# Playground gallery

The Playground is a WinUI 3 host for the [editor](editor-control.md). See [verification](verification.md) and the [demo plan](../plans/stage-3-playground-and-verification.md).

```mermaid
flowchart LR
    MainWindow --> MainPage
    MainPage --> HomePage
    HomePage --> Open
    Search --> Open
    NavigationView --> Open
    Open --> Workbench
    Open --> OtherDemos
    Open --> Settings
    Workbench --> SourceDialog
    OtherDemos --> SourceDialog
```

## Navigation

- `MainPage` owns the title bar, search box, navigation pane, and Back history. Home is the first view.
- `Gallery.cs` supplies the demo cards, menu entries, and search terms. Keep controls out of static fields.
- The language cards and Workbench use the same list. Each item specifies a `SyntaxLanguage` value. The list order can differ from the enum order.
- Workbench reads the default language from the editor. It loads the Markdown sample for `README.md`. A selection from the gallery overrides this default.
- Use Ctrl+F to search and Alt+Left to go back. A language selection opens Workbench.
- One window keeps one Workbench instance. Back restores the document and undo history. A different language loads a new document.
- Other demos release their pages on exit. This keeps large test documents out of the history.
- Settings controls the app theme for the session. The Workbench preview applies to its editor only.

```csharp
Open(Gallery.Search("python").First());
Open(Gallery.Stress);
Back();
```

## Native AOT

The Playground sets `AllowUnsafeBlocks` for the C#/WinRT generator. Assign concrete lists to the WinUI item sources. The native runtime needs the collection adapters. A successful XAML build alone cannot verify this contract.

```csharp
Languages.ItemsSource = Gallery.Languages.ToList();
```

## Source files

The project embeds the demo files. `SourceDialog` reads the XAML and C# files from the assembly. Keep the page class name and the file name in agreement. The dialog uses a read-only editor. It does not read the active document.

```xml
<EmbeddedResource Include="Demos\*.xaml;Demos\*.cs" LogicalName="Demos/%(Filename)%(Extension)" />
```
