# Delivery Roadmap

Staged delivery plan, verification gates, and scope boundaries for `Xakpc.WinUI.CodeEditor` across the two repository projects: `Xakpc.WinUI.CodeEditor` (single NuGet control library) and `Xakpc.WinUI.CodeEditor.Playground` (interactive WinUI 3 demos and verification app).

Related: [../architecture/summary.md](../architecture/summary.md), [../architecture/rendering-prior-art.md](../architecture/rendering-prior-art.md), [../practices.md](../practices.md).

## Release Status

The Win2D control and five Playground pages are available. The [desktop test](../architecture/verification.md) checks the x64 Native AOT app with a project reference or a local NuGet package. The test covers large files, cached scrolling, edit latency, theme changes and repeated unloads. It does not certify physical input, display quality or GPU memory.

```powershell
pwsh -File scripts/test-playground.ps1 -Package
```

Keep Stage 4 deferred until the device checks in [Stage 3](stage-3-playground-and-verification.md) pass. Verify ClearType at the three scales, actual 120 Hz scrolling, the system contrast switch and retained resources.

## Stage Flow

```mermaid
flowchart LR
    S0["Stage 0: Win2D and Native AOT Gate"] --> Gate{"Passes AOT, DPI, and 120 Hz scroll?"}
    Gate -->|"Yes (Win2D)"| S1["Stage 1: Core, Metrics, and Syntax Plugins"]
    Gate -->|"No (Pooled XAML)"| S1
    S1 --> S2["Stage 2: CodeEditorControl MVP"]
    S2 --> S3["Stage 3: Playground Showcase and AOT Verification"]
    S3 -.->|"Post-v1 (YAGNI until S3 passes)"| S4["Stage 4: Post-v1 Extensions"]
```

## Stage Plans

| Stage | Plan File | Scope |
|---|---|---|
| **Stage 0** | [stage-0-win2d-aot-gate.md](stage-0-win2d-aot-gate.md) | Validate `Microsoft.Graphics.Win2D` under Release Native AOT (`PublishAot=true`), DirectWrite ClearType at 100%, 150%, and 200% DPI, and 120 Hz scroll on 50,000 lines; fallback to Pooled XAML `TextBlock`s if any check fails. |
| **Stage 1** | [stage-1-core-and-syntax.md](stage-1-core-and-syntax.md) | Add CRLF/LF preservation to `EditorDocument`, implement `Core/TextMetrics.cs`, build `ISyntaxHighlighter` (`lineIndex`, packed `int` state) and `SyntaxStateCache`, and complete `Themes/SyntaxColors.xaml` and `Themes/Generic.xaml`. |
| **Stage 2** | [stage-2-editor-control-mvp.md](stage-2-editor-control-mvp.md) | Build `CodeEditorControl` split into focused partial files (`Contract`, `Rendering`, `Input`, `Commands`) with one mutation funnel, zero-GPU-cost XAML caret, full keyboard/pointer/clipboard ergonomics (including whole-line Cut and Copy), and leak-free lifecycle. |
| **Stage 3** | [stage-3-playground-and-verification.md](stage-3-playground-and-verification.md) | Build the interactive Playground demo pages (`Workbench`, `StressBench`, `CustomPlugin`, `MultiInstance`, `EdgeCases`, and planned `Customization` examples), verify every latency, memory, DPI, and theme target under Release Native AOT, and check NuGet packaging readiness. |
| **Stage 4** | [stage-4-post-v1-extensions.md](stage-4-post-v1-extensions.md) | Post-v1 deferred capabilities: host-driven range decorations, optional word wrap, inline IME (`CoreTextEditContext`), UIA `TextPattern`, and external TextMate / Tree-sitter packages. |

## Release Native AOT Target Metrics

- **50,000-line open (`LoadText` to first paint)**: `<= 50 ms`.
- **Keystroke `CommitEdit` latency on 50,000 lines**: p99 `<= 2.0 ms`.
- **120 Hz scroll frame draw time on 50,000 lines**: p99 `<= 2.0 ms`.
- **100,000-char single minified line**: smooth scroll and mid-line typing via horizontal windowing (`> 4096` chars) with zero UI freeze.
- **Lifecycle and theme stability**: 50 `TabView` `Loaded` / `Unloaded` cycles and live `Dark`, `Light`, and `HighContrast` switches pass under `PublishAot=true` with zero leaks or `RhUnbox2` crashes.

## Invariants, Rationale, and Explicit Non-Goals

- **Scope invariant**: Keep `Xakpc.WinUI.CodeEditor` strictly to code editing, gutter/line numbers, and pluggable syntax highlighting.
- **Explicit non-goals**: Do not add WebView2, Monaco, HTML rendering, IntelliSense, LSP clients, file trees, tab shells, Git diff views, or v1 code folding.
- **Lesson learned**: Validating Win2D and Release Native AOT in Stage 0 prevents discovering a blocking AOT, ClearType, or scroll-sync defect after writing the full control.
