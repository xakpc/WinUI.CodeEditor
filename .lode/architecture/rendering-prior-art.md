# Rendering and Stability Prior Art

Rendering, virtualization, and stability lessons from three WinUI 3 codebases: Karve, Verdict, and `CodeEditorControl-WinUI`.

Related: [summary.md](summary.md), [../practices.md](../practices.md), [../winui3-practices.md](../winui3-practices.md).

## Comparison of Prior Approaches

| Dimension | Karve (`KarveEditorControl`) | Verdict (`DiffView`) | `CodeEditorControl-WinUI` (`CodeWriter`) |
|-----------|------------------------------|----------------------|------------------------------------------|
| Surface | `ScrollViewer`, `Canvas`, pooled `TextBlock` | `ScrollViewer`, `ItemsRepeater` | 4 stacked Win2D `CanvasControl`s, manual `ScrollBar` |
| Scrolling | Native WinUI Composition | Native WinUI Composition | Manual `ScrollBar` and `ManipulationDelta` |
| Extra packages | None | None | `Microsoft.Graphics.Win2D` |
| Text rendering | Native XAML ClearType | Native XAML ClearType | DirectWrite ClearType (needs opaque fill) |
| Custom chrome | XAML overlays | XAML overlays | Direct2D primitives in one pass |
| Native AOT | Verified in Store MSIX | ReadyToRun and AOT-safe | Unverified (`{Binding}`, `Optimize=False`) |

## Anti-Patterns to Avoid

```mermaid
flowchart TD
    Bad["CodeWriter Anti-Patterns"]
    Bad --> B1["DrawText per char and new CanvasTextFormat per char"]
    Bad --> B2["new CanvasSolidColorBrush and Lines.ToList inside Draw"]
    Bad --> B3["Full-document string.Join and full snapshots on each keystroke"]
    Bad --> B4["Hardcoded DpiScale = 1.15f and Optimize = False in Release"]
    Bad --> B5["Reflection Binding and public static Current singleton"]
```

## Concrete Rendering Patterns

```csharp
// Win2D line-layout pattern: one cached CanvasTextLayout per visible line.
using var layout = new CanvasTextLayout(creator, visibleSlice, _textFormat, maxWidth, _pitch);
foreach (var token in lineTokens)
{
    var color = _paletteColors[(int)token.Class];
    layout.SetColor(token.Start - hStart, token.Length, color);
    if (token.Class == TokenClass.Comment)
    {
        layout.SetFontStyle(token.Start - hStart, token.Length, FontStyle.Italic);
    }
}
ds.DrawTextLayout(layout, x, y, _defaultTextBrush);
```

```csharp
// Reference-equality slot check (applies to Win2D layout cache and XAML TextBlock pool).
bool slotValid = slot.LineIndex == lineIndex
    && ReferenceEquals(slot.LineText, lineStr)
    && slot.PaletteVersion == _paletteVersion
    && slot.WindowStart == hStart
    && slot.WindowLength == hLen;
```

## Rendering Invariants and Contracts

- **Fixed pitch alignment**: Compute `pitch = Math.Round(FontSize * 1.5)` once per font or DPI change. Apply the same pitch to the text surface and the gutter.
- **Gutter outside horizontal scroll**: Place the gutter in column 0 and the text viewport in column 1. Virtualize the gutter to `[first..last]` visible lines only.
- **Horizontal windowing**: For lines longer than `4096` characters, slice rendering to `[visColStart - 64 .. visColEnd + 64]`. Keep the full line editable in `EditorDocument`.
- **Single-pass line draw (Win2D)**: Create one `CanvasTextLayout` per visible line, cache it by `(lineRef, paletteVersion, fontVersion, hStart, hLen)`, and dispose evicted layouts. Never draw one character at a time.
- **Resource lifecycle (Win2D)**: Create and cache `CanvasSolidColorBrush` and `CanvasTextFormat` objects in `CreateResources` or on theme change. Never allocate brushes inside `Draw`. Clear GPU resources on `Unloaded` and device loss.
- **Opaque ClearType surface**: Fill the text canvas with an opaque background color when using `CanvasTextAntialiasing.ClearType`. Use `CanvasTextAntialiasing.Grayscale` only over transparent surfaces.
- **Minimal canvas count**: Use at most one text and gutter `CanvasControl` plus a XAML `Rectangle` for the caret. Do not stack 4 or 5 viewport swap-chain canvases.

## Rationale and Lessons Learned

- **Karve reference cache**: `EditorDocument` replaces touched strings on every edit. `ReferenceEquals` detects edited or shifted lines in O(1) without comparing string contents.
- **Karve input safety**: Snap cursor moves and hit-testing to grapheme clusters with `StringInfo.GetNextTextElementLength` (512-character lookback cap). Buffer UTF-16 high surrogates in `CharacterReceived` and track `_desiredVisualCol` in tab-expanded columns.
- **Karve scroll and sync**: Coalesce `ViewChanged` with one `_scrollUpdateQueued` flag per frame. Use a 50 ms edge timer for drag selection outside the viewport.
- **Verdict scroll stability**: Set vertical scrollbar visibility to `Visible` and inner host `Margin` to `0` to prevent WinUI layout-cycle crashes near the bottom of large files.
- **Verdict hover rule**: Do not toggle `Visibility` on pointer hover during scroll. Toggle `Opacity` or draw on GPU so hover does not trigger Measure or Arrange passes.
- **Verdict typography**: Bundled Hack v3.003 has no ligatures and includes true bold and italic faces, so `col * charWidth` math stays exact.
- **CodeWriter DPI lesson**: Respect `XamlRoot.RasterizationScale` and pixel-snap coordinates cleanly. Never use a hardcoded `DpiScale` multiplier.
