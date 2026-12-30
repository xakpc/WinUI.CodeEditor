# Screen Reader Text and Inline IME

See [Stage 4](stage-4-post-v1-extensions.md), [editor control](../architecture/editor-control.md) and [text navigation](../architecture/text-navigation.md).

## Hard rules

These rules apply to both features. Do not ship a feature that breaks one of them.

- The editor must operate fully without the feature. If the setup fails, keep the current input path and do not show an error.
- Inline IME operates only on Windows 11. Check for support at run time. On other systems, do not create an IME context.
- Without a UI Automation client, an edit or a caret movement must do no text export and no range work.
- Without an active composition, the IME must not add work to a draw.
- An exception must not go from a UI Automation or IME callback into the framework.
- The desktop performance limits in [verification](../architecture/verification.md) stay the same.

```mermaid
flowchart LR
    Keys[CharacterReceived and keys] --> Editor[Editor core]
    Peer[UI Automation peer] --> Navigator[TextNavigator] --> Editor
    Ime[IME adapter, Windows 11] -.->|optional| Editor
```

## Screen reader

The editor exposes text, caret, selection and events. See [accessibility](../architecture/accessibility.md). The providers operate in Native AOT with an external UI Automation client.

Remaining checks: use Narrator for typing, caret movement, selection, word wrap and `LineCursor` mode. Examine the app with Accessibility Insights.

## Inline IME

Use `CoreTextEditContext`. Microsoft supports it in desktop apps [only on Windows 11](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/migrate-to-windows-app-sdk/what-is-supported). A hidden `TextBox` takes focus from the editor. A direct TSF text store needs a large COM surface.

Make a temporary test app before the implementation. Use Microsoft Pinyin and a Japanese IME, in packaged and unpackaged builds. The test must answer these questions:

- Does the candidate window appear? [WinUI issue 12554](https://github.com/microsoft/microsoft-ui-xaml/issues/12554) reports that it does not appear for a `TextBox` in unpackaged apps on Windows build 26300.
- Does one key press arrive through `CharacterReceived` and also through the IME context?
- Does `PreviewKeyDown` receive Enter, Backspace or arrow keys that the IME uses?
- Do dead keys and the emoji panel operate correctly?

Proposed design, not yet approved:

- Put the composition text in the document as a provisional edit. Use `EditTransaction` with separate internal state. Hold the host events until the commit. The result is one undo entry. `GetText()` can return provisional text for a short time.
- Give the IME only the logical line that contains the caret.

```csharp
// Sketch. A null adapter keeps the current input path.
_ime = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? TryCreateImeAdapter() : null;
```
