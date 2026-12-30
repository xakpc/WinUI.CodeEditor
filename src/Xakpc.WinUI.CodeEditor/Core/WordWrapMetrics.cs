using System.Globalization;

namespace Xakpc.WinUI.CodeEditor.Core;

/// <summary>One wrapped visual sub-row within a logical line.</summary>
/// <param name="Start">Zero-based UTF-16 start offset within the logical line.</param>
/// <param name="Length">Length of this sub-row in UTF-16 code units.</param>
/// <param name="VisualCols">Display column width consumed by this sub-row after tab expansion.</param>
internal readonly record struct WrapSlice(int Start, int Length, int VisualCols);

/// <summary>
/// Deterministic, grapheme-safe monospace word-wrap layout calculator.
/// Produces contiguous sub-row slices covering <c>[0..line.Length)</c> so each visual sub-row
/// renders at fixed pitch without allocating oversized multi-line DirectWrite layouts.
/// </summary>
internal static class WordWrapMetrics
{
    /// <summary>
    /// Computes wrapped sub-row slices for <paramref name="line"/> and writes them into <paramref name="output"/>.
    /// Always emits at least one slice (empty lines emit <c>(0, 0, 0)</c>).
    /// </summary>
    public static void ComputeSlices(ReadOnlySpan<char> line, int maxCols, int tabSize, List<WrapSlice> output)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCols);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tabSize);

        output.Clear();
        if (line.IsEmpty)
        {
            output.Add(new WrapSlice(0, 0, 0));
            return;
        }

        int len = line.Length;
        // Printable ASCII without spaces has no tabs, grapheme joins or word breaks.
        if (line.IndexOfAnyExceptInRange('!', '~') < 0)
        {
            for (int start = 0; start < len;)
            {
                int width = Math.Min(maxCols, len - start);
                output.Add(new WrapSlice(start, width, width));
                start += width;
            }
            return;
        }
        int rowStart = 0;
        int rowVisual = 0;
        int breakPos = -1;
        int breakVisual = 0;
        bool seenNonSpace = false;
        int pos = 0;

        while (pos < len)
        {
            int elemLen = NextElementLength(line, pos);
            char first = line[pos];
            int charCols = first == '\t'
                ? tabSize - (rowVisual % tabSize)
                : 1;

            if (rowVisual + charCols > maxCols && pos > rowStart)
            {
                if (breakPos > rowStart)
                {
                    output.Add(new WrapSlice(rowStart, breakPos - rowStart, breakVisual));
                    rowStart = breakPos;
                    pos = breakPos;
                }
                else
                {
                    output.Add(new WrapSlice(rowStart, pos - rowStart, rowVisual));
                    rowStart = pos;
                }

                rowVisual = 0;
                breakPos = -1;
                breakVisual = 0;
                seenNonSpace = false;
                continue;
            }

            rowVisual += charCols;
            pos += elemLen;

            if (IsBreakableWhitespace(first))
            {
                if (seenNonSpace)
                {
                    breakPos = pos;
                    breakVisual = rowVisual;
                }
            }
            else
            {
                seenNonSpace = true;
            }
        }

        if (rowStart < len)
        {
            output.Add(new WrapSlice(rowStart, len - rowStart, rowVisual));
        }
    }

    /// <summary>Returns the number of visual sub-rows required for <paramref name="line"/> without allocating.</summary>
    public static int CountWrappedRows(ReadOnlySpan<char> line, int maxCols, int tabSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCols);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tabSize);

        // A grapheme consumes at most one column per UTF-16 unit, except for tabs.
        if (line.Length <= maxCols && !line.Contains('\t')) return 1;
        if (line.IndexOfAnyExceptInRange('!', '~') < 0)
            return 1 + (line.Length - 1) / maxCols;

        int len = line.Length;
        int rows = 0;
        int rowStart = 0;
        int rowVisual = 0;
        int breakPos = -1;
        bool seenNonSpace = false;
        int pos = 0;

        while (pos < len)
        {
            int elemLen = NextElementLength(line, pos);
            char first = line[pos];
            int charCols = first == '\t'
                ? tabSize - (rowVisual % tabSize)
                : 1;

            if (rowVisual + charCols > maxCols && pos > rowStart)
            {
                rows++;
                if (breakPos > rowStart)
                {
                    rowStart = breakPos;
                    pos = breakPos;
                }
                else
                {
                    rowStart = pos;
                }

                rowVisual = 0;
                breakPos = -1;
                seenNonSpace = false;
                continue;
            }

            rowVisual += charCols;
            pos += elemLen;

            if (IsBreakableWhitespace(first))
            {
                if (seenNonSpace) breakPos = pos;
            }
            else
            {
                seenNonSpace = true;
            }
        }

        if (rowStart < len) rows++;
        return Math.Max(1, rows);
    }

    /// <summary>
    /// Maps a logical UTF-16 column to the visual sub-row index and sub-row-local column.
    /// </summary>
    public static (int SubRow, int LocalCol) FindSubRow(IReadOnlyList<WrapSlice> slices, int col)
    {
        if (slices.Count <= 1)
        {
            int max = slices.Count == 1 ? slices[0].Length : 0;
            return (0, Math.Clamp(col, 0, max));
        }

        // At a row boundary the caret belongs to the following row.
        int low = 0, high = slices.Count - 1;
        while (low < high)
        {
            int mid = low + (high - low + 1) / 2;
            if (slices[mid].Start <= col) low = mid;
            else high = mid - 1;
        }
        var slice = slices[low];
        return (low, Math.Clamp(col - slice.Start, 0, slice.Length));
    }

    private static int NextElementLength(ReadOnlySpan<char> line, int pos)
    {
        char ch = line[pos];
        if (ch < 128)
        {
            if (pos + 1 >= line.Length || line[pos + 1] < 128) return 1;
        }
        return StringInfo.GetNextTextElementLength(line[pos..]);
    }

    private static bool IsBreakableWhitespace(char ch) => ch is ' ' or '\t';
}
