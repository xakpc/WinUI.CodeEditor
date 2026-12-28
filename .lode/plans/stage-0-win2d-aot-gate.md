# Stage 0 - Win2D and Native AOT Gate

Stage 0 validates the rendering backend before we build `CodeEditorControl`. This gate proves that `Microsoft.Graphics.Win2D` builds and runs under Release Native AOT on `.NET 10` with sharp DirectWrite ClearType text and smooth 120 Hz scrolling. If any check fails, the project pivots cleanly to Pooled WinUI `TextBlock`s with zero wasted editor code.

Related: [roadmap.md](roadmap.md), [stage-1-core-and-syntax.md](stage-1-core-and-syntax.md), [../architecture/rendering-prior-art.md](../architecture/rendering-prior-art.md), [../practices.md](../practices.md).

## Stage Flow and Decision Gate

```mermaid
flowchart TD
    Add["Add Microsoft.Graphics.Win2D and Release PublishAot=true"] --> Build["Build 50k-line Win2D viewport prototype in Playground"]
    Build --> Publish["Publish Release win-x64 with Native AOT"]
    Publish --> CheckAOT{"AOT launches with zero crashes?"}
    CheckAOT -->|"No"| Fallback["Remove Win2D and lock Pooled XAML TextBlocks"]
    CheckAOT -->|"Yes"| CheckRender{"ClearType sharp at 100/150/200% DPI and draw <= 2 ms?"}
    CheckRender -->|"No"| Fallback
    CheckRender -->|"Yes"| CheckScroll{"120 Hz wheel, touchpad, and thumb scroll lag-free?"}
    CheckScroll -->|"No"| Fallback
    CheckScroll -->|"Yes"| LockWin2D["Lock Win2D backend in .lode/architecture/"]
```

## Current Test Surface

Use the [Stress bench](../architecture/verification.md) in Playground. It hosts the [production control](../architecture/editor-control.md). Use Workbench for the theme checks. The control uses a file URI for the bundled font when the file is available. This permits an unpackaged Native AOT launch. A cached command list holds the glyph runs for each visible line.

## 1. Package and Native AOT Configuration

- Add `Microsoft.Graphics.Win2D` to `Xakpc.WinUI.CodeEditor/Xakpc.WinUI.CodeEditor.csproj`.
- Enable `<PublishAot>true</PublishAot>` for Release builds in `Xakpc.WinUI.CodeEditor.Playground/Xakpc.WinUI.CodeEditor.Playground.csproj`. Keep `<Optimize>true</Optimize>` enabled in Release.
- Delete the unused template stub `Xakpc.WinUI.CodeEditor/Class1.cs`.

```xml
<!-- Playground Release Native AOT target -->
<PropertyGroup Condition="'$(Configuration)' == 'Release'">
  <PublishAot>true</PublishAot>
  <Optimize>true</Optimize>
</PropertyGroup>
```

## 2. Single-Surface Win2D Viewport Prototype

Build a minimal Win2D viewport inside `Xakpc.WinUI.CodeEditor.Playground` that exercises the exact production render path:

- **One viewport-sized `CanvasControl`**: Keep the GPU canvas sized to the viewport, never to the full document height. Direct2D textures cap at 16,384 px, so drawing only visible lines `[firstLine .. lastLine]` handles 100,000+ lines cleanly.
- **Direct scrollbars and wheel input**:
  - Place a vertical `ScrollBar` (`Visibility="Visible"` to prevent `Auto` scrollbar layout cycles) in column 1 and a horizontal `ScrollBar` in row 1.
  - Handle `PointerWheelChanged` (including precision touchpad pixel deltas and `Shift+Wheel` horizontal scroll) and `ScrollBar.ValueChanged` to update `_scrollY` and `_scrollX`, then call `_canvas.Invalidate()`.
- **Cached per-line `CanvasTextLayout` pool**:
  - Create one shared `CanvasTextFormat` in `CreateResources` with the bundled Hack font (`FontSize = 13`, `WordWrapping = CanvasWordWrapping.NoWrap`, incremental tab stops = `TabSize * charWidth`).
  - Measure fixed monospace `charWidth` and fixed `Pitch` (`Math.Round(FontSize * 1.5)`) once per font, size, or DPI change.
  - Cache one `CanvasTextLayout` per visible slot keyed by `(lineIndex, ReferenceEquals(lineStr), paletteVersion, fontVersion, hStart, hLen)`.
  - On cache miss, build one `CanvasTextLayout` for the visible slice, apply syntax token colors with `layout.SetColor(start, length, color)`, and apply italic style to comments with `layout.SetFontStyle(start, length, FontStyle.Italic)`.
  - Dispose every evicted `CanvasTextLayout` immediately.
- **Single-pass `Draw` order**:
  1. Fill the full viewport with an opaque `Color` from `SyntaxColors.xaml` (required for DirectWrite ClearType).
  2. Set `ds.TextAntialiasing = CanvasTextAntialiasing.ClearType`.
  3. Clip to the text viewport, draw the current-line highlight band, and draw visible cached `CanvasTextLayout` objects offset by `-_scrollX` at pixel-snapped coordinates.
  4. Draw the fixed left gutter background, 1 px vertical divider, and right-aligned virtualized line numbers outside the horizontal scroll clip.

```csharp
// Native AOT-safe color lookup and per-line CanvasTextLayout builder
private static Color ResolveBrushColor(ResourceDictionary resources, string key, Color fallback)
{
    return resources.TryGetValue(key, out object? value) && value is SolidColorBrush brush
        ? brush.Color
        : fallback;
}

private CanvasTextLayout BuildLineLayout(
    ICanvasResourceCreator creator,
    string text,
    ReadOnlySpan<SyntaxToken> tokens,
    Color[] palette)
{
    var layout = new CanvasTextLayout(creator, text, _textFormat, float.PositiveInfinity, _pitch);
    foreach (SyntaxToken token in tokens)
    {
        layout.SetColor(token.Start, token.Length, palette[(int)token.Class]);
        if (token.Class == TokenClass.Comment)
        {
            layout.SetFontStyle(token.Start, token.Length, Windows.UI.Text.FontStyle.Italic);
        }
    }
    return layout;
}
```

## 3. Prototype Controls and Diagnostic HUD

Add minimal controls to test every stability risk during the spike:

- **50,000-line C# fixture** generated in memory on demand.
- **Theme switch** (`Dark`, `Light`, `HighContrast`) to verify `ActualThemeChanged` palette refresh.
- **Unload / Reload toggle** that removes and re-adds the Win2D viewport in the visual tree to verify deterministic `CanvasTextLayout` and `CanvasTextFormat` disposal.
- **Live HUD** showing last frame draw time (`ms`), rolling p99 draw time (`ms`), layout cache hit rate (`%`), and `XamlRoot.RasterizationScale`.

## Invariants and Contracts

- Never draw text character-by-character; create one `CanvasTextLayout` per visible line.
- Never allocate brushes, formats, or full line copies inside `Draw`.
- Never hard-cast boxed WinRT value types (`(Color)Resources[...]`); always read `.Color` from `SolidColorBrush`.
- Never apply hardcoded DPI scale hacks; use true DIP coordinates with pixel snapping.
- Dispose every cached `CanvasTextLayout` and `_textFormat` on `Unloaded`, and recreate them cleanly on `CreateResources` / `Loaded`.

## Pass / Fail Gate Criteria

| Check | Pass Requirement | Verification Method |
|---|---|---|
| Release Native AOT publish | `dotnet publish -c Release -r win-x64` finishes with zero fatal AOT errors | CLI publish and warning check |
| Release Native AOT launch | Published `.exe` launches, renders 50,000 lines, switches themes, and unloads/reloads cleanly | Manual launch and stress check |
| DirectWrite ClearType | Text crispness matches or beats native WinUI `TextBlock` at 100%, 150%, and 200% DPI | Visual comparison |
| Frame draw latency | Cached scroll and repaint p99 `<= 2.0 ms` on 50,000 lines | Live `Stopwatch` HUD |
| Scroll smoothness | Wheel, precision touchpad, and scrollbar drag run at 120 Hz with zero 1-frame lag | Interactive scroll test |
| Lifecycle recovery | 20 rapid Unload/Reload cycles keep GPU and managed memory flat with zero exceptions | Unload/Reload toggle |

## Rationale and Lessons Learned

- Validating Win2D under `PublishAot=true` first prevents discovering a CsWinRT trimming or DirectWrite ClearType defect after implementing the full control.
- Keeping the blinking caret as a XAML `Rectangle` in Stage 2 removes all idle GPU redraws during the 530 ms blink cycle.

## Exit Action

- **All checks pass**: Lock Win2D in [../architecture/summary.md](../architecture/summary.md) and start [stage-1-core-and-syntax.md](stage-1-core-and-syntax.md).
- **Any check fails**: Remove `Microsoft.Graphics.Win2D`, lock Pooled WinUI `TextBlock`s in [../architecture/summary.md](../architecture/summary.md), and start [stage-1-core-and-syntax.md](stage-1-core-and-syntax.md).
