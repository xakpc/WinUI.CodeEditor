using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Controls;

public sealed partial class CodeEditorControl
{
    private readonly Dictionary<int, ViewZone> _viewZonesById = [];
    private readonly Dictionary<int, Border> _mountedZoneHosts = [];
    private readonly List<VisibleProjectionZone> _visibleZones = [];
    private readonly HashSet<int> _visibleZoneIds = [];
    private readonly List<int> _evictZoneIds = [];
    private readonly Dictionary<int, double> _pendingZoneHeights = [];
    private readonly HashSet<int> _pendingZoneInvalidations = [];
    private readonly List<Border> _pendingZoneDetaches = [];
    private bool _zoneHeightFlushQueued;
    private bool _zoneInvalidationQueued;
    private bool _zoneDetachQueued;

    private RectangleGeometry? _viewZoneClip;
    private RectangleGeometry? _gutterWidgetClip;
    private double _lastClipW = -1, _lastClipH = -1, _lastClipGutter = -1;

    /// <summary>Adds an interstitial XAML View Zone anchored above or below a logical line.</summary>
    public void AddViewZone(ViewZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (_viewZonesById.ContainsKey(zone.Id))
            throw new ArgumentException($"ViewZone {zone.Id} is already added.", nameof(zone));

        zone.LineIndex = Math.Clamp(zone.LineIndex, 0, Math.Max(0, LineCount - 1));
        _viewZonesById[zone.Id] = zone;
        _projection.AddZone(new ProjectionZone(
            zone.Id, zone.Anchor, zone.LineIndex, zone.Height, zone.Order, zone.IsCursorStop));
        _boundsValid = false;
        UpdateBounds();
    }

    /// <summary>Removes a View Zone from the editor.</summary>
    public bool RemoveViewZone(ViewZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return RemoveViewZone(zone.Id);
    }

    /// <summary>Removes a View Zone by its <see cref="ViewZone.Id"/>.</summary>
    public bool RemoveViewZone(int zoneId)
    {
        if (!_viewZonesById.Remove(zoneId, out var zone)) return false;
        _pendingZoneHeights.Remove(zoneId);
        _pendingZoneInvalidations.Remove(zoneId);
        ScheduleDetachZoneHost(zoneId, clearCache: true);
        _projection.RemoveZone(zoneId);
        _boundsValid = false;
        UpdateBounds();
        // The cursor falls back to the anchor line.
        if (ReferenceEquals(zone, _activeZone)) SetActiveZone(null, reveal: false);
        return true;
    }

    /// <summary>Removes all View Zones from the editor.</summary>
    public void ClearViewZones()
    {
        ClearViewZonesInternal(repaint: true);
        if (_lastActiveZone is not null) NotifySelection(reveal: false);
    }

    /// <summary>
    /// Rebuilds the realized XAML visual for a single View Zone in place without disturbing scroll offset.
    /// Deferred by one dispatcher tick so calls from inside a child button's Click handler stay safe.
    /// </summary>
    public void InvalidateViewZone(ViewZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (!_viewZonesById.ContainsKey(zone.Id)) return;

        if (_pendingZoneInvalidations.Add(zone.Id) && !_zoneInvalidationQueued)
        {
            _zoneInvalidationQueued = _queue.TryEnqueue(
                Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal,
                FlushZoneInvalidations);
        }
    }

    /// <summary>Scrolls a registered View Zone into view, deferring cleanly if layout has not completed yet.</summary>
    public void ScrollToViewZone(ViewZone zone, bool center = false)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (!_viewZonesById.ContainsKey(zone.Id) || DeferScroll(() => ScrollToViewZone(zone, center))) return;
        if (_projection.TryGetZoneBounds(zone.Id, out double top, out double height, out _))
        {
            double target = center ? top - Math.Max(0, (Viewport.ActualHeight - height) * 0.5) : top;
            Vertical.Value = Math.Clamp(target, 0, Vertical.Maximum);
        }
    }

    private void ClearViewZonesInternal(bool repaint)
    {
        if (_viewZonesById.Count == 0 && _mountedZoneHosts.Count == 0) return;

        var ids = new List<int>(_mountedZoneHosts.Keys);
        foreach (int id in ids)
            ScheduleDetachZoneHost(id, clearCache: true);

        foreach (var zone in _viewZonesById.Values)
            zone.CachedElement = null;
        _viewZonesById.Clear();
        _pendingZoneHeights.Clear();
        _pendingZoneInvalidations.Clear();
        _activeZone = null;
        _revealWhenMeasured = null;
        _projection.ClearZones();

        if (repaint)
        {
            _boundsValid = false;
            UpdateBounds();
        }
    }

    private void FlushZoneInvalidations()
    {
        _zoneInvalidationQueued = false;
        if (!IsLoaded || _pendingZoneInvalidations.Count == 0) return;

        var ids = new List<int>(_pendingZoneInvalidations);
        _pendingZoneInvalidations.Clear();

        foreach (int zoneId in ids)
        {
            if (!_viewZonesById.TryGetValue(zoneId, out var zone)) continue;
            zone.CachedElement = null;
            zone.HeightMeasured = false;
            if (_mountedZoneHosts.TryGetValue(zone.Id, out var host))
            {
                if (IsFocusInsideElement(host))
                    Focus(FocusState.Programmatic);
                var fresh = zone.CreateElement(zone);
                if (zone.KeepAlive) zone.CachedElement = fresh;
                host.Child = fresh;
            }
        }
        SyncViewZones();
    }

    private void SyncViewZones()
    {
        if (!IsLoaded || ViewZoneLayer is null || Viewport is null || Viewport.ActualHeight <= 0)
            return;

        if (_viewZonesById.Count == 0)
        {
            if (ViewZoneLayer.Visibility != Visibility.Collapsed)
                ViewZoneLayer.Visibility = Visibility.Collapsed;
            return;
        }
        if (ViewZoneLayer.Visibility != Visibility.Visible)
            ViewZoneLayer.Visibility = Visibility.Visible;

        double scroll = Vertical.Value;
        double viewH = Viewport.ActualHeight;
        double viewW = Viewport.ActualWidth;
        double overscan = Math.Max(120, _pitch * 4);

        _projection.GetVisibleZones(scroll - overscan, scroll + viewH + overscan, _visibleZones);
        _visibleZoneIds.Clear();
        foreach (var vz in _visibleZones) _visibleZoneIds.Add(vz.ZoneId);

        _evictZoneIds.Clear();
        foreach (int mountedId in _mountedZoneHosts.Keys)
        {
            if (!_visibleZoneIds.Contains(mountedId))
                _evictZoneIds.Add(mountedId);
        }
        foreach (int id in _evictZoneIds)
        {
            if (_viewZonesById.TryGetValue(id, out var z) && z.KeepAlive)
            {
                // Keep live composers mounted (collapsed) so TextBox/IME state never detaches or re-parents.
                if (_mountedZoneHosts.TryGetValue(id, out var keepHost))
                {
                    keepHost.Visibility = Visibility.Collapsed;
                    keepHost.IsHitTestVisible = false;
                }
            }
            else
            {
                ScheduleDetachZoneHost(id, clearCache: false);
            }
        }

        foreach (var vz in _visibleZones)
        {
            if (!_viewZonesById.TryGetValue(vz.ZoneId, out var zone)) continue;

            // Always reserve ScrollBarThickness so View Zone width never oscillates with scrollbar visibility.
            double left = zone.AlignToCode ? _gutter : 0;
            double width = Math.Max(40, viewW - left - ScrollBarThickness);

            if (!_mountedZoneHosts.TryGetValue(zone.Id, out var host))
            {
                var content = zone.CreateElement(zone);
                if (zone.KeepAlive) zone.CachedElement = content;

                host = new Border
                {
                    Child = content,
                    Width = width,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                int capturedId = zone.Id;
                host.SizeChanged += (_, e) => OnZoneHostSizeChanged(capturedId, e.NewSize.Height);
                host.PointerEntered += (_, _) =>
                {
                    DismissHover();
                    SetHoveredLine(-1);
                    SetEditorCursor(Microsoft.UI.Input.InputSystemCursorShape.Arrow);
                };
                host.AddHandler(PointerPressedEvent,
                    new PointerEventHandler((_, _) => OnZonePressed(capturedId)), handledEventsToo: true);
                ViewZoneLayer.Children.Add(host);
                _mountedZoneHosts[zone.Id] = host;
            }
            else
            {
                if (host.Visibility != Visibility.Visible)
                {
                    host.Visibility = Visibility.Visible;
                    host.IsHitTestVisible = true;
                }
                if (Math.Abs(host.Width - width) > 0.5)
                {
                    host.Width = width;
                }
            }

            Canvas.SetLeft(host, Snap(left));
            Canvas.SetTop(host, Snap(vz.Top - scroll));
        }
    }

    private void ScheduleDetachZoneHost(int zoneId, bool clearCache)
    {
        if (_mountedZoneHosts.Remove(zoneId, out var host))
        {
            if (IsFocusInsideElement(host))
                Focus(FocusState.Programmatic);

            host.Visibility = Visibility.Collapsed;
            host.IsHitTestVisible = false;
            _pendingZoneDetaches.Add(host);
            if (!_zoneDetachQueued)
            {
                _zoneDetachQueued = _queue.TryEnqueue(
                    Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal,
                    FlushZoneDetaches);
            }
        }

        if (clearCache && _viewZonesById.TryGetValue(zoneId, out var zone))
            zone.CachedElement = null;
    }

    private void FlushZoneDetaches()
    {
        _zoneDetachQueued = false;
        if (_pendingZoneDetaches.Count == 0) return;

        for (int i = 0; i < _pendingZoneDetaches.Count; i++)
        {
            var host = _pendingZoneDetaches[i];
            host.Child = null;
            ViewZoneLayer?.Children.Remove(host);
        }
        _pendingZoneDetaches.Clear();
    }

    private void OnZoneHostSizeChanged(int zoneId, double measuredHeight)
    {
        if (!double.IsFinite(measuredHeight) || measuredHeight <= 0) return;
        if (!_viewZonesById.TryGetValue(zoneId, out var zone)) return;
        if (!_mountedZoneHosts.TryGetValue(zoneId, out var host) || host.Visibility != Visibility.Visible)
            return;

        double snapped = Math.Max(1, Math.Ceiling(measuredHeight));
        double threshold = zone.HeightMeasured ? 1.5 : 0.5;
        if (Math.Abs(snapped - zone.Height) < threshold && zone.HeightMeasured) return;

        zone.HeightMeasured = true;
        _pendingZoneHeights[zoneId] = snapped;
        if (!_zoneHeightFlushQueued)
        {
            _zoneHeightFlushQueued = _queue.TryEnqueue(
                Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal,
                FlushZoneHeightUpdates);
        }
    }

    private void FlushZoneHeightUpdates()
    {
        _zoneHeightFlushQueued = false;
        if (!IsLoaded || _pendingZoneHeights.Count == 0) return;

        double scroll = Vertical.Value;
        double aboveViewportDelta = 0;
        bool changed = false;
        bool reveal = _revealWhenMeasured is int id && _pendingZoneHeights.ContainsKey(id);

        foreach (var (zoneId, newHeight) in _pendingZoneHeights)
        {
            if (!_viewZonesById.TryGetValue(zoneId, out var zone)) continue;
            bool wasAboveViewport = _projection.TryGetZoneBounds(zoneId, out double oldTop, out _, out _) &&
                oldTop + zone.Height < scroll;

            double delta = _projection.UpdateZoneHeight(zoneId, newHeight);
            if (Math.Abs(delta) >= 0.5)
            {
                zone.Height = newHeight;
                changed = true;
                if (wasAboveViewport) aboveViewportDelta += delta;
            }
        }
        _pendingZoneHeights.Clear();

        if (!changed) return;

        _boundsValid = false;
        UpdateBounds(repaint: false);
        if (Math.Abs(aboveViewportDelta) >= 0.5)
        {
            _suppressScrollEvent = true;
            try { Vertical.Value = Math.Clamp(scroll + aboveViewportDelta, 0, Vertical.Maximum); }
            finally { _suppressScrollEvent = false; }
            SyncGutterWidgets();
            SyncViewZones();
            NotifyViewChanged();
        }
        if (reveal && _viewZonesById.TryGetValue(_revealWhenMeasured!.Value, out var revealed))
            RevealViewZone(revealed);
        Repaint();
    }

    private void DetachOverlayChildrenOnUnload()
    {
        ClearGutterWidgetPools();
        foreach (var host in _mountedZoneHosts.Values)
            host.Child = null;
        _mountedZoneHosts.Clear();
        foreach (var host in _pendingZoneDetaches)
            host.Child = null;
        _pendingZoneDetaches.Clear();
        ViewZoneLayer?.Children.Clear();
        _pendingZoneHeights.Clear();
        _pendingZoneInvalidations.Clear();
        _zoneHeightFlushQueued = false;
        _zoneInvalidationQueued = false;
        _zoneDetachQueued = false;
        _lastClipW = _lastClipH = _lastClipGutter = -1;
    }

    private void UpdateViewportClips()
    {
        if (Viewport is null) return;
        double w = Math.Max(0, Viewport.ActualWidth);
        double h = Math.Max(0, Viewport.ActualHeight);
        if (Math.Abs(w - _lastClipW) < 0.5 &&
            Math.Abs(h - _lastClipH) < 0.5 &&
            Math.Abs(_gutter - _lastClipGutter) < 0.5)
        {
            return;
        }

        _lastClipW = w;
        _lastClipH = h;
        _lastClipGutter = _gutter;

        if (ViewZoneLayer is not null)
        {
            _viewZoneClip ??= new RectangleGeometry();
            _viewZoneClip.Rect = new Rect(0, 0, w, h);
            if (!ReferenceEquals(ViewZoneLayer.Clip, _viewZoneClip))
                ViewZoneLayer.Clip = _viewZoneClip;
        }
        if (GutterWidgetLayer is not null)
        {
            _gutterWidgetClip ??= new RectangleGeometry();
            _gutterWidgetClip.Rect = new Rect(0, 0, Math.Min(w, _gutter), h);
            if (!ReferenceEquals(GutterWidgetLayer.Clip, _gutterWidgetClip))
                GutterWidgetLayer.Clip = _gutterWidgetClip;
        }
    }

    private bool IsFocusInsideChildOverlay()
    {
        if (_root is null) return false;
        if (FocusManager.GetFocusedElement(_root) is not DependencyObject current) return false;
        while (current is not null && !ReferenceEquals(current, this))
        {
            if (ReferenceEquals(current, ViewZoneLayer) || ReferenceEquals(current, GutterWidgetLayer))
                return true;
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private bool IsFocusInsideElement(DependencyObject target)
    {
        if (_root is null) return false;
        if (FocusManager.GetFocusedElement(_root) is not DependencyObject current) return false;
        while (current is not null && !ReferenceEquals(current, this))
        {
            if (ReferenceEquals(current, target)) return true;
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }
}
