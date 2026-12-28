# Xakpc.WinUI.CodeEditor Summary

`Xakpc.WinUI.CodeEditor` is a native WinUI 3 code editor control library for `.NET 10` (`net10.0-windows10.0.26100.0`, minimum OS `10.0.17763.0`, `x86`, `x64`, and `ARM64`). The solution (`Xakpc.WinUI.CodeEditor.slnx`) contains the reusable library (`Xakpc.WinUI.CodeEditor`) and a packaged test app (`Xakpc.WinUI.CodeEditor.Playground`). The library provides code editing, a line-number gutter, and pluggable syntax highlighting with Native AOT support and no WebView2 dependency. The library uses a Win2D viewport and a XAML caret. The pure C# core keeps LF offsets for undo and detects CRLF for export. The Playground has five pages and an optional desktop performance test. See [architecture](architecture/summary.md), [verification](architecture/verification.md), and the [index](lode-map.md).

```xml
<code:CodeEditorControl ShowLineNumbers="True" />
```

```mermaid
flowchart LR
    Playground --> Control --> Document
    Control --> Win2D
```
