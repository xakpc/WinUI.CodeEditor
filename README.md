<div align="center">
  <h1>WinUI.CodeEditor</h1>

  <p>
    <a href="https://www.nuget.org/packages/Xakpc.WinUI.CodeEditor"><img src="https://img.shields.io/nuget/v/Xakpc.WinUI.CodeEditor" alt="NuGet" /></a>
    <a href="https://github.com/xakpc/WinUI.CodeEditor/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/xakpc/WinUI.CodeEditor/ci.yml?branch=master&label=CI" alt="CI" /></a>
    <a href="https://github.com/xakpc/WinUI.CodeEditor/stargazers"><img src="https://img.shields.io/github/stars/xakpc/WinUI.CodeEditor" alt="Stars" /></a>
    <a href="https://github.com/xakpc/WinUI.CodeEditor/issues"><img src="https://img.shields.io/github/issues/xakpc/WinUI.CodeEditor" alt="Issues" /></a>
    <a href="LICENSE"><img src="https://img.shields.io/github/license/xakpc/WinUI.CodeEditor" alt="MIT License" /></a>
  </p>

  <p>
    <strong>A native code editor control for WinUI 3, rendered directly on Win2D.</strong><br />
    No WebView2, no browser process overhead, and Native AOT ready.
  </p>

  <p>
    <a href="https://apps.microsoft.com/detail/9NPD3JP6PJDM">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="https://get.microsoft.com/images/en-us%20light.svg" />
        <img src="https://get.microsoft.com/images/en-us%20dark.svg" alt="Get Code Editor Playground from Microsoft Store" width="200" />
      </picture>
    </a>
  </p>

  <p>
    <a href="#quick-start">Quick start</a>
    &middot;
    <a href="#usage">Usage</a>
    &middot;
    <a href="#playground">Playground</a>
    &middot;
    <a href="#build-and-test">Build &amp; test</a>
    &middot;
    <a href="https://github.com/xakpc/WinUI.CodeEditor/issues">Issues</a>
  </p>
</div>

`Xakpc.WinUI.CodeEditor` renders text on a single virtualized Win2D surface, creating layouts only for the lines near the viewport. Drop it into a page when you need a lightweight syntax-highlighted editor, or combine its decorations, gutter lanes, and inline XAML view zones to build a diff viewer, an HTTP runner, or a small IDE.

<p align="center">
  <img src="docs/images/code-review.png" alt="Code review diff with dual line numbers, tinted lines, and inline XAML comment cards" width="760" />
</p>

| Code editing | Custom tooling |
| --- | --- |
| ![Workbench editing a Markdown file](docs/images/workbench.png) | ![HTTP runner with Run buttons in the gutter](docs/images/http-runner.png) |

## Features

- **Native Win2D viewport** — per-row glyph caching, horizontal windowing for very long lines, optional word wrap, arena-backed undo/redo, and Native AOT support
- **15 built-in languages + plain text** — C#, JavaScript, Java, C++, Go, Rust, Python, XML, JSON, YAML, SQL, PowerShell, Shell, Markdown, and Blood, plus `ISyntaxHighlighter` and `ISyntaxStylePalette` for custom grammars
- **Render-time decorations** — full-line tints, gutter tints, left accent bars, highlights, underlines, wavy squiggles, and foreground overrides without mutating text or undo history
- **Composable gutter lanes** — custom or dual line numbers (`ILineNumberProvider`), clickable GPU glyph markers, and pooled or hover-only XAML widgets
- **Inline XAML view zones** — place any WinUI element above or below any line (file headers, hunk bars, review threads, live composers) with scroll anchoring and `KeepAlive` state retention
- **Review and IDE hooks** — `LineCursor` mode for read-only review views, `HoverRequested`, `PointerPositionMoved`, `PreviewPositionPressed`, `PreviewEditorKeyDown`, `BeforePaste`, `ContextMenuOpening`, and single-undo edit transactions
- **Fluent theming** — follows Light, Dark, and High Contrast system themes out of the box, with the [Hack](src/Xakpc.WinUI.CodeEditor/Assets/Fonts/Hack-LICENSE.md) monospace font bundled

## Quick start

**Requirements:** .NET 10+, Windows SDK `10.0.19041.0`+, Windows App SDK 2.7.2+, and an `x64`, `x86`, or `ARM64` build.

Install the package:

```powershell
dotnet add package Xakpc.WinUI.CodeEditor
```

Add the control to a XAML page:

```xml
<Page
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:code="using:Xakpc.WinUI.CodeEditor.Controls">

    <code:CodeEditorControl
        x:Name="Editor"
        FontSize="14"
        TabSize="4"
        WordWrap="False" />
</Page>
```

Load text and detect the language from a file path:

```csharp
using Xakpc.WinUI.CodeEditor.Syntax;

string source = await File.ReadAllTextAsync(path);
Editor.LoadText(source, SyntaxLexer.Detect(path));
```

## Usage

### Files, languages, and text sync

`LoadText` detects LF or CRLF line endings automatically and resets undo history. Calling `LoadText(source)` with one argument keeps the current language.

```csharp
// Auto-detect from path or filename (e.g. .cs, .rs, .md, Dockerfile, Makefile)
Editor.LoadText(source, SyntaxLexer.Detect(path));

// Or switch highlighting live without reloading text or clearing undo history
Editor.Language = SyntaxLanguage.CSharp;

// New controls default to SyntaxLanguage.Markdown; use Plain to disable highlighting
Editor.Language = SyntaxLanguage.Plain;
```

Read the live buffer immediately with `GetText()`. The bindable `Text` dependency property updates 150 ms after the last keystroke so typing does not re-serialize the whole document on every character.

```csharp
string current = Editor.GetText();
```

### Line and range decorations

Decorations draw at render time and never alter document text or undo history. Use `SetLineDecoration` for diff rows, active execution lines, or gutter markers, and `SetRangeDecorations` for search matches, links, and diagnostic squiggles.

```csharp
using Microsoft.UI;
using Windows.UI;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

// Diff-style line tints and left accent stripes
Editor.ClearLineDecorations();
Editor.SetLineDecoration(2, new LineDecoration(
    Background: Color.FromArgb(40, 248, 81, 73),
    GutterBackground: Color.FromArgb(64, 248, 81, 73),
    AccentBar: Color.FromArgb(255, 248, 81, 73),
    AccentBarWidth: 3));
Editor.SetLineDecoration(3, new LineDecoration(
    Background: Color.FromArgb(40, 63, 185, 80),
    GutterBackground: Color.FromArgb(64, 63, 185, 80),
    AccentBar: Color.FromArgb(255, 63, 185, 80),
    AccentBarWidth: 3));

// Search highlights and diagnostic squiggles
Editor.SetRangeDecorations(new[]
{
    new RangeDecoration(
        Start: new TextPosition(Line: 5, Col: 4),
        End: new TextPosition(Line: 5, Col: 14),
        Kind: DecorationKind.Highlight,
        Color: Color.FromArgb(90, 255, 212, 59)),
    new RangeDecoration(
        Start: new TextPosition(Line: 8, Col: 12),
        End: new TextPosition(Line: 8, Col: 28),
        Kind: DecorationKind.Squiggle,
        Color: Colors.OrangeRed)
});
```

Range decorations live in layers. The calls above use the unnamed layer. Pass a layer name when independent features decorate the same editor, so that search does not remove diagnostics:

```csharp
Editor.SetRangeDecorations("diagnostics", squiggles);
Editor.ClearRangeDecorations("find");
```

### Find text

The control has no built-in find bar, so your app keeps control of its look, shortcuts, and search scope. It supplies the parts you need: `FindAll`, `Select`, and decoration layers.

```csharp
var matches = Editor.FindAll("star", FindOptions.MatchCase | FindOptions.WholeWord);

Editor.SetRangeDecorations("find", matches
    .Select(m => new RangeDecoration(m.Start, m.End, DecorationKind.Highlight, Color.FromArgb(110, 234, 179, 8)))
    .ToArray());

// Select a match and scroll it into view. Keyboard focus stays where it is.
if (matches.Count > 0) Editor.Select(matches[0].Start, matches[0].End);

// Replace all as one undo entry. Go from the end so that earlier positions stay valid.
Editor.BeginEditTransaction();
foreach (var m in matches.Reverse()) Editor.ReplaceRange(m.Start, m.End, "planet");
Editor.CommitEditTransaction();
```

Match positions are valid until the next edit, so search again on `TextChanged`. For a complete bar with `Ctrl+F`, `F3`, `Shift+F3`, and a match count, copy [FindBar.xaml](src/Xakpc.WinUI.CodeEditor.Playground/Demos/FindBar.xaml) and [FindBar.xaml.cs](src/Xakpc.WinUI.CodeEditor.Playground/Demos/FindBar.xaml.cs) from the Playground.

### Composable gutter lanes

Replace the default line-number gutter with any combination of `LineNumberGutterLane` (single or multi-column via `ILineNumberProvider`), `MarkerGutterLane` (GPU glyph markers with click events), and `WidgetGutterLane` (pooled or hover-only WinUI controls).

```csharp
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xakpc.WinUI.CodeEditor.Extensions;

var breakpoints = new HashSet<int> { 1, 4 };

var markerLane = new MarkerGutterLane(width: 18)
{
    HideOnHoveredLine = true,
    MarkerProvider = line => breakpoints.Contains(line)
        ? new GutterMarker("●", Colors.OrangeRed, FontSize: 11)
        : null
};
markerLane.MarkerClicked += (_, e) => ToggleBreakpoint(e.LineIndex);

// Hover-only "+" button that overlays the marker lane without reserving extra width
var hoverActionLane = new WidgetGutterLane(width: 18)
{
    OverlaysPreviousLane = true,
    ShowOnlyOnHover = true,
    WidgetHeight = 18,
    CreateWidget = () => new Button { Content = "+", Width = 18, Height = 18, Padding = new Thickness(0) },
    BindWidget = (line, element) => ((Button)element).Tag = line
};

Editor.SetGutterLanes(new GutterLane[]
{
    new LineNumberGutterLane(), // set Provider = new MyDiffNumberProvider() for dual columns
    markerLane,
    hoverActionLane
});
```

For persistent per-line controls (such as `Run` buttons next to requests in an `.http` file), leave `ShowOnlyOnHover = false` and set `HasWidget = line => IsRunnable(line)` so the lane pools only the visible buttons. A click on a widget keeps keyboard focus in the editor. For a widget that needs focus, such as a `TextBox`, set `AllowFocusOnInteraction = true` on it.

### Inline XAML view zones

Insert any WinUI element above or below a line without modifying the document. Set `KeepAlive = true` when a zone holds interactive input like a `TextBox` so its state and focus survive scrolling offscreen.

```csharp
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

var zone = new ViewZone(
    anchor: ViewZoneAnchor.AfterLine,
    lineIndex: 12,
    estimatedHeight: 112,
    createElement: _ => CreateCommentComposer())
{
    AlignToCode = true,   // false spans across the gutter as well (good for file headers)
    KeepAlive = true,     // keeps XAML state while scrolled out of view
    Order = 0,            // orders multiple zones anchored to the same line
    IsCursorStop = true   // lets Up/Down stop on this zone in LineCursor mode
};

Editor.AddViewZone(zone);
Editor.RevealViewZone(zone);

// Later:
// Editor.RemoveViewZone(zone.Id);
```

### Custom syntax highlighters and palettes

Implement `ISyntaxHighlighter` to tokenize a custom language line-by-line with zero allocations per frame. Implement `ISyntaxStylePalette` alongside it if you need custom theme-aware colors beyond the 12 built-in `TokenClass` roles.

```csharp
using Xakpc.WinUI.CodeEditor.Syntax;

public sealed class NotesHighlighter : ISyntaxHighlighter, ISyntaxStylePalette
{
    public int TokenizeLine(int lineIndex, ReadOnlySpan<char> line, int stateIn, List<SyntaxToken> tokens)
    {
        if (line.StartsWith("#"))
            tokens.Add(new SyntaxToken(0, line.Length, TokenClass.Keyword, TokenStyle.Bold, PaletteSlot: 1));
        else if (line.StartsWith("//"))
            tokens.Add(new SyntaxToken(0, line.Length, TokenClass.Comment, TokenStyle.Italic));

        return 0; // returned int carries cross-line state (e.g. block comments) to the next line
    }

    public bool TryGetColor(byte paletteSlot, bool isDark, bool isHighContrast, out uint argb)
    {
        argb = paletteSlot switch
        {
            1 => isDark ? 0xFF38BDF8u : 0xFF0369A1u,
            _ => 0u
        };
        return argb != 0u;
    }
}

Editor.Highlighter = new NotesHighlighter();
```

### Hover cards, links, paste, and context menus

The editor exposes document-coordinate hooks so host tooling does not need to reverse-engineer pointer positions or rebuild built-in menus.

```csharp
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Xakpc.WinUI.CodeEditor.Extensions;

// 1. Clamped hover card over symbols or variables
Editor.HoverDelayMs = 300;
Editor.HoverRequested += (_, e) =>
{
    if (!TryResolveSymbol(e.LineText, e.Position.Col, out string summary, out int start, out int end)) return;
    e.Content = new TextBlock { Text = summary };
    // Optional: keep one card, anchored to the token start, while the pointer stays on the token
    e.Range = (new(e.Position.Line, start), new(e.Position.Line, end));
};

// 2. Ctrl+Click navigation on URLs or identifiers
Editor.PointerPositionMoved += (_, e) =>
{
    if (e.Modifiers.HasFlag(VirtualKeyModifiers.Control) && IsLinkAt(Editor.GetLine(e.Position.Line), e.Position.Col))
        e.CursorShape = InputSystemCursorShape.Hand;
};
Editor.PreviewPositionPressed += (_, e) =>
{
    if (e.Modifiers.HasFlag(VirtualKeyModifiers.Control) && TryOpenLink(Editor.GetLine(e.Position.Line), e.Position.Col))
        e.Handled = true;
};

// 3. Transform or cancel clipboard text before paste (e.g. trim whitespace or convert cURL to .http)
Editor.BeforePaste += (_, e) =>
{
    e.Text = string.Join('\n', e.Text.Replace("\r\n", "\n").Split('\n').Select(line => line.TrimEnd()));
};

// 4. Extend the built-in context menu with ordered groups and gutter routing
Editor.ContextMenuOpening += (_, e) =>
{
    if (e.IsInGutter)
    {
        var item = new MenuFlyoutItem { Text = $"Toggle breakpoint (line {e.Position.Line + 1})" };
        item.Click += (_, _) => ToggleBreakpoint(e.Position.Line);
        e.AddItem(EditorContextMenuGroups.Primary, item);
        return;
    }

    var inspect = new MenuFlyoutItem { Text = "Inspect symbol", Icon = new SymbolIcon(Symbol.Find) };
    inspect.Click += (_, _) => InspectAt(e.Position);
    e.AddItem(EditorContextMenuGroups.Navigation, inspect);
};
```

### Atomic edits and review navigation

Wrap multi-range programmatic edits in an edit transaction so the entire operation collapses into a single undo step and fires one `DocumentChanged` delta. Set `IsInputLocked = true` while streaming automated edits so user typing cannot merge into the same step.

```csharp
using Xakpc.WinUI.CodeEditor.Core;

Editor.BeginEditTransaction();
try
{
    Editor.ReplaceRange(new TextPosition(0, 0), new TextPosition(0, 0), "// Generated\n");
    int last = Editor.LineCount - 1;
    int endCol = Editor.GetLine(last).Length;
    Editor.ReplaceRange(new TextPosition(last, endCol), new TextPosition(last, endCol), "\n// End");
}
finally
{
    Editor.CommitEditTransaction();
}
```

For read-only diff and code-review surfaces, switch `SelectionMode` to `LineCursor`. Arrow keys move a full-line highlight and stop on any `ViewZone` with `IsCursorStop = true`, while dragging still selects text for copy.

```csharp
using Windows.System;
using Xakpc.WinUI.CodeEditor.Extensions;

Editor.IsReadOnly = true;
Editor.SelectionMode = EditorSelectionMode.LineCursor;

Editor.LineCursorChanged += (_, e) =>
    UpdateSelectionStatus(e.CurrentLine, e.CurrentZone);

Editor.PreviewEditorKeyDown += (_, e) =>
{
    if (e.Key == VirtualKey.N)
    {
        Editor.ActiveViewZone = nextReviewCard; // moves cursor and reveals the card
        e.Handled = true;
    }
    else if (e.Key == VirtualKey.PageDown)
    {
        e.PassThrough = true; // let the hosting page handle it instead of the editor
    }
};

// Preserve scroll position across a document reload with view zones
double offset = Editor.VerticalOffset;
Editor.LoadText(rebuiltDiff);
AddViewZones();
Editor.ScrollToVerticalOffset(offset);
```

### Themes and fonts

The control follows `ActualTheme` (`Dark`, `Light`, and `HighContrast`). Override any named brush from [SyntaxColors.xaml](src/Xakpc.WinUI.CodeEditor/Themes/SyntaxColors.xaml) (`CodeEditorBackgroundBrush`, `CodeEditorGutterBackgroundBrush`, `SyntaxKeywordBrush`, etc.) in control or application resources. If you set a translucent or transparent background, the renderer automatically switches from ClearType to grayscale antialiasing.

To change the font, set `FontFamily` to a monospace font or fallback list:

```xml
<code:CodeEditorControl FontFamily="ms-appx:///Assets/MyFont.ttf#My Font, Cascadia Mono, Consolas" />
```

The editor picks the first available font in the list and falls back to the bundled Hack font if none are installed.

## Playground

`src/Xakpc.WinUI.CodeEditor.Playground` is a standalone WinUI 3 gallery app that exercises every control feature and ships with copyable source for each example.

[Install Code Editor Playground from the Microsoft Store](https://apps.microsoft.com/detail/9NPD3JP6PJDM) to try the control without building the solution.

- **Fundamentals** — `Workbench` (all 15 built-in languages + plain text), `Word wrap & selection`, `Syntax & palettes`
- **Feature examples** — `Decorations`, `Gutter lanes`, `View zones`, `Keys & navigation`, `Hover, pointer & paste`, each with live toggles and inline XAML/C# snippets
- **Recipes** — `Code review diff` (dual line numbers, diff tints, hover `+` buttons, inline comment threads), `HTTP runner` (custom syntax palette, pooled `Run` buttons, hover secrets, cURL paste conversion), `Extensions & IDE`, `Custom plugin`
- **Testing** — `Multiple editors`, `Stress bench`, `Edge cases`

Press `Ctrl+F` to search by feature, language, or file extension. While focus is in Workbench, `Ctrl+F` opens the editor find bar. Use **View source** or **GitHub** on any page to inspect the full code.

## Build and test

Building the full solution requires the .NET 11 SDK (the Playground targets `net11.0-windows10.0.26100.0` with Release Native AOT). The portable test suite and benchmarks run on the .NET 10 runtime.

```powershell
# Build solution
dotnet build Xakpc.WinUI.CodeEditor.slnx -p:Platform=x64

# Run portable core & lexer tests
dotnet test tests -c Release

# Run BenchmarkDotNet microbenchmarks (omit --job short for full runs)
dotnet run -c Release --project benchmarks/Xakpc.WinUI.CodeEditor.Benchmarks -- --filter '*' --job short

# Publish Release Native AOT Playground
dotnet publish src/Xakpc.WinUI.CodeEditor.Playground -c Release -p:Platform=x64 -p:GenerateAppxPackageOnBuild=true -p:AppxPackageSigningEnabled=false

# Run interactive desktop verification and perf check (PowerShell 7.4+ + VS C++ tools)
pwsh -File scripts/test-playground.ps1
pwsh -File scripts/test-playground.ps1 -Package
```

## Contributing

Bug reports and pull requests are welcome. For larger changes, open an issue first to align on the design.

1. Fork the repository and create a branch (`git checkout -b feature/my-feature`).
2. Make your changes and run the [tests](#build-and-test).
3. Commit using [Conventional Commits](https://www.conventionalcommits.org) (e.g. `feat(editor): add ...`).
4. Open a pull request.

## License

Code is licensed under the [MIT license](LICENSE). The bundled Hack font is distributed under its [own license](src/Xakpc.WinUI.CodeEditor/Assets/Fonts/Hack-LICENSE.md).

## Author

Built by Pavel Osadchuk — [xakpc.dev](https://xakpc.dev) &middot; [X / Twitter (@xakpc)](https://x.com/xakpc) &middot; [GitHub (@xakpc)](https://github.com/xakpc)

## Acknowledgments

- [Hack](https://github.com/source-foundry/Hack) — bundled monospace code font
- [WinUI Gallery](https://github.com/microsoft/WinUI-Gallery) — layout and `ControlExample` inspiration for the Playground
