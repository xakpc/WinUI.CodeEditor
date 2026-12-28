using System.Diagnostics;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI.ViewManagement;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Syntax;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Xakpc.WinUI.CodeEditor.Playground")]

namespace Xakpc.WinUI.CodeEditor.Controls;

/// <summary>A virtualized WinUI code editor with a fixed gutter and per-line syntax highlighting.</summary>
public sealed partial class CodeEditorControl : UserControl
{
    private readonly EditorDocument _doc = new();
    private readonly EditHistory _history = new();
    private readonly SyntaxStateCache _syntax = new();
    private ISyntaxHighlighter _lexer = BuiltInSyntaxHighlighter.For(DefaultLanguage);
    private readonly DispatcherQueueTimer _sync, _blink, _drag;
    private readonly UISettings _uiSettings = new();
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _queue;
    private readonly AccessibilitySettings _accessibility = new();
    private bool _isSyncingTextDp, _focused;
    private int _syncedDocVersion;
    private TextPosition _caretDp;
    private const int SyncDebounceMs = 150;
    private long _lastEditTick;
    private XamlRoot? _root;
    private long _loadStart;
    private CanvasControl? _surface;
    internal EditorMetrics Metrics { get; } = new();
    internal int SelectionLength => HasSelection ? _doc.OffsetOf(SelectionEnd) - _doc.OffsetOf(SelectionStart) : 0;
    internal int VisualColumn => Visual(_doc.Caret);
    internal string FirstLine => _doc.Lines[0];

    /// <summary>Creates an empty editable document with Markdown highlighting.</summary>
    public CodeEditorControl()
    {
        _queue = DispatcherQueue;
        InitializeComponent();
        _syntax.Reset(1);
        _blink = CreateTimer(530, true);
        _blink.Tick += (_, _) => Caret.Opacity = 1 - Caret.Opacity;
        _sync = CreateTimer(SyncDebounceMs, false);
        _sync.Tick += (_, _) => OnSyncTick();
        _drag = CreateTimer(50, true);
        _drag.Tick += (_, _) => DragTick();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        DisabledProbe.ActualThemeChanged += (_, _) => RefreshPalette();
        IsEnabledChanged += (_, _) =>
        {
            if (!IsEnabled)
            {
                _focused = false;
                ResetBlink();
            }
            RefreshPalette();
        };
        RegisterPropertyChangedCallback(FontSizeProperty, (_, _) => ResetFormat());
        RegisterPropertyChangedCallback(FontFamilyProperty, (_, _) => ResetFormat());
        RegisterPropertyChangedCallback(BackgroundProperty, (_, _) => RefreshPalette());
        RegisterPropertyChangedCallback(ForegroundProperty, (_, _) => RefreshPalette());
        RegisterPropertyChangedCallback(BorderBrushProperty, (_, _) => RefreshPalette());
        Viewport.SizeChanged += (_, _) => UpdateBounds();
        Vertical.ValueChanged += (_, _) => Repaint();
        Horizontal.ValueChanged += (_, _) => Repaint();
        GotFocus += (_, _) => { _focused = true; ResetBlink(); };
        LostFocus += (_, _) =>
        {
            _pendingHighSurrogate = null;
            _focused = false;
            _history.ResetCoalescing();
            ResetBlink();
        };
        ConnectInput();
    }

    private DispatcherQueueTimer CreateTimer(int ms, bool repeat)
    {
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(ms);
        timer.IsRepeating = repeat;
        return timer;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        if (_surface is not null) return;
        _root = XamlRoot;
        _root.Changed += RootChanged;
        _uiSettings.ColorValuesChanged += SystemColorsChanged;
        RefreshPalette();
        _surface = new CanvasControl { IsHitTestVisible = false };
        _surface.CreateResources += CreateResources;
        _surface.Draw += Draw;
        Viewport.Children.Insert(0, _surface);
        _surface.Invalidate();
        ResetBlink();
        ScheduleSync();
    }

    private void RootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        if (sender.RasterizationScale != _scale) ResetFormat();
    }

    private void SystemColorsChanged(UISettings sender, object args) =>
        _queue.TryEnqueue(RefreshPalette);

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        if (_root is not null) _root.Changed -= RootChanged;
        _root = null;
        _uiSettings.ColorValuesChanged -= SystemColorsChanged;
        _focused = false;
        _pendingHighSurrogate = null;
        StopDrag();
        _blink.Stop();
        _sync.Stop();
        SyncText();
        ClearLayouts();
        _boundsValid = false;
        _caretVisible = false;
        _caretLeft = float.NaN;
        _caretTop = float.NaN;
        _format?.Dispose();
        _format = null;
        if (_surface is { } surface)
        {
            _surface = null;
            surface.Draw -= Draw;
            surface.CreateResources -= CreateResources;
            surface.RemoveFromVisualTree();
            if (Viewport.Children.Contains(surface)) Viewport.Children.Remove(surface);
        }
    }

    /// <summary>Loads a new document, detects line endings and clears history and scroll offsets.</summary>
    public void LoadText(string text)
    {
        _loadStart = Stopwatch.GetTimestamp();
        _sync.Stop();
        _doc.SetText(text);
        _history.Clear();
        _syntax.Reset(LineCount);
        _desiredVisualCol = null;
        _pendingHighSurrogate = null;
        _syncedDocVersion = _doc.Version;
        SetTextValue(text);
        ClearLayouts();
        UpdateWidths(0, LineCount - 1, true);
        Vertical.Value = Horizontal.Value = 0;
        UpdateBounds();
        NotifySelection();
        TextChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Returns current text immediately, including edits pending property synchronization.</summary>
    public string GetText() => _doc.GetText();

    private void ScheduleSync()
    {
        if (!IsLoaded || _syncedDocVersion == _doc.Version) return;
        _lastEditTick = Environment.TickCount64;
        if (!_sync.IsRunning)
        {
            _sync.Interval = TimeSpan.FromMilliseconds(SyncDebounceMs);
            _sync.Start();
        }
    }

    private void OnSyncTick()
    {
        if (_syncedDocVersion == _doc.Version) return;
        long elapsed = Environment.TickCount64 - _lastEditTick;
        if (elapsed < SyncDebounceMs - 5)
        {
            _sync.Interval = TimeSpan.FromMilliseconds(Math.Max(10, SyncDebounceMs - elapsed));
            _sync.Start();
            return;
        }
        SyncText();
    }

    private void SyncText()
    {
        if (_syncedDocVersion == _doc.Version) return;
        _syncedDocVersion = _doc.Version;
        SetTextValue(GetText());
    }

    private void SetTextValue(string text)
    {
        if (Text == text) return;
        _isSyncingTextDp = true;
        try { SetValue(TextProperty, text); }
        finally { _isSyncingTextDp = false; }
    }

    internal void Insert(string text, bool standalone = true) =>
        ApplyUserRangeEdit(SelectionStart, SelectionEnd, text, standalone);

    private void ApplyUserRangeEdit(TextPosition start, TextPosition end, string text, bool standalone,
        TextPosition? newAnchor = null, TextPosition? newCaret = null)
    {
        if (IsReadOnly || (start == end && text.Length == 0)) return;
        long timestamp = Stopwatch.GetTimestamp();
        text = EditorDocument.Normalize(text);
        int count = LineCount;
        int offset = _doc.OffsetOf(start);
        int anchor = _doc.Anchor == start ? offset : _doc.OffsetOf(_doc.Anchor);
        int caret = HasSelection ? _doc.OffsetOf(_doc.Caret) : anchor;
        string removed = _doc.GetTextInRange(start, end);
        UpdateWidths(start.Line, end.Line, false, remove: true);
        _doc.DeleteRange(start, end);
        var after = _doc.InsertText(start, text);
        _doc.Caret = newCaret ?? after;
        _doc.Anchor = newAnchor ?? _doc.Caret;
        int anchorAfter = newAnchor is null ? offset + text.Length : _doc.OffsetOf(_doc.Anchor);
        int caretAfter = newCaret is null ? offset + text.Length : _doc.OffsetOf(_doc.Caret);
        if (standalone)
            _history.RecordStandaloneEdit(offset, removed, text, anchor, caret, anchorAfter, caretAfter);
        else
            _history.RecordEdit(offset, removed, text, anchor, caret, anchorAfter, caretAfter);
        CommitEdit(start.Line, end.Line, LineCount - count, timestamp);
    }

    private void CommitEdit(int first, int oldEnd, int delta, long timestamp)
    {
        _desiredVisualCol = null;
        _pendingHighSurrogate = null;
        _syntax.Edited(first, oldEnd, delta, LastVisible, _doc, _lexer);
        UpdateWidths(first, oldEnd + delta, false);
        UpdateBounds(repaint: false);
        NotifySelection();
        ScheduleSync();
        Metrics.Commit.Add(Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
        TextChanged?.Invoke(this, EventArgs.Empty);
    }

    private void NotifySelection()
    {
        if (_caretDp != _doc.Caret)
        {
            _caretDp = _doc.Caret;
            CaretPosition = _doc.Caret;
        }
        EnsureCaretVisible(repaint: false);
        Repaint();
        ResetBlink(positionCaret: false);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
