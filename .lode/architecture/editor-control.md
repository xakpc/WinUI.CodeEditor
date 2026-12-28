# Editor Control

See [architecture](summary.md), [text and undo](text-and-undo.md), [syntax](syntax-plugins.md), and [verification](verification.md).

```csharp
var editor = new CodeEditorControl { Language = SyntaxLanguage.CSharp };
editor.LoadText("int value = 3;\r\n");
editor.CaretPosition = new TextPosition(0, 4);
string text = editor.GetText();
```

```mermaid
flowchart LR
    Input --> ApplyUserRangeEdit --> History
    ApplyUserRangeEdit --> CommitEdit
    History --> Restore --> CommitEdit
    CommitEdit --> SyntaxStateCache
    CommitEdit --> Viewport
    CommitEdit --> SyncText
```

## Public Contract

- Use the control in the `Xakpc.WinUI.CodeEditor.Controls` namespace.
- The `Language` property selects a grammar. It hides the inherited language tag. A non-null `Highlighter` takes precedence.
- `LoadText` clears undo and sets the text property from the input. The control does not join all lines on load.
- `TextChanged` reports a change immediately. Read `GetText()` for the current value. The `Text` property updates after 150 ms of inactivity.
- Selection endpoints are UTF-16 positions. The end is exclusive.
- Read-only mode blocks user edits, undo, and redo. Hosts can still load documents.

## Source Files

| File in Controls | Function |
|---|---|
| CodeEditorControl.xaml | Viewport, pointer canvas, caret and scroll bars |
| CodeEditorControl.cs | Document, history, timers, lifetime and edit path |
| CodeEditorControl.Properties.cs | Dependency properties and events |
| CodeEditorControl.Rendering.cs | Layout cache, theme colors, scroll bounds and selection |
| CodeEditorControl.Input.cs | Keys, text, pointer and drag timer |
| CodeEditorControl.Commands.cs | History, clipboard, indentation and deletion |
| EditorMetrics.cs | Draw and edit durations for the Playground |

## Rendering Rules

One Win2D canvas draws the text, selection and gutter. Each visible slot holds text and number layouts. It also stores a Win2D command list for the text. The list lets Win2D reuse glyph runs during scroll. The dispatcher can prepare two rows in the direction of travel. A slot checks the logical index, string reference, input lexer state and visible range. A theme, font, grammar or device change clears the slots. A change to a block comment can affect a row with the same string reference.

Use an opaque background for ClearType. Read brush colors from the named theme dictionary. Use the font file URI under the application directory. An unpackaged app cannot always resolve a package URI. The XAML caret blinks every 530 ms without a canvas redraw. The drag timer runs every 50 ms outside the viewport. Unload stops timers, releases pointer capture, removes event handlers from external sources and releases drawing resources. Reload creates a new canvas.

## Scroll Bounds

The editor counts lines by display width. Remove the old widths before an edit or history change. Add the replacement widths in `CommitEdit`. Use the largest key for horizontal scroll. This keeps the range correct when the longest line becomes shorter. Reset all counts after a tab size change.
