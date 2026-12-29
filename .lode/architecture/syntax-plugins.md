# Syntax Highlighting and Plugin Architecture

Syntax highlighting runs at render time, operates per line, and supports pluggable tokenizers. The library includes a built-in lexer (`Syntax/SyntaxLexer.cs`) and theme brushes (`Themes/SyntaxColors.xaml`).

Related: [summary.md](summary.md), [rendering-prior-art.md](rendering-prior-art.md), [../practices.md](../practices.md).

## Current Built-In Lexer (`Syntax/SyntaxLexer.cs`, `Syntax/SyntaxGrammars.cs`)

- **Dependencies**: Zero external dependencies and Native AOT safe. Uses lock-free grammar tables, static ASCII dispatch tables, SIMD `SearchValues<char>` / `IndexOfAny` scanners, and no `RegexOptions.Compiled`.
- The 16 values of `SyntaxLanguage` are `Plain`, `CSharp`, `JavaScript`, `Java`, `Cpp`, `Go`, `Rust`, `Python`, `Xml`, `Json`, `Yaml`, `Sql`, `PowerShell`, `Shell`, `Markdown` and `Blood`. Append new values to keep the numeric values stable.
- **Detection**: `SyntaxLexer.Detect(filePath)` maps filenames (`Dockerfile`, `Makefile`) and file extensions to `SyntaxLanguage`.
- **Cross-line state**: Carries packed `int` state across lines for block comments (`/* */`, nested Rust `/* /* */ */`, PowerShell `<# #>`), verbatim and raw strings (C# `$$"""`, Rust `r#"..."#` / `br##"..."##`), template strings, Python triple quotes with escape handling, XML comments/tags/CDATA, and Markdown fences.
- **State-only fast path**: `SyntaxLexer.ScanLineState(line, language, stateIn)` computes the exact end-of-line state without token emission. Stateless grammars (`Plain`, `Json`, `Yaml`, `Shell`) return `0` in O(1); stateful grammars jump between delimiter triggers via SIMD `IndexOfAny`.
- **Window clipping**: `BuiltInSyntaxHighlighter.TokenizeWindow` emits only tokens overlapping `[clipStart, clipEnd)` and stops scanning at `clipEnd` for lines above `TextMetrics.WindowThreshold`.
- **Keyword lookup**: Combines control and normal keywords in one `FrozenDictionary<string, TokenClass>` per grammar, prefiltered by 64-bit length and ASCII first-character bitmasks so most identifiers skip hashing.
- **Tokens**: `SyntaxToken(int Start, int Length, TokenClass Class, TokenStyle Style = TokenStyle.None, byte PaletteSlot = 0)` fits in 12 bytes and carries optional `Bold`, `Italic`, `Underline`, or `Regular` flags plus an optional custom palette slot (`1..255`). Uncovered characters render as `TokenClass.Text`.
- **Custom Palettes**: A highlighter can also implement `ISyntaxStylePalette` (`TryGetColor(byte paletteSlot, bool isDark, bool isHighContrast, out uint argb)`) to supply theme-aware colors beyond the 12 built-in `TokenClass` roles without referencing WinUI types.
- **Token classes (12)**: `Text`, `Keyword`, `ControlKeyword`, `Type`, `Method`, `Variable`, `String`, `Number`, `Comment`, `Preprocessor`, `Tag`, and `Attribute`.

```csharp
SyntaxLanguage lang = SyntaxLexer.Detect("README.md");
List<SyntaxToken>[] allTokens = SyntaxLexer.Tokenize(document.Lines, lang);
int nextState = SyntaxLexer.ScanLineState(document.Lines[0], lang, 0);
```

## Markdown

The [control](editor-control.md) starts with Markdown. `Detect` selects Markdown for `.md`, `.markdown`, `.mdown`, and `.mkd`. It returns `Plain` for an unknown file type.

`Syntax/MarkdownLexer.cs` uses the existing token colors. It identifies headings that start with a number sign, quotes, list markers, task boxes, rules, emphasis, links, images, and code. It gives code in a fenced block one color. It does not parse the language inside the block.

Markdown uses one signed integer for the line state. Zero means normal text. A positive value counts backticks. A negative value counts tildes. A closing fence must use the same character and at least the opening length. Only white space can follow it. The full length lets the cache detect an edit that changes which fence closes the block.

## Blood

`SyntaxLexer.Detect` selects `SyntaxLanguage.Blood` for `.blood` files. The [control](editor-control.md) also accepts a language without a file name.

```csharp
editor.LoadText("fn count() -> u64 { 13 }", SyntaxLanguage.Blood);
```

`Syntax/BloodLexer.cs` uses the [Blood editor grammar](https://github.com/anomalyco/blood/blob/dev/editors/textmate/blood.tmLanguage.json) as a reference. The scanner identifies attributes, raw names, scalar types, calls, numbers and line comments. Blood uses `//` and `///` for comments. A slash and an asterisk do not start a comment.

State zero means code. State −1 means a block string. Three double quotes at the end of a line open a block. The closing quotes must start a line after optional spaces. A positive state stores the raw string hash count plus one. The offset distinguishes a raw string without hashes from code. A line without a double quote keeps its input state.

Ordinary strings and block strings support `$name`, `${expression}` and `$$`. The scanner keeps each expression on one line. It limits recursive scans to 16 levels to protect the stack. Byte strings, C strings and raw strings have no interpolation.

The built-in highlighter implements `ISyntaxStylePalette`. Blood uses the token class number as the color slot. It uses red shades for light and dark themes and keeps the default font styles. High contrast, disabled text and host brush overrides keep their normal colors. Other built-in languages use slot zero. The [Playground](playground.md#blood-sample) owns the graphic.

## Theme Palette (`Themes/SyntaxColors.xaml`)

`Themes/SyntaxColors.xaml` defines a standalone `ResourceDictionary` with `Dark`, `Light`, and `HighContrast` `ThemeDictionaries`:

- Editor surfaces, border, divider, caret, current line, and gutter use WinUI 3 system theme resources (`SolidBackgroundFillColor*`, `ControlStrokeColorDefault`, `DividerStrokeColorDefault`, `TextFillColor*`, `SubtleFillColorSecondary`) in `Dark` and `Light`, and system accessibility colors in `HighContrast`.
- `CodeEditorSelectionBrush` uses `SystemAccentColor` (`AccentFillColorSelectedTextBackgroundBrush` at runtime) with translucent opacity in `Dark` and `Light`, and `SystemColorHighlightColor` in `HighContrast`.
- Syntax keys: `Syntax{Keyword,ControlKeyword,Type,Method,Variable,String,Number,Comment,Preprocessor,Tag,Attribute,Text}Brush`. `SyntaxTextBrush`, `SyntaxCommentBrush`, and `SyntaxPreprocessorBrush` align to system text colors; the other token classes use semantic Dark and Light colors and system text colors in `HighContrast`.
- `Generic.xaml` merges `SyntaxColors.xaml` for the default style. Host apps can override any named brush in control resources or application resources.

## Syntax Plugin Contract (`ISyntaxHighlighter`)

Use a shared `BuiltInSyntaxHighlighter.For(language)` or supply a custom instance.

```csharp
public interface ISyntaxHighlighter
{
    /// <summary>Initial cross-line state before line 0.</summary>
    int InitialState => 0;

    /// <summary>
    /// Tokenizes one line into caller-owned tokens and returns the end-of-line state.
    /// </summary>
    int TokenizeLine(int lineIndex, ReadOnlySpan<char> line, int stateIn, List<SyntaxToken> tokens);
}
```

## Incremental Re-Lexing Flow

```mermaid
flowchart LR
    Edit["Edit on line k"] --> Lex["Tokenize line k with endState[k - 1]"]
    Lex --> Check{"newEndState == cachedEndState[k]?"}
    Check -->|Yes| Stop["Stop and repaint line k only"]
    Check -->|No| Next["Advance to line k + 1 until state converges or viewport ends"]
```

## Invariants and Contracts

- **Read-only highlighting**: A highlighter reads line text and writes `SyntaxToken` spans into the caller's list. It never mutates `EditorDocument`.
- **Value-comparable state**: `int` line state allows O(1) convergence checks (`newEndState == cachedEndState[k]`) and zero-allocation storage (`int[] _lineEndStates`, 4 bytes per line).
- **Direct theme indexing**: `TokenClass` maps directly to a flat `Color[12]` or `Brush[12]` cache with zero dictionary lookups during `Draw`.

## Rationale and Lessons Learned

- **Why pass `lineIndex`**: Passing one `int` costs almost nothing and enables line-0 rules (shebang `#!`, YAML frontmatter `---`) and AST-backed plugins (Tree-sitter, Roslyn) without breaking the interface later.
- **Why `int` state**: Complex grammars such as TextMate can intern rule stacks to `int` IDs inside an external adapter package (`Xakpc.WinUI.CodeEditor.TextMate`) without forcing object allocations on simple lexers.
- **Packed state**. For code and XML, `SyntaxLexer.TokenizeLine` and `SyntaxLexer.ScanLineState` store the mode in bits 0 to 7, the raw delimiter count or nested block-comment depth in bits 8 to 15, and the triple quote character in bits 16 to 31. Unused bits stay clear so equivalent states converge.
- **Invalidation**. `SyntaxStateCache` uses `SyntaxLexer.ScanLineState` directly for built-in grammars and `Array.Clear` for stateless grammars. It compares the last changed line with the matching old line, shifts built-in states when lines move, and invalidates the suffix for custom plugins because the line index can change the result.
- **State contract**. `ScanLineState` must match `TokenizeLine` for each language, line and input state. Tests in `tests/SyntaxLexerTests.cs` check all enum values, token bounds and visible spans. Tests in `tests/BloodTests.cs` also check the palette and edits to raw string delimiters.
- **Out-of-scope packages**: Keep TextMate (`TextMateSharp`) and Tree-sitter adapters in separate optional NuGet packages outside v1 core scope.
