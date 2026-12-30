using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Controls;

public sealed partial class CodeEditorControl
{
    private int? _desiredVisualCol;
    private char? _pendingHighSurrogate;
    private bool _suppressCharacter;
    private uint? _pointer;
    // Also set for gutter marker clicks and host-handled presses, which do not start a drag.
    private uint? _handledPress;
    private int _clicks, _lineAnchor;
    private bool _lineDrag;
    private Point _lastClick, _dragPoint;
    private long _lastClickTime;

    private void ConnectInput()
    {
        PreviewKeyDown += HandleKey;
        CharacterReceived += HandleCharacter;
        Overlay.PointerPressed += Press;
        Overlay.PointerMoved += Drag;
        Overlay.PointerExited += (_, _) => DismissHover();
        // Buttons mark the press as handled. Listen to handled events also.
        GutterWidgetLayer.AddHandler(PointerPressedEvent, new PointerEventHandler(PressGutterWidget), true);
        GutterWidgetLayer.PointerEntered += (_, _) => SetEditorCursor(InputSystemCursorShape.Arrow);
        Viewport.PointerExited += (_, _) =>
        {
            DismissHover();
            SetHoveredLine(-1);
            SetEditorCursor(InputSystemCursorShape.IBeam);
        };
        Overlay.PointerReleased += Release;
        Overlay.PointerCaptureLost += (_, _) => StopDrag();
        Overlay.PointerCanceled += (_, _) => StopDrag();
        PointerWheelChanged += Wheel;
    }

    // GutterWidgetLayer sets AllowFocusOnInteraction to false and its children inherit the value.
    // A widget that needs focus after a click, such as a TextBox, sets the property to true.
    private void PressGutterWidget(object sender, PointerRoutedEventArgs args)
    {
        if (args.OriginalSource is FrameworkElement { AllowFocusOnInteraction: true }) return;
        if (!_focused || IsFocusInsideChildOverlay()) Focus(FocusState.Pointer);
    }

    private static bool Down(VirtualKey key) =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) != 0;

    private static VirtualKeyModifiers ActiveModifiers()
    {
        var mods = VirtualKeyModifiers.None;
        if (Down(VirtualKey.Control)) mods |= VirtualKeyModifiers.Control;
        if (Down(VirtualKey.Shift)) mods |= VirtualKeyModifiers.Shift;
        if (Down(VirtualKey.Menu)) mods |= VirtualKeyModifiers.Menu;
        return mods;
    }

    private void HandleCharacter(UIElement sender, CharacterReceivedRoutedEventArgs args)
    {
        if (IsFocusInsideChildOverlay()) return;
        char ch = args.Character;
        if (_suppressCharacter || char.IsControl(ch) || (Down(VirtualKey.Control) && !Down(VirtualKey.Menu))) return;
        args.Handled = true;
        if (IsReadOnly || IsInputLocked) return;
        char? high = _pendingHighSurrogate;
        _pendingHighSurrogate = null;
        if (char.IsHighSurrogate(ch)) _pendingHighSurrogate = ch;
        else if (!char.IsLowSurrogate(ch)) Insert(ch.ToString(), false);
        else if (high is char first) Insert(new string([first, ch]), false);
    }

    private void HandleKey(object sender, KeyRoutedEventArgs args)
    {
        if (IsFocusInsideChildOverlay()) return;
        if (SendKey(args.Key, ActiveModifiers())) args.Handled = true;
    }

    private bool ProcessKey(VirtualKey key, bool shift, bool ctrl)
    {
        if (key == VirtualKey.Escape && _hoverVisible)
        {
            DismissHover();
            return true;
        }

        if (IsInputLocked) return true;

        var pos = _doc.Caret;
        string line = _doc.Lines[pos.Line];

        if (SelectionMode == EditorSelectionMode.LineCursor)
        {
            switch (key)
            {
                case VirtualKey.Up: MoveLineCursor(-1); break;
                case VirtualKey.Down: MoveLineCursor(1); break;
                case VirtualKey.PageUp:
                case VirtualKey.PageDown:
                    int step = Math.Max(1, (int)(Viewport.ActualHeight / _pitch));
                    if (key == VirtualKey.PageUp) step = -step;
                    int next = Math.Clamp(pos.Line + step, 0, LineCount - 1);
                    Move(new(next, 0), false);
                    break;
                case VirtualKey.Home when ctrl: Move(default, false); break;
                case VirtualKey.End when ctrl: Move(new(LineCount - 1, 0), false); break;
                case VirtualKey.A when ctrl: SelectAll(); break;
                case VirtualKey.C when ctrl: Copy(false); break;
                case VirtualKey.Escape: Move(new(pos.Line, 0), false); break;
                default: return false;
            }
            return true;
        }

        switch (key)
        {
            case VirtualKey.Left:
            case VirtualKey.Right:
                bool left = key == VirtualKey.Left;
                Move(!shift && HasSelection ? left ? SelectionStart : SelectionEnd : Step(left, ctrl), shift);
                break;
            case VirtualKey.Up:
            case VirtualKey.Down:
            case VirtualKey.PageUp:
            case VirtualKey.PageDown:
                MoveVertical(key, shift);
                break;
            case VirtualKey.Home:
                Move(ctrl ? default : new(pos.Line, TextMetrics.GetSmartHomeCol(line, pos.Col)), shift);
                break;
            case VirtualKey.End: Move(ctrl ? _doc.EndPosition() : new(pos.Line, line.Length), shift); break;
            case VirtualKey.Escape: Move(pos, false); break;
            case VirtualKey.A when ctrl: SelectAll(); break;
            case VirtualKey.C when ctrl: Copy(false); break;
            case VirtualKey.X when ctrl: Copy(true); break;
            case VirtualKey.V when ctrl: Paste(); break;
            case VirtualKey.Z when ctrl && !shift: Undo(); break;
            case VirtualKey.Z when ctrl:
            case VirtualKey.Y when ctrl: Redo(); break;
            case VirtualKey.Enter when !ctrl: NewLine(); break;
            case VirtualKey.Tab when !ctrl: Indent(shift); break;
            case VirtualKey.Back: Delete(true, ctrl); break;
            case VirtualKey.Delete: Delete(false, ctrl); break;
            default: return false;
        }
        _pendingHighSurrogate = null;
        ResetBlink();
        return true;
    }

    private void MoveVertical(VirtualKey key, bool shift)
    {
        var pos = _doc.Caret;
        if (WordWrap && _wrapCols > 0 && key is VirtualKey.Up or VirtualKey.Down)
        {
            string curLine = _doc.Lines[pos.Line];
            PrepareSlices(curLine);
            var (subRow, localCol) = WordWrapMetrics.FindSubRow(_wrapSliceScratch, pos.Col);
            var curSlice = _wrapSliceScratch[subRow];
            _desiredVisualCol ??= TextMetrics.ColToVisualCol(curLine.AsSpan(curSlice.Start, curSlice.Length), localCol, TabSize);

            int targetLine = pos.Line;
            int targetSubRow = key == VirtualKey.Up ? subRow - 1 : subRow + 1;
            if (targetSubRow < 0)
            {
                if (pos.Line == 0) return;
                targetLine = pos.Line - 1;
                PrepareSlices(_doc.Lines[targetLine]);
                targetSubRow = _wrapSliceScratch.Count - 1;
            }
            else if (targetSubRow >= _wrapSliceScratch.Count)
            {
                if (pos.Line >= LineCount - 1) return;
                targetLine = pos.Line + 1;
                PrepareSlices(_doc.Lines[targetLine]);
                targetSubRow = 0;
            }

            string destLine = _doc.Lines[targetLine];
            var destSlice = _wrapSliceScratch[targetSubRow];
            int destLocalCol = TextMetrics.VisualColToCol(
                destLine.AsSpan(destSlice.Start, destSlice.Length),
                _desiredVisualCol.Value,
                TabSize);
            Move(new(targetLine, destSlice.Start + destLocalCol), shift, vertical: true);
            return;
        }

        int step = key is VirtualKey.Up or VirtualKey.Down ? 1 : Math.Max(1, (int)(Viewport.ActualHeight / _pitch));
        if (key is VirtualKey.Up or VirtualKey.PageUp) step = -step;
        int target = Math.Clamp(pos.Line + step, 0, LineCount - 1);
        _desiredVisualCol ??= Visual(pos);
        Move(new(target, TextMetrics.VisualColToCol(_doc.Lines[target], _desiredVisualCol.Value, TabSize)), shift, true);
    }

    private TextPosition Step(bool back, bool word, bool backspace = false)
    {
        var pos = _doc.Caret;
        string line = _doc.Lines[pos.Line];
        if (back)
        {
            if (pos.Col == 0) return pos.Line == 0 ? pos : new(pos.Line - 1, _doc.Lines[pos.Line - 1].Length);
            int col = word ? TextMetrics.PrevWordCol(line, pos.Col) :
                backspace ? TextMetrics.BackspaceGraphemeCol(line, pos.Col) : TextMetrics.PrevGraphemeCol(line, pos.Col);
            return new(pos.Line, col);
        }
        if (pos.Col == line.Length) return AfterLine(pos.Line);
        return new(pos.Line, word ? TextMetrics.NextWordCol(line, pos.Col) : TextMetrics.NextGraphemeCol(line, pos.Col));
    }

    private void Move(TextPosition pos, bool extend, bool vertical = false)
    {
        pos = _doc.Clamp(pos);
        pos = new(pos.Line, TextMetrics.SnapToGraphemeStart(_doc.Lines[pos.Line], pos.Col));
        SetSelection(extend ? _doc.Anchor : pos, pos, vertical);
    }

    private void SetSelection(TextPosition anchor, TextPosition caret, bool vertical = false)
    {
        if (!vertical) _desiredVisualCol = null;
        _pendingHighSurrogate = null;
        _history.ResetCoalescing();
        _activeZone = null;
        _doc.Anchor = anchor;
        _doc.Caret = caret;
        NotifySelection();
    }

    /// <summary>Maps a viewport-relative point in DIPs to the nearest UTF-16 document coordinate.</summary>
    public TextPosition HitTestPosition(Point viewportPoint) => Hit(viewportPoint);

    private TextPosition Hit(Point point)
    {
        var yHit = _projection.HitTestY(point.Y + Vertical.Value);
        int line = yHit.LineIndex;
        string text = _doc.Lines[line];

        if (!WordWrap)
        {
            if (_rows.Length > 0 && _rows[line % _rows.Length] is { } row && row.Index == line &&
                row.Length > 0 && ReferenceEquals(row.Text, text))
            {
                row.Layout.HitTest((float)(point.X - Origin(row)), 0, out var region, out bool trailing);
                int col = row.Start + region.CharacterIndex;
                if (trailing) col += region.CharacterCount;
                return new(line, TextMetrics.SnapToGraphemeStart(text, col));
            }
            int visual = (int)Math.Round((point.X - _gutter - 8 + Horizontal.Value) / _advance);
            return new(line, TextMetrics.VisualColToCol(text, visual, TabSize));
        }

        int subRow = yHit.SubRow;
        if (_wrappedRows.TryGetValue((line, subRow), out var wrow) &&
            wrow.Length > 0 && ReferenceEquals(wrow.Text, text))
        {
            wrow.Layout.HitTest((float)(point.X - Origin(wrow)), 0, out var region, out bool trailing);
            int col = wrow.Start + region.CharacterIndex;
            if (trailing) col += region.CharacterCount;
            return new(line, TextMetrics.SnapToGraphemeStart(text, col));
        }

        PrepareSlices(text);
        var slice = _wrapSliceScratch[Math.Clamp(subRow, 0, _wrapSliceScratch.Count - 1)];
        int wVisual = (int)Math.Round((point.X - _gutter - 8) / _advance);
        int localCol = TextMetrics.VisualColToCol(text.AsSpan(slice.Start, slice.Length), wVisual, TabSize);
        return new(line, TextMetrics.SnapToGraphemeStart(text, slice.Start + localCol));
    }

    private void Press(object sender, PointerRoutedEventArgs args)
    {
        // A release outside the editor can leave an old value.
        if (_pointer is null) _handledPress = null;
        if (IsInputLocked) return;
        var point = args.GetCurrentPoint(Overlay);
        if (!point.Properties.IsLeftButtonPressed || _pointer is not null) return;
        Focus(FocusState.Pointer);
        DismissHover();

        Point pt = point.Position;
        if (TryHandleGutterMarkerClick(pt))
        {
            args.Handled = true;
            _handledPress = args.Pointer.PointerId;
            return;
        }

        var pos = Hit(pt);
        if (PreviewPositionPressed is not null)
        {
            var previewArgs = new EditorPointerEventArgs(pos, pt, ActiveModifiers(), pt.X < _gutter);
            PreviewPositionPressed.Invoke(this, previewArgs);
            if (previewArgs.Handled)
            {
                args.Handled = true;
                _handledPress = args.Pointer.PointerId;
                return;
            }
        }

        args.Handled = true;
        _pointer = _handledPress = args.Pointer.PointerId;
        Overlay.CapturePointer(args.Pointer);
        _dragPoint = pt;
        long now = Environment.TickCount64;
        _clicks = now - _lastClickTime < 500 && Math.Abs(_dragPoint.X - _lastClick.X) < 4 &&
            Math.Abs(_dragPoint.Y - _lastClick.Y) < 4 ? _clicks % 3 + 1 : 1;
        _lastClick = _dragPoint;
        _lastClickTime = now;
        bool extend = Down(VirtualKey.Shift);
        _lineDrag = _dragPoint.X < _gutter || _clicks == 3;
        if (_lineDrag)
        {
            _lineAnchor = extend ? _doc.Anchor.Line : pos.Line;
            SelectLines(pos.Line);
        }
        else if (_clicks == 2 && !extend)
        {
            var (start, end) = TextMetrics.GetWordRange(_doc.Lines[pos.Line], pos.Col);
            SetSelection(new(pos.Line, start), new(pos.Line, end));
        }
        else Move(pos, extend);
    }

    private void Release(object sender, PointerRoutedEventArgs args)
    {
        if (_handledPress == args.Pointer.PointerId)
        {
            // If the release stays unhandled, the root ScrollViewer takes the focus that the press set.
            _handledPress = null;
            args.Handled = true;
        }
        if (_pointer == args.Pointer.PointerId) StopDrag();
    }

    private void SelectLines(int line)
    {
        if (line < _lineAnchor) SetSelection(AfterLine(_lineAnchor), new(line, 0));
        else SetSelection(new(_lineAnchor, 0), AfterLine(line));
    }

    private void Drag(object sender, PointerRoutedEventArgs args)
    {
        Point point = args.GetCurrentPoint(Overlay).Position;
        bool inGutter = point.X < _gutter;

        var yHit = _projection.HitTestY(point.Y + Vertical.Value);
        SetHoveredLine(yHit.IsViewZone ? -1 : yHit.LineIndex);

        if (_pointer is null)
        {
            var defaultShape = inGutter ? InputSystemCursorShape.Arrow : InputSystemCursorShape.IBeam;
            if (!yHit.IsViewZone && !IsInputLocked)
            {
                var pos = Hit(point);
                if (PointerPositionMoved is not null)
                {
                    var moveArgs = new EditorPointerEventArgs(pos, point, ActiveModifiers(), inGutter);
                    PointerPositionMoved.Invoke(this, moveArgs);
                    SetEditorCursor(moveArgs.CursorShape ?? defaultShape);
                }
                else
                {
                    SetEditorCursor(defaultShape);
                }

                if (!inGutter) ScheduleHover(pos);
                else DismissHover();
            }
            else
            {
                SetEditorCursor(defaultShape);
                DismissHover();
            }
            return;
        }

        if (_pointer != args.Pointer.PointerId) return;
        DismissHover();
        _dragPoint = point;
        if (point.Y < 0 || point.Y > Overlay.ActualHeight ||
            (!_lineDrag && (point.X < _gutter || point.X > Overlay.ActualWidth)))
        {
            if (!_drag.IsRunning) _drag.Start();
        }
        else
        {
            _drag.Stop();
            DragTick();
        }
        args.Handled = true;
    }

    private void DragTick()
    {
        if (_pointer is null) return;
        var point = _dragPoint;
        var edge = new Point(Math.Clamp(point.X, Math.Min(_gutter, Overlay.ActualWidth), Overlay.ActualWidth),
            Math.Clamp(point.Y, 0, Math.Max(0, Overlay.ActualHeight - 1)));
        Vertical.Value = Math.Clamp(Vertical.Value + (point.Y - edge.Y) * 0.5, 0, Vertical.Maximum);
        if (!_lineDrag && !WordWrap)
            Horizontal.Value = Math.Clamp(Horizontal.Value + (point.X - edge.X) * 0.5, 0, Horizontal.Maximum);
        var pos = Hit(edge);
        if (_lineDrag) SelectLines(pos.Line);
        else Move(pos, true);
    }

    private void StopDrag()
    {
        _drag.Stop();
        if (_pointer is null) return;
        _pointer = null;
        Overlay.ReleasePointerCaptures();
    }

    internal void SetEditorCursor(InputSystemCursorShape shape)
    {
        Viewport.SetCursorShape(shape);
        Overlay.SetCursorShape(shape);
    }

    private void Wheel(object sender, PointerRoutedEventArgs args)
    {
        var properties = args.GetCurrentPoint(Overlay).Properties;
        double delta = properties.MouseWheelDelta / 120.0;
        if (!WordWrap && (properties.IsHorizontalMouseWheel || Down(VirtualKey.Shift)))
            Horizontal.Value = Math.Clamp(Horizontal.Value + delta * _advance * (properties.IsHorizontalMouseWheel ? 6 : -6), 0, Horizontal.Maximum);
        else
            Vertical.Value = Math.Clamp(Vertical.Value - delta * _pitch * 3, 0, Vertical.Maximum);
        args.Handled = true;
    }
}
