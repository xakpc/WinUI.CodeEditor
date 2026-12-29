# Xakpc.WinUI.CodeEditor Summary

`Xakpc.WinUI.CodeEditor` is a WinUI 3 code editor for Windows (x86, x64, ARM64). The library targets `net10.0-windows10.0.19041.0`. The minimum OS version is `10.0.17763.0`. The library supports Native AOT and has no WebView2 dependency. It uses a Win2D viewport, gutter lanes, a XAML caret, syntax plugins, decorations, optional word wrap and XAML view zones. The C# core uses LF offsets for undo and detects CRLF for export. The native [Playground](architecture/playground.md) targets `net11.0-windows10.0.26100.0`. It has interactive examples with XAML and C# source, recipe pages, 15 language samples and a desktop performance test. See [architecture](architecture/summary.md), [verification](architecture/verification.md) and the [index](lode-map.md).

```xml
<code:CodeEditorControl ShowLineNumbers="True" />
```

```mermaid
flowchart LR
    Playground --> Control --> Document
    Control --> Win2D
```
