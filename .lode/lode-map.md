# Lode Map

Hierarchical index of all memory files in `.lode/`. Read this file before you search the codebase.

## Core

- [summary.md](summary.md) - One-paragraph snapshot of `Xakpc.WinUI.CodeEditor`, its scope, and current repository state.
- [terminology.md](terminology.md) - Short `(term - meaning)` glossary for the project domain.
- [practices.md](practices.md) - Project rules for scope, code style, Native AOT safety, stability, and testing.
- [winui3-practices.md](winui3-practices.md) - WinUI 3 and Windows App SDK rules for APIs, XAML, threading, theming, and UI testing.

## Architecture (`architecture/`)

- [architecture/summary.md](architecture/summary.md) - Subsystem boundaries, repository layout, core invariants, and platform mappings.
- [architecture/rendering-prior-art.md](architecture/rendering-prior-art.md) - Rendering, virtualization, and stability lessons from Karve, Verdict, and `CodeEditorControl-WinUI`.
- [architecture/text-and-undo.md](architecture/text-and-undo.md) - Pure-C# document model (`EditorDocument`, `TextPosition`) and arena-backed undo journal (`EditHistory`).
- [architecture/accessibility.md](architecture/accessibility.md) - UI Automation peer, text ranges, events, contracts and limits.
- [architecture/text-navigation.md](architecture/text-navigation.md) - `TextNavigator` units, range movement, search and limits for UI Automation.
- [architecture/search.md](architecture/search.md) - Text search, range selection, decoration layers and the host find bar.
- [architecture/syntax-plugins.md](architecture/syntax-plugins.md) - Built-in syntax for 15 languages and plain text, theme brushes, and the `ISyntaxHighlighter` contract.

- [architecture/editor-control.md](architecture/editor-control.md) - Input, render cache, text sync, and resource lifetime.
- [architecture/playground.md](architecture/playground.md) - Gallery navigation, sample selection, and source files.
- [architecture/verification.md](architecture/verification.md) - Portable tests, Playground, desktop performance test, and package checks.
- [architecture/release.md](architecture/release.md) - CI, version tags and NuGet publication.
- [architecture/store-assets.md](architecture/store-assets.md) - Generated MSIX icons, NuGet icon, Store artwork, and listing copy.
- [architecture/demo-film.md](architecture/demo-film.md) - Launch film and Microsoft Store trailer: scene recorder, timeline, soundtrack and render.

## Plans (`plans/`)

- [plans/roadmap.md](plans/roadmap.md) - Staged delivery overview, Release Native AOT targets, and explicit non-goals.
- [plans/playground-platforms.md](plans/playground-platforms.md) - Playground build targets, Microsoft Store release and xakpc web release.
- [plans/editor-performance.md](plans/editor-performance.md) - Editor performance priorities, correctness checks and test inputs.
- [plans/stage-0-win2d-aot-gate.md](plans/stage-0-win2d-aot-gate.md) - Stage 0: Win2D and Release Native AOT validation gate, single-canvas layout pool design, and Pooled XAML fallback.
- [plans/stage-1-core-and-syntax.md](plans/stage-1-core-and-syntax.md) - Stage 1: `EditorDocument` CRLF/LF preservation, `TextMetrics`, `ISyntaxHighlighter`, packed-`int` `SyntaxLexer`, `SyntaxStateCache`, and `Generic.xaml`.
- [plans/stage-2-editor-control-mvp.md](plans/stage-2-editor-control-mvp.md) - Stage 2: `CodeEditorControl` partial layout, public API, mutation funnel, XAML caret, and full keyboard/pointer/clipboard ergonomics.
- [plans/stage-3-playground-and-verification.md](plans/stage-3-playground-and-verification.md) - Stage 3: 5 interactive Playground demo pages, Release Native AOT verification matrix, and NuGet readiness.
- [plans/stage-4-post-v1-extensions.md](plans/stage-4-post-v1-extensions.md) - Stage 4: Post-v1 extensions (range decorations, optional word wrap, inline IME/UIA, external TextMate/Tree-sitter plugins).
- [plans/accessibility-and-ime.md](plans/accessibility-and-ime.md) - Screen reader text and Windows 11 inline IME: hard rules, design and next steps.
- [plans/monaco-extension-platform.md](plans/monaco-extension-platform.md) - Unified Monaco-style extension seams (rich syntax, decorations, gutter lanes, view zones, word wrap, and input hooks) for Karve and Verdict.

## Index Use

```powershell
Get-Content .lode/architecture/verification.md
```

```mermaid
flowchart LR
    Index --> Architecture
    Index --> Plans
```

Use the architecture files for current contracts. Plans specify the release targets.

## Temporary Files (`tmp/`)

- `.lode/tmp/` - Git-ignored session notes, temporary logs, and handovers. Do not store permanent knowledge here.
