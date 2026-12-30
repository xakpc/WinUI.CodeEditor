# Terminology

- **Anchor** - The fixed endpoint of a text selection. When `Anchor` equals `Caret`, no selection exists.
- **AOT Unbox Pitfall** - A Native AOT runtime error (`InvalidCastException` in `RhUnbox2`) caused by casting a boxed WinRT value type directly from `object`.
- **Caret** - The active cursor endpoint of a text selection.
- **Decoration Layer** - A named set of range decorations. A change to one layer does not change the other layers.
- **EditDelta** - A flat-offset record `(Offset, RemoveLength, InsertText, Anchor, Caret)` that `EditHistory` returns to apply an undo or redo change in place.
- **EditHistory** - A pure-C# undo and redo journal that stores compact `Edit` structs and text slices in a reusable `char[]` arena.
- **EditorDocument** - A pure-C# text buffer that stores `\n`-free lines, `Caret`, `Anchor`, `Version`, and `MaxLineLength`.
- **Grapheme Cluster** - One character as a user sees it, such as a UTF-16 surrogate pair, combining mark sequence, or emoji ZWJ sequence.
- **Gutter** - The fixed left margin outside horizontal scroll that hosts composable lanes (line numbers, GPU markers, and virtualized XAML widgets).
- **Gutter Lane (`GutterLane`)** - A vertical strip in the gutter (`LineNumberGutterLane`, `MarkerGutterLane`, or `WidgetGutterLane`). A lane can reserve width or overlay the preceding lane.
- **Horizontal Windowing** - A rendering technique that slices lines longer than 4096 characters to the visible column range plus overscan.
- **LayoutProjection** - A pure-C# Fenwick-tree height engine mapping logical lines, wrapped sub-rows, and View Zones to Y coordinates, with an O(1) fast path when unwrapped and free of View Zones.
- **LineCursor** - An `EditorSelectionMode` value for read-only review views that highlights the active line with a left accent bar and no blinking caret while keeping drag text copy active.
- **LineState** - An integer value that carries lexer state from the end of line `i` to the start of line `i + 1`.
- **Mutation Funnel** - The single edit path (`ApplyUserRangeEdit` to `CommitEdit`) that updates `EditorDocument`, `EditHistory`, syntax state, visuals, and debounced `Text` sync together.
- **Pitch** - The fixed line height in DIPs (`Math.Round(FontSize * 1.5)`) shared by the text surface and the gutter.
- **Render-Time Highlighting** - Applying syntax colors only when the renderer draws visible lines, without changing document text or undo history.
- **Syntax Plugin (`ISyntaxHighlighter`)** - The per-line tokenizer interface that lets a host swap the built-in lexer for custom, TextMate, or Tree-sitter highlighters.
- **SyntaxToken** - A `(Start, Length, Class, Style, PaletteSlot)` span on one line that assigns a `TokenClass` role, optional `TokenStyle` flags, and an optional custom palette slot to text.
- **TextPosition** - A zero-based `(Line, Col)` UTF-16 character coordinate in an `EditorDocument`.
- **TextRange** - A `(Start, End)` pair of `TextPosition` values with an exclusive end. `FindAll` returns these.
- **TokenClass** - A semantic syntax category: `Text`, `Keyword`, `ControlKeyword`, `Type`, `Method`, `Variable`, `String`, `Number`, `Comment`, `Preprocessor`, `Tag`, or `Attribute`.
- **View Zone (`ViewZone`)** - An interstitial XAML element anchored before or after a logical line (for file headers, hunk bars, inline threads, and live composers).
- **VisualCol** - A monospace display column after tab expansion. It differs from raw UTF-16 `Col` for vertical cursor movement and hit-testing.

Related: [lode-map.md](lode-map.md), [summary.md](summary.md), [architecture/summary.md](architecture/summary.md).

```csharp
var origin = new TextPosition(0, 0);
```

```mermaid
flowchart LR
    Anchor --> Selection
    Caret --> Selection
```

Use logical coordinates for edits. Expanded tab widths change with the view.
