using Xakpc.WinUI.CodeEditor.Core;

namespace Xakpc.WinUI.CodeEditor.Controls;

public sealed partial class CodeEditorControl
{
    /// <summary>
    /// Finds plain text in document order. Matches do not overlap. The text can contain line breaks, and each
    /// break matches LF and CRLF. The positions are valid until the next edit.
    /// </summary>
    /// <param name="text">Text to find. Empty text has no matches.</param>
    /// <param name="options">Case and word rules.</param>
    /// <param name="maxCount">Stops the search after this number of matches.</param>
    public IReadOnlyList<TextRange> FindAll(string text, FindOptions options = FindOptions.None, int maxCount = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCount);
        return TextSearch.FindAll(_doc.Lines, text, options, maxCount);
    }

    /// <summary>
    /// Selects a range and scrolls the shortest distance that shows it. If the range does not fit, the caret stays
    /// visible. The selection grows to include complete characters. This method does not move keyboard focus.
    /// </summary>
    /// <param name="anchor">The fixed end of the selection.</param>
    /// <param name="caret">The end that moves when the user extends the selection.</param>
    public void Select(TextPosition anchor, TextPosition caret)
    {
        anchor = _doc.Clamp(anchor);
        caret = _doc.Clamp(caret);
        bool empty = anchor == caret, forward = anchor < caret;
        anchor = SnapToCharacter(anchor, up: !empty && !forward);
        caret = SnapToCharacter(caret, up: forward);

        SetSelection(anchor, caret);
        if (DeferScroll(RevealSelection)) return;
        RevealSelection();
    }

    private void RevealSelection()
    {
        // Show the caret last. It takes precedence if the range is larger than the viewport.
        RevealPosition(_doc.Anchor);
        RevealPosition(_doc.Caret);
        Repaint();
    }

    private TextPosition SnapToCharacter(TextPosition position, bool up)
    {
        string line = _doc.Lines[position.Line];
        int col = TextMetrics.SnapToGraphemeStart(line, position.Col);
        if (up && col < position.Col) col = TextMetrics.NextGraphemeCol(line, col);
        return new(position.Line, col);
    }
}
