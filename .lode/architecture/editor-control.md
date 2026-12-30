# Editor Control

See [architecture](summary.md), [text and undo](text-and-undo.md), [syntax](syntax-plugins.md), and [verification](verification.md).

```csharp
var editor = new CodeEditorControl();
editor.LoadText("int value = 3;\r\n", SyntaxLanguage.CSharp);
editor.CaretPosition = new TextPosition(0, 4);
string text = editor.GetText();
```

```mermaid
flowchart LR
    Input --> ApplyUserRangeEdit --> ApplyRangeEdit
    ReplaceRange --> ApplyRangeEdit
    ApplyRangeEdit --> History
    ApplyRangeEdit --> EditTransaction --> History
    ApplyRangeEdit --> CommitEdit
    History --> Restore --> CommitEdit
    CommitEdit --> SyntaxStateCache
    CommitEdit --> Viewport
    CommitEdit --> SyncText
```

## Public Contract

- Use the control in the `Xakpc.WinUI.CodeEditor.Controls` namespace.
- The `Language` property selects a grammar. It hides the inherited language tag. A non-null `Highlighter` takes precedence.
- `DefaultLanguage` selects `SyntaxLanguage.Markdown` for the dependency property and the initial lexer. Keep these values equal. The property callback can stay idle when the host uses the default. Set `Language` to `SyntaxLanguage.Plain` for plain text.
- `LoadText(text, language)` sets `Language` before it calls `LoadText(text)`. The call with one argument keeps the current grammar. Both calls clear undo and set the text property from the input. The control does not join all lines on load.
- To change only the syntax colors and styles, set `Language`. This operation keeps the text and undo history.
- `TextChanged` reports a change immediately. Read `GetText()` for the current value. The `Text` property updates after 150 ms of inactivity.
- Selection endpoints are UTF-16 positions. The end is exclusive.
- Read-only mode blocks user edits, undo, and redo. Hosts can still load documents.

- The document, history, projection, wrap and cursor canvas types are internal. `TextMetrics`, `TextPosition` and the types in `Extensions` and `Syntax` are public. Make a type public only if a host needs it.
- `GetOffset` and `GetPosition` use flat UTF-16 offsets. Each line separator counts as one character, also for CRLF.
- `CopyLineWithoutSelection` is true by default. If it is false, `CanCopy` and `CanCut` need a selection.

## Host navigation

`CodeEditorControl.Navigation.cs` contains the scroll position, the zone cursor and the key preview. Karve and Verdict need these contracts.

```csharp
double offset = editor.VerticalOffset;
editor.LoadText(rebuiltDiff);
AddViewZones(editor);
editor.ScrollToVerticalOffset(offset);
```

- `LoadText` clears the zones and moves to the top. A host restores the offset after it adds the zones.
- `ScrollToLine` and `ScrollToViewZone` put the target at the top or center. `RevealLine` and `RevealViewZone` move the shortest distance. Before layout, the control keeps only the last scroll request.
- The first measurement of a zone can be larger than the estimate. `RevealViewZone` reveals the zone again after this measurement.
- `ViewChanged` reports a change of an offset, a scroll range or the viewport height. The control compares the values, thus one change sends one event.
- `ViewZone.Order` sorts zones with the same anchor and line. Equal values keep the insertion order.
- In `LineCursor` mode, Up, Down and clicks stop on zones with `IsCursorStop`. `LayoutProjection.MoveCursor` calculates the next stop. `ActiveViewZone` can hold a zone that is not a stop. The caret then has the anchor line and column zero.
- A click activates a zone but does not scroll. A scroll during the press can move the button away from the pointer.
- An edit, a load, a selection change or the removal of the zone moves the cursor back to a line. `LineCursorChanged` also reports changes between zones.
- `PreviewEditorKeyDown` occurs before the editor commands, also when `IsInputLocked` is true. `Handled` consumes the key. `PassThrough` keeps the key for the page. Both stop the character input for that key. A handler on the inherited `PreviewKeyDown` event of the control runs after the editor.
- `ShowCaretWhenInputLocked` shows the caret during animated edits.

## Hover and gutter focus

```csharp
editor.HoverRequested += (_, e) =>
{
    var (start, end) = TextMetrics.GetWordRange(e.LineText, e.Position.Col);
    e.Range = (new(e.Position.Line, start), new(e.Position.Line, end));
    e.Content = new TextBlock { Text = e.LineText[start..end] };
};
```

- `EditorHoverEventArgs.Range` is optional. While the pointer stays in the range, the editor keeps the hover and sends no new request. The two edges are in the range, because a hit test rounds to the nearest column. The card starts at `Range.Start`.
- The range also applies if `Content` is null. A host that shows its own card gets the same behavior.
- If the pointer returns to the range before the delay ends, `ScheduleHover` removes the pending request.
- `GutterWidgetLayer` sets `AllowFocusOnInteraction` to false, and its widgets inherit the value. A click thus keeps focus in the editor. `PressGutterWidget` moves focus to the editor if a different element had it.
- If the editor handles a press, it also handles the release of the same pointer. If the release stays unhandled, the root `ScrollViewer` of WinUI takes the focus from the editor. This rule includes gutter marker clicks and presses that a `PreviewPositionPressed` handler consumes. A right-button release stays unhandled for the context menu.
- A host sets `AllowFocusOnInteraction` to true on a widget that needs focus. The Tab key can always move focus to a widget. The editor ignores keys while a child widget has focus.
- A `LineNumberGutterLane` without a provider reserves two digits, the same as the default gutter. `ILineNumberProvider.MinDigits` replaces this value.

## Transactions

`BeginEditTransaction` starts an [edit journal](text-and-undo.md) and stops the text timer. All replacements in the transaction update the view. The journal includes replacements with `recordUndo: false`. Undo and redo are unavailable during the transaction. Commit makes one undo entry if the text changed. It updates the text property and sends one `DocumentChanged` event with the old range and the net change in line count. A load cancels the transaction.

```csharp
editor.LoadText("A\r\nBC");
editor.BeginEditTransaction();
editor.ReplaceRange(new(1, 0), new(1, 1), "X");
editor.CommitEditTransaction();
editor.Undo();
// The result is "A\r\nBC".
```

`GetText()` stores an export of a pending edit for the next property update. An edit, a load or a change to the line ending removes this copy. The control releases its reference when it updates the property.

## Source Files

| File in Controls | Function |
|---|---|
| CodeEditorControl.xaml | Viewport, pointer canvas, caret, gutter widget layer, view zone layer, hover host, and scroll bars |
| CodeEditorControl.cs | Document, history, projection, timers, lifetime, transactions, and edit path |
| CodeEditorControl.Properties.cs | Dependency properties, line accessors, and events |
| CodeEditorControl.Rendering.cs | Fast-path and wrapped layout cache, decorations, theme colors, scroll bounds, and selection |
| CodeEditorControl.Extensions.cs | Line and range decorations, composable gutter lanes, widget pools, and hover card |
| CodeEditorControl.ViewZones.cs | Interstitial XAML View Zone virtualization, coalesced height commits, and focus isolation |
| CodeEditorControl.Navigation.cs | Scroll position, offsets, zone cursor, key preview, and host options |
| CodeEditorControl.Search.cs | `FindAll`, `Select` and range reveal, see [search](search.md) |
| CodeEditorControl.Input.cs | Keys, text, pointer, hit-test, hover, line-cursor navigation, and drag timer |
| CodeEditorControl.Commands.cs | History, public clipboard commands (`Cut`, `Copy`, `Paste`, `BeforePaste`), indentation, and deletion |
| CodeEditorControl.ContextMenu.cs | Extensible right-click and keyboard (`Shift+F10`) `MenuFlyout` with ordered groups and gutter routing |
| CodeEditorAutomationPeer.cs, EditorTextRange.cs, CodeEditorControl.Automation.cs | Screen reader text, see [accessibility](accessibility.md) |
| EditorMetrics.cs | Draw and edit durations for the Playground |

## Extension Seams

- **Decorations**: `SetLineDecoration` draws full-line tints, gutter-only tints, and left accent stripes. `SetRangeDecorations` draws highlights, underlines, wavy squiggles, and foreground overrides without mutating document text.
- **Composable Gutter Lanes**: `SetGutterLanes` arranges `LineNumberGutterLane` (with optional `ILineNumberProvider` for dual diff columns), `MarkerGutterLane` (GPU glyphs with click events), and `WidgetGutterLane` (pooled XAML controls or lazy `ShowOnlyOnHover` buttons that toggle `Opacity` and `IsHitTestVisible` without layout churn).
- **Word Wrap and View Zones**: `LayoutProjection` runs in O(1) fast-path mode when `WordWrap == false` and no View Zones exist. When `WordWrap == true`, `WordWrapMetrics` slices lines into fixed-pitch sub-rows cached per `(line, subRow)`. `AddViewZone` anchors interstitial XAML blocks before or after lines in `ViewZoneLayer`. `SizeChanged` height changes commit asynchronously via one coalesced `DispatcherQueue.TryEnqueue` call with scroll anchoring to prevent `LayoutCycleException`. `KeepAlive` zones collapse in place instead of detaching and re-parenting `TextBox` trees, and `RemoveViewZone` / `InvalidateViewZone` defer XAML child removal or swap by one dispatcher tick (moving focus back to the editor first) so WinUI finishes unwinding `Button.Click` and text services cleanly. View Zone width reserves `ScrollBarThickness` unconditionally and reuses cached `RectangleGeometry` clips. `PreviewKeyDown` yields to focused elements inside `ViewZoneLayer` or `GutterWidgetLayer`.
- **Interaction and Transactions**: `SelectionMode = LineCursor` replaces the blinking caret with a full-line cursor and 2 DIP accent bar while keeping copyable drag selection. `HitTestPosition`, `GetPositionBounds`, `HoverRequested`, `PointerPositionMoved`, `PreviewPositionPressed`, `BeforePaste`, `ContextMenuOpening`, `FlushTextSync`, `DocumentChanged`, `GetLine`, deferred `ScrollToLine` / `ScrollToViewZone`, `IsInputLocked`, and `BeginEditTransaction` / `ReplaceRange` / `CommitEditTransaction` support host extensions cleanly. `Viewport` uses `CursorGrid` with cached `IBeam`, `Arrow`, and `Hand` cursors; hover scheduling, dismissal, and hover-widget updates guard against unchanged writes and keep `HoverOverlay` collapsed when idle so pointer movement never triggers layout passes that reset `ProtectedCursor`.
- **Context Menu**: `CodeEditorControl` handles `ContextRequested` for pointer right-click and keyboard (`Shift+F10` / Menu key) when `IsContextMenuEnabled` is true and `ContextFlyout` is null. Requests that originate inside `ViewZoneLayer`, `GutterWidgetLayer`, scroll bars, or view-zone empty space pass through untouched. On the text surface, a click inside an active selection preserves the selection; a click outside moves the caret (or active line in `LineCursor` mode). Built-in items populate ordered groups (`EditorContextMenuGroups.History`, `.Clipboard`, `.Selection`) with well-known IDs (`EditorContextMenuIds`): `Undo`, `Redo`, `Cut`, `Copy`, `Paste`, and `Select All`. When `IsReadOnly` is true, editing items (`Undo`, `Redo`, `Cut`, `Paste`) are hidden. `Cut` and `Copy` stay enabled with an empty selection to cut or copy the current line. A gutter right-click leaves selection unchanged, starts with an empty item list (`IsInGutter = true`), and opens no flyout if the host adds no items. Hosts subscribe to `ContextMenuOpening` to add any `MenuFlyoutItemBase` into ordered groups, inspect or remove items by ID, remove groups, clear items, or cancel the menu. `ContextMenuModel<TItem>` sorts groups stably and inserts one separator between each pair of non-empty visible groups with no leading, trailing, or duplicate dividers. Unload, `LoadText`, and `IsInputLocked` close any active flyout.

## Rendering Rules

One Win2D canvas draws the text, selection and gutter. Each visible slot holds text and number layouts. It also stores a Win2D command list for the text. The list lets Win2D reuse glyph runs during scroll. The dispatcher can prepare two rows in the direction of travel. A slot checks the logical index, string reference, input lexer state and visible range. For lines longer than `TextMetrics.WindowThreshold`, `GetRow` uses `BuiltInSyntaxHighlighter.TokenizeWindow` to emit tokens only for the horizontal window. A theme, font, grammar or device change clears the slots. A change to a block comment can affect a row with the same string reference. Custom line-number layouts, marker formats, and marker layouts stay cached across frames (`TrimGutterDrawCachesBeforeDraw` / `DisposeGutterDrawCaches`), and squiggles use `ds.DrawLine` segments; never allocate and immediately dispose Win2D resources while `CanvasDrawingSession` is active.

Zero-size XAML theme probes inside `CodeEditorControl.xaml` resolve WinUI 3 system brushes (`SolidBackgroundFillColor*Brush`, `TextFillColor*Brush`, `DividerStrokeColorDefaultBrush`, `SubtleFillColorSecondaryBrush`, `ControlStrokeColorDefaultBrush`, `ControlFillColorDisabledBrush`, and `AccentFillColorSelectedTextBackgroundBrush`) in the control's `ActualTheme`. Host brush overrides in control or application resources take precedence. `ContrastPreview` and system high contrast use `UISettings.UIElementColor`.

The control defaults to an opaque Fluent system surface with ClearType text antialiasing. If a host sets a translucent or transparent `Background` or `CodeEditorBackgroundBrush`, the renderer switches to Grayscale antialiasing and leaves the gutter background transparent unless overridden. The control honors standard `Control` properties (`Background`, `Foreground`, `FontFamily`, `FontSize`, `BorderBrush`, `BorderThickness`, `CornerRadius`, `Padding`), enables system focus visuals with `ControlCornerRadius` and `TextControlBorderThemeThickness`, and applies `TextFillColorDisabledBrush` and `ControlFillColorDisabledBrush` when `IsEnabled` is false. Resolve packaged `ms-appx:///` font URIs to local files under the application directory so unpackaged apps load fonts reliably. `ResolveFontFamily` reads a list such as `ms-appx:///Fonts/My.ttf#My, Cascadia Mono, Consolas` from left to right and gives Win2D the first font that is available. Do not give a list to Win2D: it shows Segoe UI without an error. If no font in the list is available, the editor uses the included Hack font. The XAML caret blinks every 530 ms without a canvas redraw. The drag timer runs every 50 ms outside the viewport. Unload stops timers, releases pointer capture, removes event handlers from external sources and releases drawing resources. Reload creates a new canvas.

## Scroll Bounds

The editor counts lines by display width. It removes the old widths before an edit or a history change. It uses the largest key for horizontal scroll. A tab size change resets the counts.

Add widths and update wrap counts only through `oldEnd + delta`. A negative delta moves the end towards the start. A larger range counts some unchanged lines twice. Test a line join followed by a change to the longest remaining line.

`CommitEdit` restores width counts before callbacks. `UpdateBounds` skips scroll bar updates if the inputs are the same on an unwrapped edit with the default gutter. A custom gutter can use the edited text to update a widget. Wrapped edits can change the height without a change to the number of lines. Both cases require a bounds update. `ScheduleSync` uses the last edit time to avoid a timer restart for each keystroke.

The vertical and horizontal scroll bars overlay the viewport edges with `IndicatorMode="MouseIndicator"`. Each scroll bar stays collapsed until its content exceeds the viewport. The horizontal bar starts after the gutter, and both bars leave a 12 DIP corner gap when shown together.

## Wrapped Rows

`PrepareSlices` reuses the last slice list for the same line string, column limit and tab size. Drawing, caret placement, hit tests and keyboard navigation use this list. `WordWrapMetrics` uses one row if the UTF-16 length fits and the line has no tab. For printable ASCII without spaces, it calculates breaks at the column limit. Other inputs use the text element and tab rules.

`Draw` calculates the first and last visible sub-row from the pitch. On the first layout miss for a logical line it prepares tokens through the end of the last visible row. Other misses on that line reuse these tokens. A built-in grammar uses a window above `TextMetrics.WindowThreshold`. A custom highlighter receives the full logical line and input state.

The cache uses the logical line and sub-row as the key. Before drawing, `TrimWrappedLayouts` removes rows with an old line string or more than four rows outside the viewport. Distance in logical lines alone cannot limit memory for a single long line.

## Range Decorations

Highlights and squiggles are overlays. Changes to them require a draw. Only foreground colors and underlines affect the recorded glyphs. Each named layer keeps its own marks, see [search](search.md). `RebuildRangeDecorations` joins the layers and keeps the style list for each unchanged line. A row checks this list by reference. Removal of the last style on a line also causes a layout miss.
