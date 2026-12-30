using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.System;
using Xakpc.WinUI.CodeEditor.Core;

namespace Xakpc.WinUI.CodeEditor.Extensions;

/// <summary>Controls how the editor displays and navigates the active line or insertion point.</summary>
public enum EditorSelectionMode : byte
{
    /// <summary>Standard code editor mode with a blinking caret and character navigation.</summary>
    Caret = 0,
    /// <summary>
    /// Read-only review mode: Up/Down/PageUp/PageDown and click move a full-line cursor highlight
    /// without a blinking caret, while pointer drag still selects text for copy.
    /// </summary>
    LineCursor = 1
}

/// <summary>Event arguments raised after the pointer pauses over a document position.</summary>
public sealed class EditorHoverEventArgs : EventArgs
{
    /// <summary>Creates hover arguments for a document coordinate.</summary>
    public EditorHoverEventArgs(TextPosition position, Rect anchorBounds, string lineText)
    {
        Position = position;
        AnchorBounds = anchorBounds;
        LineText = lineText;
    }

    /// <summary>Hovered zero-based UTF-16 document coordinate.</summary>
    public TextPosition Position { get; }

    /// <summary>Viewport-relative bounding rectangle of the hovered character cell in DIPs.</summary>
    public Rect AnchorBounds { get; }

    /// <summary>Full logical text of the hovered line.</summary>
    public string LineText { get; }

    /// <summary>
    /// Optional document range that this hover describes, such as a whole identifier. While the pointer stays
    /// between <c>Start</c> and <c>End</c>, both edges included, the editor keeps the current hover and does not raise
    /// <c>HoverRequested</c> again. The built-in card is anchored to <c>Start</c>.
    /// Leave <c>null</c> to limit the hover to <see cref="Position"/>.
    /// </summary>
    public (TextPosition Start, TextPosition End)? Range { get; set; }

    /// <summary>
    /// Optional lightweight <see cref="UIElement"/> to display inside the editor's clamped hover card overlay.
    /// Leave <c>null</c> to suppress the built-in hover popup or manage positioning externally.
    /// </summary>
    public UIElement? Content { get; set; }
}

/// <summary>Event arguments raised for pointer movement or press over resolved document coordinates.</summary>
public sealed class EditorPointerEventArgs : EventArgs
{
    /// <summary>Creates pointer arguments for a resolved document position.</summary>
    public EditorPointerEventArgs(
        TextPosition position,
        Point viewportPoint,
        VirtualKeyModifiers modifiers,
        bool isInGutter)
    {
        Position = position;
        ViewportPoint = viewportPoint;
        Modifiers = modifiers;
        IsInGutter = isInGutter;
    }

    /// <summary>Resolved zero-based UTF-16 document position.</summary>
    public TextPosition Position { get; }

    /// <summary>Pointer position relative to the editor viewport in DIPs.</summary>
    public Point ViewportPoint { get; }

    /// <summary>Active keyboard modifiers (Control, Shift, Menu).</summary>
    public VirtualKeyModifiers Modifiers { get; }

    /// <summary>True when the pointer is over the gutter area.</summary>
    public bool IsInGutter { get; }

    /// <summary>Optional cursor shape override (for example <see cref="InputSystemCursorShape.Hand"/> on Ctrl+hover URLs).</summary>
    public InputSystemCursorShape? CursorShape { get; set; }

    /// <summary>Set true on <c>PreviewPositionPressed</c> to suppress default caret placement or selection.</summary>
    public bool Handled { get; set; }
}

/// <summary>Event arguments allowing hosts to transform or cancel clipboard paste text.</summary>
public sealed class BeforePasteEventArgs : EventArgs
{
    /// <summary>Creates paste arguments initialized with the clipboard text.</summary>
    public BeforePasteEventArgs(string text)
    {
        Text = text;
    }

    /// <summary>Text to insert. Hosts may replace this string (for example converting cURL to .http).</summary>
    public string Text { get; set; }

    /// <summary>Set true to cancel the paste operation.</summary>
    public bool Cancel { get; set; }
}

/// <summary>Event arguments raised when the active line cursor changes in <see cref="EditorSelectionMode.LineCursor"/>.</summary>
public sealed class LineCursorChangedEventArgs : EventArgs
{
    /// <summary>Creates line-cursor change arguments.</summary>
    public LineCursorChangedEventArgs(
        int previousLine, int currentLine, ViewZone? previousZone = null, ViewZone? currentZone = null)
    {
        PreviousLine = previousLine;
        CurrentLine = currentLine;
        PreviousZone = previousZone;
        CurrentZone = currentZone;
    }

    /// <summary>Previous zero-based active line index.</summary>
    public int PreviousLine { get; }

    /// <summary>New zero-based active line index. For a View Zone, this is its anchor line.</summary>
    public int CurrentLine { get; }

    /// <summary>View Zone that held the cursor before, or <c>null</c> for a code line.</summary>
    public ViewZone? PreviousZone { get; }

    /// <summary>View Zone that holds the cursor now, or <c>null</c> for a code line.</summary>
    public ViewZone? CurrentZone { get; }
}

/// <summary>Event arguments raised before the editor processes a key.</summary>
public sealed class EditorKeyEventArgs : EventArgs
{
    /// <summary>Creates key arguments.</summary>
    public EditorKeyEventArgs(VirtualKey key, VirtualKeyModifiers modifiers)
    {
        Key = key;
        Modifiers = modifiers;
    }

    /// <summary>The pressed key.</summary>
    public VirtualKey Key { get; }

    /// <summary>Active Control, Shift, and Alt modifiers.</summary>
    public VirtualKeyModifiers Modifiers { get; }

    /// <summary>Set true when the host processed the key. The editor and the page do not receive it.</summary>
    public bool Handled { get; set; }

    /// <summary>
    /// Set true to make the editor ignore the key and let it continue to the page, for example to a page
    /// shortcut on an arrow key. <see cref="Handled"/> takes precedence.
    /// </summary>
    public bool PassThrough { get; set; }
}
