# Xakpc.WinUI.CodeEditor

A fast, native code editor control for WinUI 3. It draws with Win2D, supports Native AOT, and does not use WebView2.

![A code review diff with two line number columns, tinted lines, and comment cards between the lines](https://raw.githubusercontent.com/xakpc/WinUI.CodeEditor/master/docs/images/code-review.png)

## Features

- Virtualized rendering, word wrap, undo and redo
- Highlighting for 15 languages, plus `ISyntaxHighlighter` for your own
- Decorations, gutter lanes, and XAML view zones between lines
- Events for keys, hover, pointer, paste, and the context menu
- Light, dark, and high contrast themes, with the Hack font included

## Requirements

- A WinUI 3 app that targets .NET 10 or later and Windows SDK `10.0.19041.0` or later
- Windows App SDK 2.7.2 or later
- An x64, x86, or ARM64 build

## Get started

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

Editor.LoadText("int value = 3;", SyntaxLanguage.CSharp);
string text = Editor.GetText();
```

For a file, use `Editor.LoadText(source, SyntaxLexer.Detect(path))`.

## More

- [Usage guide](https://github.com/xakpc/WinUI.CodeEditor#usage)
- [Changelog](https://github.com/xakpc/WinUI.CodeEditor/blob/master/CHANGELOG.md)
- [Issues](https://github.com/xakpc/WinUI.CodeEditor/issues)

The code uses the MIT license. The Hack font license is in the package.
