using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Xakpc.WinUI.CodeEditor.Core;

namespace Xakpc.WinUI.CodeEditor.Extensions;

/// <summary>Standard sort orders for context menu groups separated automatically by dividers.</summary>
public static class EditorContextMenuGroups
{
    /// <summary>Navigation actions such as Go to Definition or Follow Link.</summary>
    public const int Navigation = 100;

    /// <summary>Host-primary domain actions such as Send Request, Copy as cURL, or Add Comment.</summary>
    public const int Primary = 200;

    /// <summary>Built-in Undo and Redo actions.</summary>
    public const int History = 300;

    /// <summary>Built-in Cut, Copy, and Paste actions.</summary>
    public const int Clipboard = 400;

    /// <summary>Built-in Select All and selection actions.</summary>
    public const int Selection = 500;

    /// <summary>Formatting, refactoring, and code transformation actions.</summary>
    public const int Format = 600;

    /// <summary>Secondary or miscellaneous actions placed at the bottom of the menu.</summary>
    public const int Other = 900;
}

/// <summary>Well-known item identifiers for built-in editor context menu items.</summary>
public static class EditorContextMenuIds
{
    /// <summary>Identifier for the built-in Undo item.</summary>
    public const string Undo = "editor.undo";

    /// <summary>Identifier for the built-in Redo item.</summary>
    public const string Redo = "editor.redo";

    /// <summary>Identifier for the built-in Cut item.</summary>
    public const string Cut = "editor.cut";

    /// <summary>Identifier for the built-in Copy item.</summary>
    public const string Copy = "editor.copy";

    /// <summary>Identifier for the built-in Paste item.</summary>
    public const string Paste = "editor.paste";

    /// <summary>Identifier for the built-in Select All item.</summary>
    public const string SelectAll = "editor.selectAll";
}

/// <summary>
/// Event arguments raised before the editor opens its context menu, allowing hosts to add,
/// inspect, modify, reorder, or remove WinUI menu items across ordered groups.
/// </summary>
public sealed class EditorContextMenuEventArgs : EventArgs
{
    private readonly ContextMenuModel<MenuFlyoutItemBase> _model;

    internal EditorContextMenuEventArgs(
        ContextMenuModel<MenuFlyoutItemBase> model,
        TextPosition position,
        Point viewportPoint,
        string lineText,
        bool isInGutter,
        bool isKeyboardInvoked,
        bool hasSelection,
        TextPosition selectionStart,
        TextPosition selectionEnd)
    {
        _model = model;
        Position = position;
        ViewportPoint = viewportPoint;
        LineText = lineText;
        IsInGutter = isInGutter;
        IsKeyboardInvoked = isKeyboardInvoked;
        HasSelection = hasSelection;
        SelectionStart = selectionStart;
        SelectionEnd = selectionEnd;
    }

    /// <summary>Target zero-based UTF-16 document coordinate (or start of line when <see cref="IsInGutter"/> is true).</summary>
    public TextPosition Position { get; }

    /// <summary>Anchor point relative to the editor viewport in DIPs.</summary>
    public Point ViewportPoint { get; }

    /// <summary>Full logical text of the target line.</summary>
    public string LineText { get; }

    /// <summary>True when the context menu was requested over the gutter area.</summary>
    public bool IsInGutter { get; }

    /// <summary>True when the context menu was requested from the keyboard (Shift+F10 or Menu key).</summary>
    public bool IsKeyboardInvoked { get; }

    /// <summary>True when the editor has a non-empty text selection.</summary>
    public bool HasSelection { get; }

    /// <summary>Start of the current selection (equal to caret when <see cref="HasSelection"/> is false).</summary>
    public TextPosition SelectionStart { get; }

    /// <summary>Exclusive end of the current selection (equal to caret when <see cref="HasSelection"/> is false).</summary>
    public TextPosition SelectionEnd { get; }

    /// <summary>Number of items currently queued for display.</summary>
    public int ItemCount => _model.Count;

    /// <summary>Set true to suppress opening the built-in context menu.</summary>
    public bool Cancel { get; set; }

    /// <summary>
    /// Adds any WinUI <see cref="MenuFlyoutItemBase"/> (such as <see cref="MenuFlyoutItem"/>,
    /// <see cref="MenuFlyoutSubItem"/>, or <see cref="ToggleMenuFlyoutItem"/>) into the specified
    /// ordered group. Separators between non-empty groups are inserted automatically.
    /// </summary>
    public void AddItem(int groupOrder, MenuFlyoutItemBase item, string? id = null) =>
        _model.Add(groupOrder, item, id);

    /// <summary>Finds a queued menu item by its identifier (for example <see cref="EditorContextMenuIds.Copy"/>).</summary>
    public MenuFlyoutItemBase? FindItem(string id) => _model.Find(id);

    /// <summary>Removes all queued menu items matching <paramref name="id"/>.</summary>
    public bool RemoveItem(string id) => _model.Remove(id);

    /// <summary>Removes all queued menu items in <paramref name="groupOrder"/>.</summary>
    public int RemoveGroup(int groupOrder) => _model.RemoveGroup(groupOrder);

    /// <summary>Removes all queued menu items so the host can populate the menu from scratch.</summary>
    public void ClearItems() => _model.Clear();
}
