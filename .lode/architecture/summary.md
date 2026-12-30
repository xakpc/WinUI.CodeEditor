# Architecture Summary

`Xakpc.WinUI.CodeEditor` separates pure-C# text, undo, and syntax logic from the WinUI 3 input and render layer. This split keeps core code fast, deterministic, and testable without a XAML runtime.

Related: [rendering-prior-art.md](rendering-prior-art.md), [text-and-undo.md](text-and-undo.md), [syntax-plugins.md](syntax-plugins.md), [../practices.md](../practices.md), [../plans/roadmap.md](../plans/roadmap.md).

## Subsystem Boundaries

```mermaid
flowchart LR
    Host["Host WinUI App or Playground"] <-->|Text, Language, Theme, Events| Control["CodeEditorControl (WinUI 3)"]
    Control --> Input["Input and Selection"]
    Input -->|ApplyUserRangeEdit| Funnel["CommitEdit Funnel"]
    Funnel --> Doc["Core/EditorDocument"]
    Funnel --> Undo["Core/EditHistory"]
    Funnel --> Sync["Debounced Text DP Sync"]
    Control --> Renderer["Virtualized Render Surface"]
    Renderer --> Gutter["Virtualized Gutter"]
    Renderer --> Syntax["ISyntaxHighlighter Plugin"]
    Syntax -.->|default| BuiltIn["Syntax/SyntaxLexer"]
    Syntax -.->|optional| Plugins["TextMate or Tree-sitter"]
```

## Current Repository Modules

- `Directory.Build.props` - Centralizes `build/bin/`, `build/obj/`, and `build/AppPackages/` outputs and debug symbol settings.
- `src/Xakpc.WinUI.CodeEditor/Core/TextPosition.cs` - Zero-based `(Line, Col)` value type.
- `src/Xakpc.WinUI.CodeEditor/Core/EditorDocument.cs` - Pure-C# line buffer, Fenwick offset index, selection state, and range edits.
- `src/Xakpc.WinUI.CodeEditor/Core/EditHistory.cs` - Delta undo and redo journal with a reusable `char[]` arena.
- `src/Xakpc.WinUI.CodeEditor/Core/EditTransaction.cs` - Records the original text of an expanding range for one undo entry. See [text and undo](text-and-undo.md).
- `src/Xakpc.WinUI.CodeEditor/Core/WordWrapMetrics.cs` - Deterministic, grapheme-safe monospace wrap slicer.
- `src/Xakpc.WinUI.CodeEditor/Core/LayoutProjection.cs` - Fenwick-tree vertical projection for lines, wrapped sub-rows, and View Zones with an O(1) fast path.
- `src/Xakpc.WinUI.CodeEditor/Core/DocumentChangedEventArgs.cs` - Line-range mutation metadata for host incremental rescans.
- `src/Xakpc.WinUI.CodeEditor/Core/ContextMenuModel.cs` - Pure-C# ordered group builder and separator collapser for context menus.
- `src/Xakpc.WinUI.CodeEditor/Extensions/` - Generic host extension models: `EditorDecorations.cs`, `GutterLanes.cs`, `ViewZone.cs`, `EditorInteractionEvents.cs`, and `EditorContextMenu.cs`.
- `src/Xakpc.WinUI.CodeEditor/Syntax/SyntaxLexer.cs` - [Syntax](syntax-plugins.md) for 15 languages and plain text. The lexer can calculate the line state without tokens. Markdown and Blood have separate scanners.
- `src/Xakpc.WinUI.CodeEditor/Syntax/ISyntaxHighlighter.cs` - Per-line syntax plugin contract and optional `ISyntaxStylePalette`.
- `src/Xakpc.WinUI.CodeEditor/Syntax/SyntaxGrammars.cs` - Lock-free grammar tables, static ASCII dispatch tables, and bitmask-filtered `FrozenDictionary` keyword maps.
- `src/Xakpc.WinUI.CodeEditor/Controls/CursorCanvas.cs` - `Canvas` subclass that scopes `ProtectedCursor` to the editor area.
- `src/Xakpc.WinUI.CodeEditor/Controls/CodeEditorAutomationPeer.cs` - UI Automation peer exposing the control as a focusable `Edit` element.
- `src/Xakpc.WinUI.CodeEditor/Themes/SyntaxColors.xaml` - Dark, Light, and HighContrast brush resources.
- `src/Xakpc.WinUI.CodeEditor/Assets/Fonts/` - Bundled Hack v3.003 fonts (`Regular`, `Bold`, `Italic`, `BoldItalic`).
- `src/Xakpc.WinUI.CodeEditor.Playground/` - Interactive WinUI 3 showcase application hosting all editor use cases, demos, stress tests, and Release Native AOT checks.
- `tests/Editor.Tests.csproj` - Portable `net10.0` xUnit test suite included in `Xakpc.WinUI.CodeEditor.slnx`.
- `benchmarks/Xakpc.WinUI.CodeEditor.Benchmarks/` - Portable `net10.0` BenchmarkDotNet suite for lexer throughput and burst edit/undo profiling.

## Concrete Wiring Pattern

```csharp
// Pure-C# core objects have no WinUI dependency.
var document = new EditorDocument();
var history = new EditHistory();

document.SetText(initialText);
history.Clear();

var language = SyntaxLexer.Detect(filePath);
var editor = new CodeEditorControl { Language = language };
editor.LoadText(initialText);
```

## Core Invariants and Contracts

1. **Single source of truth**: `EditorDocument` owns text and selection (`Caret` and `Anchor`). The public `Text` dependency property syncs outward on a debounced timer (`150` to `200 ms`, gated by `Document.Version`) and inward on external assignment only.
2. **Single mutation funnel**: Every user edit flows through one range-edit funnel (`ApplyUserRangeEdit` to `CommitEdit`). The funnel updates `EditorDocument`, writes one delta to `EditHistory`, invalidates syntax state, repaints visible lines, and restarts `Text` sync.
3. **Render-time highlighting**: Highlighters return `SyntaxToken` spans on demand. Highlighters do not modify document text or undo history.
4. **Fixed line metrics**: Compute `Pitch` (`Math.Round(FontSize * 1.5)`) and monospace character width once per font, size, or DPI change. Gutter rows and text rows align mathematically without per-line measurement.
5. **Instance isolation**: Do not use static control singletons. Each control instance owns its document, history, caches, timers, and GPU resources.

## Design Decisions

1. **Rendering backend**. [CodeEditorControl](editor-control.md) uses one Win2D surface. The renderer uses opaque colors, cached layouts and a separate XAML caret. See [verification](verification.md) for the release checks.
2. **Surface and v1 editing rules**:
   - Draw an opaque Fluent system surface by default so DirectWrite ClearType renders cleanly, and switch automatically to Grayscale antialiasing when a host supplies a translucent or transparent surface.
   - Support whole-line Cut and Copy when `Ctrl+X` or `Ctrl+C` runs with an empty selection.
   - Preserve original `\r\n` or `\n` line endings on load and export.
   - Supply text search, selection and decoration layers, but leave the find bar to the host. See [search.md](search.md).
3. **Syntax plugin contract**: Use `ISyntaxHighlighter` with `int lineIndex`, `int` line state, and `TokenClass` spans so theme lookup stays O(1). See [syntax-plugins.md](syntax-plugins.md).
4. **Two-project layout**: Ship `Xakpc.WinUI.CodeEditor` as the single NuGet control library, and use `Xakpc.WinUI.CodeEditor.Playground` as the real interactive WinUI 3 app for all demos, stress benchmarks, and Release Native AOT verification. Keep `Core/` and `Syntax/` pure C# with no WinUI references.

## Build Platforms

The solution maps both projects to x64, x86, and ARM64. The library produces portable managed code. The host selects the matching native Win2D DLL with its Windows runtime identifier. A direct library build with no platform uses the current processor to resolve Win2D. Keep the solution mapping explicit. An AnyCPU solution mapping alone cannot select a native library.

## Lessons Learned

- Separating `Core/` and `Syntax/` from WinUI lets automated tests run on any machine with `dotnet test`.
- Keeping the blinking caret as a XAML `Rectangle` avoids GPU canvas redraws every 530 ms.
