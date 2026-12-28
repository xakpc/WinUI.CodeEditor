using System.Buffers;
using System.Runtime.CompilerServices;

namespace Xakpc.WinUI.CodeEditor.Syntax;

internal static class MarkdownLexer
{
    private static readonly SearchValues<char> InlineTriggers = SearchValues.Create('\\', '[', '!', '`', '*', '_', '~');
    private static readonly SearchValues<char> StarOrBackslash = SearchValues.Create('*', '\\');
    private static readonly SearchValues<char> UnderscoreOrBackslash = SearchValues.Create('_', '\\');
    private static readonly SearchValues<char> TildeOrBackslash = SearchValues.Create('~', '\\');

    // Zero means prose. A positive length denotes backticks and a negative length denotes tildes.
    internal static int ScanLineState(ReadOnlySpan<char> line, int fence)
    {
        int start = 0;
        while (start < line.Length && line[start] == ' ')
        {
            start++;
            if (start > 3) return fence;
        }
        if (start == line.Length) return fence;

        char first = line[start];
        if (first is not ('`' or '~')) return fence;

        var text = line[start..];
        int run = RunLength(text);
        if (run < 3) return fence;

        int marker = first == '`' ? run : -run;
        var suffix = text[run..];
        if (fence == 0 && (first == '~' || !suffix.Contains('`')))
            return marker;
        if ((fence > 0 && marker >= fence || fence < 0 && marker <= fence) && suffix.Trim().IsEmpty)
            return 0;
        return fence;
    }

    internal static int TokenizeLine(
        ReadOnlySpan<char> line, int fence, List<SyntaxToken> tokens, int clipStart = 0, int clipEnd = int.MaxValue)
    {
        var text = line.TrimStart(' ');
        if (text.IsEmpty) return fence;
        int start = line.Length - text.Length;
        char first = text[0];
        int run = RunLength(text);

        if (start <= 3 && first is ('`' or '~') && run >= 3)
        {
            int marker = first == '`' ? run : -run;
            var suffix = text[run..];
            if (fence == 0 && (first == '~' || !suffix.Contains('`')))
            {
                AddToken(tokens, start, text.Length, TokenClass.Preprocessor, clipStart, clipEnd);
                return marker;
            }
            if ((fence > 0 && marker >= fence || fence < 0 && marker <= fence) && suffix.Trim().IsEmpty)
            {
                AddToken(tokens, start, run, TokenClass.Preprocessor, clipStart, clipEnd);
                return 0;
            }
        }
        if (fence != 0 || start >= 4 || first == '\t')
        {
            AddToken(tokens, start, text.Length, TokenClass.String, clipStart, clipEnd);
            return fence;
        }

        if (first == '#' && run <= 6 && IsSpaceOrEnd(text, run))
            AddToken(tokens, start, text.Length, TokenClass.Keyword, clipStart, clipEnd);
        else if (first == '>')
            AddToken(tokens, start, text.Length, TokenClass.Comment, clipStart, clipEnd);
        else if (first is ('-' or '*' or '_') && run >= 3 && text[run..].Trim().IsEmpty)
            AddToken(tokens, start, run, TokenClass.Preprocessor, clipStart, clipEnd);
        else
        {
            int marker = ListMarkerLength(text);
            if (marker > 0)
            {
                AddToken(tokens, start, marker, TokenClass.ControlKeyword, clipStart, clipEnd);
                start += marker;
            }
            TokenizeInline(line, start, tokens, clipStart, clipEnd);
        }
        return 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddToken(List<SyntaxToken> tokens, int start, int length, TokenClass kind, int clipStart, int clipEnd)
    {
        if (start < clipEnd && start + length > clipStart)
            tokens.Add(new(start, length, kind));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int RunLength(ReadOnlySpan<char> text) => text.Length - text.TrimStart(text[0]).Length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsSpaceOrEnd(ReadOnlySpan<char> text, int index) =>
        index == text.Length || text[index] is ' ' or '\t';

    private static int ListMarkerLength(ReadOnlySpan<char> text)
    {
        int length = 1;
        if (text[0] is not ('-' or '+' or '*'))
        {
            int digits = text.IndexOfAnyExceptInRange('0', '9');
            if (digits is < 1 or > 9 || text[digits] is not ('.' or ')')) return 0;
            length = digits + 1;
        }
        if (!IsSpaceOrEnd(text, length)) return 0;
        var rest = text[length..].TrimStart();
        if (rest is ['[', ' ' or 'x' or 'X', ']', ..] && IsSpaceOrEnd(rest, 3))
            return text.Length - rest.Length + 3;
        return length;
    }

    private static void TokenizeInline(ReadOnlySpan<char> line, int i, List<SyntaxToken> tokens, int clipStart, int clipEnd)
    {
        while (i < line.Length && i < clipEnd)
        {
            int rel = line[i..].IndexOfAny(InlineTriggers);
            if (rel < 0) return;
            i += rel;
            if (i >= clipEnd) return;

            char c = line[i];
            if (c == '\\')
            {
                i += 2;
                continue;
            }
            if (c is '[' or '!' && TryLink(line, tokens, ref i, clipStart, clipEnd)) continue;
            if (c is not ('`' or '*' or '_' or '~'))
            {
                i++;
                continue;
            }

            int start = i;
            int run = RunLength(line[i..]);
            i += run;
            if (c != '`' && (run > 3 || IsSpaceOrEnd(line, i))) continue;
            if (c == '~' && run != 2) continue;
            if (c == '_' && start > 0 && char.IsLetterOrDigit(line[start - 1])) continue;

            int endIndex = FindClosingRun(line, i, c, run);
            if (endIndex < 0) continue;
            var role = c switch
            {
                '`' => TokenClass.String,
                '~' => TokenClass.Comment,
                _ => run == 1 ? TokenClass.ControlKeyword : TokenClass.Type
            };
            AddToken(tokens, start, endIndex - start, role, clipStart, clipEnd);
            i = endIndex;
        }
    }

    private static bool TryLink(ReadOnlySpan<char> line, List<SyntaxToken> tokens, ref int i, int clipStart, int clipEnd)
    {
        int open = line[i] == '!' ? i + 1 : i;
        if (open == line.Length || line[open] != '[') return false;
        // Stop at a new label so a line of unmatched brackets only takes one pass.
        int length = line[(open + 1)..].IndexOfAny('[', ']');
        if (length < 0) return false;
        int close = open + 1 + length;
        if (!line[close..].StartsWith("](")) return false;

        int depth = 1;
        for (int end = close + 2; end < line.Length; end++)
        {
            if (line[end] == '\\') end++;
            else if (line[end] == '[') return false;
            else if (line[end] == '(') depth++;
            else if (line[end] == ')' && --depth == 0)
            {
                AddToken(tokens, i, close + 1 - i, TokenClass.Method, clipStart, clipEnd);
                AddToken(tokens, close + 1, end - close, TokenClass.String, clipStart, clipEnd);
                i = end + 1;
                return true;
            }
        }
        return false;
    }

    private static int FindClosingRun(ReadOnlySpan<char> line, int i, char marker, int length)
    {
        if (marker == '`')
        {
            while (i < line.Length)
            {
                int rel = line[i..].IndexOf('`');
                if (rel < 0) return -1;
                i += rel;
                int run = RunLength(line[i..]);
                int end = i + run;
                if (run == length) return end;
                i = end;
            }
            return -1;
        }

        SearchValues<char> pair = marker == '*' ? StarOrBackslash
            : marker == '_' ? UnderscoreOrBackslash
            : TildeOrBackslash;

        while (i < line.Length)
        {
            int rel = line[i..].IndexOfAny(pair);
            if (rel < 0) return -1;
            i += rel;
            if (line[i] == '\\')
            {
                i += 2;
                continue;
            }
            int run = RunLength(line[i..]);
            int end = i + run;
            if (char.IsWhiteSpace(line[i - 1])) return -1;
            if (marker == '_' && end < line.Length && char.IsLetterOrDigit(line[end])) return -1;
            return run == length ? end : -1;
        }
        return -1;
    }
}
