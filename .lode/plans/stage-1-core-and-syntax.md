# Stage 1 - Core Model, Metrics, Syntax Plugins, and Theme Resources

Stage 1 completes the pure-C# editing foundation, the pluggable `ISyntaxHighlighter` pipeline, and the WinUI theme dictionaries inside `Xakpc.WinUI.CodeEditor`. Every file in `Core/` and `Syntax/` stays free of WinUI and XAML dependencies.

Related: [roadmap.md](roadmap.md), [stage-0-win2d-aot-gate.md](stage-0-win2d-aot-gate.md), [stage-2-editor-control-mvp.md](stage-2-editor-control-mvp.md), [../architecture/text-and-undo.md](../architecture/text-and-undo.md), [../architecture/syntax-plugins.md](../architecture/syntax-plugins.md).

## Stage 1 Data Flow

```mermaid
flowchart LR
    Raw["External Text (CRLF or LF)"] --> Doc["Core/EditorDocument (detects LineEnding, stores LF lines)"]
    Doc --> Metrics["Core/TextMetrics (graphemes, words, VisualCol, hWindow)"]
    Doc --> Cache["Syntax/SyntaxStateCache (int[] lineEndStates)"]
    Cache --> Plugin["Syntax/ISyntaxHighlighter"]
    Plugin -.-> BuiltIn["BuiltInSyntaxHighlighter -> SyntaxLexer (packed int state)"]
    Plugin -.-> External["Custom or External Highlighters"]
    Theme["Themes/Generic.xaml -> SyntaxColors.xaml"] --> Palette["12 TokenClass + Surface Brushes"]
```

## 1. Line-Ending Preservation in `Core/EditorDocument.cs`

`EditorDocument` stores `\n`-free lines internally so edits and offset math stay simple. Extend `EditorDocument` to detect and preserve original line endings on load and export:

- Add `public enum LineEnding : byte { Lf, CrLf }`.
- Add `public LineEnding LineEnding { get; set; } = LineEnding.Lf;`.
- Add `public static LineEnding DetectLineEnding(string text)`:
  - Scan up to the first `\n`. Return `LineEnding.CrLf` if the previous char is `\r`, or `LineEnding.Lf` if not. If no `\n` exists, return `LineEnding.Lf` (or keep the current setting when desired).
- Update `SetText(string text)`:
  - Detect `LineEnding` before normalization, convert `\r\n` and `\r` to `\n`, split into `_lines`, and reset `Caret` and `Anchor`.
- Update `GetText(LineEnding? lineEnding = null)`:
  - Join `_lines` with `"\r\n"` when `(lineEnding ?? LineEnding) == LineEnding.CrLf`, or `"\n"` otherwise.
  - Keep `GetTextNormalized()` if internal callers need canonical `\n` text.

### Invariants
- `EditorDocument.Lines[i]` never contains `\r` or `\n`.
- `OffsetOf` and `PositionAt` always count each line break as 1 char (`\n`) so `EditHistory` deltas stay independent of `LineEnding`.

## 2. Pure-C# Navigation and Column Math (`Core/TextMetrics.cs`)

Add `Core/TextMetrics.cs` as a stateless pure-C# utility shared by input handling and rendering:

- **Grapheme cluster stepping** (never split UTF-16 surrogate pairs, combining marks, or emoji ZWJ sequences):
  - `NextGraphemeCol(string line, int col)`: advance using `StringInfo.GetNextTextElementLength(line.AsSpan(col))`.
  - `PrevGraphemeCol(string line, int col)`: walk forward from `Math.Max(0, col - 512)` (bounded 512-char lookback keeps operation O(1) on 100,000-char lines) to locate the previous cluster start.
  - `SnapToGraphemeStart(string line, int col)`: snap pointer hit-test results to valid cluster boundaries.
  - `BackspaceGraphemeCol(string line, int col)`: delete trailing combining marks individually when present, or remove one full surrogate pair / ZWJ unit cleanly.
- **Word-boundary scanning** (`Ctrl+Left`, `Ctrl+Right`, `Ctrl+Backspace`, `Ctrl+Delete`, double-click word select):
  - Classify characters into `Word` (`char.IsLetterOrDigit(c) || c == '_'`), `Whitespace` (`char.IsWhiteSpace(c)`), and `Punctuation`.
  - Provide `PrevWordCol`, `NextWordCol`, and `GetWordRange(string line, int col)`.
- **Tab-expanded visual columns** (for sticky Up/Down column tracking and pixel hit-testing):
  - `ColToVisualCol(ReadOnlySpan<char> line, int col, int tabSize)`: expand `\t` to the next `tabSize` multiple (`vCol + (tabSize - (vCol % tabSize))`).
  - `VisualColToCol(ReadOnlySpan<char> line, int targetVisualCol, int tabSize)`: map a visual column back to the nearest valid grapheme `Col`.
- **Smart Home**:
  - `GetSmartHomeCol(string line, int currentCol)`: find the first non-whitespace index `indentCol`. Return `indentCol` when `currentCol != indentCol`; otherwise return `0`.
- **Horizontal windowing for ultra-long lines**:
  - Threshold: `4096` chars, overscan `64` chars on each side.
  - `ComputeHorizontalWindow(string line, int firstVisibleCol, int visibleColCount, int tabSize)` returns `(int StartCol, int Length, int VisualOffsetCols)`. Lines `<= 4096` chars return `(0, line.Length, 0)` without slicing.

## 3. Pluggable Syntax Highlighting (`Syntax/`)

### 3.1 `Syntax/ISyntaxHighlighter.cs`

```csharp
namespace Xakpc.WinUI.CodeEditor.Syntax;

public interface ISyntaxHighlighter
{
    /// <summary>Initial cross-line state before line 0 (value-equality comparable).</summary>
    int InitialState => 0;

    /// <summary>
    /// Tokenizes one line into caller-owned <paramref name="tokens"/> (cleared by caller)
    /// and returns the end-of-line state passed to lineIndex + 1.
    /// </summary>
    int TokenizeLine(int lineIndex, ReadOnlySpan<char> line, int stateIn, List<SyntaxToken> tokens);
}
```

### 3.2 Single-Line Packed-`int` State in `Syntax/SyntaxLexer.cs`

Pack `LexState` into a single 32-bit `int` (zero boxing, value-comparable):
- Bits `0..7`: `Mode` (`Normal`, `BlockComment`, `VerbatimString`, `RawString`, `TemplateString`, `TripleString`, `XmlComment`, `XmlTag`).
- Bits `8..15`: `RawQuoteCount` (C# raw string delimiter length, clamped `0..255`).
- Bits `16..31`: `TripleQuote` (`'\''` or `'"'`).

Expose `public static int TokenizeLine(ReadOnlySpan<char> line, SyntaxLanguage language, int stateIn, List<SyntaxToken> tokens)`. Implement batch `Tokenize(IReadOnlyList<string>, SyntaxLanguage)` on top of `TokenizeLine` so no lexing code duplicates. Accept `ReadOnlySpan<char>` in internal helpers (`LexCode`, `LexXml`, `LexData`) to avoid substring allocations.

### 3.3 `Syntax/BuiltInSyntaxHighlighter.cs`

- Wrap `SyntaxLexer.TokenizeLine` in `sealed class BuiltInSyntaxHighlighter(SyntaxLanguage language) : ISyntaxHighlighter`.
- Cache one immutable instance per `SyntaxLanguage` value (14 static singletons) so language switching creates zero allocations.

### 3.4 `Syntax/SyntaxStateCache.cs`

- Store `int[] _lineEndStates` (parallel to document lines) and `int _validThroughLine` (watermark of valid cached end-states).
- On load or highlighter change: resize `_lineEndStates` to `lineCount` and set `_validThroughLine = -1`.
- On edit at `[startLine .. endLine]` with `lineDelta`:
  - Shift `_lineEndStates` in place for added or removed lines (grow capacity by 2x).
  - Re-lex `startLine` with `stateIn = startLine == 0 ? highlighter.InitialState : _lineEndStates[startLine - 1]`.
  - Advance forward while `newEndState != oldEndState` and `line <= viewportLastLine`.
  - Stop immediately when `newEndState == oldEndState` (O(1) on 99% of edits). If states still differ past `viewportLastLine`, pull `_validThroughLine` back to `viewportLastLine` so lines below the viewport update lazily on scroll.
- On render of `[firstLine .. lastLine]`: call `EnsureValidThrough(lastLine, document, highlighter)`.

## 4. Theme Dictionary and Auto-Discovery (`Themes/`)

### 4.1 Complete `Themes/SyntaxColors.xaml`

Add opaque editor surface and gutter keys to `Dark`, `Light`, and `HighContrast` `ThemeDictionaries`:

| Resource Key | Dark | Light | HighContrast |
|---|---|---|---|
| `CodeEditorBackgroundBrush` | `#1E1E1E` | `#FFFFFF` | `SystemColorWindowColor` |
| `CodeEditorGutterBackgroundBrush` | `#1E1E1E` | `#F8F8F8` | `SystemColorWindowColor` |
| `CodeEditorGutterForegroundBrush` | `#858585` | `#6E7681` | `SystemColorGrayTextColor` |
| `CodeEditorGutterActiveForegroundBrush` | `#C6C6C6` | `#1F2328` | `SystemColorWindowTextColor` |
| `CodeEditorGutterDividerBrush` | `#2B2B2B` | `#E5E5E5` | `SystemColorWindowTextColor` |
| `CodeEditorCaretBrush` | `#AEAFAD` | `#1F2328` | `SystemColorWindowTextColor` |

### 4.2 Add `Themes/Generic.xaml`

- Merge `ms-appx:///Xakpc.WinUI.CodeEditor/Themes/SyntaxColors.xaml` inside `Themes/Generic.xaml` and define the default style for `CodeEditorControl`.
- Consumers install the `Xakpc.WinUI.CodeEditor` NuGet package and use `<code:CodeEditorControl />` with zero manual `App.xaml` wiring, while keeping resource overrides possible.

## Rationale and Contracts

- Passing `int lineIndex` into `ISyntaxHighlighter.TokenizeLine` costs one CPU register and enables line-0 rules (`#!`, frontmatter) and line-indexed external AST plugins (Tree-sitter, Roslyn) without breaking the contract later.
- Keeping `Core/` and `Syntax/` free of WinUI dependencies preserves fast isolated builds and clean separation of concerns.
