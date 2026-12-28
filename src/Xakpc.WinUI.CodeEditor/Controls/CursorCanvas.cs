using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;

namespace Xakpc.WinUI.CodeEditor.Controls;

/// <summary>
/// Canvas showing the editor cursor (I-beam by default, Hand or Arrow as needed).
/// UIElement.ProtectedCursor is protected, so this subclass scopes cursor changes to the
/// content area without leaking into the gutter or surrounding chrome.
/// </summary>
public sealed partial class CursorCanvas : Canvas
{
    private InputSystemCursorShape _currentShape = InputSystemCursorShape.IBeam;

    /// <summary>Creates a text cursor surface.</summary>
    public CursorCanvas()
    {
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.IBeam);
    }

    /// <summary>Changes the pointer shape over this canvas.</summary>
    public void SetCursorShape(InputSystemCursorShape shape)
    {
        if (_currentShape == shape) return;
        _currentShape = shape;
        ProtectedCursor = InputSystemCursor.Create(shape);
    }
}
