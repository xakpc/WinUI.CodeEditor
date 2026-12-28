# WinUI 3 and Windows App SDK Practices

API rules for WinUI 3 and Windows App SDK desktop code. These rules prevent legacy UWP API errors and Native AOT failures.

Related: [practices.md](practices.md), [architecture/rendering-prior-art.md](architecture/rendering-prior-art.md).

## Legacy UWP API Replacements

| Do not use (Legacy UWP) | Use instead (WinUI 3) |
|-------------------------|-----------------------|
| `Windows.UI.Popups.MessageDialog` | `ContentDialog` with `XamlRoot` set |
| `CoreDispatcher.RunAsync` / `Dispatcher.RunAsync` | `DispatcherQueue.TryEnqueue()` |
| `Window.Current` | Explicit host window reference |
| `Windows.UI.Xaml.*` | `Microsoft.UI.Xaml.*` |
| `Windows.UI.Composition` | `Microsoft.UI.Composition` |
| `Windows.UI.Colors` | `Microsoft.UI.Colors` |
| `ApplicationView` / `CoreWindow` | `Microsoft.UI.Windowing.AppWindow` |
| `CoreApplicationViewTitleBar` | `AppWindowTitleBar` or WinUI `TitleBar` |
| `GetForCurrentView()` | `AppWindow` or `XamlRoot` APIs |
| `Windows.Storage.Pickers` | `Microsoft.Windows.Storage.Pickers` with `WindowId` |

## Concrete WinUI 3 Code Patterns

```csharp
using System; // Required for WinRT IAsyncOperation<T>.AsTask()
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

// Marshal background work to the UI thread with DispatcherQueue.
DispatcherQueue.TryEnqueue(() =>
{
    if (!IsLoaded) return;
    UpdateViewport();
});

// Scope pointer cursor changes to one Canvas (see Controls/CursorCanvas.cs).
public sealed partial class CursorCanvas : Canvas
{
    public CursorCanvas()
    {
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.IBeam);
    }
}
```

```xml
<!-- Use compiled {x:Bind} with explicit x:DataType and ThemeResource brushes. -->
<DataTemplate x:DataType="local:LanguageItem">
    <TextBlock
        Text="{x:Bind DisplayName, Mode=OneTime}"
        Foreground="{ThemeResource TextFillColorPrimaryBrush}" />
</DataTemplate>
```

## Threading and Control Lifecycle

```mermaid
flowchart LR
    BG["Background thread"] -->|DispatcherQueue.TryEnqueue| UI["UI STA thread"]
    UI --> Loaded["Control Loaded: hook timers and GPU resources"]
    Loaded --> Theme["ActualThemeChanged: rebuild brush cache"]
    Loaded --> Unloaded["Control Unloaded: stop timers and dispose resources"]
    Unloaded -->|Re-entered in TabView| Loaded
```

## Invariants and Contracts

- **XAML namespace**: Map the default XAML and C# UI namespaces to `Microsoft.UI.Xaml`.
- **Compiled bindings**: Use `{x:Bind}` everywhere. Do not use `{Binding}` in library XAML. Set `x:DataType` on every `DataTemplate`.
- **Binding modes**: Use `Mode=OneTime` for static values, `Mode=OneWay` for dynamic display values, and `Mode=TwoWay` only for editable inputs.
- **Window interop**: Obtain a `WindowId` through `WindowNative.GetWindowHandle` and `Win32Interop.GetWindowIdFromWindow` when calling `AppWindow` or picker APIs.
- **Async event handlers**: Wrap every `async void` handler in `try` / `catch` and guard continuations with `IsLoaded`.
- **Theming**: Use `{ThemeResource}` for chrome brushes. Rebuild cached brushes on `ActualThemeChanged`.
- **Host UI controls**: Prefer `Grid` over deep `StackPanel` trees. Use `NavigationView`, `InfoBar`, `TeachingTip`, `NumberBox`, and `ItemsView` in host apps such as Playground.
- **Spacing and typography**: Use a 4 px spacing grid (`4`, `8`, `12`, `16`) and built-in WinUI `TextBlock` styles for host chrome. Use bundled `Hack` font for code surfaces.

## Rationale and Lessons Learned

- **Native AOT trimming**: Reflection `{Binding}` and boxed WinRT value-type casts fail under Native AOT. If a third-party package causes an AOT WinRT marshalling crash, register the type with `[assembly: WinRT.GeneratedWinRTExposedExternalTypeAttribute(typeof(...))]`.
- **Missing `using System;`**: Omitting `using System;` when awaiting `IAsyncOperation<T>.AsTask()` causes a misleading `CS1061` compiler error.
- **TabView reload**: WinUI controls inside `TabView` or cached pages fire `Unloaded` and later fire `Loaded` again. Resource cleanup must be reversible.
- **TabView vertical alignment**: The default WinUI 3 `TabView` style sets `VerticalAlignment="Top"`. Set `VerticalAlignment="Stretch"` on a `TabView` that hosts a canvas-backed editor so the content fills its grid row instead of shrinking to scrollbar height.
- **XAML metadata setters**: Avoid `init`-only setters on public XAML-exposed types when the XAML type-info generator expects mutable properties.
- **ProtectedCursor scoping**: `UIElement.ProtectedCursor` is protected. Subclass `Canvas` (`Controls/CursorCanvas.cs`) to change the cursor shape only inside the text area. Cache `InputSystemCursor` instances instead of creating a new cursor on each pointer move.
- **Avoid idle layout passes over ProtectedCursor**: Periodic timers that assign `TextBlock.Text` with unchanged text trigger WinUI layout passes that reset `ProtectedCursor` to the default arrow. Compare the new string with the previous value before writing `TextBlock.Text`.
- **Desktop HighContrast events**: Do not subscribe to `AccessibilitySettings.HighContrastChanged` in desktop WinUI 3 apps. It throws `COMException (0x80070490)` without a UWP `CoreWindow`. Subscribe to `UISettings.ColorValuesChanged` and read `AccessibilitySettings.HighContrast` inside the callback.
- **Per-control system theme resolution**: `ResourceDictionary.TryGetValue` searches merged dictionaries in the application's active theme, not a control's `RequestedTheme`. Use zero-size XAML elements bound with `{ThemeResource}` inside the control to read WinUI 3 system brushes in the control's `ActualTheme` without Native AOT value-type unboxing.
- **UI testing boundary**: Standard MSTest, xUnit, or NUnit projects cannot create `Microsoft.UI.Xaml` controls. Use plain `net10.0` tests for pure-C# logic and a WinUI Desktop Unit Test App (`[UITestMethod]`) only for visual tree tests.
