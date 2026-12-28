# Xakpc.WinUI.CodeEditor Summary

`Xakpc.WinUI.CodeEditor` is a WinUI 3 code editor library for .NET 10 on Windows (x86, x64, ARM64). The target is `net10.0-windows10.0.26100.0`. The minimum OS version is `10.0.17763.0`. The library supports Native AOT and has no WebView2 dependency. It uses a Win2D viewport, composable gutter lanes, a XAML caret, rich syntax plugins, decorations, optional word wrap, and interstitial XAML view zones. The C# core uses LF offsets for undo and detects CRLF for export. The packaged [Playground](architecture/playground.md) provides WinUI-Gallery-style `ControlExample` pages for each feature (with live config options and dynamic XAML/C# snippets), separate recipe pages (`Extensions & IDE`, `HTTP runner`, `Code review diff`, `Custom plugin`), 15 language samples, and a desktop performance test. See [architecture](architecture/summary.md), [verification](architecture/verification.md), and the [index](lode-map.md).

```xml
<code:CodeEditorControl ShowLineNumbers="True" />
```

```mermaid
flowchart LR
    Playground --> Control --> Document
    Control --> Win2D
```
