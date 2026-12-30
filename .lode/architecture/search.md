# Search

The library finds text, selects ranges and draws marks. The host owns the find bar. See the [control](editor-control.md), [text and undo](text-and-undo.md), the [Playground](playground.md) and the [plan](../plans/stage-4-post-v1-extensions.md).

```csharp
var matches = editor.FindAll("star", FindOptions.WholeWord, maxCount: 10_000);
editor.SetRangeDecorations("find", marks);
editor.Select(matches[0].Start, matches[0].End);
```

```mermaid
flowchart LR
    FindBar[Host find bar] --> FindAll --> TextSearch --> Lines[Document lines]
    FindBar --> Select --> Reveal[Reveal anchor, then caret]
    FindBar --> Layer[Decoration layer] --> Rebuild[RebuildRangeDecorations]
```

## Rationale

A host can search more than one editor or file. It also has its own style, text and shortcuts. Thus the control has no find bar and does not use Ctrl+F or F3. The library has no regular expressions. A host can run them on `GetText()`.

## Text search

- `Core/TextSearch.cs` is internal and has no WinUI dependency. `CodeEditorControl.FindAll` is the public method.
- The result is in document order and has no overlaps. Positions are valid until the next edit.
- The search uses ordinal comparison. The default ignores case.
- The search reads the lines and does not join the document. Text with line breaks must agree with the end of one line, all full lines between, and the start of the last line. LF and CRLF give the same result.
- `WholeWord` rejects a match if one of its edges has word characters on its two sides. Letters, digits, underscores and combining marks are word characters. If a match is rejected, the search continues one character later.
- `TextNavigator.Find` is a separate search for [UI Automation](text-navigation.md). It finds one match in a range.

## Selection

- `Select(anchor, caret)` clamps the positions and extends the range to full characters. It scrolls the shortest distance and does not move focus.
- It reveals the anchor and then the caret. Without the first step, a match to the left of the viewport shows only its end. Before layout, the control keeps the reveal as the pending scroll request.
- The private method `SetSelection` is for input. It reveals only the caret. Do not use `Select` for a drag or for Select All, because the view then moves to the anchor first.

## Decoration layers

- `SetRangeDecorations(layer, ranges)` replaces one layer. The method without a name uses the unnamed layer. `ClearRangeDecorations` has the same two forms.
- The unnamed layer draws first. Named layers draw above it in the order of their first use. An empty layer keeps its place.
- Range decorations do not move with the text. The host sets them again after an edit.

## Replace

Use a transaction and replace from the last match to the first. The earlier positions stay valid, and the result is one undo entry. The "Find and replace" card on the `NavigationPage` of the Playground shows this with the smallest amount of code.

## Host find bar

`Demos/FindBar.xaml` in the Playground is an example to copy. `WorkbenchPage` calls `Attach` and adds the shortcuts.

- Ctrl+F opens the bar with the selected text of one line. F3 and Shift+F3 move between matches and wrap. Enter and Shift+Enter do the same in the text box. Escape closes the bar and gives focus to the editor.
- User input in the text box selects the first match from the start of the selection. An edit in the document updates the matches but does not move the caret.
- The `ScopeOwner` of each shortcut is the page. The gallery keeps Ctrl+F while focus is outside Workbench.
- The bar stops at 10,000 matches and then shows a plus sign.
