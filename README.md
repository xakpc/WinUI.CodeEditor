# Xakpc.WinUI.CodeEditor

[![NuGet](https://img.shields.io/nuget/vpre/Xakpc.WinUI.CodeEditor)](https://www.nuget.org/packages/Xakpc.WinUI.CodeEditor) [![CI](https://github.com/xakpc/Xakpc.WinUI.CodeEditor/actions/workflows/ci.yml/badge.svg)](https://github.com/xakpc/Xakpc.WinUI.CodeEditor/actions/workflows/ci.yml)

A WinUI 3 code editor with a virtualized Win2D viewport, line numbers, undo and redo, and pluggable syntax highlighting. The package targets `net10.0-windows10.0.19041.0`. Apps targeting .NET 10 or later with Windows SDK target 19041 or later can use it. Build the host for x64, x86, or ARM64.

## Use the control

Add the package to your WinUI 3 app.

```powershell
dotnet add package Xakpc.WinUI.CodeEditor --prerelease
```

Then add the controls namespace to your page.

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

## Build a custom host

Read `VerticalOffset` before you reload a document and pass it to `ScrollToVerticalOffset` after you add the view zones again. `RevealLine` and `RevealViewZone` scroll only when needed. `GetOffset` and `GetPosition` convert between positions and flat offsets, where each line separator counts as one character.

Handle `PreviewEditorKeyDown` to replace an editor key. Set `Handled` when your code processed the key, or `PassThrough` to leave it for the page.

```csharp
Editor.PreviewEditorKeyDown += (_, e) =>
{
    if (e.Key != VirtualKey.PageDown) return;
    Editor.ScrollToVerticalOffset(Editor.VerticalOffset + Editor.ViewportHeight * 0.9);
    e.Handled = true;
};
```

For review views, set `SelectionMode` to `LineCursor`. The arrow keys also stop on each `ViewZone` with `IsCursorStop`, and `ActiveViewZone` reads or moves the cursor. Use `ViewZone.Order` to arrange zones on the same line.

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

## License

The code uses the [MIT license](https://github.com/xakpc/Xakpc.WinUI.CodeEditor/blob/master/LICENSE). The bundled Hack font has [its own license](https://github.com/xakpc/Xakpc.WinUI.CodeEditor/blob/master/src/Xakpc.WinUI.CodeEditor/Assets/Fonts/Hack-LICENSE.md), which is also in the package.
