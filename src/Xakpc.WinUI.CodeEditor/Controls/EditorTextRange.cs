using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Automation.Text;
using Xakpc.WinUI.CodeEditor.Core;

namespace Xakpc.WinUI.CodeEditor.Controls;

/// <summary>
/// A UI Automation text range. Clients can keep a range after an edit, so each use clamps the endpoints.
/// WinUI calls the providers on the UI thread.
/// </summary>
internal sealed partial class EditorTextRange(
    CodeEditorControl editor, CodeEditorAutomationPeer peer, TextPosition start, TextPosition end) : ITextRangeProvider
{
    private const int IsReadOnlyAttribute = 40015; // UIA_IsReadOnlyAttributeId

    private TextPosition _start = start, _end = end;

    private static NavigationUnit Map(TextUnit unit) => unit switch
    {
        TextUnit.Character => NavigationUnit.Character,
        TextUnit.Word => NavigationUnit.Word,
        TextUnit.Line => NavigationUnit.Line,
        TextUnit.Paragraph => NavigationUnit.Paragraph,
        // Pages and formats are not exposed. UI Automation then uses the next larger unit.
        _ => NavigationUnit.Document
    };

    public ITextRangeProvider Clone() => new EditorTextRange(editor, peer, _start, _end);

    public bool Compare(ITextRangeProvider textRangeProvider) =>
        textRangeProvider is EditorTextRange other && other._start == _start && other._end == _end;

    public int CompareEndpoints(TextPatternRangeEndpoint endpoint, ITextRangeProvider textRangeProvider,
        TextPatternRangeEndpoint targetEndpoint) =>
        textRangeProvider is EditorTextRange other ? Get(endpoint).CompareTo(other.Get(targetEndpoint)) : 0;

    public void ExpandToEnclosingUnit(TextUnit unit) =>
        (_start, _end) = editor.Navigator.Expand(_start, Map(unit));

    public ITextRangeProvider? FindAttribute(int attributeId, object value, bool backward) =>
        attributeId == IsReadOnlyAttribute && value is bool expected && expected == editor.IsReadOnly ? Clone() : null;

    public ITextRangeProvider? FindText(string text, bool backward, bool ignoreCase) =>
        editor.Navigator.Find(_start, _end, text ?? string.Empty, backward, ignoreCase) is var (first, last)
            ? new EditorTextRange(editor, peer, first, last)
            : null;

    public object? GetAttributeValue(int attributeId) =>
        attributeId == IsReadOnlyAttribute ? editor.IsReadOnly : null;

    public void GetBoundingRectangles(out double[] returnValue) =>
        returnValue = editor.GetScreenRectangles(_start, _end);

    public IRawElementProviderSimple GetEnclosingElement() => peer.Provider;

    public string GetText(int maxLength) => editor.Navigator.GetText(_start, _end, maxLength);

    public int Move(TextUnit unit, int count)
    {
        (_start, _end, int moved) = editor.Navigator.MoveRange(_start, _end, Map(unit), count);
        return moved;
    }

    public int MoveEndpointByUnit(TextPatternRangeEndpoint endpoint, TextUnit unit, int count)
    {
        var (position, moved) = editor.Navigator.Move(Get(endpoint), Map(unit), count);
        Set(endpoint, position);
        return moved;
    }

    public void MoveEndpointByRange(TextPatternRangeEndpoint endpoint, ITextRangeProvider textRangeProvider,
        TextPatternRangeEndpoint targetEndpoint)
    {
        if (textRangeProvider is EditorTextRange other) Set(endpoint, other.Get(targetEndpoint));
    }

    public void Select() => editor.SelectFromAutomation(_start, _end);

    // The editor has one selection. Extend it only when there is nothing to replace.
    public void AddToSelection()
    {
        if (!editor.HasSelection) Select();
    }

    public void RemoveFromSelection()
    {
    }

    public void ScrollIntoView(bool alignToTop) => editor.ScrollFromAutomation(alignToTop ? _start : _end, alignToTop);

    public IRawElementProviderSimple[] GetChildren() => [];

    private TextPosition Get(TextPatternRangeEndpoint endpoint) =>
        endpoint == TextPatternRangeEndpoint.Start ? _start : _end;

    // An endpoint that crosses the other one moves both.
    private void Set(TextPatternRangeEndpoint endpoint, TextPosition position)
    {
        if (endpoint == TextPatternRangeEndpoint.Start)
        {
            _start = position;
            if (_end < position) _end = position;
        }
        else
        {
            _end = position;
            if (_start > position) _start = position;
        }
    }
}
