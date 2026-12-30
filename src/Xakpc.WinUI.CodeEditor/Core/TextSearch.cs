using System.Text;

namespace Xakpc.WinUI.CodeEditor.Core;

/// <summary>A range in the document.</summary>
/// <param name="Start">Inclusive UTF-16 start position.</param>
/// <param name="End">Exclusive UTF-16 end position.</param>
public readonly record struct TextRange(TextPosition Start, TextPosition End);

/// <summary>Rules for a text search. The default ignores case and also finds parts of words.</summary>
[Flags]
public enum FindOptions
{
    /// <summary>Ignores case and also finds parts of words.</summary>
    None = 0,
    /// <summary>Finds only text with the same case.</summary>
    MatchCase = 1,
    /// <summary>Finds only text that is not part of a longer word.</summary>
    WholeWord = 2
}

/// <summary>Plain text search over document lines. It does not join the document.</summary>
internal static class TextSearch
{
    public static List<TextRange> FindAll(IReadOnlyList<string> lines, string text, FindOptions options, int maxCount)
    {
        var matches = new List<TextRange>();
        text = EditorDocument.Normalize(text);
        if (text.Length == 0) return matches;

        var comparison = options.HasFlag(FindOptions.MatchCase) ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        bool wholeWord = options.HasFlag(FindOptions.WholeWord);
        string[] parts = text.Split('\n');
        int extra = parts.Length - 1;
        int line = 0, col = 0;
        while (line + extra < lines.Count && matches.Count < maxCount)
        {
            string first = lines[line];
            int start = extra == 0
                ? first.AsSpan(col).IndexOf(text, comparison) + col
                : first.Length - parts[0].Length;
            // IndexOf returns -1 for no match, which gives col - 1.
            if (start < col || (extra > 0 && !MatchesLines(lines, line, start, parts, comparison)))
            {
                line++;
                col = 0;
                continue;
            }

            var range = new TextRange(new(line, start),
                extra == 0 ? new(line, start + text.Length) : new(line + extra, parts[^1].Length));
            if (wholeWord && !IsWholeWord(lines, range))
            {
                if (extra == 0) col = start + 1;
                else (line, col) = (line + 1, 0);
                continue;
            }
            matches.Add(range);
            (line, col) = (range.End.Line, range.End.Col);
        }
        return matches;
    }

    private static bool MatchesLines(IReadOnlyList<string> lines, int line, int start, string[] parts, StringComparison comparison)
    {
        if (!lines[line].AsSpan(start).Equals(parts[0], comparison)) return false;
        for (int i = 1; i < parts.Length - 1; i++)
            if (!lines[line + i].Equals(parts[i], comparison)) return false;
        return lines[line + parts.Length - 1].StartsWith(parts[^1], comparison);
    }

    // An edge is inside a word only if there are word characters on its two sides.
    private static bool IsWholeWord(IReadOnlyList<string> lines, TextRange range) =>
        !IsInsideWord(lines[range.Start.Line], range.Start.Col) && !IsInsideWord(lines[range.End.Line], range.End.Col);

    private static bool IsInsideWord(string line, int col)
    {
        if (col == 0 || col == line.Length) return false;
        Rune.DecodeLastFromUtf16(line.AsSpan(0, col), out var before, out _);
        Rune.DecodeFromUtf16(line.AsSpan(col), out var after, out _);
        return IsWord(before) && IsWord(after);
    }

    // A combining mark belongs to the letter before it.
    private static bool IsWord(Rune rune) => Rune.IsLetterOrDigit(rune) || rune.Value == '_' ||
        Rune.GetUnicodeCategory(rune) is System.Globalization.UnicodeCategory.NonSpacingMark
            or System.Globalization.UnicodeCategory.SpacingCombiningMark;
}
