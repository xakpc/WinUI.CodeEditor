# Stage 4 - Post-v1 Polish and Plugin Ecosystem

Stage 4 records high-value features that stay **deferred** until Stages 0 through 3 pass all Release Native AOT, latency, and stability gates. Deferring them keeps v1 focused and fast while Stages 1 and 2 preserve clean extension seams.

Related: [roadmap.md](roadmap.md), [stage-2-editor-control-mvp.md](stage-2-editor-control-mvp.md), [stage-3-playground-and-verification.md](stage-3-playground-and-verification.md), [../architecture/syntax-plugins.md](../architecture/syntax-plugins.md).

## Extension Seams

```mermaid
flowchart LR
    Core["CodeEditorControl (v1 Core)"]
    Core -.->|"Decoration Seam"| Deco["Host-Driven Range Decorations (Search and Squiggles)"]
    Core -.->|"Layout Seam"| Wrap["Optional Word Wrap (Fixed-Pitch Fast Path Preserved)"]
    Core -.->|"Platform Text Services Seam"| Ime["Inline IME (CoreTextEditContext) and UIA TextPattern"]
    Core -.->|"ISyntaxHighlighter + Optional ISyntaxPalette"| Plugins["External NuGet Packages: TextMate and Tree-sitter"]
```

## 1. Host-Driven Range Decorations

Do not build a Find bar or LSP client into the core control. The library supplies text search, selection and decoration layers. The host supplies the bar, the shortcuts and the search scope. See [search](../architecture/search.md) for the contracts.

- Keep the core library free of search regex engines and language server protocols.
- If Karve and Verdict need almost the same bar, move the Playground `FindBar` to an optional public control. Do not put it in `CodeEditorControl`.

## 2. Optional Word Wrap

- Add `bool WordWrap` defaulting to `false`.
- **Hard invariant**: When `WordWrap == false`, keep the O(1) fixed-pitch math (`y = lineIndex * pitch`) completely untouched with zero wrap-table lookups.
- When `WordWrap == true`, maintain an incremental wrapped-row prefix table for dirty/visible line ranges so gutter line numbers align to the first visual row of each logical line.

## 3. Inline IME Composition and UIA Accessibility

See the [screen reader and IME plan](accessibility-and-ime.md) for the rules, design and current status.


## 4. External Syntax Plugin Packages (Separate NuGet Packages)

Keep `Xakpc.WinUI.CodeEditor` lightweight by shipping heavy grammar engines as separate optional packages implementing `ISyntaxHighlighter`:

- **`Xakpc.WinUI.CodeEditor.TextMate`**:
  - Wraps TextMate `.tmLanguage.json` grammars (`TextMateSharp`).
  - Interns rule stacks into a per-instance `Dictionary<RuleStack, int>` so `TokenizeLine` returns zero-allocation `int` states compatible with `SyntaxStateCache`.
  - Add an optional `ISyntaxPalette` interface only when full custom TextMate color palettes beyond the 12 `TokenClass` roles are required.
- **`Xakpc.WinUI.CodeEditor.TreeSitter`**:
  - Uses incremental AST parsing and leverages the `int lineIndex` parameter already present on `ISyntaxHighlighter.TokenizeLine`.

## Permanent Non-Goals

Never add to the core `Xakpc.WinUI.CodeEditor` library:
- WebView2, Monaco, or HTML rendering
- IntelliSense, LSP clients, or completion popups
- File explorers, tab shells, split-view containers, or project trees
- Domain-specific Git diff parsers, PR/ADO clients, or `.http` request runners (hosts build these on generic View Zones, Gutter Lanes, and Decorations; see [monaco-extension-platform.md](monaco-extension-platform.md))
- Code folding (reconsider only after core editing, rendering, and optional word wrap are proven)
