using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Windows.Foundation;

namespace Xakpc.WinUI.CodeEditor.Controls;

/// <summary>UI Automation peer that exposes the text, caret and selection of a <see cref="CodeEditorControl"/>.</summary>
public sealed partial class CodeEditorAutomationPeer : FrameworkElementAutomationPeer, ITextProvider2, IValueProvider
{
    private readonly CodeEditorControl _editor;

    /// <summary>Creates an automation peer for <paramref name="owner"/>.</summary>
    public CodeEditorAutomationPeer(CodeEditorControl owner) : base(owner)
    {
        _editor = owner;
    }

    /// <inheritdoc/>
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Edit;

    /// <inheritdoc/>
    protected override string GetClassNameCore() => nameof(CodeEditorControl);

    /// <inheritdoc/>
    protected override bool IsKeyboardFocusableCore() => true;

    /// <inheritdoc/>
    protected override object? GetPatternCore(PatternInterface patternInterface) => patternInterface switch
    {
        PatternInterface.Text or PatternInterface.Text2 or PatternInterface.Value => this,
        _ => base.GetPatternCore(patternInterface)
    };

    internal IRawElementProviderSimple Provider => ProviderFromPeer(this);

    ITextRangeProvider ITextProvider.DocumentRange => new EditorTextRange(_editor, this, default, _editor.DocumentEnd);

    SupportedTextSelection ITextProvider.SupportedTextSelection => SupportedTextSelection.Single;

    ITextRangeProvider[] ITextProvider.GetSelection() =>
        [new EditorTextRange(_editor, this, _editor.SelectionStart, _editor.SelectionEnd)];

    ITextRangeProvider[] ITextProvider.GetVisibleRanges()
    {
        var (start, end) = _editor.GetVisibleTextRange();
        return [new EditorTextRange(_editor, this, start, end)];
    }

    ITextRangeProvider ITextProvider.RangeFromPoint(Point screenLocation)
    {
        var position = _editor.PositionFromScreen(screenLocation);
        return new EditorTextRange(_editor, this, position, position);
    }

    // A View Zone or gutter widget maps to the text beside it.
    ITextRangeProvider ITextProvider.RangeFromChild(IRawElementProviderSimple childElement)
    {
        var position = PeerFromProvider(childElement) is FrameworkElementAutomationPeer child
            ? _editor.PositionFromChild(child.Owner)
            : _editor.CaretPosition;
        return new EditorTextRange(_editor, this, position, position);
    }

    ITextRangeProvider ITextProvider2.GetCaretRange(out bool isActive)
    {
        isActive = _editor.HasTextFocus;
        var caret = _editor.CaretPosition;
        return new EditorTextRange(_editor, this, caret, caret);
    }

    // The editor does not expose annotation elements.
    ITextRangeProvider ITextProvider2.RangeFromAnnotation(IRawElementProviderSimple annotationElement) =>
        ((ITextProvider)this).RangeFromChild(annotationElement);

    bool IValueProvider.IsReadOnly => _editor.IsReadOnly || _editor.IsInputLocked;

    string IValueProvider.Value => _editor.GetAutomationValue();

    void IValueProvider.SetValue(string value) => _editor.SetAutomationValue(value);
}
