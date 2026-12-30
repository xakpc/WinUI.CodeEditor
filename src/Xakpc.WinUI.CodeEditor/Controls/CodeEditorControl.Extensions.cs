using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Controls;

public sealed partial class CodeEditorControl
{
    private readonly record struct ResolvedGutterLane(
        GutterLane Lane,
        double Left,
        double Width,
        int NumberColumns,
        double NumberColumnWidth);

    private readonly Dictionary<int, LineDecoration> _lineDecorations = [];
    // The unnamed layer is always first. Named layers draw above it in the order of their first use.
    private readonly List<(string Name, RangeDecoration[] Items)> _rangeLayers = [(string.Empty, [])];
    private readonly Dictionary<int, List<RangeDecoration>> _overlaysByLine = [];
    private Dictionary<int, List<RangeDecoration>>? _stylesByLine;

    private readonly LineNumberGutterLane _defaultNumberLane = new();
    private List<GutterLane>? _customGutterLanes;
    private readonly List<ResolvedGutterLane> _resolvedLanes = [];
    private readonly Dictionary<WidgetGutterLane, List<UIElement>> _widgetPools = [];
    private readonly Dictionary<WidgetGutterLane, UIElement?> _hoverWidgets = [];
    private readonly Dictionary<WidgetGutterLane, int> _hoverWidgetLines = [];
    private int _hoveredLine = -1;

    private TextPosition? _pendingHoverPos;
    private TextPosition? _activeHoverPos;
    private (TextPosition Start, TextPosition End)? _activeHoverRange;
    private bool _hoverVisible;

    /// <summary>Assigns a per-line visual decoration (background tint, gutter tint, or left accent bar).</summary>
    public void SetLineDecoration(int lineIndex, LineDecoration decoration)
    {
        if (lineIndex < 0) return;
        _lineDecorations[lineIndex] = decoration;
        _surface?.Invalidate();
    }

    /// <summary>Removes any per-line decoration on <paramref name="lineIndex"/>.</summary>
    public void RemoveLineDecoration(int lineIndex)
    {
        if (_lineDecorations.Remove(lineIndex))
            _surface?.Invalidate();
    }

    /// <summary>Removes all per-line decorations.</summary>
    public void ClearLineDecorations()
    {
        if (_lineDecorations.Count == 0) return;
        _lineDecorations.Clear();
        _surface?.Invalidate();
    }

    /// <summary>
    /// Replaces the inline range decorations (highlights, underlines, squiggles, or foreground overrides)
    /// of the unnamed layer. Named layers do not change.
    /// </summary>
    public void SetRangeDecorations(IEnumerable<RangeDecoration>? decorations) =>
        SetRangeDecorations(string.Empty, decorations);

    /// <summary>
    /// Replaces the inline range decorations of one layer. Use layers when independent features, such as search
    /// and diagnostics, decorate the same editor. A named layer draws above the unnamed layer and above the named
    /// layers that were used before it.
    /// </summary>
    /// <param name="layer">Layer name, case-sensitive. An empty string is the unnamed layer.</param>
    /// <param name="decorations">The new decorations, or <c>null</c> to clear the layer.</param>
    public void SetRangeDecorations(string layer, IEnumerable<RangeDecoration>? decorations)
    {
        ArgumentNullException.ThrowIfNull(layer);
        RangeDecoration[] items = decorations is null ? [] : [.. decorations];
        int index = _rangeLayers.FindIndex(entry => entry.Name == layer);
        if (items.Length == 0 && (index < 0 || _rangeLayers[index].Items.Length == 0)) return;
        // Keep the entry of an empty layer. The draw order must not change when a host sets the layer again.
        if (index < 0) _rangeLayers.Add((layer, items));
        else _rangeLayers[index] = (layer, items);
        RebuildRangeDecorations();
    }

    private void RebuildRangeDecorations()
    {
        _overlaysByLine.Clear();
        Dictionary<int, List<RangeDecoration>>? styles = null;
        foreach (var (_, items) in _rangeLayers)
        {
            foreach (var dec in items)
            {
                var start = dec.Start <= dec.End ? dec.Start : dec.End;
                var end = dec.Start <= dec.End ? dec.End : dec.Start;
                if (start == end) continue;
                var normalized = dec with { Start = start, End = end };
                var target = dec.Kind is DecorationKind.Foreground or DecorationKind.Underline
                    ? (styles ??= []) : _overlaysByLine;
                for (int line = Math.Max(0, start.Line); line <= end.Line; line++)
                {
                    if (!target.TryGetValue(line, out var list))
                    {
                        list = [];
                        target[line] = list;
                    }
                    list.Add(normalized);
                }
            }
        }

        // Only foreground and underline are recorded into the glyph command list.
        // Preserve the list identity for each unchanged line, including mixed updates.
        if (styles is not null && _stylesByLine is not null)
        {
            foreach (var (line, next) in styles)
            {
                if (_stylesByLine.TryGetValue(line, out var previous) && previous.SequenceEqual(next))
                    styles[line] = previous;
            }
        }
        _stylesByLine = styles;
        _surface?.Invalidate();
    }

    /// <summary>Removes the inline range decorations of the unnamed layer. Named layers do not change.</summary>
    public void ClearRangeDecorations() => SetRangeDecorations(string.Empty, null);

    /// <summary>Removes the inline range decorations of one layer.</summary>
    public void ClearRangeDecorations(string layer) => SetRangeDecorations(layer, null);

    /// <summary>
    /// Configures composable gutter lanes (such as dual diff line numbers, marker lanes, and interactive
    /// widget lanes). Pass <c>null</c> to restore the default single-column line number gutter.
    /// </summary>
    public void SetGutterLanes(IEnumerable<GutterLane>? lanes)
    {
        ClearGutterWidgetPools();
        _customGutterLanes = lanes is null ? null : [.. lanes];
        _boundsValid = false;
        ClearLayouts();
        UpdateBounds();
        SyncGutterWidgets();
    }

    /// <summary>Repaints the gutter and rebinds visible widget gutter lanes without reloading text.</summary>
    public void RefreshGutter()
    {
        _boundsValid = false;
        UpdateBounds(repaint: false);
        SyncGutterWidgets();
        _surface?.Invalidate();
    }

    /// <summary>Dismisses any active hover card immediately.</summary>
    public void DismissHover()
    {
        if (_hoverTimer.IsRunning) _hoverTimer.Stop();
        _pendingHoverPos = null;
        bool wasActive = _hoverVisible || _activeHoverPos is not null;
        _activeHoverPos = null;
        _activeHoverRange = null;
        _hoverVisible = false;
        if (HoverHost is not null)
        {
            if (HoverHost.Visibility != Visibility.Collapsed)
                HoverHost.Visibility = Visibility.Collapsed;
            if (HoverHost.Child is not null)
                HoverHost.Child = null;
        }
        if (HoverOverlay is not null && HoverOverlay.Visibility != Visibility.Collapsed)
            HoverOverlay.Visibility = Visibility.Collapsed;
        if (wasActive)
            HoverDismissed?.Invoke(this, EventArgs.Empty);
    }

    private double ComputeGutterLayout()
    {
        _resolvedLanes.Clear();
        double x = 0;
        double prevLeft = 0;
        double prevWidth = 0;

        if (_customGutterLanes is null)
        {
            if (!ShowLineNumbers) return 0;
            double width = Snap(20 + Math.Max(2, CountDigits(LineCount)) * _advance);
            _resolvedLanes.Add(new ResolvedGutterLane(_defaultNumberLane, 0, width, 1, width - 20));
            return width;
        }

        foreach (var lane in _customGutterLanes)
        {
            if (!lane.IsVisible) continue;
            if (lane is LineNumberGutterLane numLane)
            {
                if (!ShowLineNumbers && numLane.Provider is null) continue;
                int cols = Math.Max(1, numLane.Provider?.ColumnCount ?? 1);
                int minDigits = Math.Max(1, numLane.Provider?.MinDigits ?? 2);
                int digits = Math.Max(minDigits, CountDigits(LineCount));
                double colW = Math.Ceiling(digits * _advance);
                double autoW = numLane.HorizontalPadding * 2 + cols * colW + Math.Max(0, cols - 1) * numLane.ColumnSpacing;
                double w = Snap(lane.Width > 0 ? lane.Width : autoW);
                double effectiveColW = Math.Max(_advance, (w - numLane.HorizontalPadding * 2 - Math.Max(0, cols - 1) * numLane.ColumnSpacing) / cols);
                double left = lane.OverlaysPreviousLane ? prevLeft : x;
                double resolvedW = lane.OverlaysPreviousLane && lane.Width <= 0 ? prevWidth : w;
                _resolvedLanes.Add(new ResolvedGutterLane(lane, left, resolvedW, cols, effectiveColW));
                if (!lane.OverlaysPreviousLane)
                {
                    prevLeft = x;
                    prevWidth = resolvedW;
                    x += resolvedW;
                }
            }
            else
            {
                double w = Snap(Math.Max(0, lane.Width));
                double left = lane.OverlaysPreviousLane ? prevLeft : x;
                double resolvedW = lane.OverlaysPreviousLane && w <= 0 ? prevWidth : w;
                _resolvedLanes.Add(new ResolvedGutterLane(lane, left, resolvedW, 0, 0));
                if (!lane.OverlaysPreviousLane)
                {
                    prevLeft = x;
                    prevWidth = resolvedW;
                    x += resolvedW;
                }
            }
        }

        return x;
    }

    private void SyncGutterWidgets()
    {
        if (!IsLoaded || GutterWidgetLayer is null || _pitch <= 0) return;

        bool hasAnyWidgetLane = false;
        foreach (var resolved in _resolvedLanes)
        {
            if (resolved.Lane is WidgetGutterLane)
            {
                hasAnyWidgetLane = true;
                break;
            }
        }
        if (!hasAnyWidgetLane)
        {
            if (GutterWidgetLayer.Visibility != Visibility.Collapsed)
                GutterWidgetLayer.Visibility = Visibility.Collapsed;
            return;
        }
        if (GutterWidgetLayer.Visibility != Visibility.Visible)
            GutterWidgetLayer.Visibility = Visibility.Visible;

        int first = FirstVisible;
        int last = LastVisible;
        double scroll = Vertical.Value;

        foreach (var resolved in _resolvedLanes)
        {
            if (resolved.Lane is not WidgetGutterLane lane) continue;

            if (lane.ShowOnlyOnHover)
            {
                SyncHoverWidgetLane(lane, resolved, first, last, scroll);
                continue;
            }

            if (!_widgetPools.TryGetValue(lane, out var pool))
            {
                pool = [];
                _widgetPools[lane] = pool;
            }

            if (IsInputLocked || lane.CreateWidget is null)
            {
                foreach (var w in pool) w.Visibility = Visibility.Collapsed;
                continue;
            }

            int slot = 0;
            int maxPool = Math.Max(1, lane.MaxPooledWidgets);
            double widgetH = lane.WidgetHeight > 0 ? lane.WidgetHeight : _pitch;

            for (int line = first; line <= last && slot < maxPool; line++)
            {
                if (lane.HasWidget is not null && !lane.HasWidget(line)) continue;

                if (slot >= pool.Count)
                {
                    var created = lane.CreateWidget();
                    if (created is null) continue;
                    GutterWidgetLayer.Children.Add(created);
                    pool.Add(created);
                }

                var widget = pool[slot++];
                lane.BindWidget?.Invoke(line, widget);
                double top = _projection.GetLineTop(line) - scroll + (_pitch - widgetH) * 0.5;
                Canvas.SetLeft(widget, Snap(resolved.Left));
                Canvas.SetTop(widget, Snap(top));
                widget.Visibility = Visibility.Visible;
            }

            for (int i = slot; i < pool.Count; i++)
                pool[i].Visibility = Visibility.Collapsed;
        }
    }

    private void SyncHoverWidgetLane(
        WidgetGutterLane lane,
        ResolvedGutterLane resolved,
        int first,
        int last,
        double scroll)
    {
        _hoverWidgets.TryGetValue(lane, out var widget);
        int hovered = _hoveredLine;
        bool shouldShow = !IsInputLocked &&
            hovered >= first &&
            hovered <= last &&
            hovered >= 0 &&
            hovered < LineCount &&
            (lane.HasWidget is null || lane.HasWidget(hovered));

        if (!shouldShow)
        {
            if (widget is not null)
            {
                if (widget.Opacity != 0) widget.Opacity = 0;
                if (widget.IsHitTestVisible) widget.IsHitTestVisible = false;
            }
            return;
        }

        if (widget is null)
        {
            if (lane.CreateWidget is null) return;
            widget = lane.CreateWidget();
            if (widget is null) return;
            GutterWidgetLayer.Children.Add(widget);
            _hoverWidgets[lane] = widget;
        }

        double widgetH = lane.WidgetHeight > 0 ? lane.WidgetHeight : _pitch;
        double top = Snap(_projection.GetLineTop(hovered) - scroll + (_pitch - widgetH) * 0.5);
        double left = Snap(resolved.Left);
        if (Canvas.GetLeft(widget) != left) Canvas.SetLeft(widget, left);
        if (Canvas.GetTop(widget) != top) Canvas.SetTop(widget, top);

        if (!_hoverWidgetLines.TryGetValue(lane, out int boundLine) || boundLine != hovered)
        {
            _hoverWidgetLines[lane] = hovered;
            lane.BindWidget?.Invoke(hovered, widget);
        }

        // Toggle Opacity/IsHitTestVisible (never Visibility) to prevent Measure/Arrange churn on hover during scroll.
        if (widget.Opacity != 1) widget.Opacity = 1;
        if (!widget.IsHitTestVisible) widget.IsHitTestVisible = true;
    }

    private void ClearGutterWidgetPools()
    {
        if (GutterWidgetLayer is not null)
            GutterWidgetLayer.Children.Clear();
        _widgetPools.Clear();
        _hoverWidgets.Clear();
        _hoverWidgetLines.Clear();
    }

    private void SetHoveredLine(int line)
    {
        if (_hoveredLine == line) return;
        _hoveredLine = line;

        bool needsRepaint = false;
        bool hasHoverWidget = false;
        foreach (var resolved in _resolvedLanes)
        {
            if (resolved.Lane is MarkerGutterLane { HideOnHoveredLine: true }) needsRepaint = true;
            if (resolved.Lane is WidgetGutterLane { ShowOnlyOnHover: true }) hasHoverWidget = true;
        }
        if (hasHoverWidget) SyncGutterWidgets();
        if (needsRepaint) _surface?.Invalidate();
    }

    private bool TryHandleGutterMarkerClick(Point point)
    {
        if (point.X >= _gutter) return false;
        var yHit = _projection.HitTestY(point.Y + Vertical.Value);
        if (yHit.IsViewZone) return false;

        foreach (var resolved in _resolvedLanes)
        {
            if (resolved.Lane is not MarkerGutterLane markerLane || markerLane.MarkerProvider is null) continue;
            if (point.X < resolved.Left || point.X > resolved.Left + resolved.Width) continue;
            var marker = markerLane.MarkerProvider(yHit.LineIndex);
            if (marker is { } m)
            {
                markerLane.RaiseMarkerClicked(yHit.LineIndex, m);
                return true;
            }
        }

        return false;
    }

    private readonly Dictionary<int, CanvasTextFormat> _markerFormats = [];
    private readonly Dictionary<(string Glyph, int SizeKey, int WidthKey), CanvasTextLayout> _markerLayouts = [];
    private readonly Dictionary<string, CanvasTextLayout> _customNumberCache = [];

    private void DisposeGutterDrawCaches()
    {
        foreach (var layout in _markerLayouts.Values) layout.Dispose();
        _markerLayouts.Clear();
        foreach (var fmt in _markerFormats.Values) fmt.Dispose();
        _markerFormats.Clear();
        foreach (var layout in _customNumberCache.Values) layout.Dispose();
        _customNumberCache.Clear();
    }

    private void TrimGutterDrawCachesBeforeDraw()
    {
        if (_customNumberCache.Count > 512)
        {
            foreach (var layout in _customNumberCache.Values) layout.Dispose();
            _customNumberCache.Clear();
        }
        if (_markerLayouts.Count > 128)
        {
            foreach (var layout in _markerLayouts.Values) layout.Dispose();
            _markerLayouts.Clear();
        }
    }

    private CanvasTextLayout GetCustomNumberLayout(CanvasControl sender, string label)
    {
        if (_customNumberCache.TryGetValue(label, out var cached))
            return cached;
        var created = new CanvasTextLayout(sender, label, _format, 1024, (float)_pitch);
        _customNumberCache[label] = created;
        return created;
    }

    private CanvasTextLayout GetMarkerLayout(CanvasControl sender, string glyph, double fontSize, double laneWidth)
    {
        int sizeKey = Math.Max(60, (int)Math.Round(fontSize * 10));
        int widthKey = Math.Max(1, (int)Math.Round(laneWidth * 10));
        var key = (glyph, sizeKey, widthKey);
        if (_markerLayouts.TryGetValue(key, out var cached))
            return cached;

        if (!_markerFormats.TryGetValue(sizeKey, out var fmt))
        {
            fmt = new CanvasTextFormat
            {
                FontFamily = _resolvedFontFamily,
                FontSize = sizeKey / 10f,
                WordWrapping = CanvasWordWrapping.NoWrap,
                HorizontalAlignment = CanvasHorizontalAlignment.Center,
                VerticalAlignment = CanvasVerticalAlignment.Center
            };
            _markerFormats[sizeKey] = fmt;
        }

        var created = new CanvasTextLayout(sender, glyph, fmt, (float)Math.Max(1, laneWidth), (float)_pitch);
        _markerLayouts[key] = created;
        return created;
    }

    private void DrawGutterLanes(CanvasDrawingSession ds, CanvasControl sender, int first, int last, double scroll, int active)
    {
        if (_format is null) return;

        foreach (var resolved in _resolvedLanes)
        {
            if (resolved.Lane is LineNumberGutterLane numLane)
            {
                if (numLane.Provider is null)
                {
                    for (int i = first; i <= last; i++)
                    {
                        double y = _projection.GetLineTop(i) - scroll + _baselineOffset;
                        var numberLayout = GetLineNumberLayout(sender, i);
                        ds.DrawTextLayout(
                            numberLayout,
                            Snap(resolved.Left + resolved.Width - numLane.HorizontalPadding - numberLayout.LayoutBounds.Width),
                            Snap(y),
                            i == active ? _activeNumber : _gutterForeground);
                    }
                }
                else
                {
                    var provider = numLane.Provider;
                    int cols = resolved.NumberColumns;
                    double colW = resolved.NumberColumnWidth;
                    for (int i = first; i <= last; i++)
                    {
                        double y = _projection.GetLineTop(i) - scroll + _baselineOffset;
                        var fg = i == active ? _activeNumber : _gutterForeground;
                        for (int c = 0; c < cols; c++)
                        {
                            string? label = provider.GetLineNumber(i, c);
                            if (string.IsNullOrEmpty(label)) continue;
                            double colRight = resolved.Left + numLane.HorizontalPadding + (c + 1) * colW + c * numLane.ColumnSpacing;
                            var layout = GetCustomNumberLayout(sender, label);
                            ds.DrawTextLayout(layout, Snap(colRight - layout.LayoutBounds.Width), Snap(y), fg);
                        }
                    }
                }
            }
            else if (resolved.Lane is MarkerGutterLane markerLane && markerLane.MarkerProvider is not null)
            {
                for (int i = first; i <= last; i++)
                {
                    if (markerLane.HideOnHoveredLine && i == _hoveredLine) continue;
                    var marker = markerLane.MarkerProvider(i);
                    if (marker is not { } m || string.IsNullOrEmpty(m.Glyph)) continue;
                    double lineTop = _projection.GetLineTop(i) - scroll;
                    var markerLayout = GetMarkerLayout(sender, m.Glyph, m.FontSize, resolved.Width);
                    ds.DrawTextLayout(markerLayout, Snap(resolved.Left), Snap(lineTop), m.Color);
                }
            }
        }
    }

    internal bool IsHoverCardVisible => _hoverVisible;
    internal double HoverCardLeft => Canvas.GetLeft(HoverHost);

    internal void ScheduleHover(TextPosition pos)
    {
        if (HoverRequested is null || IsInputLocked)
        {
            if (_hoverVisible || _pendingHoverPos is not null || _activeHoverPos is not null)
                DismissHover();
            return;
        }

        if (_activeHoverPos == pos ||
            _activeHoverRange is { } range && pos >= range.Start && pos <= range.End)
        {
            // The pointer came back before the delay ended. Do not replace the current hover.
            _pendingHoverPos = null;
            _hoverTimer.Stop();
            return;
        }
        if (_pendingHoverPos == pos && _hoverTimer.IsRunning) return;

        _pendingHoverPos = pos;
        _hoverTimer.Stop();
        _hoverTimer.Start();
    }

    private void OnHoverTick()
    {
        if (!IsLoaded || _pendingHoverPos is not { } pos || HoverRequested is null)
            return;
        if (pos.Line < 0 || pos.Line >= LineCount)
        {
            DismissHover();
            return;
        }

        var bounds = GetPositionBounds(pos);
        var args = new EditorHoverEventArgs(pos, bounds, _doc.Lines[pos.Line]);
        HoverRequested.Invoke(this, args);

        _activeHoverPos = pos;
        _activeHoverRange = args.Range;
        if (args.Content is null)
        {
            if (HoverHost.Visibility != Visibility.Collapsed)
                HoverHost.Visibility = Visibility.Collapsed;
            if (HoverHost.Child is not null)
                HoverHost.Child = null;
            if (HoverOverlay.Visibility != Visibility.Collapsed)
                HoverOverlay.Visibility = Visibility.Collapsed;
            _hoverVisible = false;
            return;
        }

        if (HoverOverlay.Visibility != Visibility.Visible)
            HoverOverlay.Visibility = Visibility.Visible;
        HoverHost.Child = args.Content;
        HoverHost.Visibility = Visibility.Visible;
        HoverHost.Measure(new Size(Math.Max(120, Viewport.ActualWidth - 16), Math.Max(80, Viewport.ActualHeight - 16)));
        double cardW = HoverHost.DesiredSize.Width;
        double cardH = HoverHost.DesiredSize.Height;

        if (args.Range is { } range) bounds = GetPositionBounds(range.Start);
        double left = Math.Clamp(bounds.X, 8, Math.Max(8, Viewport.ActualWidth - cardW - 8));
        double top = Math.Max(8, bounds.Y + bounds.Height + 4);
        if (top + cardH > Viewport.ActualHeight - 8)
            top = Math.Max(8, bounds.Y - cardH - 4);

        Canvas.SetLeft(HoverHost, Snap(left));
        Canvas.SetTop(HoverHost, Snap(top));
        _hoverVisible = true;
    }

    private void ShiftDecorationsAndZones(int first, int oldEnd, int delta)
    {
        if (_lineDecorations.Count > 0)
        {
            var shifted = new Dictionary<int, LineDecoration>(_lineDecorations.Count);
            foreach (var (line, dec) in _lineDecorations)
            {
                if (line < first) shifted[line] = dec;
                else if (line > oldEnd)
                {
                    int next = line + delta;
                    if (next >= 0 && next < LineCount) shifted[next] = dec;
                }
            }
            _lineDecorations.Clear();
            foreach (var (line, dec) in shifted) _lineDecorations[line] = dec;
        }

        foreach (var zone in _viewZonesById.Values)
        {
            if (zone.LineIndex > oldEnd)
                zone.LineIndex = Math.Clamp(zone.LineIndex + delta, 0, LineCount - 1);
            else if (zone.LineIndex >= LineCount)
                zone.LineIndex = LineCount - 1;
        }
    }
}
