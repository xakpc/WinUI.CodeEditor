# Editor Performance

Use the [desktop test](../architecture/verification.md) to check the [release targets](roadmap.md). Compare each [editor control](../architecture/editor-control.md) operation with the same operation on the same device.

```mermaid
flowchart TD
    Correctness[Check undo and line counts] --> Widths[Check scroll limits]
    Widths --> Overlay[Reuse layouts for highlights]
    Widths --> Wrap[Reduce wrap and syntax scans]
    Widths --> Text[Measure text copies]
    Overlay --> Compare[Compare times and allocations]
    Wrap --> Compare
    Text --> Compare
```

## Correctness Before Timing

- Keep [undo offsets](../architecture/text-and-undo.md) in LF units. Read only the affected range for a transaction. Keep the export format for the public text. Check undo and redo after changes on the second and last lines of a CRLF file.
- Record the initial line count at the start of a transaction. Check that `DocumentChanged` gives the correct old line range and net change after an insertion or a deletion.
- Add widths only through `oldEnd + delta` after an edit. Use the same limit for wrap counts. Join two lines above the longest line. Then shorten that line. Compare the scroll limits with a fresh load of the same text.

## Rendering Checks

1. Move a highlight on a fixed viewport. Highlights and squiggles are drawn separately from the glyphs. If only these marks change, keep the text layouts. Check both the old and new decorations. A change to a foreground color or an underline must update the affected layouts. Include removal of the last mark in each test.
2. Enable wrap on 50,000 short lines. When a line fits, skip the scan of text elements for the row count. A tab can increase the width. Use the full calculation if the line contains a tab.
3. Use one [built-in lexer](../architecture/syntax-plugins.md) window for the visible rows of one long line per draw. Keep tokens that cross a row boundary. Compare them with the full scan. For a custom highlighter, preserve the input state and logical line index.
4. Reuse wrap slices for the same line string, wrap width and tab size. Use the same data for drawing, caret position and pointer input. Keep the full calculation for tabs, spaces and Unicode when a short calculation assumes visible ASCII characters only.
5. Set the wrapped cache limit in visual rows. Remove old string references and dispose of unused layouts and command lists. Move and edit at many positions in a single long line. Check that the cache size depends on the viewport.

```csharp
// A short line without tabs needs only one row.
int rows = line.Length <= columns && !line.Contains('\t')
    ? 1
    : WordWrapMetrics.CountWrappedRows(line, columns, tabSize);

// Compare with the two-token JSON sample. Use 50,000 or 500,000 values.
string dense = "[" + string.Join(",", Enumerable.Repeat("1", valueCount)) + "]";
```

## Large Document Tests

- Measure a single replacement with `FlushTextSync()` and a transaction with the same change. Measure bytes allocated on the UI thread. A small change must need only one full text export. Test the memory cost of two distant changes separately. One undo range includes the gap.
- Measure a character and a line break at the same position. Include the first offset query after each change. Test a large paste, undo and redo with wrap and view zones. Measure the index and height calculations before a change to document storage.
- Measure a first jump to the end of a document and a second jump into the scanned text. Record cache misses and draw time. Keep these measurements separate from one-line scroll steps.
- Record the time to the first draw separately from the draw callback duration. Check frame presentation and native memory on the device. A shorter callback alone cannot establish a display rate.
