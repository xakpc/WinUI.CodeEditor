# Stage 2 - `CodeEditorControl` Full Editing MVP

Stage 2 implements `CodeEditorControl` in `Xakpc.WinUI.CodeEditor/Controls/` on the backend selected in Stage 0 and the core/syntax engine from Stage 1. The control splits cleanly into partial files by concern so each subsystem stays focused and maintainable.

Related: [roadmap.md](roadmap.md), [stage-1-core-and-syntax.md](stage-1-core-and-syntax.md), [stage-3-playground-and-verification.md](stage-3-playground-and-verification.md), [../architecture/summary.md](../architecture/summary.md), [../winui3-practices.md](../winui3-practices.md).

## Single Mutation Funnel

Route every user edit through one path so `EditorDocument`, `EditHistory`, `SyntaxStateCache`, the viewport renderer, and the debounced `Text` property never drift out of sync.

```mermaid
flowchart LR
    Input["Keyboard, Pointer, Clipboard, Commands"] --> Funnel["ApplyUserRangeEdit(start, end, insertText)"]
    Funnel --> Doc["EditorDocument.DeleteRange and InsertText"]
    Doc --> Undo["EditHistory.RecordEdit(...)"]
    Undo --> Syntax["SyntaxStateCache.NotifyEdit(startLine, endLine, lineDelta)"]
    Syntax --> Commit["CommitEdit()"]
    Commit --> View["Update Scroll Bounds, Invalidate Surface, Position Caret"]
    Commit --> Sync["Raise SelectionChanged and Restart 150 ms Text Sync Timer"]
```

## Partial-Class Layout

| File | Responsibility |
|---|---|
| `Controls/CodeEditorControl.xaml` | Visual shell: outer `Grid`, render viewport, `CursorCanvas` overlay with blinking caret `Rectangle`, vertical and horizontal `ScrollBar`s. |
| `Controls/CodeEditorControl.cs` | Instance state, `Loaded` / `Unloaded` / `ActualThemeChanged` lifecycle, focus, `ApplyUserRangeEdit` to `CommitEdit` funnel, debounced `Text` sync, imperative helpers. |
| `Controls/CodeEditorControl.Properties.cs` | Public DependencyProperties, read-only state properties, and `TextChanged` / `SelectionChanged` events. |
| `Controls/CodeEditorControl.Rendering.cs` | Win2D `CanvasControl` + per-line `CanvasTextLayout` pool (or Pooled XAML fallback), gutter sizing, horizontal windowing, theme `Color[]` array, caret positioning, `ScrollToLine` / `EnsureCaretVisible`. |
| `Controls/CodeEditorControl.Input.cs` | `KeyDown`, `CharacterReceived` (with UTF-16 high-surrogate buffering), pointer click/Shift+click/drag/double-click/triple-click/gutter-click, 50 ms drag edge auto-scroll, wheel scroll. |
| `Controls/CodeEditorControl.Commands.cs` | Undo/Redo, Clipboard (`Ctrl+C/X/V` + whole-line Cut/Copy), `Tab`/`Shift+Tab` multi-line indent/unindent, `Enter` auto-indent, `Ctrl+A`, `Esc`. |

## Public Control API (`CodeEditorControl.Properties.cs`)

```csharp
public sealed partial class CodeEditorControl : UserControl
{
    // DependencyProperties
    public string Text { get; set; }                          // Debounced outward sync (150 ms, Version-gated)
    public SyntaxLanguage Language { get; set; }              // Default: SyntaxLanguage.Plain
    public ISyntaxHighlighter? Highlighter { get; set; }      // Overrides Language when non-null
    public int TabSize { get; set; }                          // Default: 4 (clamped 1..16)
    public bool InsertSpaces { get; set; }                    // Default: true
    public bool ShowLineNumbers { get; set; }                 // Default: true
    public bool HighlightCurrentLine { get; set; }            // Default: true
    public bool IsReadOnly { get; set; }                      // Default: false
    public TextPosition CaretPosition { get; set; }           // Two-way caret coordinate

    // Imperative API (avoids flattening large buffers via DP)
    public LineEnding LineEnding { get; set; }
    public int LineCount { get; }
    public TextPosition SelectionStart { get; }
    public TextPosition SelectionEnd { get; }
    public bool HasSelection { get; }
    public bool CanUndo { get; }
    public bool CanRedo { get; }

    public void LoadText(string text);                        // Detects LineEnding, clears undo, resets scroll/caret
    public string GetText();                                  // Exports with preserved LineEnding
    public void Undo();
    public void Redo();
    public void SelectAll();
    public void ScrollToLine(int lineIndex, bool center = false);

    // Events
    public event EventHandler? TextChanged;
    public event EventHandler? SelectionChanged;
}
```

### Debounced `Text` Sync Contract
- Use a single-shot `150 ms` `DispatcherQueueTimer` (aliased to `Microsoft.UI.Dispatching.DispatcherQueueTimer`).
- Track `_syncedDocVersion` and an `_isSyncingTextDp` guard flag.
- On external `Text` assignment when `_isSyncingTextDp` is `false`, call `LoadText(newValue)` only when `newValue` differs from the current document.
- `LoadText(string)` sets `_syncedDocVersion = _doc.Version` so loading a 50,000-line file never triggers an immediate outward `GetText()` flatten.

## Input and Editing Contracts

### Keyboard (`CodeEditorControl.Input.cs`)
- **Horizontal movement**: `Left` and `Right` step by grapheme cluster (`TextMetrics`). `Ctrl+Left` and `Ctrl+Right` jump by word boundary. When a selection is active without `Shift`, `Left` collapses to `SelectionStart` and `Right` collapses to `SelectionEnd`.
- **Vertical movement**: `Up`, `Down`, `PageUp`, and `PageDown` preserve `_desiredVisualCol` (tab-expanded column) across consecutive vertical steps; any horizontal move or edit clears `_desiredVisualCol`.
- **Line and document jumps**: `Home` uses Smart Home (toggles between first non-whitespace indent and column 0); `End` moves to line end; `Ctrl+Home` / `Ctrl+End` move to `(0, 0)` / `EndPosition()`.
- **Selection**: Holding `Shift` with any navigation key keeps `Anchor` fixed and moves `Caret`. `Esc` collapses the selection.
- **Character input (`CharacterReceived`)**:
  - Ignore control characters `< 0x20` (handled in `KeyDown`).
  - Buffer UTF-16 high surrogates (`char.IsHighSurrogate(ch)`) in `_pendingHighSurrogate` and combine with the next low surrogate before calling `ApplyUserRangeEdit`. Clear stale surrogates on navigation or focus loss.
  - When `IsReadOnly == true`, block all mutating commands while allowing navigation, selection, and Copy.

### Pointer (`CodeEditorControl.Input.cs`)
- **Cursor scoping**: `CursorCanvas` sets `InputSystemCursorShape.Arrow` over the gutter and `InputSystemCursorShape.IBeam` over the text viewport.
- **Click and Shift+Click**: Map pixel `(x, y)` to `(int)((y + _scrollY) / _pitch)` and `VisualColToCol` (accounting for `_scrollX` and horizontal window offset).
- **Double-click**: Select the word at pointer (`TextMetrics.GetWordRange`).
- **Triple-click**: Select the full line including trailing `\n` when not on the last line.
- **Gutter click and drag**: Click a line number to select that full line; drag vertically in the gutter to select whole-line ranges.
- **Drag edge auto-scroll**: Capture pointer on `PointerPressed`. When dragging outside the viewport, run a `50 ms` `DispatcherQueueTimer` that scrolls proportionally to overshoot and updates `Caret`. Stop timer and release capture on `PointerReleased` or `PointerCaptureLost`.

### Commands (`CodeEditorControl.Commands.cs`)
- **Undo and Redo**: `Ctrl+Z` calls `EditHistory.Undo()`, applies `EditorDocument.ApplyDelta`, restores `Anchor` and `Caret`, and invalidates `SyntaxStateCache`. `Ctrl+Y` and `Ctrl+Shift+Z` run `EditHistory.Redo()`. Never record undo or redo restores into `EditHistory`.
- **Whole-line Copy and Cut (VS Code style)**:
  - `Ctrl+C` with selection copies the selected range. With empty selection, copies the full current line plus trailing line break (`Document.LineEnding`).
  - `Ctrl+X` with selection cuts the selected range. With empty selection, deletes the entire current line (including its newline) as one standalone undo edit and places it on the clipboard.
- **Paste (`Ctrl+V`)**: Read clipboard text with `Clipboard.GetContent().GetTextAsync().AsTask()` inside `try` / `catch` (`async void`), normalize line endings with `EditorDocument.Normalize`, and record with `EditHistory.RecordStandaloneEdit`.
- **Enter with auto-indent**: Copy leading spaces and tabs from the current line (up to `Caret.Col`) onto the new line.
- **Tab and Shift+Tab**:
  - Collapsed selection + `Tab`: insert `\t` or spaces to the next `TabSize` stop.
  - Multi-line selection + `Tab`: indent all covered lines (skip the last line when `SelectionEnd.Col == 0`) as one standalone undo delta.
  - `Shift+Tab`: remove up to one leading `\t` or up to `TabSize` leading spaces per covered line as one standalone undo delta.
- **Backspace and Delete**: Use `BackspaceGraphemeCol`, `NextGraphemeCol`, and word boundaries (`Ctrl+Backspace` / `Ctrl+Delete` as standalone undo units).

## Caret, Theme, and Lifecycle Invariants

- **Zero-GPU-cost caret**: Render a 2 px XAML `Rectangle` inside `CursorCanvas` (`IsHitTestVisible="False"`). Blink opacity on a `530 ms` `DispatcherQueueTimer`. Reset timer and show opacity `1` on every keystroke or click. Hide on `LostFocus` or when scrolled outside the text viewport.
- **Instance isolation**: No static control singletons. Each `CodeEditorControl` owns its document, history, syntax cache, timers, layout pool, and palette array.
- **Deterministic cleanup**: On `Unloaded`, stop caret blink, drag auto-scroll, and `Text` sync timers, and dispose GPU resources. On `Loaded`, re-resolve theme brushes, recreate timers/resources, and repaint.
- **Theme updates**: On `ActualThemeChanged`, re-resolve the 12-entry `Color[]` token palette and surface colors via `(SolidColorBrush)res` → `.Color`, increment `_paletteVersion`, and invalidate the render surface.
