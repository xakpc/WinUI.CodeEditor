# Practices

Engineering rules, Native AOT guardrails, and test boundaries for `Xakpc.WinUI.CodeEditor`.

Related: [winui3-practices.md](winui3-practices.md), [architecture/summary.md](architecture/summary.md), [plans/roadmap.md](plans/roadmap.md).

## Commit Messages

Use Conventional Commits for all commits, including the initial commit. Select the type that describes the change. Use an optional scope to identify the component.

```text
feat: add WinUI code editor and Native AOT playground
fix(rendering): refresh the palette when the theme changes
```

## Scope and Architecture Rules

- Keep the library focused on code editing, pluggable syntax highlighting, and generic host extension seams (decorations, composable gutter lanes, word wrap, interstitial view zones, and input hooks).
- Do not add domain features (file trees, tabs, LSP clients, IntelliSense popups, `.http` runners, Git diff parsers, review workflow state, or WebView2) to the core library.
- Keep document storage, selection math, height projection, word-wrap geometry, undo logic, and syntax lexers in pure C# with no WinUI references.
- Apply syntax colors at render time only. Do not mutate document text to apply formatting.
- Keep hot paths allocation-light. Do not call `GetText()`, copy all lines, or measure every line on a keystroke or scroll frame.

## Stack and Code Style

- Target `net10.0-windows10.0.19041.0` in the library. This lets .NET 10 and .NET 11 apps with Windows API target 19041 or later use the same package.
- Target `net11.0-windows10.0.26100.0` in the native Playground. Use the .NET 11 SDK for the solution. Keep `TargetPlatformMinVersion` at `10.0.17763.0` in both projects.
- Build `Xakpc.WinUI.CodeEditor.Playground` for `x86`, `x64`, and `ARM64`. Keep the library platform-neutral.
- Enable `Nullable` and `ImplicitUsings` in all projects.
- Use file-scoped namespaces, Allman braces, `is null` / `is not null`, pattern matching, `PascalCase` for public members, and `_camelCase` for private fields.
- Alias `DispatcherQueueTimer` explicitly because both `Windows.System` and `Microsoft.UI.Dispatching` define it.

```csharp
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

// Safe under Native AOT: cast to reference type SolidColorBrush, then read Color.
var accentBrush = (SolidColorBrush)Resources["AccentFillColorDefaultBrush"];
var accentColor = accentBrush.Color;

// Unsafe under Native AOT (throws InvalidCastException in RhUnbox2):
// var bad = (Windows.UI.Color)Resources["SystemAccentColor"];
```

## Mutation and Lifecycle Flow

```mermaid
flowchart LR
    Edit["User input"] --> Funnel["ApplyUserRangeEdit / CommitEdit"]
    Funnel --> Doc["EditorDocument"]
    Funnel --> Hist["EditHistory"]
    Funnel --> Lex["Incremental syntax cache"]
    Funnel --> View["Viewport repaint"]
    Funnel --> Sync["Debounced Text DP timer"]
```

## Invariants and Contracts

- **Single mutation funnel**: Route every user edit through one range-edit funnel. The funnel updates `EditorDocument`, records one delta in `EditHistory`, updates syntax state, repaints visible lines, and restarts the debounced `Text` sync timer (`150` to `200 ms`, gated by `Document.Version`).
- **Instance isolation**: Do not expose static control singletons such as `public static CodeEditor Current`. Each instance owns its document, history, caches, timers, and GPU objects.
- **Deterministic cleanup**: Stop every `DispatcherQueueTimer` and dispose every Win2D or DirectWrite object on `Unloaded`. Recreate resources cleanly on the next `Loaded` event.
- **Native AOT compatibility**: Use `{x:Bind}` in XAML, avoid runtime reflection serialization, avoid `RegexOptions.Compiled`, and keep `<Optimize>True</Optimize>` in Release builds.

## Rationale and Lessons Learned

- **Pure-C# core**: Plain `net10.0` unit tests cannot create WinUI XAML types. Keeping `Core/` and `Syntax/` free of WinUI lets `dotnet test` validate editing logic headlessly.
- **No `Auto` vertical scrollbar**: WinUI `ScrollViewer` can enter a layout-cycle crash when `Auto` scrollbars toggle near the end of large virtualized content. Keep vertical scrollbar visibility stable and set inner host margins to `0`.
- **WinRT unboxing bug**: Direct value-type casts from `ResourceDictionary` pass in Debug JIT builds and fail in Release Native AOT builds. Always read `.Color` from a `SolidColorBrush` or use pattern matching (`is T`).
- **Regex under AOT**: `RegexOptions.Compiled` falls back to interpreted mode under Native AOT. Use hand-written scanners (such as `SyntaxLexer`) or `[GeneratedRegex]`.

## Verification Strategy

1. **Interactive Playground showcase (`Xakpc.WinUI.CodeEditor.Playground`)**: Run dedicated WinUI 3 demo pages covering all 14 languages, Dark/Light/HighContrast themes, 100%, 150%, and 200% DPI scaling, custom `ISyntaxHighlighter` plugins, split-view and `TabView` unload/reload cycles, and Unicode/CRLF/ergonomics edge cases.
2. **Built-in Playground stress checks**: Measure 50,000-line open time (`<= 50 ms`), keystroke `CommitEdit` latency (`p99 <= 2.0 ms`), 100,000-character single minified lines, 120 Hz scroll frames, and synthetic edit/undo bursts inside Playground.
3. **Release Native AOT gate**: Publish and launch `Xakpc.WinUI.CodeEditor.Playground` with `PublishAot=true` to verify zero trim warnings, zero `RhUnbox2` crashes, and clean runtime recovery. Keep `Core/` and `Syntax/` pure C# so logic remains isolated and easy to test.
