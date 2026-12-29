# Text Model and Undo Core

The pure-C# editing core lives in `Xakpc.WinUI.CodeEditor/Core/` with no WinUI or XAML dependencies.

Related: [summary.md](summary.md), [../practices.md](../practices.md), [syntax-plugins.md](syntax-plugins.md).

## Core Files

| File | Responsibility |
|------|----------------|
| `Core/TextPosition.cs` | Zero-based `(Line, Col)` `readonly record struct` with `IComparable<TextPosition>` and comparison operators. |
| `Core/EditorDocument.cs` | Line buffer, caret and anchor selection, range edits, flat-offset `ApplyDelta`, and incremental `MaxLineLength`. |
| `Core/EditHistory.cs` | Delta undo and redo journal (`EditDelta`, compact `Edit[]`, reusable `char[]` arena) with word-level coalescing. |

## Undo and Redo Data Flow

```mermaid
flowchart TD
    Edit["User range edit"] --> Rec["EditHistory.RecordEdit(...)"]
    Rec -->|"contiguous single grapheme within 600 ms"| Merge["Extend last Edit in char[] arena"]
    Rec -->|"word boundary, flip, jump, paste, or idle"| Push["Push new Edit entry"]
    Push -->|"over maxDepth or maxUndoChars"| Compact["Compact arena and drop oldest entry"]
    Undo["Ctrl+Z calls Undo()"] --> Delta["EditDelta(Offset, RemoveLength, InsertText, Anchor, Caret)"]
    Delta --> Apply["EditorDocument.ApplyDelta(...)"]
```

## Concrete Usage Example

```csharp
var doc = new EditorDocument();
var history = new EditHistory(maxDepth: 200, coalesceMs: 600, maxUndoChars: 2_000_000);

doc.SetText("int x = 1;\r\n");
history.Clear();

// Record a user edit at flat offset 8, replacing "1" with "42".
int offset = doc.OffsetOf(new TextPosition(0, 8));
doc.DeleteRange(new TextPosition(0, 8), new TextPosition(0, 9));
doc.Caret = doc.InsertText(new TextPosition(0, 8), "42");
doc.CollapseSelection();
history.RecordEdit(offset, "1", "42", offset, offset + 1, offset + 2, offset + 2);

// Undo restores only the touched lines through ApplyDelta.
if (history.Undo() is EditDelta delta)
{
    doc.ApplyDelta(delta.Offset, delta.RemoveLength, delta.InsertText);
    doc.Anchor = doc.PositionAt(delta.Anchor);
    doc.Caret = doc.PositionAt(delta.Caret);
}
```

## EditorDocument Invariants

- **Non-empty line list**: `_lines` always contains at least one entry. An empty document is `[""]`.
- **No embedded line breaks**: Strings in `_lines` never contain `\n` or `\r`. `SetText` detects the first LF and normalizes all line breaks. Use `GetTextNormalized()` for internal offsets.
- **Immutable line references**: Every edit assigns a new string instance to each changed `_lines[i]`. Renderers use `ReferenceEquals` to detect changed lines in O(1).
- **Version counter**: `Version` increments on every text change (`SetText`, `InsertText`, `DeleteRange`, `ApplyDelta`, `ReplaceSelection`) and never on cursor movement.
- **Ordered selection**: `SelectionStart` is `min(Caret, Anchor)`, `SelectionEnd` is `max(Caret, Anchor)`, and `HasSelection` is `Caret != Anchor`.
- **Incremental `MaxLineLength`**: `InsertText` and `DeleteRange` update `_maxLineLength` over touched lines only. A full scan runs lazily only when a longest line shrinks.
- **In-place delta apply**: `ApplyDelta(offset, removeLength, insertText)` edits only the lines touched by an `EditDelta` without flattening the buffer.
- **Block Fenwick offset index**. Each block contains up to 64 lines. Each line has a weight of `line.Length + 1`. Let N be the line count and B be the block count. A load or a change to the number of lines makes the index invalid. The first call to `EnsureOffsetIndex()` then reads all N lines. This includes a call from `TextLength()`. With a valid index, `TextLength()` takes O(1) time. `OffsetOf` and `PositionAt` take O(log B + 64) time. An edit on one line updates a valid index in O(log B) time.

## Transaction Journal

`Core/EditTransaction.cs` saves the initial selection offsets and line count. It tracks the range of changed text in current coordinates. Before a replacement, it saves any original text that extends the range to the left or right. It moves the end to its new position after the edit. The text outside the range stays unchanged.

Commit reads the final range. It uses LF units for both sides of the [control](editor-control.md) undo entry. A small change needs no full document comparison. Two distant changes include the text between them because one history entry describes one continuous range. The old last line equals the final last line of the change minus the net line count change.

`EditorDocument.SetText` splits the input at LF, CRLF and single CR characters in one pass. It does not make a normalized copy of the input. This avoids a temporary string the size of the document for CRLF files.

## EditHistory Contracts

- Call `RecordEdit` for genuine user edits only. Call `Clear()` on document load. Never record undo or redo restores.
- Any new edit discards the redo branch. The next `Compact()` reclaims abandoned arena characters.
- Pass `timestampMs` in unit tests for deterministic coalescing checks.
- A coalescing run starts a new undo unit on any of these conditions:
  1. Whitespace insert (`char.IsWhiteSpace(inserted[0])`).
  2. Operation change between insert and delete.
  3. Caret discontinuity (`offset` does not continue the prior edit).
  4. Selection replace, multi-grapheme edit, paste, or `RecordStandaloneEdit`.
  5. Idle gap of `coalesceMs` (`600 ms`) or more.

## Rationale and Lessons Learned

- **Arena memory bound**: Storing full document copies on each keystroke wastes memory and stalls large files. The `char[]` arena bounds retained undo text to `maxUndoChars` (`2,000,000` chars, about 4 MB) while keeping at least one undo entry. `DropOldest` defers arena compaction until `EnsureUndo` or `EnforceMemoryBudget` needs space, and `IsSingleGrapheme` fast-paths single ASCII characters.
- **Offset index tests**. Test a character insertion and a line break separately. A line break can make the next offset query read the full document. A series of character insertions on one line does not measure this cost. See [verification](verification.md).
- **Line endings**. Pass the source text directly to `SetText`. Early normalization loses the original CRLF setting. `GetText()` uses the stored setting unless the caller specifies a separator.
- **Navigation**. `TextMetrics` maps UTF-16 offsets to tab stops. It uses text elements for movement. Backspace can remove a final combining mark. A window includes 64 extra columns on each side of a long line.
