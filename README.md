# Xakpc.WinUI.CodeEditor

A WinUI 3 code editor with a virtualized Win2D viewport, line numbers, undo and redo, and pluggable syntax highlighting. The package targets `net10.0-windows10.0.19041.0`. Apps targeting .NET 10 or later with Windows SDK target 19041 or later can use it. Build the host for x64, x86, or ARM64.

## Use the control

Reference the `Xakpc.WinUI.CodeEditor` package. Add the controls namespace to your page.

```xml
<Page
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:code="using:Xakpc.WinUI.CodeEditor.Controls">
    <code:CodeEditorControl x:Name="Editor" FontSize="14" TabSize="4" />
</Page>
```

```csharp
using Xakpc.WinUI.CodeEditor.Syntax;

Editor.LoadText("# Field notes\r\n\r\n- [ ] Observe **Vega**");
```

New editors use `SyntaxLanguage.Markdown`. The editor colors headings, lists, quotes, emphasis, links, and code. It keeps the Markdown source editable. To disable highlighting, set `Editor.Language = SyntaxLanguage.Plain`.

For a string, pass the language directly. You can also set `Language="Blood"` in XAML or assign `Editor.Language = SyntaxLanguage.Blood` to change highlighting without reloading the document.

```csharp
Editor.LoadText("fn count() -> u64 { 13 }", SyntaxLanguage.Blood);
```

For a file, use `Editor.LoadText(source, SyntaxLexer.Detect(path))`. The detector recognizes `.blood` as [Blood](https://github.com/anomalyco/blood) and `.md`, `.markdown`, `.mdown`, and `.mkd` as Markdown. Unknown extensions use plain text. Calling `LoadText(source)` keeps the current language.

Use `GetText()` to read current text. The bindable `Text` property updates 150 ms after the last edit. `LoadText` detects LF or CRLF and resets history. Selection coordinates use zero-based lines and UTF-16 offsets. Set `Highlighter` to an `ISyntaxHighlighter` to override the built-in grammar.

Use `BeginEditTransaction()` and `CommitEditTransaction()` to group multiple replacements into one undo step. Edits remain visible during a transaction. Undo and redo resume on commit, which also updates `Text` and reports the affected lines through `DocumentChanged`. When streaming edits, set `IsInputLocked` to prevent user input from joining the same undo step.

## Explore the Playground

The Playground opens on a gallery of demos and 16 language samples. Workbench starts with a Markdown sample unless you choose another language from the gallery. Press `Ctrl+F` to search by name, file extension, or feature. Use `Alt+Left` to go back. Workbench keeps your edits while you visit other pages. Choosing a different language loads its sample and clears the previous document.

Search for `.blood` to open a star catalog example. Blood uses crimson syntax colors in light and dark themes and system colors in high contrast. The splat effect is exclusive to the Playground.

Each demo has a **View source** button for its XAML and C# files. Select a file and use **Copy code** to copy its contents. **Settings** changes the app theme for the current session. Workbench also has an independent theme preview.

The layout takes inspiration from [Microsoft's WinUI Gallery](https://github.com/microsoft/WinUI-Gallery).

## Build and test

Use the .NET 11 SDK to build the solution. The native Playground targets `net11.0-windows10.0.26100.0` and uses Native AOT for Release publishing. The portable tests and benchmarks require the .NET 10 runtime.

```powershell
dotnet build Xakpc.WinUI.CodeEditor.slnx -p:Platform=x64
dotnet test tests -c Release
dotnet run -c Release --project benchmarks/Xakpc.WinUI.CodeEditor.Benchmarks -- --filter '*' --job short
dotnet publish src/Xakpc.WinUI.CodeEditor.Playground -c Release -p:Platform=x64 -p:GenerateAppxPackageOnBuild=true -p:AppxPackageSigningEnabled=false
pwsh -File scripts/test-playground.ps1
pwsh -File scripts/test-playground.ps1 -Package
```

BenchmarkDotNet measures the portable core, including syntax, editing, wrap calculations and undo. Use `--filter '*DocumentBenchmarks*'` to focus on large documents. Omit `--job short` for longer measurements.

Run the desktop test in an interactive Windows session with PowerShell 7.4 or later and the Visual Studio C++ tools for Native AOT. The package switch builds a local package and uses it in the same Playground test. Each run writes a report under `.lode/tmp/` and closes the test app. It measures cached scroll, distant jumps, moving highlights, dense wrapped JSON and text synchronization. Draw timings end at the Win2D callback. Check display refresh, touchpad input and text quality in the interactive Playground.

The Hack font license is included in `Assets/Fonts/Hack-LICENSE.md` in the library.
