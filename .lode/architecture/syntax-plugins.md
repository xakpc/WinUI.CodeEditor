# Syntax Highlighting and Plugin Architecture

Syntax highlighting runs at render time, operates per line, and supports pluggable tokenizers. The library includes a built-in lexer (`Syntax/SyntaxLexer.cs`) and theme brushes (`Themes/SyntaxColors.xaml`).

Related: [summary.md](summary.md), [rendering-prior-art.md](rendering-prior-art.md), [../practices.md](../practices.md).

## Current Built-In Lexer (`Syntax/SyntaxLexer.cs`)

- **Dependencies**: Zero external dependencies and Native AOT safe. Uses hand-written character scanners with no `RegexOptions.Compiled`.
- **Languages (14)**: `Plain`, `CSharp`, `JavaScript`, `Java`, `Cpp`, `Go`, `Rust`, `Python`, `Xml`, `Json`, `Yaml`, `Sql`, `PowerShell`, and `Shell`.
- **Detection**: `SyntaxLexer.Detect(filePath)` maps filenames (`Dockerfile`, `Makefile`) and file extensions to `SyntaxLanguage`.
- **Cross-line state**: Carries `LexState` across lines for block comments (`/* */`, `<# #>`), verbatim and raw C# strings, template strings, Python triple quotes, and XML comments or tags.
- **Tokens**: `SyntaxToken(int Start, int Length, TokenClass Class)` covers colored spans; uncovered characters render as `TokenClass.Text`.
- **Token classes (12)**: `Text`, `Keyword`, `ControlKeyword`, `Type`, `Method`, `Variable`, `String`, `Number`, `Comment`, `Preprocessor`, `Tag`, and `Attribute`.

```csharp
// Current implemented API in Syntax/SyntaxLexer.cs:
SyntaxLanguage lang = SyntaxLexer.Detect("Program.cs");
List<SyntaxToken>[] allTokens = SyntaxLexer.Tokenize(document.Lines, lang);
```

## Theme Palette (`Themes/SyntaxColors.xaml`)

`Themes/SyntaxColors.xaml` defines a standalone `ResourceDictionary` with `Dark` (VS Code Dark+), `Light` (VS Code Light+), and `HighContrast` (system accessibility colors) `ThemeDictionaries`:

- Syntax keys: `Syntax{Keyword,ControlKeyword,Type,Method,Variable,String,Number,Comment,Preprocessor,Tag,Attribute,Text}Brush`.
- The editor surface, selection, current line, caret, and gutter use named brushes. `Generic.xaml` merges the dictionary for the default style.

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
- **Packed state**. `SyntaxLexer.TokenizeLine` stores the mode in bits 0 to 7, the raw quote count in bits 8 to 15, and the triple delimiter in bits 16 to 31. It clears unused bits.
- **Invalidation**. `SyntaxStateCache` compares the last changed line with the matching old line. It shifts built-in states when lines move. It invalidates the suffix for custom plugins because the line index can change the result.
- **Out-of-scope packages**: Keep TextMate (`TextMateSharp`) and Tree-sitter adapters in separate optional NuGet packages outside v1 core scope.
