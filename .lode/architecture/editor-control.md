# Editor Control

See [architecture](summary.md), [text and undo](text-and-undo.md), [syntax](syntax-plugins.md), and [verification](verification.md).

```csharp
var editor = new CodeEditorControl { Language = SyntaxLanguage.CSharp };
editor.LoadText("int value = 3;\r\n");
editor.CaretPosition = new TextPosition(0, 4);
string text = editor.GetText();
```

```mermaid
flowchart LR
    Input --> ApplyUserRangeEdit --> History
    ApplyUserRangeEdit --> CommitEdit
    History --> Restore --> CommitEdit
    CommitEdit --> SyntaxStateCache
    CommitEdit --> Viewport
    CommitEdit --> SyncText
```

## Public Contract

- Use the control in the `Xakpc.WinUI.CodeEditor.Controls` namespace.
- The `Language` property selects a grammar. It hides the inherited language tag. A non-null `Highlighter` takes precedence.
- `DefaultLanguage` selects `SyntaxLanguage.Markdown` for the dependency property and the initial lexer. Keep these values equal. The property callback can stay idle when the host uses the default. Set `Language` to `SyntaxLanguage.Plain` for plain text.
- `LoadText` clears undo and sets the text property from the input. The control does not join all lines on load.
- `TextChanged` reports a change immediately. Read `GetText()` for the current value. The `Text` property updates after 150 ms of inactivity.
- Selection endpoints are UTF-16 positions. The end is exclusive.
- Read-only mode blocks user edits, undo, and redo. Hosts can still load documents.

## Source Files

| File in Controls | Function |
|---|---|
| CodeEditorControl.xaml | Viewport, pointer canvas, caret and scroll bars |
| CodeEditorControl.cs | Document, history, timers, lifetime and edit path |
| CodeEditorControl.Properties.cs | Dependency properties and events |
| CodeEditorControl.Rendering.cs | Layout cache, theme colors, scroll bounds and selection |
| CodeEditorControl.Input.cs | Keys, text, pointer and drag timer |
| CodeEditorControl.Commands.cs | History, clipboard, indentation and deletion |
| EditorMetrics.cs | Draw and edit durations for the Playground |

## Rendering Rules

One Win2D canvas draws the text, selection and gutter. Each visible slot holds text and number layouts. It also stores a Win2D command list for the text. The list lets Win2D reuse glyph runs during scroll. The dispatcher can prepare two rows in the direction of travel. A slot checks the logical index, string reference, input lexer state and visible range. For lines longer than `TextMetrics.WindowThreshold`, `GetRow` uses `BuiltInSyntaxHighlighter.TokenizeWindow` to emit tokens only for the horizontal window. A theme, font, grammar or device change clears the slots. A change to a block comment can affect a row with the same string reference.

Zero-size XAML theme probes inside `CodeEditorControl.xaml` resolve WinUI 3 system brushes (`SolidBackgroundFillColor*Brush`, `TextFillColor*Brush`, `DividerStrokeColorDefaultBrush`, `SubtleFillColorSecondaryBrush`, `ControlStrokeColorDefaultBrush`, `ControlFillColorDisabledBrush`, and `AccentFillColorSelectedTextBackgroundBrush`) in the control's `ActualTheme`. Host brush overrides in control or application resources take precedence. `ContrastPreview` and system high contrast use `UISettings.UIElementColor`.

The control defaults to an opaque Fluent system surface with ClearType text antialiasing. If a host sets a translucent or transparent `Background` or `CodeEditorBackgroundBrush`, the renderer switches to Grayscale antialiasing and leaves the gutter background transparent unless overridden. The control honors standard `Control` properties (`Background`, `Foreground`, `FontFamily`, `FontSize`, `BorderBrush`, `BorderThickness`, `CornerRadius`, `Padding`), enables system focus visuals with `ControlCornerRadius` and `TextControlBorderThemeThickness`, and applies `TextFillColorDisabledBrush` and `ControlFillColorDisabledBrush` when `IsEnabled` is false. Resolve packaged `ms-appx:///` font URIs to local files under the application directory so unpackaged apps load fonts reliably. The XAML caret blinks every 530 ms without a canvas redraw. The drag timer runs every 50 ms outside the viewport. Unload stops timers, releases pointer capture, removes event handlers from external sources and releases drawing resources. Reload creates a new canvas.

## Scroll Bounds

The editor counts lines by display width. Remove the old widths before an edit or history change. Add the replacement widths in `CommitEdit`. Use the largest key for horizontal scroll. This keeps the range correct when the longest line becomes shorter. Reset all counts after a tab size change. `UpdateBounds` caches its layout inputs (`LineCount`, widest column count, viewport size, metrics, and gutter toggle) and skips XAML `ScrollBar` updates when unchanged. `CommitEdit` coalesces bounds updates, caret visibility checks, and canvas invalidation to one repaint per edit, and `ScheduleSync` tracks the last edit timestamp so rapid bursts avoid restarting the debounce timer on every keystroke.

The vertical and horizontal scroll bars overlay the viewport edges with `IndicatorMode="MouseIndicator"`. Each scroll bar stays collapsed until its content exceeds the viewport. The horizontal bar starts after the gutter, and both bars leave a 12 DIP corner gap when shown together.
