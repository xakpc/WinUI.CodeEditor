# Xakpc.WinUI.CodeEditor Summary

`Xakpc.WinUI.CodeEditor` is a WinUI 3 code editor library for .NET 10 on Windows (x86, x64, ARM64). The target is `net10.0-windows10.0.26100.0`. The minimum OS version is `10.0.17763.0`. The library supports Native AOT and has no WebView2 dependency. It uses a Win2D viewport, a line number gutter, a XAML caret, and syntax plugins. The C# core uses LF offsets for undo and detects CRLF for export. The packaged [Playground](architecture/playground.md) has a gallery with five demos, 14 language samples, and a desktop performance test. See [architecture](architecture/summary.md), [verification](architecture/verification.md), and the [index](lode-map.md).

```xml
<code:CodeEditorControl ShowLineNumbers="True" />
```

```mermaid
flowchart LR
    Playground --> Control --> Document
    Control --> Win2D
```
