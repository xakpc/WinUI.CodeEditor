# Text Navigation

`Core/TextNavigator.cs` supplies text range operations for UI Automation. It is internal, reads the document only and has no WinUI dependency. The [UI Automation peer](accessibility.md) uses it. See the [plan](../plans/accessibility-and-ime.md) and [text and undo](text-and-undo.md).

```csharp
var navigator = new TextNavigator(document) { WrapColumns = 80, TabSize = 4 };
var (start, end) = navigator.Expand(document.Caret, NavigationUnit.Line);
string text = navigator.GetText(start, end, maxLength: 1000);
```

```mermaid
flowchart LR
    Navigator[TextNavigator] --> Document[EditorDocument]
    Navigator --> TextMetrics
    Navigator --> WordWrapMetrics
```

## Units

- Units are contiguous. All units joined together equal the document.
- A line break is one character and one word unit. A line or paragraph includes its line break.
- A word includes the whitespace after it. Indentation is a separate word.
- A line is a wrapped row if `WrapColumns` is more than zero. A paragraph is always a logical line.

## Invariants

- `Move` moves an insertion point and can stop at the document end. `MoveRange` moves a unit. A nonempty range can go to the document end only by line or paragraph, and only if the last line is empty. Without this rule, a client that reads until `MoveRange` returns zero does not stop.
- All inputs are clamped. A position from before an edit is safe, but it can refer to different text.
- `GetText` stops at the limit. It does not export the full range first.
- Clients can use `int.MaxValue` as a count. `Move` skips full logical lines for paragraphs, unwrapped lines and ASCII characters. Backward, word and wrapped moves go one unit at a time.
- The instance keeps the last wrap slices. Use it only on the UI thread.
