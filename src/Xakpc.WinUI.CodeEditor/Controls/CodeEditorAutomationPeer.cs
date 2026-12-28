using Microsoft.UI.Xaml.Automation.Peers;

namespace Xakpc.WinUI.CodeEditor.Controls;

/// <summary>UI Automation peer exposing <see cref="CodeEditorControl"/> as a focusable Edit element.</summary>
public sealed partial class CodeEditorAutomationPeer : FrameworkElementAutomationPeer
{
    /// <summary>Creates an automation peer for <paramref name="owner"/>.</summary>
    public CodeEditorAutomationPeer(CodeEditorControl owner) : base(owner)
    {
    }

    /// <inheritdoc/>
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Edit;

    /// <inheritdoc/>
    protected override string GetClassNameCore() => nameof(CodeEditorControl);

    /// <inheritdoc/>
    protected override bool IsKeyboardFocusableCore() => true;
}
