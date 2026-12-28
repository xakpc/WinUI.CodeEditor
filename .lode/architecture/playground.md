# Playground gallery

The Playground is a WinUI 3 gallery host for the [editor](editor-control.md). It follows the WinUI Gallery `ControlExample` pattern for per-feature examples and keeps full-page recipes in separate categories. See [verification](verification.md) and the [demo plan](../plans/stage-3-playground-and-verification.md).

```mermaid
flowchart LR
    MainWindow --> MainPage
    MainPage --> HomePage
    MainPage --> FeaturePages["Feature ControlExample Pages"]
    MainPage --> RecipePages["Workbench / Recipes / Testing"]
    FeaturePages --> ControlExample["ControlExample (Options + Output + Source code)"]
    RecipePages --> SourceDialog
```

## Navigation categories

- `MainPage` owns the title bar, search box, `NavigationView`, and Back history. Home is the first view.
- `Gallery.cs` defines four groups plus 15 language cards:
  - **Fundamentals**: `Workbench`, `Word wrap & selection`, `Syntax & palettes`
  - **Feature examples**: `Decorations`, `Gutter lanes`, `View zones`, `Hover, pointer & paste`
  - **Recipes**: `Extensions & IDE`, `HTTP runner`, `Code review diff`, `Custom plugin`
  - **Testing**: `Multiple editors`, `Stress bench`, `Edge cases`
- Use Ctrl+F to search and Alt+Left to go back. A language selection opens `Workbench` with that language.
- One window keeps one `Workbench` instance. Other pages release on exit.
- Settings controls the app theme for the session.

## ControlExample pattern

The six scrollable feature pages (`IsScrollableGallery = true`) stack reusable `Controls/ControlExample` cards inside `GalleryHost`:

- Each card renders a live `CodeEditorControl` on the left and optional `Options` and `Output` panels on the right.
- A collapsible `Expander` ("Source code") at the bottom shows copyable **XAML** and **C#** tabs in a read-only `CodeEditorControl`.
- `ControlExampleSubstitution` entries bind `$(Key)` and `$(Key:lower)` placeholders inside embedded `Snippets/*.txt` templates so option changes update the displayed code live.
- Source rendering is lazy: `CodeViewer` populates only when the `Expander` opens.

```xml
<controls:ControlExample HeaderText="Word wrap and editor layout"
                         XamlSource="WordWrap_Layout.xaml.txt"
                         CSharpSource="WordWrap_Layout.cs.txt">
    <code:CodeEditorControl x:Name="WrapEditor" Height="260" WordWrap="True" />
    <controls:ControlExample.Options>
        <ToggleSwitch x:Name="WordWrapToggle" Header="WordWrap" IsOn="True" />
    </controls:ControlExample.Options>
    <controls:ControlExample.Substitutions>
        <controls:ControlExampleSubstitution x:Name="SubWordWrap" Key="WordWrap" Value="True" />
    </controls:ControlExample.Substitutions>
</controls:ControlExample>
```

## Native AOT and embedded sources

- The Playground sets `AllowUnsafeBlocks` for C#/WinRT collection adapters. Assign concrete lists (`ToList()`) to `ItemsRepeater.ItemsSource` and concrete arrays to `SetGutterLanes` / `SetRangeDecorations`.
- Wire `ToggleSwitch.Toggled` and `ComboBox.SelectionChanged` in code-behind after `InitializeComponent()` so initial XAML state never fires handlers before sibling controls exist.
- Embedded resources include both full demo files (`Demos/*.xaml`, `Demos/*.cs` for `SourceDialog` on recipe/workbench pages) and minimal snippet templates (`Snippets/*.txt` for `ControlExample`). Always set `WithCulture="false"` so MSBuild does not treat `.cs.` in `*.cs.txt` as the Czech (`cs`) satellite culture.

```xml
<EmbeddedResource Include="Demos\*.xaml;Demos\*.cs" LogicalName="Demos/%(Filename)%(Extension)" WithCulture="false" />
<EmbeddedResource Include="Snippets\*.txt" LogicalName="Snippets/%(Filename)%(Extension)" WithCulture="false" />
```
