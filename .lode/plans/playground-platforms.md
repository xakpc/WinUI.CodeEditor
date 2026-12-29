# Playground platforms

See the [Playground](../architecture/playground.md), [editor control](../architecture/editor-control.md) and [verification](../architecture/verification.md).

## Scope

The native Playground targets `net11.0-windows10.0.26100.0`. Keep it independent of Uno and mobile workloads. Use a separate .NET 11 Uno project for the other platforms. Link the shared gallery pages, XAML, C# and samples. This keeps the examples in agreement.

Keep the Uno control in the repository. Build it from source. Keep the `Xakpc.WinUI.CodeEditor` NuGet package for Windows only. Do not put Uno assemblies, dependencies or build targets in this package.

## Distribution

| Playground target | Use |
|---|---|
| Native WinUI 3 | Release the Windows app through the Microsoft Store. |
| Uno WebAssembly | Host the static files on the xakpc website. |
| Uno Skia Desktop | Check the desktop build for Linux, macOS and Windows. Do not distribute a second Windows app. |
| Uno Android, iOS and tvOS | Check each build. Do not release these apps. |

```mermaid
flowchart TD
    Pages[Shared gallery files] --> Windows[Native WinUI Playground]
    Pages --> Uno[Uno Playground]
    Uno --> Browser[WebAssembly]
    Windows --> Store[Microsoft Store]
    Browser --> Site[xakpc website]
    Uno --> Other[Desktop, Android, iOS and tvOS]
    Other --> Check[Build checks]
```

## Build design

Use the [Uno target frameworks](https://platform.uno/docs/articles/migrating-from-net10-to-net11.html) in the planned Uno project. Select the targets for each build host. Use a Mac with Xcode for Apple mobile and TV builds.

```xml
<PropertyGroup>
  <TargetFrameworks>
    net11.0-browserwasm;net11.0-desktop;
    net11.0-android;net11.0-ios;net11.0-tvos
  </TargetFrameworks>
  <IsPackable>false</IsPackable>
</PropertyGroup>
```

- Keep the Windows runtime identifiers, manifest, MSIX settings, Native AOT and desktop test in the native Windows project.
- Keep the title bar and window icon setup in the native Windows build. The browser must load the Hack fonts from web assets.
- Keep the Windows package test. Use a project reference for Uno builds. A normal library pack must produce only the Windows target.
- A successful build does not verify input, layout or rendering on a device. Report device tests separately.

## Browser checks

1. Test one highlighted line in a browser before selecting a renderer. The editor uses the text layout for drawing, pointer positions and the caret. Desktop support for a Win2D library does not establish browser support.
2. Check a tab, an emoji and a wrapped line. Click, type, select, copy, paste and undo. Check that the caret agrees with the text.
3. Check scrolling, line numbers and view zones. Test the gallery, theme switch and source view.
4. Serve the static files from the intended site path. Check a fresh load and a reload. Check the WebAssembly files, fonts and styles. Keep deployment separate from the build.
