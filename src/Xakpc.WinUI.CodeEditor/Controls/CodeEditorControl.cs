using System.Diagnostics;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Windows.UI.ViewManagement;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;
using Xakpc.WinUI.CodeEditor.Syntax;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Xakpc.WinUI.CodeEditor.Playground")]

namespace Xakpc.WinUI.CodeEditor.Controls;

/// <summary>A virtualized WinUI code editor with composable gutters, decorations, word wrap, and interstitial view zones.</summary>
public sealed partial class CodeEditorControl : UserControl
{
    private readonly EditorDocument _doc = new();
    private readonly EditHistory _history = new();
    private readonly SyntaxStateCache _syntax = new();
    private readonly LayoutProjection _projection = new();
    private ISyntaxHighlighter _lexer = BuiltInSyntaxHighlighter.For(DefaultLanguage);
    private readonly DispatcherQueueTimer _sync, _blink, _drag, _hoverTimer;
    private readonly UISettings _uiSettings = new();
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _queue;
    private readonly AccessibilitySettings _accessibility = new();
    private bool _isSyncingTextDp, _focused;
    private int _syncedDocVersion;
    private string? _pendingExport;
    private int _lastActiveLine;
    private TextPosition _caretDp;
    private const int SyncDebounceMs = 150;
    private long _lastEditTick;
    private XamlRoot? _root;
    private long _loadStart;
    private CanvasControl? _surface;

    // Programmatic edit transaction state (batches animated/multi-step edits into one undo unit).
    private EditTransaction? _transaction;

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
        _projection.Reset(1, _pitch, wordWrap: false);
        _blink = CreateTimer(530, true);
        _blink.Tick += (_, _) => Caret.Opacity = 1 - Caret.Opacity;
        _sync = CreateTimer(SyncDebounceMs, false);
        _sync.Tick += (_, _) => OnSyncTick();
        _drag = CreateTimer(50, true);
        _drag.Tick += (_, _) => DragTick();
        _hoverTimer = CreateTimer(220, false);
        _hoverTimer.Tick += (_, _) => OnHoverTick();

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
        Viewport.SizeChanged += (_, _) => OnViewportSizeChanged();
        Vertical.ValueChanged += (_, _) => OnScrollChanged();
        Horizontal.ValueChanged += (_, _) => OnScrollChanged();
        GotFocus += (_, _) => { _focused = true; ResetBlink(); };
        LostFocus += (_, _) =>
        {
            _pendingHighSurrogate = null;
            _focused = false;
            _history.ResetCoalescing();
            DismissHover();
            ResetBlink();
        };
        ConnectInput();
        ConnectContextMenu();
    }

    /// <inheritdoc/>
    protected override AutomationPeer OnCreateAutomationPeer() => new CodeEditorAutomationPeer(this);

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
        UpdateViewportClips();
        SyncGutterWidgets();
        SyncViewZones();
        TryApplyPendingScroll();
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
        DismissHover();
        CloseContextMenu();
        _blink.Stop();
        _sync.Stop();
        _hoverTimer.Stop();
        SyncText();
        ClearLayouts();
        DetachOverlayChildrenOnUnload();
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

    /// <summary>Sets the built-in language and loads text without a file path. A custom Highlighter still takes precedence.</summary>
    public void LoadText(string text, SyntaxLanguage language)
    {
        Language = language;
        LoadText(text);
    }

    /// <summary>Loads a new document, detects line endings and clears history, scroll offsets, and view zones.</summary>
    public void LoadText(string text)
    {
        _loadStart = Stopwatch.GetTimestamp();
        _sync.Stop();
        DismissHover();
        CloseContextMenu();
        _transaction = null;
        _pendingScroll = null;

        int oldCount = LineCount;
        _doc.SetText(text);
        _pendingExport = null;
        _history.Clear();
        _syntax.Reset(LineCount);
        ClearViewZonesInternal(repaint: false);
        _projection.Reset(LineCount, _pitch, WordWrap);
        _wrapCols = 0;
        _desiredVisualCol = null;
        _pendingHighSurrogate = null;
        _syncedDocVersion = _doc.Version;
        SetTextValue(text);
        ClearLayouts();
        UpdateWidths(0, LineCount - 1, true);
        _boundsValid = false;
        _suppressScrollEvent = true;
        try { Vertical.Value = Horizontal.Value = 0; }
        finally { _suppressScrollEvent = false; }
        UpdateBounds();
        NotifySelection();
        DocumentChanged?.Invoke(this, new DocumentChangedEventArgs(0, Math.Max(0, oldCount - 1), LineCount - oldCount, isWholeDocumentLoad: true));
        TextChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Returns current text immediately, including edits pending property synchronization.</summary>
    public string GetText()
    {
        // If a host reads pending text, share that export with the debounce timer.
        if (_syncedDocVersion == _doc.Version) return _doc.GetText();
        return _pendingExport ??= _doc.GetText();
    }

    /// <summary>Flushes any pending debounced update to the <see cref="Text"/> dependency property immediately.</summary>
    public void FlushTextSync()
    {
        _sync.Stop();
        SyncText();
    }

    /// <summary>
    /// Begins a programmatic edit transaction so subsequent <see cref="ReplaceRange"/> calls update visuals
    /// immediately and commit as one standalone undo entry on <see cref="CommitEditTransaction"/>.
    /// </summary>
    public void BeginEditTransaction()
    {
        if (_transaction is not null) return;
        _sync.Stop();
        _transaction = new EditTransaction(_doc);
        DismissHover();
    }

    /// <summary>
    /// Commits an active programmatic edit transaction as one standalone undo delta and flushes text sync.
    /// </summary>
    public void CommitEditTransaction()
    {
        if (_transaction is not { } transaction) return;
        _transaction = null;
        var change = transaction.Commit(_doc, _history);
        FlushTextSync();
        SyncGutterWidgets();
        SyncViewZones();
        DocumentChanged?.Invoke(this, change);
        TextChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Programmatically replaces a range of text without requiring user keyboard focus.
    /// </summary>
    public void ReplaceRange(
        TextPosition start,
        TextPosition end,
        string text,
        bool recordUndo = true,
        TextPosition? newAnchor = null,
        TextPosition? newCaret = null)
    {
        start = _doc.Clamp(start);
        end = _doc.Clamp(end);
        if (end < start) (start, end) = (end, start);
        ApplyRangeEdit(start, end, text ?? string.Empty, standalone: true, recordUndo, newAnchor, newCaret);
    }

    private void ScheduleSync()
    {
        if (_transaction is not null || !IsLoaded || _syncedDocVersion == _doc.Version) return;
        _lastEditTick = Environment.TickCount64;
        if (!_sync.IsRunning)
        {
            _sync.Interval = TimeSpan.FromMilliseconds(SyncDebounceMs);
            _sync.Start();
        }
    }

    private void OnSyncTick()
    {
        if (_transaction is not null || _syncedDocVersion == _doc.Version) return;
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
        string text = GetText();
        _pendingExport = null;
        _syncedDocVersion = _doc.Version;
        SetTextValue(text);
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
        if (IsReadOnly || IsInputLocked) return;
        ApplyRangeEdit(start, end, text, standalone, recordUndo: true, newAnchor, newCaret);
    }

    private void ApplyRangeEdit(TextPosition start, TextPosition end, string text, bool standalone,
        bool recordUndo, TextPosition? newAnchor, TextPosition? newCaret)
    {
        if (start == end && text.Length == 0) return;
        long timestamp = Stopwatch.GetTimestamp();
        text = EditorDocument.Normalize(text);
        int count = LineCount;
        recordUndo &= _transaction is null;
        int offset = recordUndo ? _doc.OffsetOf(start) : 0;
        int anchor = !recordUndo || _doc.Anchor == start ? offset : _doc.OffsetOf(_doc.Anchor);
        int caret = recordUndo && HasSelection ? _doc.OffsetOf(_doc.Caret) : anchor;
        string removed = recordUndo ? _doc.GetTextInRange(start, end) : string.Empty;

        UpdateWidths(start.Line, end.Line, false, remove: true);
        TextPosition after;
        if (_transaction is { } transaction)
        {
            after = transaction.Replace(_doc, start, end, text);
        }
        else
        {
            _doc.DeleteRange(start, end);
            after = _doc.InsertText(start, text);
        }
        _doc.Caret = newCaret is { } nc ? _doc.Clamp(nc) : after;
        _doc.Anchor = newAnchor is { } na ? _doc.Clamp(na) : _doc.Caret;
        if (recordUndo)
        {
            int caretAfter = _doc.Caret == after ? offset + text.Length : _doc.OffsetOf(_doc.Caret);
            int anchorAfter = HasSelection ? _doc.OffsetOf(_doc.Anchor) : caretAfter;
            if (standalone)
                _history.RecordStandaloneEdit(offset, removed, text, anchor, caret, anchorAfter, caretAfter);
            else
                _history.RecordEdit(offset, removed, text, anchor, caret, anchorAfter, caretAfter);
        }
        CommitEdit(start.Line, end.Line, LineCount - count, timestamp, suppressHostSync: _transaction is not null);
    }

    private void CommitEdit(int first, int oldEnd, int delta, long timestamp, bool suppressHostSync = false)
    {
        _pendingExport = null;
        _activeZone = null;
        // Restore the width counts before a hover callback or custom lexer can query the view.
        int newEnd = oldEnd + delta;
        UpdateWidths(first, newEnd, false);
        DismissHover();
        _desiredVisualCol = null;
        _pendingHighSurrogate = null;
        _projection.ApplyLineDelta(first, oldEnd, delta);
        if (WordWrap && _wrapCols > 0)
        {
            for (int i = first; i <= newEnd; i++)
                _projection.SetVisualRowCount(i, WordWrapMetrics.CountWrappedRows(_doc.Lines[i], _wrapCols, TabSize));
            if (delta != 0) ClearWrappedLayouts();
        }
        if (delta != 0)
            ShiftDecorationsAndZones(first, oldEnd, delta);
        _syntax.Edited(first, oldEnd, delta, LastVisible, _doc, _lexer);
        // Custom gutters may bind widgets to the edited text even at the same width.
        if (WordWrap || _customGutterLanes is not null) _boundsValid = false;
        UpdateBounds(repaint: false);
        NotifySelection();
        if (!suppressHostSync)
        {
            ScheduleSync();
            Metrics.Commit.Add(Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
            DocumentChanged?.Invoke(this, new DocumentChangedEventArgs(first, oldEnd, delta));
            TextChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void NotifySelection(bool reveal = true)
    {
        if (_caretDp != _doc.Caret)
        {
            _caretDp = _doc.Caret;
            CaretPosition = _doc.Caret;
        }
        int active = _doc.Caret.Line;
        int prevActive = _lastActiveLine;
        _lastActiveLine = active;
        var prevZone = _lastActiveZone;
        _lastActiveZone = _activeZone;

        if (reveal) EnsureCaretVisible(repaint: false);
        Repaint();
        ResetBlink(positionCaret: false);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        if (SelectionMode == EditorSelectionMode.LineCursor &&
            (prevActive != active || !ReferenceEquals(prevZone, _lastActiveZone)))
            LineCursorChanged?.Invoke(this, new LineCursorChangedEventArgs(prevActive, active, prevZone, _lastActiveZone));
    }
}
