# Stage 3 - Playground Showcase App and Release Native AOT Verification

Stage 3 builds `Xakpc.WinUI.CodeEditor.Playground` into a full interactive WinUI 3 showcase app covering every real use case, custom plugin scenario, multi-instance lifecycle, and performance stress test. Every target is verified on the **Release Native AOT** build.

Related: [roadmap.md](roadmap.md), [stage-2-editor-control-mvp.md](stage-2-editor-control-mvp.md), [stage-4-post-v1-extensions.md](stage-4-post-v1-extensions.md), [../practices.md](../practices.md), [../winui3-practices.md](../winui3-practices.md).

## Playground Navigation Shell

```mermaid
flowchart TD
    Window["MainWindow (MicaBackdrop)"] --> Shell["MainPage (TitleBar and NavigationView)"]
    Shell --> Home["HomePage (demo and language cards)"]
    Shell --> Settings["App theme"]
    Shell --> P1["Demos/WorkbenchPage — Full Editor, Settings, Live Perf HUD"]
    Shell --> P2["Demos/StressBenchPage — 50k Lines, 100k-Char Line, Block Comments"]
    Shell --> P3["Demos/CustomPluginPage — Live Custom ISyntaxHighlighter Demo"]
    Shell --> P4["Demos/MultiInstancePage — Split View and TabView Unload/Reload"]
    Shell --> P5["Demos/EdgeCasesPage — Unicode/ZWJ, CRLF/LF, Smart Home, Whole-Line Cut"]
    Shell --> P6["Demos/CustomizationPage (Planned) — Themes, Brushes, Translucent Surface, Fonts, Frame"]
```

## Interactive Demo Pages

### 1. `Demos/WorkbenchPage.xaml` (Language Samples)
Interactive editor workbench for daily feature and visual checks:
- **Top command bar**:
  - `Language` picker covering all 14 `SyntaxLanguage` values with curated code samples.
  - Use the app theme or select a dark, light, or high contrast preview.
  - Controls for `FontSize` (`10..28`), `TabSize` (`2`, `4`, `8`), `InsertSpaces`, `ShowLineNumbers`, `HighlightCurrentLine`, and `IsReadOnly`.
  - Undo and Redo buttons bound to live `CanUndo` and `CanRedo` via `{x:Bind}`.
- **Center**: `CodeEditorControl` with opaque surface framed cleanly inside WinUI 3 Mica chrome (4 px / 8 px / 16 px grid).
- **Bottom status bar**: `Ln X, Col Y`, selection count, `LineEnding` (`CRLF` / `LF`) switch, active `Language`, and live Perf HUD (`Last Draw ms`, `p99 Draw ms`, `CommitEdit ms`, `LineCount`).

### 2. `Demos/StressBenchPage.xaml` (Large Files and Hot-Path Benchmarks)
Deterministic in-app stress generators with built-in `Stopwatch` metrics:
- **50,000-line C# fixture**: Measures `LoadText` to first paint (`ms`), tracks rolling p99 `CommitEdit` latency while typing, and tracks frame draw time during fast scrollbar drag and wheel scroll.
- **100,000-char single minified JSON line**: Verifies horizontal windowing (`> 4096` chars) keeps horizontal scroll, selection, and mid-line typing responsive with zero UI freeze.
- **Multi-line state convergence stress**: 20,000-line fixture with a quick toggle to insert/remove `/*` at line 0, verifying O(1) incremental re-lexing and viewport-bounded state updates in `SyntaxStateCache`.
- **Synthetic burst runner**: Executes 1,000 edits and 500 Undo/Redo operations against the live control and prints `min / avg / p99 ms` and managed memory delta.

### 3. `Demos/CustomPluginPage.xaml` (Custom `ISyntaxHighlighter` Demo)
Proves third-party plugin extensibility with zero edits to `Xakpc.WinUI.CodeEditor`:
- Implements a custom highlighter in Playground (for example, an `.http` request/response highlighter) that uses both `lineIndex` (line-0 variable/header rule) and `int` cross-line state (`StateHeaders` to `StateJsonBody`).
- Lets the user toggle between the custom `ISyntaxHighlighter` and built-in `Language` modes live.

```csharp
// Example Playground plugin exercising lineIndex and int cross-line state
public sealed class HttpFileHighlighter : ISyntaxHighlighter
{
    private const int StateHeaders = 0;
    private const int StateJsonBody = 1;

    public int TokenizeLine(int lineIndex, ReadOnlySpan<char> line, int stateIn, List<SyntaxToken> tokens)
    {
        if (line.StartsWith("###"))
        {
            tokens.Add(new SyntaxToken(0, line.Length, TokenClass.Preprocessor));
            return StateHeaders;
        }
        if (lineIndex == 0 && line.StartsWith("@"))
        {
            tokens.Add(new SyntaxToken(0, line.Length, TokenClass.Variable));
            return StateHeaders;
        }
        if (stateIn == StateHeaders && line.Trim().IsEmpty)
        {
            return StateJsonBody;
        }
        if (stateIn == StateJsonBody)
        {
            SyntaxLexer.TokenizeLine(line, SyntaxLanguage.Json, 0, tokens);
            return StateJsonBody;
        }
        // Highlight HTTP method, URL, and header keys...
        return StateHeaders;
    }
}
```

### 4. `Demos/MultiInstancePage.xaml` (Isolation and `TabView` Lifecycle)
Verifies zero static singletons and leak-free `Loaded` / `Unloaded` cycles:
- **Split-view mode**: Two independent `CodeEditorControl` instances side by side with separate documents, languages, font sizes, and undo stacks.
- **`TabView` mode**: Add, close, and switch tabs so each tab triggers `Unloaded` and `Loaded` on its `CodeEditorControl`.
- **Cycle stress button**: Switches tabs 50 times programmatically and prints `GC.GetTotalMemory(true)` before and after to confirm zero timer or GPU leaks.

### 5. `Demos/EdgeCasesPage.xaml` (Correctness and Ergonomics Lab)
Preloaded fixtures for subtle editing edge cases:
- **Unicode and graphemes**: Emoji ZWJ families (`👨‍👩‍👧‍👦`), regional flags (`🇺🇦`), combining marks (`e\u0301`), and mixed CJK/ASCII to verify cursor stepping, Backspace, Delete, and pointer clicks never split UTF-16 surrogates.
- **Mixed tabs and spaces**: Live readout showing `Col` vs `VisualCol` while moving Up and Down to verify sticky visual column behavior.
- **CRLF vs LF verifier**: Loads explicit `\r\n` and `\n` documents, allows edits and undo/redo, and displays escaped line endings from `GetText()`.
- **Ergonomics sandbox**: Interactive prompts covering Smart `Home`, `Tab`/`Shift+Tab`, whole-line `Ctrl+C`/`Ctrl+X`, double-click word, triple-click line, gutter select, and drag edge auto-scroll.

### 6. `Demos/CustomizationPage.xaml` (Planned — Brushes, Surfaces, and Styling Recipes)
Shows host applications how to customize `CodeEditorControl` using WinUI 3 resources and control properties:
- **System default**: Shows the opaque Fluent system surface (`SolidBackgroundFillColor*Brush`), Windows accent selection (`AccentFillColorSelectedTextBackgroundBrush` / `SystemAccentColor`), `ControlCornerRadius`, and `ControlStrokeColorDefaultBrush`.
- **Translucent and Mica surfaces**: Shows `Background="Transparent"` and `{ThemeResource CardBackgroundFillColorDefaultBrush}` over `MicaBackdrop`, with automatic switching from `ClearType` to `Grayscale` antialiasing.
- **Brush and theme overrides**: Shows overriding `CodeEditor*Brush` and `Syntax*Brush` keys in `CodeEditorControl.Resources` and `ThemeDictionaries` (for example, a custom accent selection or palette preset).
- **Typography, frame, and state controls**: Interactive controls for `FontFamily`, `FontSize`, `Foreground`, `BorderBrush`, `BorderThickness`, `CornerRadius`, `Padding`, and `IsEnabled` (`TextFillColorDisabledBrush` / `ControlFillColorDisabledBrush`).
- **Copyable XAML recipes**: Integrates with `SourceDialog` so users can inspect and copy the XAML and C# customization examples.

## Automated Desktop Test

Use the [verification procedure](../architecture/verification.md). The report covers one active display configuration. The test uses programmatic scroll steps. Keep physical input and display checks separate.

```powershell
pwsh -File scripts/test-playground.ps1
pwsh -File scripts/test-playground.ps1 -Package
```

## Release Native AOT Verification Matrix

Verify every row on the **Release Native AOT** build (`dotnet publish -c Release -r win-x64` with `PublishAot=true`):

| Scenario / Metric | Target |
|---|---|
| Release Native AOT publish | Zero build errors, zero trim warnings in `Xakpc.WinUI.CodeEditor` |
| Cold launch of published `.exe` | Launches cleanly with zero `InvalidCastException` (`RhUnbox2`) or CsWinRT errors |
| 50,000-line C# open (`LoadText` to first paint) | `<= 50 ms` |
| Keystroke `CommitEdit` on 50,000 lines | p99 `<= 2.0 ms` |
| Frame draw time during 120 Hz scroll on 50,000 lines | p99 `<= 2.0 ms` |
| 100,000-char single minified line | Smooth horizontal scroll and mid-line typing with zero UI freeze |
| Theme switches (`Dark` / `Light` / `HighContrast`) | Instant full repaint of text, gutter, selection, and caret |
| DPI scaling (100%, 150%, 200%) | Sharp ClearType text, exact gutter alignment, pixel-snapped caret |
| 50 `TabView` Unload/Reload cycles | Flat memory, zero timer leaks, zero GPU errors |

## NuGet Packaging Readiness

Before completing Stage 3, verify `Xakpc.WinUI.CodeEditor` packs cleanly as a single NuGet package:
- Confirm `Themes/Generic.xaml`, `Themes/SyntaxColors.xaml`, `Assets/Fonts/Hack-*.ttf`, and `Hack-LICENSE.md` resolve properly from a packaged library reference.
- Confirm zero `{Binding}` usages, zero static control singletons, and XML docs on public APIs.
- Update `.lode/` to reflect the final shipped system state.
