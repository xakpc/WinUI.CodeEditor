using System.Globalization;
using System.Text;

namespace Xakpc.WinUI.CodeEditor.Core;

/// <summary>Navigation in UTF-16 text and tab-expanded display columns.</summary>
public static class TextMetrics
{
    /// <summary>Lines longer than this use a viewport slice.</summary>
    public const int WindowThreshold = 4096;
    private const int Overscan = 64;

    /// <summary>Returns the start of the containing grapheme or the end of the line.</summary>
    public static int SnapToGraphemeStart(string line, int col) => Snap(line, Math.Clamp(col, 0, line.Length));

    private static int Snap(ReadOnlySpan<char> line, int col)
    {
        if (col == 0 || col == line.Length || (line[col] < 128 && line[col - 1] < 128)) return col;

        // Start at most 512 units back in ordinary text. Do not enter a
        // surrogate pair or lose parity inside a run of regional indicators.
        int start = Math.Max(0, col - 512);
        if (start > 0 && char.IsLowSurrogate(line[start])) start--;
        while (start >= 2 && line[start - 2] == '\ud83c' && line[start - 1] is >= '\udde6' and <= '\uddff')
            start -= 2;
        if (start > 0)
        {
            // A single cluster can exceed the lookback (e.g. a long run of
            // combining marks). Find a safe boundary in that exceptional case.
            int next = start + StringInfo.GetNextTextElementLength(line[start..]);
            if (next >= col) start = 0;
        }
        while (start < col)
        {
            int end = start + StringInfo.GetNextTextElementLength(line[start..]);
            if (end > col) break;
            start = end;
        }
        return start;
    }

    /// <summary>Advances one text element.</summary>
    public static int NextGraphemeCol(string line, int col)
    {
        col = Math.Clamp(col, 0, line.Length);
        return col + StringInfo.GetNextTextElementLength(line.AsSpan(col));
    }

    /// <summary>Moves back one text element.</summary>
    public static int PrevGraphemeCol(string line, int col) => SnapToGraphemeStart(line, Math.Max(0, col - 1));

    /// <summary>Removes a final combining mark separately, preserving emoji sequences.</summary>
    public static int BackspaceGraphemeCol(string line, int col)
    {
        int start = PrevGraphemeCol(line, col);
        if (col <= start || col > line.Length) return start;
        Rune.DecodeLastFromUtf16(line.AsSpan(0, col), out var rune, out int length);
        return Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
            && rune.Value is not (>= 0xfe00 and <= 0xfe0f or >= 0xe0100 and <= 0xe01ef or 0x20e3)
            ? col - length : start;
    }

    private enum Kind { Word, Space, Punctuation }

    private static Kind Classify(string line, int col) =>
        char.IsWhiteSpace(line[col]) ? Kind.Space :
        char.IsLetterOrDigit(line, col) || line[col] == '_' ? Kind.Word : Kind.Punctuation;

    /// <summary>Moves to the start of the preceding word or punctuation run.</summary>
    public static int PrevWordCol(string line, int col)
    {
        while (col > 0 && char.IsWhiteSpace(line[col - 1])) col--;
        if (col == 0) return 0;
        col = PrevGraphemeCol(line, col);
        var kind = Classify(line, col);
        while (col > 0)
        {
            int previous = PrevGraphemeCol(line, col);
            if (Classify(line, previous) != kind) break;
            col = previous;
        }
        return col;
    }

    /// <summary>Moves over the current run and following whitespace.</summary>
    public static int NextWordCol(string line, int col)
    {
        if (col >= line.Length) return line.Length;
        var kind = Classify(line, col);
        while (col < line.Length && Classify(line, col) == kind) col = NextGraphemeCol(line, col);
        while (col < line.Length && char.IsWhiteSpace(line[col])) col = NextGraphemeCol(line, col);
        return col;
    }

    /// <summary>Finds the run under a double click. End is exclusive.</summary>
    public static (int Start, int End) GetWordRange(string line, int col)
    {
        if (line.Length == 0) return (0, 0);
        int start = SnapToGraphemeStart(line, Math.Min(col, line.Length - 1));
        var kind = Classify(line, start);
        int end = start;
        while (start > 0)
        {
            int previous = PrevGraphemeCol(line, start);
            if (Classify(line, previous) != kind) break;
            start = previous;
        }
        while (end < line.Length && Classify(line, end) == kind) end = NextGraphemeCol(line, end);
        return (start, end);
    }

    /// <summary>Expands tabs to the next tab stop.</summary>
    public static int ColToVisualCol(ReadOnlySpan<char> line, int col, int tabSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tabSize);
        int visual = 0;
        var remaining = line[..Math.Clamp(col, 0, line.Length)];
        int i;
        while ((i = remaining.IndexOf('\t')) >= 0)
        {
            visual += i;
            visual += tabSize - visual % tabSize;
            remaining = remaining[(i + 1)..];
        }
        return visual + remaining.Length;
    }

    /// <summary>Maps a display column to the nearest insertion point.</summary>
    public static int VisualColToCol(ReadOnlySpan<char> line, int targetVisualCol, int tabSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tabSize);
        int col = 0, visual = 0;
        while (visual < targetVisualCol && col < line.Length)
        {
            int run = line[col..].IndexOf('\t');
            if (run < 0 || visual + run >= targetVisualCol)
            {
                col += Math.Min(line.Length - col, targetVisualCol - visual);
                break;
            }
            visual += run;
            col += run;
            int width = tabSize - visual % tabSize;
            if ((targetVisualCol - visual) * 2 < width) break;
            visual += width;
            col++;
        }
        int start = Snap(line, col);
        if (start == col) return col;
        int length = StringInfo.GetNextTextElementLength(line[start..]);
        return (col - start) * 2 < length ? start : start + length;
    }

    /// <summary>Alternates between the first non-space and the start of the line.</summary>
    public static int GetSmartHomeCol(string line, int currentCol)
    {
        int indent = line.Length - line.AsSpan().TrimStart().Length;
        return currentCol == indent ? 0 : indent;
    }

    /// <summary>Returns a grapheme-aligned slice with overscan. The input uses display columns.</summary>
    public static (int StartCol, int Length, int VisualOffsetCols) ComputeHorizontalWindow(
        string line, int firstVisibleCol, int visibleColCount, int tabSize)
    {
        if (line.Length <= WindowThreshold) return (0, line.Length, 0);
        int start = VisualColToCol(line, firstVisibleCol - Overscan, tabSize);
        int end = VisualColToCol(line, firstVisibleCol + visibleColCount + Overscan, tabSize);
        int offset = ColToVisualCol(line, start, tabSize);
        // DirectWrite starts its tab grid at the first column in the slice.
        while (start > 0 && offset % tabSize != 0 && line.AsSpan(start, end - start).Contains('\t'))
        {
            start = PrevGraphemeCol(line, start);
            offset = ColToVisualCol(line, start, tabSize);
        }
        return (start, end - start, offset);
    }
}
