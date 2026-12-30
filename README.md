<a id="readme-top"></a>

[![NuGet][nuget-shield]][nuget-url]
[![CI][ci-shield]][ci-url]
[![Stargazers][stars-shield]][stars-url]
[![Issues][issues-shield]][issues-url]
[![MIT License][license-shield]][license-url]

<br />
<div align="center">
  <h1 align="center">WinUI.CodeEditor</h1>

  <p align="center">
    A fast, native code editor control for WinUI 3. No WebView2.
    <br />
    <a href="#usage"><strong>Read the usage guide »</strong></a>
    <br />
    <br />
    <a href="#explore-the-playground">Explore the Playground</a>
    &middot;
    <a href="https://github.com/xakpc/WinUI.CodeEditor/issues/new">Report a bug</a>
    &middot;
    <a href="https://github.com/xakpc/WinUI.CodeEditor/issues/new">Request a feature</a>
  </p>
</div>

<details>
  <summary>Table of contents</summary>
  <ol>
    <li>
      <a href="#about-the-project">About the project</a>
      <ul>
        <li><a href="#features">Features</a></li>
        <li><a href="#built-with">Built with</a></li>
      </ul>
    </li>
    <li>
      <a href="#getting-started">Getting started</a>
      <ul>
        <li><a href="#prerequisites">Prerequisites</a></li>
        <li><a href="#installation">Installation</a></li>
      </ul>
    </li>
    <li>
      <a href="#usage">Usage</a>
      <ul>
        <li><a href="#build-a-custom-host">Build a custom host</a></li>
        <li><a href="#explore-the-playground">Explore the Playground</a></li>
      </ul>
    </li>
    <li><a href="#build-and-test">Build and test</a></li>
    <li><a href="#roadmap">Roadmap</a></li>
    <li><a href="#contributing">Contributing</a></li>
    <li><a href="#license">License</a></li>
    <li><a href="#contact">Contact</a></li>
    <li><a href="#acknowledgments">Acknowledgments</a></li>
  </ol>
</details>

## About the project

![A code review diff with two line number columns, tinted lines, and comment cards between the lines][review-screenshot]

`Xakpc.WinUI.CodeEditor` draws text with Win2D and creates layouts only for the lines near the viewport. It works as a plain text editor, and it has the extension points to build a diff viewer, an HTTP client, or a small IDE on top.

| Edit code | Build your own tool |
|---|---|
| ![The Workbench page with a Markdown document][workbench-screenshot] | ![An HTTP request file with Run buttons in the gutter][http-screenshot] |

### Features

- Virtualized rendering, word wrap, undo and redo, and Native AOT support
- Highlighting for 15 languages, plus `ISyntaxHighlighter` for your own
- Line and range decorations, including highlights, underlines, and squiggles
- Gutter lanes for line numbers, markers, and XAML widgets
- View zones that place any XAML element between lines
- A line cursor for review views that also stops on view zones
- Events for keys, hover, pointer, paste, and the context menu
- Light, dark, and high contrast themes, with the Hack font included

### Built with

- [.NET 10](https://dotnet.microsoft.com)
- [Windows App SDK and WinUI 3](https://learn.microsoft.com/windows/apps/winui/winui3/)
- [Win2D](https://github.com/microsoft/Win2D)

<p align="right">(<a href="#readme-top">back to top</a>)</p>

## Getting started

### Prerequisites

- A WinUI 3 app that targets .NET 10 or later
- Windows SDK target `10.0.19041.0` or later
- Windows App SDK 2.7.2 or later
- An x64, x86, or ARM64 build

### Installation

1. Add the package to your app.

   ```powershell
   dotnet add package Xakpc.WinUI.CodeEditor --prerelease
   ```

2. Add the control to your page.

   ```xml
   <Page
       xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
       xmlns:code="using:Xakpc.WinUI.CodeEditor.Controls">
       <code:CodeEditorControl x:Name="Editor" FontSize="14" TabSize="4" />
   </Page>
   ```

3. Load some text.

   ```csharp
   using Xakpc.WinUI.CodeEditor.Syntax;

   Editor.LoadText("int value = 3;", SyntaxLanguage.CSharp);
   ```

<p align="right">(<a href="#readme-top">back to top</a>)</p>

## Usage

New editors use `SyntaxLanguage.Markdown`. The editor colors headings, lists, quotes, emphasis, links, and code. It keeps the Markdown source editable. To disable highlighting, set `Editor.Language = SyntaxLanguage.Plain`.

For a string, pass the language directly. You can also set `Language="Blood"` in XAML or assign `Editor.Language = SyntaxLanguage.Blood` to change highlighting without reloading the document.

```csharp
Editor.LoadText("fn count() -> u64 { 13 }", SyntaxLanguage.Blood);
```

For a file, use `Editor.LoadText(source, SyntaxLexer.Detect(path))`. The detector recognizes `.blood` as [Blood](https://github.com/anomalyco/blood) and `.md`, `.markdown`, `.mdown`, and `.mkd` as Markdown. Unknown extensions use plain text. Calling `LoadText(source)` keeps the current language.

Use `GetText()` to read current text. The bindable `Text` property updates 150 ms after the last edit. `LoadText` detects LF or CRLF and resets history. Selection coordinates use zero-based lines and UTF-16 offsets. Set `Highlighter` to an `ISyntaxHighlighter` to override the built-in grammar.

Use `BeginEditTransaction()` and `CommitEditTransaction()` to group multiple replacements into one undo step. Edits remain visible during a transaction. Undo and redo resume on commit, which also updates `Text` and reports the affected lines through `DocumentChanged`. When streaming edits, set `IsInputLocked` to prevent user input from joining the same undo step.

### Build a custom host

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

To use your own font, set `FontFamily`. It accepts a list, such as `ms-appx:///Assets/MyFont.ttf#My Font, Cascadia Mono, Consolas`, and the editor uses the first font that is available. Use a fixed-width font.

### Explore the Playground

The Playground opens on a gallery of demos and 16 language samples. Workbench starts with a Markdown sample unless you choose another language from the gallery. Press `Ctrl+F` to search by name, file extension, or feature. Use `Alt+Left` to go back. Workbench keeps your edits while you visit other pages. Choosing a different language loads its sample and clears the previous document.

Search for `.blood` to open a star catalog example. Blood uses crimson syntax colors in light and dark themes and system colors in high contrast. The splat effect is exclusive to the Playground.

Feature pages show a short, copyable example under each demo. Recipe and testing pages have a **View source** button for their XAML and C# files. The **GitHub** button on each page opens the same files in this repository. **Settings** changes the app theme for the current session. Workbench also has an independent theme preview.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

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

<p align="right">(<a href="#readme-top">back to top</a>)</p>

## Roadmap

- [ ] First NuGet preview
- [ ] Stable 1.0.0 release
- [ ] Playground in the Microsoft Store
- [ ] Inline IME composition
- [ ] UI Automation text support for screen readers
- [ ] Optional TextMate and Tree-sitter highlighters

See the [changelog][changelog-url] for what each version contains and the [open issues][issues-url] for known problems.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

## Contributing

Bug reports and pull requests are welcome. For a larger change, open an issue first so we can agree on the approach.

1. Fork the repository.
2. Create a branch: `git checkout -b feature/my-feature`
3. Make the change and run the [tests](#build-and-test).
4. Commit with a [Conventional Commits](https://www.conventionalcommits.org) message: `git commit -m "feat(editor): add my feature"`
5. Push the branch and open a pull request.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

## License

The code uses the [MIT license][license-url]. The bundled Hack font has [its own license](src/Xakpc.WinUI.CodeEditor/Assets/Fonts/Hack-LICENSE.md), which is also in the package.

## Contact

Pavel Osadchuk - [@xakpc](https://github.com/xakpc)

Project link: [https://github.com/xakpc/WinUI.CodeEditor](https://github.com/xakpc/WinUI.CodeEditor)

## Acknowledgments

- [Hack](https://github.com/source-foundry/Hack), the bundled font
- [WinUI Gallery](https://github.com/microsoft/WinUI-Gallery), the inspiration for the Playground
- [Best README Template](https://github.com/othneildrew/Best-README-Template)

<p align="right">(<a href="#readme-top">back to top</a>)</p>

[nuget-shield]: https://img.shields.io/nuget/vpre/Xakpc.WinUI.CodeEditor?style=for-the-badge
[nuget-url]: https://www.nuget.org/packages/Xakpc.WinUI.CodeEditor
[ci-shield]: https://img.shields.io/github/actions/workflow/status/xakpc/WinUI.CodeEditor/ci.yml?branch=master&style=for-the-badge&label=CI
[ci-url]: https://github.com/xakpc/WinUI.CodeEditor/actions/workflows/ci.yml
[stars-shield]: https://img.shields.io/github/stars/xakpc/WinUI.CodeEditor?style=for-the-badge
[stars-url]: https://github.com/xakpc/WinUI.CodeEditor/stargazers
[issues-shield]: https://img.shields.io/github/issues/xakpc/WinUI.CodeEditor?style=for-the-badge
[issues-url]: https://github.com/xakpc/WinUI.CodeEditor/issues
[license-shield]: https://img.shields.io/github/license/xakpc/WinUI.CodeEditor?style=for-the-badge
[license-url]: LICENSE
[changelog-url]: CHANGELOG.md
[review-screenshot]: docs/images/code-review.png
[workbench-screenshot]: docs/images/workbench.png
[http-screenshot]: docs/images/http-runner.png
