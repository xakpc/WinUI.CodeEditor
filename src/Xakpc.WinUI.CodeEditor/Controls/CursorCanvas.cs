using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;

namespace Xakpc.WinUI.CodeEditor.Controls;

/// <summary>
/// Canvas showing the editor cursor (I-beam by default, Hand or Arrow as needed).
/// UIElement.ProtectedCursor is protected, so this subclass scopes cursor changes to the
/// content area without leaking into the gutter or surrounding chrome.
/// </summary>
internal sealed partial class CursorCanvas : Canvas
{
    private readonly InputSystemCursor _ibeam = InputSystemCursor.Create(InputSystemCursorShape.IBeam);
    private readonly InputSystemCursor _arrow = InputSystemCursor.Create(InputSystemCursorShape.Arrow);
    private readonly InputSystemCursor _hand = InputSystemCursor.Create(InputSystemCursorShape.Hand);
    private InputSystemCursorShape _currentShape = InputSystemCursorShape.IBeam;

    /// <summary>Creates a text cursor surface.</summary>
    public CursorCanvas()
    {
        ProtectedCursor = _ibeam;
    }

    /// <summary>Changes the pointer shape over this canvas.</summary>
    public void SetCursorShape(InputSystemCursorShape shape)
    {
        if (_currentShape == shape) return;
        _currentShape = shape;
        ProtectedCursor = shape switch
        {
            InputSystemCursorShape.IBeam => _ibeam,
            InputSystemCursorShape.Arrow => _arrow,
            InputSystemCursorShape.Hand => _hand,
            _ => InputSystemCursor.Create(shape)
        };
    }
}

/// <summary>
/// Grid hosting the editor viewport and overlay layers with an inherited <see cref="InputSystemCursor"/>.
/// </summary>
internal sealed partial class CursorGrid : Grid
{
    private readonly InputSystemCursor _ibeam = InputSystemCursor.Create(InputSystemCursorShape.IBeam);
    private readonly InputSystemCursor _arrow = InputSystemCursor.Create(InputSystemCursorShape.Arrow);
    private readonly InputSystemCursor _hand = InputSystemCursor.Create(InputSystemCursorShape.Hand);
    private InputSystemCursorShape _currentShape = InputSystemCursorShape.IBeam;

    /// <summary>Creates a cursor-managed viewport grid.</summary>
    public CursorGrid()
    {
        ProtectedCursor = _ibeam;
    }

    /// <summary>Changes the inherited pointer shape across the viewport.</summary>
    public void SetCursorShape(InputSystemCursorShape shape)
    {
        if (_currentShape == shape) return;
        _currentShape = shape;
        ProtectedCursor = shape switch
        {
            InputSystemCursorShape.IBeam => _ibeam,
            InputSystemCursorShape.Arrow => _arrow,
            InputSystemCursorShape.Hand => _hand,
            _ => InputSystemCursor.Create(shape)
        };
    }
}
