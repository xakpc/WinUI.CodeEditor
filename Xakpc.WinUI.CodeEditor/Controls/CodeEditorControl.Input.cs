using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;
using Xakpc.WinUI.CodeEditor.Core;

namespace Xakpc.WinUI.CodeEditor.Controls;

public sealed partial class CodeEditorControl
{
    private int? _desiredVisualCol;
    private char? _pendingHighSurrogate;
    private uint? _pointer;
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
        Overlay.PointerReleased += (_, e) => { if (_pointer == e.Pointer.PointerId) StopDrag(); };
        Overlay.PointerCaptureLost += (_, _) => StopDrag();
        Overlay.PointerCanceled += (_, _) => StopDrag();
        Overlay.PointerWheelChanged += Wheel;
    }

    private static bool Down(VirtualKey key) =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) != 0;

    private void HandleCharacter(UIElement sender, CharacterReceivedRoutedEventArgs args)
    {
        char ch = args.Character;
        if (char.IsControl(ch) || (Down(VirtualKey.Control) && !Down(VirtualKey.Menu))) return;
        args.Handled = true;
        if (IsReadOnly) return;
        char? high = _pendingHighSurrogate;
        _pendingHighSurrogate = null;
        if (char.IsHighSurrogate(ch)) _pendingHighSurrogate = ch;
        else if (!char.IsLowSurrogate(ch)) Insert(ch.ToString(), false);
        else if (high is char first) Insert(new string([first, ch]), false);
    }

    private void HandleKey(object sender, KeyRoutedEventArgs args)
    {
        if (Down(VirtualKey.Menu)) return;
        bool shift = Down(VirtualKey.Shift), ctrl = Down(VirtualKey.Control);
        var pos = _doc.Caret;
        string line = _doc.Lines[pos.Line];
        args.Handled = true;
        switch (args.Key)
        {
            case VirtualKey.Left:
            case VirtualKey.Right:
                bool left = args.Key == VirtualKey.Left;
                Move(!shift && HasSelection ? left ? SelectionStart : SelectionEnd : Step(left, ctrl), shift);
                break;
            case VirtualKey.Up:
            case VirtualKey.Down:
            case VirtualKey.PageUp:
            case VirtualKey.PageDown:
                int step = args.Key is VirtualKey.Up or VirtualKey.Down ? 1 : Math.Max(1, (int)(Viewport.ActualHeight / _pitch));
                if (args.Key is VirtualKey.Up or VirtualKey.PageUp) step = -step;
                int target = Math.Clamp(pos.Line + step, 0, LineCount - 1);
                _desiredVisualCol ??= Visual(pos);
                Move(new(target, TextMetrics.VisualColToCol(_doc.Lines[target], _desiredVisualCol.Value, TabSize)), shift, true);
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
            default: args.Handled = false; return;
        }
        _pendingHighSurrogate = null;
        ResetBlink();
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
        Select(extend ? _doc.Anchor : pos, pos, vertical);
    }

    private void Select(TextPosition anchor, TextPosition caret, bool vertical = false)
    {
        if (!vertical) _desiredVisualCol = null;
        _pendingHighSurrogate = null;
        _history.ResetCoalescing();
        _doc.Anchor = anchor;
        _doc.Caret = caret;
        NotifySelection();
    }

    private TextPosition Hit(Point point)
    {
        int line = Math.Clamp((int)Math.Floor((point.Y + Vertical.Value) / _pitch), 0, LineCount - 1);
        string text = _doc.Lines[line];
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

    private void Press(object sender, PointerRoutedEventArgs args)
    {
        var point = args.GetCurrentPoint(Overlay);
        if (!point.Properties.IsLeftButtonPressed || _pointer is not null) return;
        Focus(FocusState.Pointer);
        args.Handled = true;
        _pointer = args.Pointer.PointerId;
        Overlay.CapturePointer(args.Pointer);
        _dragPoint = point.Position;
        long now = Environment.TickCount64;
        _clicks = now - _lastClickTime < 500 && Math.Abs(_dragPoint.X - _lastClick.X) < 4 &&
            Math.Abs(_dragPoint.Y - _lastClick.Y) < 4 ? _clicks % 3 + 1 : 1;
        _lastClick = _dragPoint;
        _lastClickTime = now;
        var pos = Hit(_dragPoint);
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
            Select(new(pos.Line, start), new(pos.Line, end));
        }
        else Move(pos, extend);
    }

    private void SelectLines(int line)
    {
        if (line < _lineAnchor) Select(AfterLine(_lineAnchor), new(line, 0));
        else Select(new(_lineAnchor, 0), AfterLine(line));
    }

    private void Drag(object sender, PointerRoutedEventArgs args)
    {
        Point point = args.GetCurrentPoint(Overlay).Position;
        Overlay.SetCursorShape(point.X < _gutter ? InputSystemCursorShape.Arrow : InputSystemCursorShape.IBeam);
        if (_pointer != args.Pointer.PointerId) return;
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
        Vertical.Value += (point.Y - edge.Y) * 0.5;
        if (!_lineDrag) Horizontal.Value += (point.X - edge.X) * 0.5;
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

    private void Wheel(object sender, PointerRoutedEventArgs args)
    {
        var properties = args.GetCurrentPoint(Overlay).Properties;
        double delta = properties.MouseWheelDelta / 120.0;
        if (properties.IsHorizontalMouseWheel || Down(VirtualKey.Shift))
            Horizontal.Value += delta * _advance * (properties.IsHorizontalMouseWheel ? 6 : -6);
        else Vertical.Value -= delta * _pitch * 3;
        args.Handled = true;
    }
}
