using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Controls;

public sealed partial class CodeEditorControl
{
    private Action? _pendingScroll;
    private int? _revealWhenMeasured;
    private (double Y, double X, double Height, double MaxY, double MaxX) _lastView;
    private ViewZone? _activeZone, _lastActiveZone;
    private Border? _zoneCursor;

    private bool HasLayout => IsLoaded && Viewport is not null && Viewport.ActualHeight > 0;

    // ─── Scroll position ─────────────────────────────────────────────────────

    /// <summary>Current vertical scroll offset in DIPs.</summary>
    public double VerticalOffset => Vertical.Value;

    /// <summary>Current horizontal scroll offset in DIPs. Always zero when <see cref="WordWrap"/> is on.</summary>
    public double HorizontalOffset => Horizontal.Value;

    /// <summary>Largest vertical offset for the current content and viewport.</summary>
    public double ScrollableHeight => Vertical.Maximum;

    /// <summary>Largest horizontal offset for the current content and viewport.</summary>
    public double ScrollableWidth => Horizontal.Maximum;

    /// <summary>Height of the visible text area in DIPs.</summary>
    public double ViewportHeight => Viewport.ActualHeight;

    /// <summary>Raised after a scroll offset, scroll range, or the viewport height changes.</summary>
    public event EventHandler? ViewChanged;

    /// <summary>
    /// Scrolls to a vertical offset in DIPs, clamped to the scroll range. Defers cleanly if not yet laid out.
    /// To keep the position across <see cref="LoadText(string)"/>, read <see cref="VerticalOffset"/> first,
    /// add the View Zones again, and then call this method.
    /// </summary>
    public void ScrollToVerticalOffset(double offset)
    {
        if (!double.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset));
        if (DeferScroll(() => ScrollToVerticalOffset(offset))) return;
        Vertical.Value = Math.Clamp(offset, 0, Vertical.Maximum);
    }

    /// <summary>Scrolls to a horizontal offset in DIPs, clamped to the scroll range.</summary>
    public void ScrollToHorizontalOffset(double offset)
    {
        if (!double.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset));
        Horizontal.Value = Math.Clamp(offset, 0, Horizontal.Maximum);
    }

    /// <summary>Scrolls the shortest distance that shows a line. Does nothing if the line is fully visible.</summary>
    public void RevealLine(int lineIndex)
    {
        if (DeferScroll(() => RevealLine(lineIndex))) return;
        int line = Math.Clamp(lineIndex, 0, LineCount - 1);
        Reveal(_projection.GetLineTop(line), _projection.GetLineCodeHeight(line));
    }

    /// <summary>Scrolls the shortest distance that shows a View Zone. Shows the top of a zone taller than the viewport.</summary>
    public void RevealViewZone(ViewZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (!_viewZonesById.ContainsKey(zone.Id) || DeferScroll(() => RevealViewZone(zone))) return;
        // The first measurement can be taller than the estimate. Reveal the zone again at its real height.
        _revealWhenMeasured = zone.HeightMeasured ? null : zone.Id;
        if (_projection.TryGetZoneBounds(zone.Id, out double top, out double height, out _))
            Reveal(top, height);
    }

    private void Reveal(double top, double height)
    {
        double view = Math.Max(_pitch, Viewport.ActualHeight - (Horizontal.Visibility == Visibility.Visible ? ScrollBarThickness : 0));
        double next = Math.Min(top, Math.Max(Vertical.Value, top + height - view));
        if (Math.Abs(next - Vertical.Value) > 0.0001) Vertical.Value = Math.Clamp(next, 0, Vertical.Maximum);
    }

    // A new scroll request replaces an older one that still waits for layout.
    private bool DeferScroll(Action scroll)
    {
        bool defer = !HasLayout;
        _pendingScroll = defer ? scroll : null;
        return defer;
    }

    private void TryApplyPendingScroll()
    {
        if (_pendingScroll is not { } scroll || !HasLayout) return;
        _pendingScroll = null;
        scroll();
    }

    private void NotifyViewChanged()
    {
        var view = (Vertical.Value, Horizontal.Value, Viewport.ActualHeight, Vertical.Maximum, Horizontal.Maximum);
        if (view == _lastView) return;
        _lastView = view;
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    // ─── Offsets ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Converts a position to a flat UTF-16 offset. Each line separator counts as one character,
    /// also when <see cref="LineEnding"/> is CRLF.
    /// </summary>
    public int GetOffset(TextPosition position) => _doc.OffsetOf(position);

    /// <summary>Converts a flat offset from <see cref="GetOffset"/> to a position, clamped to the document.</summary>
    public TextPosition GetPosition(int offset) => _doc.PositionAt(offset);

    // ─── View Zone cursor ────────────────────────────────────────────────────

    /// <summary>
    /// The View Zone that holds the line cursor, or <c>null</c> when a code line holds it. Setting a zone moves
    /// <see cref="CaretPosition"/> to its anchor line and reveals the zone. The zone does not need
    /// <see cref="ViewZone.IsCursorStop"/>, which only controls the arrow keys and clicks.
    /// </summary>
    /// <exception cref="InvalidOperationException">The mode is not <see cref="EditorSelectionMode.LineCursor"/>.</exception>
    /// <exception cref="ArgumentException">The zone is not in this editor.</exception>
    public ViewZone? ActiveViewZone
    {
        get => _activeZone;
        set
        {
            if (value is not null)
            {
                if (SelectionMode != EditorSelectionMode.LineCursor)
                    throw new InvalidOperationException("A View Zone can be active only in LineCursor mode.");
                if (!_viewZonesById.TryGetValue(value.Id, out var known) || !ReferenceEquals(known, value))
                    throw new ArgumentException("Add the View Zone to this editor first.", nameof(value));
            }
            SetActiveZone(value, reveal: true);
        }
    }

    /// <summary>
    /// Returns the live element of a View Zone, for example to place a flyout, or <c>null</c> while the zone is offscreen.
    /// </summary>
    public UIElement? GetViewZoneElement(ViewZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return _mountedZoneHosts.TryGetValue(zone.Id, out var host) && host.Visibility == Visibility.Visible
            ? host.Child
            : null;
    }

    private void SetActiveZone(ViewZone? zone, bool reveal)
    {
        if (!ReferenceEquals(zone, _activeZone))
        {
            _activeZone = zone;
            if (zone is not null)
            {
                _desiredVisualCol = null;
                _pendingHighSurrogate = null;
                _history.ResetCoalescing();
                _doc.Anchor = _doc.Caret = new(zone.LineIndex, 0);
            }
            NotifySelection(reveal);
        }
        if (reveal && zone is not null && ReferenceEquals(zone, _activeZone)) RevealViewZone(zone);
    }

    private void MoveLineCursor(int direction)
    {
        var (line, zoneId) = _projection.MoveCursor(_doc.Caret.Line, _activeZone?.Id ?? -1, direction);
        if (_viewZonesById.TryGetValue(zoneId, out var zone)) SetActiveZone(zone, reveal: true);
        else Move(new(line, 0), false);
    }

    private void OnZonePressed(int zoneId)
    {
        if (SelectionMode != EditorSelectionMode.LineCursor || IsInputLocked ||
            !_viewZonesById.TryGetValue(zoneId, out var zone) || !zone.IsCursorStop) return;
        // Do not scroll: the control under the pointer must stay there until the click ends.
        SetActiveZone(zone, reveal: false);
        _queue.TryEnqueue(() =>
        {
            if (IsLoaded && !IsFocusInsideChildOverlay()) Focus(FocusState.Pointer);
        });
    }

    // XAML zones cover the canvas, so the accent bar of an active zone is also XAML.
    private void SyncZoneCursor()
    {
        if (_activeZone is not { } zone || !_mountedZoneHosts.ContainsKey(zone.Id) ||
            !_projection.TryGetZoneBounds(zone.Id, out double top, out double height, out _))
        {
            if (_zoneCursor is not null) _zoneCursor.Visibility = Visibility.Collapsed;
            return;
        }

        _zoneCursor ??= new Border { Width = 2, IsHitTestVisible = false };
        if (!ViewZoneLayer.Children.Contains(_zoneCursor))
        {
            Canvas.SetZIndex(_zoneCursor, 1);
            ViewZoneLayer.Children.Add(_zoneCursor);
        }
        if (_zoneCursor.Background is not SolidColorBrush brush || brush.Color != _accentColor)
            _zoneCursor.Background = new SolidColorBrush(_accentColor);
        _zoneCursor.Height = height;
        Canvas.SetTop(_zoneCursor, Snap(top - Vertical.Value));
        _zoneCursor.Visibility = Visibility.Visible;
    }

    // ─── Keys and options ────────────────────────────────────────────────────

    /// <summary>
    /// Raised before the editor processes a key, also in read-only mode and while <see cref="IsInputLocked"/> is true.
    /// Hosts can replace a command or let a key continue to the page. Not raised while a control inside a
    /// View Zone or gutter widget has focus.
    /// </summary>
    public event EventHandler<EditorKeyEventArgs>? PreviewEditorKeyDown;

    /// <summary>Identifies the <see cref="ShowCaretWhenInputLocked"/> dependency property.</summary>
    public static readonly DependencyProperty ShowCaretWhenInputLockedProperty = DependencyProperty.Register(
        nameof(ShowCaretWhenInputLocked), typeof(bool), typeof(CodeEditorControl),
        new PropertyMetadata(false, (sender, _) => ((CodeEditorControl)sender).ResetBlink()));

    /// <summary>Keeps the caret visible while <see cref="IsInputLocked"/> is true, for animated edits. Defaults to false.</summary>
    public bool ShowCaretWhenInputLocked
    {
        get => GetValue(ShowCaretWhenInputLockedProperty) is bool value && value;
        set => SetValue(ShowCaretWhenInputLockedProperty, value);
    }

    /// <summary>Identifies the <see cref="CopyLineWithoutSelection"/> dependency property.</summary>
    public static readonly DependencyProperty CopyLineWithoutSelectionProperty = DependencyProperty.Register(
        nameof(CopyLineWithoutSelection), typeof(bool), typeof(CodeEditorControl), new PropertyMetadata(true));

    /// <summary>Lets Copy and Cut use the current line when nothing is selected. Defaults to true.</summary>
    public bool CopyLineWithoutSelection
    {
        get => GetValue(CopyLineWithoutSelectionProperty) is bool value ? value : true;
        set => SetValue(CopyLineWithoutSelectionProperty, value);
    }

    internal bool CanShowCaret =>
        SelectionMode == EditorSelectionMode.Caret && (!IsInputLocked || ShowCaretWhenInputLocked);

    /// <summary>Runs the host preview and then the editor command. Returns true when the key is consumed.</summary>
    internal bool SendKey(VirtualKey key, VirtualKeyModifiers modifiers)
    {
        _suppressCharacter = false;
        if (PreviewEditorKeyDown is { } preview)
        {
            var args = new EditorKeyEventArgs(key, modifiers);
            preview.Invoke(this, args);
            _suppressCharacter = args.Handled || args.PassThrough;
            if (_suppressCharacter) return args.Handled;
        }
        return !modifiers.HasFlag(VirtualKeyModifiers.Menu) && ProcessKey(key,
            modifiers.HasFlag(VirtualKeyModifiers.Shift), modifiers.HasFlag(VirtualKeyModifiers.Control));
    }
}
