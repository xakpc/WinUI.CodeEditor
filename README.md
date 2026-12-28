# Xakpc.WinUI.CodeEditor

A WinUI 3 code editor with a virtualized Win2D viewport, line numbers, undo and redo, and pluggable syntax highlighting. The library targets .NET 10 on Windows. Build the host for x64, x86, or ARM64.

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

Editor.Language = SyntaxLanguage.CSharp;
Editor.LoadText("var answer = 42;\r\n");
```

Use `GetText()` to read current text. The bindable `Text` property updates 150 ms after the last edit. `LoadText` detects LF or CRLF and resets history. Selection coordinates use zero-based lines and UTF-16 offsets. Set `Highlighter` to an `ISyntaxHighlighter` to override the built-in grammar.

## Build and test

```powershell
dotnet build Xakpc.WinUI.CodeEditor.slnx -p:Platform=x64
dotnet test tests -c Release
pwsh -File scripts/test-playground.ps1
pwsh -File scripts/test-playground.ps1 -Package
```

Run the desktop test in an interactive Windows session with PowerShell 7.4 or later and the Visual Studio C++ tools for Native AOT. The package switch builds a local package and uses it in the same Playground test. Each run writes a report under `.lode/tmp/` and closes the test app. Draw timings end at the Win2D callback. Check display refresh, touchpad input and text quality in the interactive Playground.

The Hack font license is included in `Assets/Fonts/Hack-LICENSE.md` in the library.
