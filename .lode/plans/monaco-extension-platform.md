# Monaco-Style Extension Platform Plan

`CodeEditorControl` serves as the shared WinUI 3 base for domain hosts such as `Xakpc.Karve` (`.http` runner) and `Xakpc.Verdict` (code review diff). The library provides generic extension seams only. Domain parsers, HTTP execution, Git logic, and review workflows stay in host applications.

Related: [roadmap.md](roadmap.md), [stage-4-post-v1-extensions.md](stage-4-post-v1-extensions.md), [../architecture/editor-control.md](../architecture/editor-control.md), [../practices.md](../practices.md).

## Layer Stack

```mermaid
flowchart TB
    Root["RootGrid"]
    Root --> Viewport["Viewport"]
    Root --> Scroll["Overlay ScrollBars (Z=4)"]
    Viewport --> Surface["Win2D CanvasControl (Z=0)"]
    Viewport --> Overlay["CursorCanvas + Caret (Z=1)"]
    Viewport --> GutterLayer["GutterWidgetLayer (Z=2, pass-through)"]
    Viewport --> ZoneLayer["ViewZoneLayer (Z=3, pass-through)"]
```

## Concrete Usage

```csharp
var editor = new CodeEditorControl
{
    WordWrap = true,
    SelectionMode = EditorSelectionMode.LineCursor,
    IsReadOnly = true
};
editor.SetLineDecoration(0, new LineDecoration(Background: addedTint, AccentBar: accentColor));
editor.AddViewZone(new ViewZone(ViewZoneAnchor.AfterLine, lineIndex: 0, estimatedHeight: 96,
    createElement: zone => BuildReviewCard(zone)) { AlignToCode = true, KeepAlive = true });
```

## Subsystems and Public Seams

1. **Rich Syntax (`Syntax`)**:
   - Extend `SyntaxToken` with `TokenStyle` (`Bold`, `Italic`, `Underline`) and `byte PaletteSlot` while keeping the 12-byte struct size.
   - Add `ISyntaxPalette` so custom highlighters can supply extra color slots beyond the 12 `TokenClass` roles.
2. **Pure-C# Height Projection and Word Wrap (`Core`)**:
   - `WordWrapMetrics` computes deterministic, grapheme-safe monospace wrap slices per line.
   - `LayoutProjection` maps `lineIndex <-> Y` and `Y -> (lineIndex, subRow)` using a Fenwick tree over line heights and View Zone heights.
   - **Fast-path invariant**: When `WordWrap == false` and `ViewZones.Count == 0`, bypass the Fenwick tree and use `line * pitch` directly in O(1).
3. **Decorations (`Extensions`)**:
   - `LineDecoration` supports full-line background tint, gutter-only tint, and a 2 DIP left accent bar.
   - `RangeDecoration` supports `Highlight`, `Underline`, `Squiggle`, and `Foreground` spans clipped to visible rows.
4. **Composable Gutter Lanes (`Extensions`)**:
   - `ILineNumberProvider` supplies 1 or 2 formatted line-number columns per line (for sequential lines or `[old#][new#]` diff hunks).
   - `MarkerGutterLane` draws GPU glyph markers and handles marker clicks.
   - `WidgetGutterLane` mounts virtualized XAML controls in `GutterWidgetLayer` (persistent buttons or hover-only buttons).
5. **Interstitial View Zones (`Extensions`)**:
   - `ViewZone` anchors `BeforeLine` or `AfterLine` with `AlignToCode`, `KeepAlive`, and `Func<ViewZone, UIElement>`.
   - `ViewZoneLayer` mounts only visible zones plus overscan, positions them with `Canvas.SetTop`, and defers `SizeChanged` height commits through one coalesced `DispatcherQueue.TryEnqueue` call.
   - `PreviewKeyDown` yields to focused child elements inside `ViewZoneLayer` or `GutterWidgetLayer`.
6. **Interaction, Input, and Transactions (`Controls`, `Core`, `Extensions`)**:
   - `EditorSelectionMode`: `Caret` (default) or `LineCursor` (full-line highlight without blinking caret, with copyable drag selection).
   - `HitTestPosition`, `GetPositionBounds`, `HoverRequested` / `HoverDismissed`, `PointerPositionMoved` (cursor override), `PreviewPositionPressed` (cancelable), `BeforePaste` (mutable and cancelable), `FlushTextSync`.
   - `GetLine`, `Lines`, `DocumentChanged` (`FirstLine`, `OldEndLine`, `LineDelta`, `IsWholeDocumentLoad`), deferred `ScrollToLine` and `ScrollToViewZone`, `IsInputLocked`, `ReplaceRange`, and undo transaction batching.
   - `CodeEditorAutomationPeer` exposes `AutomationControlType.Edit` for UI tests.

## Invariants

- Keep `Core/` and `Syntax/` pure C# with no WinUI references so `tests/Editor.Tests.csproj` tests projection, wrap, and lexer behavior headlessly.
- Never mutate `LayoutProjection` or `ScrollBar` bounds synchronously inside `SizeChanged`. Always coalesce height commits on the dispatcher to prevent WinUI `LayoutCycleException`.
- Keep `GutterWidgetLayer` and `ViewZoneLayer` `Background` null so empty space passes pointer input to `Overlay`.
- Keep all public extension APIs Native AOT safe (no reflection, no `RhUnbox2` value-type unboxing).

## Verification Gates

- Portable xUnit tests for `WordWrapMetrics`, `LayoutProjection`, `SyntaxToken`, and programmatic transactions.
- Two Playground demos: **HTTP Runner** (Karve features) and **Code Review Diff** (Verdict features with live resizing `TextBox` composers).
- Release Native AOT build of `Xakpc.WinUI.CodeEditor.Playground` with zero trim errors.
