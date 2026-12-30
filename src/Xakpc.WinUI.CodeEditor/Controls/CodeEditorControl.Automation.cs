using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Controls;

// Text access for UI Automation. Nothing here runs until a client asks for the automation peer.
public sealed partial class CodeEditorControl
{
    private TextNavigator? _navigator;
    private bool _hasPeer, _automationQueued, _automationTextChanged;
    private (TextPosition Anchor, TextPosition Caret, ViewZone? Zone) _automationSelection;

    /// <inheritdoc/>
    protected override AutomationPeer OnCreateAutomationPeer()
    {
        _hasPeer = true;
        return new CodeEditorAutomationPeer(this);
    }

    internal TextNavigator Navigator
    {
        get
        {
            _navigator ??= new TextNavigator(_doc);
            _navigator.WrapColumns = WordWrap ? _wrapCols : 0;
            _navigator.TabSize = TabSize;
            return _navigator;
        }
    }

    internal TextPosition DocumentEnd => _doc.EndPosition();

    internal bool HasTextFocus => _focused && !IsFocusInsideChildOverlay();

    // The property holds the current text when no update is pending. Do not export it again.
    internal string GetAutomationValue() => _syncedDocVersion == _doc.Version ? Text ?? string.Empty : GetText();

    internal void SetAutomationValue(string? value) =>
        ApplyUserRangeEdit(default, _doc.EndPosition(), value ?? string.Empty, standalone: true);

    internal void SelectFromAutomation(TextPosition start, TextPosition end)
    {
        if (!IsInputLocked) SetSelection(_doc.Clamp(start), _doc.Clamp(end));
    }

    internal void ScrollFromAutomation(TextPosition position, bool alignToTop)
    {
        double height = Viewport.ActualHeight;
        if (height <= 0) return;
        double top = GetDocumentPositionRect(position).Y;
        Vertical.Value = Math.Clamp(alignToTop ? top : top + _pitch - height, 0, Vertical.Maximum);
    }

    internal (TextPosition Start, TextPosition End) GetVisibleTextRange()
    {
        if (Viewport.ActualHeight <= 0) return (_doc.Caret, _doc.Caret);
        double x = _gutter + 8;
        return (Navigator.Expand(Hit(new(x, 0)), NavigationUnit.Line).Start,
            Navigator.Expand(Hit(new(x, Viewport.ActualHeight - 1)), NavigationUnit.Line).End);
    }

    internal TextPosition PositionFromScreen(Point screen)
    {
        if (XamlRoot?.CoordinateConverter is not { } converter) return _doc.Caret;
        var root = converter.ConvertScreenToLocal(new Windows.Graphics.PointInt32((int)screen.X, (int)screen.Y));
        return Hit(XamlRoot.Content.TransformToVisual(Viewport).TransformPoint(root));
    }

    internal TextPosition PositionFromChild(UIElement child)
    {
        double y = child.TransformToVisual(Viewport).TransformPoint(default).Y;
        return new(_projection.HitTestY(y + Vertical.Value).LineIndex, 0);
    }

    /// <summary>Returns left, top, width and height in screen pixels for each visible row of a range.</summary>
    internal double[] GetScreenRectangles(TextPosition start, TextPosition end)
    {
        start = _doc.Clamp(start);
        end = _doc.Clamp(end);
        if (start >= end || Viewport.ActualHeight <= 0 || XamlRoot?.CoordinateConverter is not { } converter) return [];

        // Limit the loop to the viewport. A range can be the complete document.
        var (firstVisible, lastVisible) = GetVisibleTextRange();
        if (start < firstVisible) start = firstVisible;
        if (end > lastVisible) end = lastVisible;
        var toRoot = Viewport.TransformToVisual(XamlRoot.Content);
        var result = new List<double>();
        while (start < end)
        {
            var next = Navigator.Expand(start, NavigationUnit.Line).End;
            var left = GetPositionBounds(start);
            double right;
            if (end < next) right = GetPositionBounds(end).X;
            else
            {
                // The position after the last character can be on the next row. Measure from that character.
                var last = next.Line > start.Line
                    ? new TextPosition(start.Line, _doc.Lines[start.Line].Length)
                    : new TextPosition(next.Line, TextMetrics.PrevGraphemeCol(_doc.Lines[next.Line], next.Col));
                var bounds = GetPositionBounds(last);
                right = bounds.X + bounds.Width;
            }

            double x1 = Math.Max(left.X, _gutter), x2 = Math.Min(right, Viewport.ActualWidth);
            double y1 = Math.Max(left.Y, 0), y2 = Math.Min(left.Y + _pitch, Viewport.ActualHeight);
            if (x2 > x1 && y2 > y1)
            {
                var screen = converter.ConvertLocalToScreen(toRoot.TransformBounds(new Rect(x1, y1, x2 - x1, y2 - y1)));
                result.AddRange((double[])[screen.X, screen.Y, screen.Width, screen.Height]);
            }
            start = next;
        }
        return result.ToArray();
    }

    /// <summary>Queues one text or selection event for each burst of changes when a client listens.</summary>
    private void NotifyAutomation(bool textChanged)
    {
        if (!_hasPeer) return;
        if (!textChanged && !_automationQueued && _automationSelection == (_doc.Anchor, _doc.Caret, _activeZone)) return;
        if (!AutomationPeer.ListenerExists(textChanged
            ? AutomationEvents.TextPatternOnTextChanged
            : AutomationEvents.TextPatternOnTextSelectionChanged)) return;
        _automationTextChanged |= textChanged;
        if (_automationQueued) return;
        _automationQueued = _queue.TryEnqueue(DispatcherQueuePriority.Low, RaiseAutomationEvents);
    }

    private void RaiseAutomationEvents()
    {
        bool textChanged = _automationTextChanged;
        _automationQueued = _automationTextChanged = false;
        if (!IsLoaded || FrameworkElementAutomationPeer.FromElement(this) is not { } peer) return;
        try
        {
            if (textChanged) peer.RaiseAutomationEvent(AutomationEvents.TextPatternOnTextChanged);
            var selection = (_doc.Anchor, _doc.Caret, _activeZone);
            if (_automationSelection == selection) return;
            _automationSelection = selection;
            if (_activeZone is { } zone)
            {
                // The caret is on the anchor line. A selection event would read that line, not the zone.
                if (GetZoneAnnouncement(zone) is { Length: > 0 } text)
                    peer.RaiseNotificationEvent(AutomationNotificationKind.Other,
                        AutomationNotificationProcessing.MostRecent, text, "EditorViewZone");
                return;
            }
            peer.RaiseAutomationEvent(AutomationEvents.TextPatternOnTextSelectionChanged);
        }
        catch (Exception ex)
        {
            // A failed client must not stop the editor.
            Debug.WriteLine(ex);
        }
    }

    /// <summary>Returns the accessible name of a live zone, or its visible text.</summary>
    internal string GetZoneAnnouncement(ViewZone zone)
    {
        if (GetViewZoneElement(zone) is not { } element) return string.Empty;
        if (AutomationProperties.GetName(element) is { Length: > 0 } name) return name;
        var parts = new List<string>();
        int length = 0;
        CollectText(element);
        return string.Join(", ", parts);

        void CollectText(DependencyObject node)
        {
            if (length > 1000 || node is UIElement { Visibility: Visibility.Collapsed }) return;
            if (node is TextBlock block)
            {
                if (string.IsNullOrWhiteSpace(block.Text)) return;
                parts.Add(block.Text);
                length += block.Text.Length;
                return;
            }
            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++) CollectText(VisualTreeHelper.GetChild(node, i));
        }
    }
}
