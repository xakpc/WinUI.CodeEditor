using System.Text;

namespace Xakpc.WinUI.CodeEditor.Core;

/// <summary>A unit of text that an assistive technology can read or move by.</summary>
internal enum NavigationUnit
{
    /// <summary>One text element or one line break.</summary>
    Character,
    /// <summary>One word or punctuation run with the whitespace after it.</summary>
    Word,
    /// <summary>One visible row. Without word wrap this is a logical line.</summary>
    Line,
    /// <summary>One logical line.</summary>
    Paragraph,
    /// <summary>The complete document.</summary>
    Document
}

/// <summary>
/// Read-only text range operations for UI Automation. Units are contiguous: each unit ends where the
/// next one starts, and a line break belongs to the line that it ends.
/// </summary>
internal sealed class TextNavigator(EditorDocument document)
{
    private readonly List<WrapSlice> _slices = [];
    private string? _slicedLine;
    private int _slicedColumns, _slicedTabSize;

    /// <summary>Wrap width in display columns, or zero without word wrap.</summary>
    public int WrapColumns { get; set; }

    /// <summary>Tab width in display columns.</summary>
    public int TabSize { get; set; } = 4;

    /// <summary>Returns the unit that contains a position. At the document end, a character or word is empty.</summary>
    public (TextPosition Start, TextPosition End) Expand(TextPosition position, NavigationUnit unit)
    {
        position = document.Clamp(position);
        int index = position.Line, col = position.Col;
        string line = document.Lines[index];
        switch (unit)
        {
            case NavigationUnit.Document:
                return (default, document.EndPosition());
            case NavigationUnit.Line when WrapColumns > 0:
                PrepareSlices(line);
                int row = WordWrapMetrics.FindSubRow(_slices, col).SubRow;
                var slice = _slices[row];
                return (new(index, slice.Start),
                    row == _slices.Count - 1 ? AfterLine(index) : new(index, slice.Start + slice.Length));
            case NavigationUnit.Line:
            case NavigationUnit.Paragraph:
                return (new(index, 0), AfterLine(index));
        }

        if (col == line.Length) return (position, AfterLine(index));
        if (unit == NavigationUnit.Character)
        {
            col = TextMetrics.SnapToGraphemeStart(line, col);
            return (new(index, col), new(index, TextMetrics.NextGraphemeCol(line, col)));
        }

        int start = TextMetrics.GetWordRange(line, col).Start;
        if (start > 0 && char.IsWhiteSpace(line[start])) start = TextMetrics.PrevWordCol(line, start);
        return (new(index, start), new(index, TextMetrics.NextWordCol(line, start)));
    }

    /// <summary>Moves a position over unit boundaries. Returns the signed number of boundaries crossed.</summary>
    public (TextPosition Position, int Moved) Move(TextPosition position, NavigationUnit unit, int count)
    {
        position = document.Clamp(position);
        int moved = 0;
        while (moved < count)
        {
            // Clients pass very large counts to find the document end. Skip complete lines.
            int skipped = SkipLines(ref position, unit, count - moved);
            if (skipped > 0)
            {
                moved += skipped;
                continue;
            }
            var next = Expand(position, unit).End;
            if (next <= position) break;
            position = next;
            moved++;
        }
        while (moved > count)
        {
            var previous = Previous(position, unit);
            if (previous >= position) break;
            position = previous;
            moved--;
        }
        return (position, moved);
    }

    /// <summary>Moves a range. A nonempty range becomes the target unit, and an empty range stays empty.</summary>
    public (TextPosition Start, TextPosition End, int Moved) MoveRange(
        TextPosition start, TextPosition end, NavigationUnit unit, int count)
    {
        start = document.Clamp(start);
        end = document.Clamp(end);
        if (count == 0) return (start, end, 0);
        if (start == end)
        {
            var (caret, steps) = Move(start, unit, count);
            return (caret, caret, steps);
        }

        var (target, moved) = Move(Expand(start, unit).Start, unit, count);
        // The document end starts a unit only when the last line is empty. Otherwise a client
        // that reads until Move returns zero would stay on the last unit forever.
        if (moved > 0 && target == document.EndPosition() &&
            !(unit is NavigationUnit.Line or NavigationUnit.Paragraph && target.Col == 0))
        {
            target = Previous(target, unit);
            moved--;
        }
        if (moved == 0) return (start, end, 0);
        var range = Expand(target, unit);
        return (range.Start, range.End, moved);
    }

    /// <summary>Returns LF-separated text. A negative limit means no limit.</summary>
    public string GetText(TextPosition start, TextPosition end, int maxLength = -1)
    {
        start = document.Clamp(start);
        end = document.Clamp(end);
        if (maxLength < 0) return start < end ? document.GetTextInRange(start, end) : string.Empty;

        // Stop at the limit. Do not export the complete range first.
        var text = new StringBuilder();
        for (int i = start.Line; i <= end.Line && text.Length < maxLength; i++)
        {
            string line = document.Lines[i];
            int from = i == start.Line ? start.Col : 0;
            int to = i == end.Line ? end.Col : line.Length;
            if (to > from) text.Append(line.AsSpan(from, Math.Min(to - from, maxLength - text.Length)));
            if (i < end.Line && text.Length < maxLength) text.Append('\n');
        }
        return text.ToString();
    }

    /// <summary>Finds the first or last match in a range.</summary>
    public (TextPosition Start, TextPosition End)? Find(
        TextPosition start, TextPosition end, string text, bool backward, bool ignoreCase)
    {
        start = document.Clamp(start);
        end = document.Clamp(end);
        text = EditorDocument.Normalize(text);
        if (text.Length == 0 || start >= end) return null;
        var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        if (text.Contains('\n'))
        {
            string range = document.GetTextInRange(start, end);
            int match = backward ? range.LastIndexOf(text, comparison) : range.IndexOf(text, comparison);
            if (match < 0) return null;
            int offset = document.OffsetOf(start) + match;
            return (document.PositionAt(offset), document.PositionAt(offset + text.Length));
        }

        int step = backward ? -1 : 1;
        for (int i = backward ? end.Line : start.Line; i >= start.Line && i <= end.Line; i += step)
        {
            string line = document.Lines[i];
            int from = i == start.Line ? start.Col : 0;
            int to = i == end.Line ? end.Col : line.Length;
            var span = line.AsSpan(from, to - from);
            int match = backward ? span.LastIndexOf(text, comparison) : span.IndexOf(text, comparison);
            if (match >= 0) return (new(i, from + match), new(i, from + match + text.Length));
        }
        return null;
    }

    private TextPosition Previous(TextPosition position, NavigationUnit unit)
    {
        var start = Expand(position, unit).Start;
        if (start < position || position == default) return start;
        return Expand(position.Col > 0
            ? new(position.Line, position.Col - 1)
            : new(position.Line - 1, document.Lines[position.Line - 1].Length), unit).Start;
    }

    private int SkipLines(ref TextPosition position, NavigationUnit unit, int limit)
    {
        if (position.Col != 0) return 0;
        int line = position.Line, last = document.LineCount - 1, moved = 0;
        if (unit == NavigationUnit.Paragraph || (unit == NavigationUnit.Line && WrapColumns <= 0))
        {
            moved = Math.Min(limit, last - line);
            line += moved;
        }
        else if (unit == NavigationUnit.Character)
        {
            // Every ASCII character is one text element.
            while (line < last && document.Lines[line] is var text && text.Length < limit - moved && Ascii.IsValid(text))
            {
                moved += text.Length + 1;
                line++;
            }
        }
        if (moved > 0) position = new(line, 0);
        return moved;
    }

    private TextPosition AfterLine(int line) =>
        line + 1 < document.LineCount ? new(line + 1, 0) : document.EndPosition();

    private void PrepareSlices(string line)
    {
        if (ReferenceEquals(line, _slicedLine) && _slicedColumns == WrapColumns && _slicedTabSize == TabSize) return;
        WordWrapMetrics.ComputeSlices(line, WrapColumns, TabSize, _slices);
        (_slicedLine, _slicedColumns, _slicedTabSize) = (line, WrapColumns, TabSize);
    }
}
