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
    private int _lastActiveLine;
    private TextPosition _caretDp;
    private const int SyncDebounceMs = 150;
    private long _lastEditTick;
    private XamlRoot? _root;
    private long _loadStart;
    private CanvasControl? _surface;

    // Programmatic edit transaction state (batches animated/multi-step edits into one undo unit).
    private bool _inTransaction;
    private string? _txOriginalText;
    private int _txOriginalAnchor;
    private int _txOriginalCaret;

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

    /// <summary>Loads a new document, detects line endings and clears history, scroll offsets, and view zones.</summary>
    public void LoadText(string text)
    {
        _loadStart = Stopwatch.GetTimestamp();
        _sync.Stop();
        DismissHover();
        _inTransaction = false;
        _txOriginalText = null;
        _pendingScrollLine = null;
        _pendingScrollZoneId = null;

        int oldCount = LineCount;
        _doc.SetText(text);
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
    public string GetText() => _doc.GetText();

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
        if (_inTransaction) return;
        _inTransaction = true;
        _txOriginalText = _doc.GetText();
        _txOriginalAnchor = _doc.OffsetOf(_doc.Anchor);
        _txOriginalCaret = _doc.OffsetOf(_doc.Caret);
        DismissHover();
    }

    /// <summary>
    /// Commits an active programmatic edit transaction as one standalone undo delta and flushes text sync.
    /// </summary>
    public void CommitEditTransaction()
    {
        if (!_inTransaction) return;
        string original = _txOriginalText ?? string.Empty;
        int oldAnchor = _txOriginalAnchor;
        int oldCaret = _txOriginalCaret;
        _inTransaction = false;
        _txOriginalText = null;

        string current = _doc.GetText();
        if (!string.Equals(original, current, StringComparison.Ordinal))
        {
            (int prefix, int suffix) = CommonEdges(original, current);
            int oldMidLen = original.Length - prefix - suffix;
            string oldMid = original.Substring(prefix, oldMidLen);
            string newMid = current.Substring(prefix, current.Length - prefix - suffix);
            int newAnchor = _doc.OffsetOf(_doc.Anchor);
            int newCaret = _doc.OffsetOf(_doc.Caret);
            _history.RecordStandaloneEdit(prefix, oldMid, newMid, oldAnchor, oldCaret, newAnchor, newCaret);
        }

        FlushTextSync();
        SyncGutterWidgets();
        SyncViewZones();
        DocumentChanged?.Invoke(this, new DocumentChangedEventArgs(0, Math.Max(0, LineCount - 1), 0, isWholeDocumentLoad: false));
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
        if (start == end && string.IsNullOrEmpty(text)) return;

        long timestamp = Stopwatch.GetTimestamp();
        text = EditorDocument.Normalize(text ?? string.Empty);
        int count = LineCount;
        int offset = _doc.OffsetOf(start);
        int anchor = _doc.Anchor == start ? offset : _doc.OffsetOf(_doc.Anchor);
        int caret = HasSelection ? _doc.OffsetOf(_doc.Caret) : anchor;
        string removed = recordUndo && !_inTransaction ? _doc.GetTextInRange(start, end) : string.Empty;

        UpdateWidths(start.Line, end.Line, false, remove: true);
        _doc.DeleteRange(start, end);
        var after = _doc.InsertText(start, text);
        _doc.Caret = newCaret is { } nc ? _doc.Clamp(nc) : after;
        _doc.Anchor = newAnchor is { } na ? _doc.Clamp(na) : _doc.Caret;

        if (recordUndo && !_inTransaction)
        {
            int anchorAfter = newAnchor is null ? offset + text.Length : _doc.OffsetOf(_doc.Anchor);
            int caretAfter = newCaret is null ? offset + text.Length : _doc.OffsetOf(_doc.Caret);
            _history.RecordStandaloneEdit(offset, removed, text, anchor, caret, anchorAfter, caretAfter);
        }

        CommitEdit(start.Line, end.Line, LineCount - count, timestamp, suppressHostSync: _inTransaction);
    }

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
        if (IsReadOnly || IsInputLocked || (start == end && text.Length == 0)) return;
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

    private void CommitEdit(int first, int oldEnd, int delta, long timestamp, bool suppressHostSync = false)
    {
        DismissHover();
        _desiredVisualCol = null;
        _pendingHighSurrogate = null;
        _projection.ApplyLineDelta(first, oldEnd, delta);
        if (WordWrap && _wrapCols > 0)
        {
            int lastUpdated = Math.Min(LineCount - 1, oldEnd + Math.Max(0, delta));
            for (int i = first; i <= lastUpdated; i++)
                _projection.SetVisualRowCount(i, WordWrapMetrics.CountWrappedRows(_doc.Lines[i], _wrapCols, TabSize));
            if (delta != 0) ClearWrappedLayouts();
        }
        if (delta != 0)
            ShiftDecorationsAndZones(first, oldEnd, delta);
        _syntax.Edited(first, oldEnd, delta, LastVisible, _doc, _lexer);
        UpdateWidths(first, Math.Min(LineCount - 1, oldEnd + Math.Max(0, delta)), false);
        _boundsValid = false;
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

    private void NotifySelection()
    {
        if (_caretDp != _doc.Caret)
        {
            _caretDp = _doc.Caret;
            CaretPosition = _doc.Caret;
        }
        int active = _doc.Caret.Line;
        int prevActive = _lastActiveLine;
        _lastActiveLine = active;

        EnsureCaretVisible(repaint: false);
        Repaint();
        ResetBlink(positionCaret: false);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        if (SelectionMode == EditorSelectionMode.LineCursor && prevActive != active)
            LineCursorChanged?.Invoke(this, new LineCursorChangedEventArgs(prevActive, active));
    }

    private static (int PrefixLength, int SuffixLength) CommonEdges(string current, string target)
    {
        int prefix = 0;
        int shared = Math.Min(current.Length, target.Length);
        while (prefix < shared && current[prefix] == target[prefix]) prefix++;
        if (prefix > 0 && prefix < current.Length && prefix < target.Length &&
            (char.IsHighSurrogate(current[prefix - 1]) || char.IsHighSurrogate(target[prefix - 1])))
            prefix--;

        int suffix = 0;
        int maxSuffix = shared - prefix;
        while (suffix < maxSuffix && current[current.Length - suffix - 1] == target[target.Length - suffix - 1])
            suffix++;
        int cs = current.Length - suffix;
        int ts = target.Length - suffix;
        if (suffix > 0 &&
            ((cs < current.Length && char.IsLowSurrogate(current[cs])) ||
             (ts < target.Length && char.IsLowSurrogate(target[ts]))))
            suffix--;

        return (prefix, suffix);
    }
}
