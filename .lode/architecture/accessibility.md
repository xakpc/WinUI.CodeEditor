# Accessibility

The editor exposes its text to screen readers through UI Automation. See [editor control](editor-control.md), [text navigation](text-navigation.md) and [verification](verification.md).

```csharp
var peer = FrameworkElementAutomationPeer.CreatePeerForElement(editor);
var text = (ITextProvider2)peer.GetPattern(PatternInterface.Text2);
var word = text.GetCaretRange(out bool isActive);
word.ExpandToEnclosingUnit(TextUnit.Word);
```

```mermaid
flowchart LR
    Client[Screen reader] --> Peer[CodeEditorAutomationPeer]
    Peer --> Range[EditorTextRange] --> TextNavigator --> Document[EditorDocument]
    Edit[CommitEdit, LoadText, NotifySelection] --> Notify[NotifyAutomation] -->|one queued event| Client
```

## Files

| File in Controls | Function |
|---|---|
| CodeEditorAutomationPeer.cs | `Edit` element with the Text, Text2 and Value patterns |
| EditorTextRange.cs | Text range that clamps its endpoints at each use |
| CodeEditorControl.Automation.cs | Geometry, selection, value and events |

## Contracts

- `NotifyAutomation` returns immediately until a client asks for the peer. It then checks `ListenerExists`. It sends one text event and one selection event for each burst at low dispatcher priority.
- In `LineCursor` mode, an active View Zone sends a notification and no selection event. The notification has the `AutomationProperties.Name` of the zone element. Without a name, it has the visible `TextBlock` text. A move back to the line sends a selection event, also if the caret did not change.
- A client can keep a range after an edit. The range stays safe, but it can refer to different text.
- `GetBoundingRectangles` returns screen pixels for visible rows only. `XamlRoot.CoordinateConverter` does the conversion.
- `GetAttributeValue` returns null for an unsupported attribute. WinUI converts null to the reserved "not supported" value. `DependencyProperty.UnsetValue` does not do this.
- `SetValue` is one user edit with undo. In read-only mode or with `IsInputLocked`, it does nothing. Selection from a client also does nothing while `IsInputLocked` is true.
- The editor has one selection. `AddToSelection` operates only if there is no selection. `RemoveFromSelection` does nothing.
- The theme probes use `AccessibilityView="Raw"`. Without this value, a reader finds four empty text elements.
- The host must set `AutomationProperties.Name`.

## Limits

- A zone that is not live when the event is sent has no announcement.
- Syntax colors and decorations are not exposed as text attributes.
