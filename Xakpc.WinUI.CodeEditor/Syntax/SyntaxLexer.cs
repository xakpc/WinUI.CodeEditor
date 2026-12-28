namespace Xakpc.WinUI.CodeEditor.Syntax;

/// <summary>Semantic role of a syntax span.</summary>
public enum TokenClass : byte
{
    /// <summary>Text token role.</summary>
    Text,
    /// <summary>Keyword token role.</summary>
    Keyword,
    /// <summary>ControlKeyword token role.</summary>
    ControlKeyword,
    /// <summary>Type token role.</summary>
    Type,
    /// <summary>Method token role.</summary>
    Method,
    /// <summary>Variable token role.</summary>
    Variable,
    /// <summary>String token role.</summary>
    String,
    /// <summary>Number token role.</summary>
    Number,
    /// <summary>Comment token role.</summary>
    Comment,
    /// <summary>Preprocessor token role.</summary>
    Preprocessor,
    /// <summary>Tag token role.</summary>
    Tag,
    /// <summary>Attribute token role.</summary>
    Attribute
}

/// <summary>UTF-16 span within one logical line.</summary>
public readonly record struct SyntaxToken(int Start, int Length, TokenClass Class);

/// <summary>Grammar used for tokenization.</summary>
public enum SyntaxLanguage
{
    /// <summary>Plain grammar.</summary>
    Plain,
    /// <summary>CSharp grammar.</summary>
    CSharp,
    /// <summary>JavaScript grammar.</summary>
    JavaScript,
    /// <summary>Java grammar.</summary>
    Java,
    /// <summary>Cpp grammar.</summary>
    Cpp,
    /// <summary>Go grammar.</summary>
    Go,
    /// <summary>Rust grammar.</summary>
    Rust,
    /// <summary>Python grammar.</summary>
    Python,
    /// <summary>Xml grammar.</summary>
    Xml,
    /// <summary>Json grammar.</summary>
    Json,
    /// <summary>Yaml grammar.</summary>
    Yaml,
    /// <summary>Sql grammar.</summary>
    Sql,
    /// <summary>PowerShell grammar.</summary>
    PowerShell,
    /// <summary>Shell grammar.</summary>
    Shell
}

/// <summary>
/// Small, allocation-light lexical highlighter. It is not a parser: it classifies keywords,
/// strings, comments, numbers, preprocessor lines, tags and a few identifier heuristics
/// (method = identifier followed by '(', type = PascalCase identifier not after '.').
/// State (block comments, verbatim/raw/template strings, XML tags) carries across lines, so
/// callers tokenize a contiguous run of lines in one call.
/// Text not covered by a token is plain text.
/// </summary>
public static class SyntaxLexer
{
    /// <summary>Selects a grammar by file name or extension.</summary>
    public static SyntaxLanguage Detect(string path)
    {
        var name = Path.GetFileName(path).ToLowerInvariant();
        if (name is "dockerfile" or "makefile")
        {
            return SyntaxLanguage.Shell;
        }

        return Path.GetExtension(name) switch
        {
            ".cs" or ".csx" => SyntaxLanguage.CSharp,
            ".js" or ".jsx" or ".ts" or ".tsx" or ".mjs" or ".cjs" => SyntaxLanguage.JavaScript,
            ".java" or ".kt" or ".kts" or ".scala" or ".swift" or ".dart" => SyntaxLanguage.Java,
            ".c" or ".h" or ".cpp" or ".hpp" or ".cc" or ".cxx" or ".m" => SyntaxLanguage.Cpp,
            ".go" => SyntaxLanguage.Go,
            ".rs" => SyntaxLanguage.Rust,
            ".py" => SyntaxLanguage.Python,
            ".xml" or ".xaml" or ".axaml" or ".csproj" or ".vbproj" or ".fsproj" or ".props" or ".targets"
                or ".config" or ".resx" or ".nuspec" or ".slnx" or ".html" or ".htm" or ".svg" or ".xsd"
                or ".appxmanifest" or ".manifest" or ".pubxml" or ".razor" or ".cshtml" => SyntaxLanguage.Xml,
            ".json" or ".jsonc" => SyntaxLanguage.Json,
            ".yml" or ".yaml" => SyntaxLanguage.Yaml,
            ".sql" => SyntaxLanguage.Sql,
            ".ps1" or ".psm1" or ".psd1" => SyntaxLanguage.PowerShell,
            ".sh" or ".bash" or ".zsh" or ".cmd" or ".bat" => SyntaxLanguage.Shell,
            _ => SyntaxLanguage.Plain
        };
    }

    /// <summary>Tokenizes a complete document in line order.</summary>
    public static List<SyntaxToken>[] Tokenize(IReadOnlyList<string> lines, SyntaxLanguage language)
    {
        var result = new List<SyntaxToken>[lines.Count];
        int state = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            var tokens = new List<SyntaxToken>();
            state = TokenizeLine(lines[i], language, state, tokens);
            result[i] = tokens;
        }
        return result;
    }

    /// <summary>Appends spans for one line and returns the packed state for the next line.</summary>
    public static int TokenizeLine(ReadOnlySpan<char> line, SyntaxLanguage language, int stateIn, List<SyntaxToken> tokens)
    {
        var state = new LexState
        {
            Mode = (Mode)(stateIn & 255),
            RawQuoteCount = (stateIn >> 8) & 255,
            TripleQuote = (char)(stateIn >> 16)
        };
        switch (language)
        {
            case SyntaxLanguage.Plain:
                return 0;
            case SyntaxLanguage.Xml:
                LexXml(line, tokens, ref state);
                break;
            case SyntaxLanguage.Json:
            case SyntaxLanguage.Yaml:
                LexData(line, tokens, language);
                return 0;
            default:
                LexCode(line, tokens, ref state, Grammar.For(language));
                break;
        }
        // Drop obsolete delimiter bits so equivalent states converge.
        return state.Mode switch
        {
            Mode.RawString => (int)state.Mode | (Math.Min(255, state.RawQuoteCount) << 8),
            Mode.TripleString => (int)state.Mode | (state.TripleQuote << 16),
            _ => (int)state.Mode
        };
    }

    private enum Mode : byte
    {
        Normal,
        BlockComment,
        VerbatimString,
        RawString,
        TemplateString,
        TripleString,
        XmlComment,
        XmlTag
    }

    private struct LexState
    {
        public Mode Mode;
        public int RawQuoteCount;
        public char TripleQuote;
    }

    // ---------- C-like / script languages ----------

    private static void LexCode(ReadOnlySpan<char> s, List<SyntaxToken> tokens, ref LexState st, Grammar g)
    {
        var i = 0;
        var n = s.Length;

        // Continue a construct that spans lines.
        i = ContinueMultiline(s, tokens, ref st, g, i);

        if (st.Mode == Mode.Normal && g.HashPreprocessor)
        {
            var first = FirstNonSpace(s, i);
            if (first < n && s[first] == '#')
            {
                tokens.Add(new SyntaxToken(first, n - first, TokenClass.Preprocessor));
                return;
            }
        }

        while (i < n && st.Mode == Mode.Normal)
        {
            var c = s[i];

            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            // Line comments
            if (g.LineComment is { } lc && s[i..].StartsWith(lc, StringComparison.Ordinal))
            {
                tokens.Add(new SyntaxToken(i, n - i, TokenClass.Comment));
                return;
            }
            if (g.HashComment && c == '#')
            {
                tokens.Add(new SyntaxToken(i, n - i, TokenClass.Comment));
                return;
            }
            if (g.Language == SyntaxLanguage.Sql && c == '-' && i + 1 < n && s[i + 1] == '-')
            {
                tokens.Add(new SyntaxToken(i, n - i, TokenClass.Comment));
                return;
            }

            // Block comments
            if (g.BlockComments && c == '/' && i + 1 < n && s[i + 1] == '*')
            {
                st.Mode = Mode.BlockComment;
                i = ContinueMultiline(s, tokens, ref st, g, i, startOffset: 2);
                continue;
            }
            if (g.Language == SyntaxLanguage.PowerShell && c == '<' && i + 1 < n && s[i + 1] == '#')
            {
                st.Mode = Mode.BlockComment;
                i = ContinueMultiline(s, tokens, ref st, g, i, startOffset: 2);
                continue;
            }

            // Strings
            if (g.Language == SyntaxLanguage.CSharp && TryCSharpString(s, tokens, ref st, ref i))
            {
                continue;
            }
            if (g.Language == SyntaxLanguage.Python && (c == '"' || c == '\'') && i + 2 < n && s[i + 1] == c && s[i + 2] == c)
            {
                st.Mode = Mode.TripleString;
                st.TripleQuote = c;
                i = ContinueMultiline(s, tokens, ref st, g, i, startOffset: 3);
                continue;
            }
            if ((g.Language is SyntaxLanguage.JavaScript && c == '`') || (g.Language is SyntaxLanguage.Go && c == '`'))
            {
                st.Mode = Mode.TemplateString;
                i = ContinueMultiline(s, tokens, ref st, g, i, startOffset: 1);
                continue;
            }
            if (c == '"' || (c == '\'' && g.SingleQuoteStrings))
            {
                var end = ScanQuoted(s, i + 1, c, g.BackslashEscapes);
                tokens.Add(new SyntaxToken(i, end - i, TokenClass.String));
                i = end;
                continue;
            }
            if (c == '\'' && !g.SingleQuoteStrings)
            {
                // char literal or lifetime ('a in Rust): only color when it closes quickly.
                var end = ScanQuoted(s, i + 1, '\'', true);
                if (end - i <= 8 && end <= n && s[end - 1] == '\'')
                {
                    tokens.Add(new SyntaxToken(i, end - i, TokenClass.String));
                    i = end;
                    continue;
                }
                i++;
                continue;
            }

            // Numbers
            if (char.IsDigit(c) || (c == '.' && i + 1 < n && char.IsDigit(s[i + 1]) && (i == 0 || !IsIdentPart(s[i - 1]))))
            {
                var start = i;
                i++;
                while (i < n && (char.IsLetterOrDigit(s[i]) || s[i] == '.' || s[i] == '_'))
                {
                    if (s[i] == '.' && (i + 1 >= n || !char.IsDigit(s[i + 1])))
                    {
                        break;
                    }
                    i++;
                }
                tokens.Add(new SyntaxToken(start, i - start, TokenClass.Number));
                continue;
            }

            // Variables ($name) in shell languages
            if (c == '$' && g.DollarVariables && i + 1 < n && (IsIdentStart(s[i + 1]) || s[i + 1] == '{'))
            {
                var start = i;
                i++;
                if (s[i] == '{')
                {
                    while (i < n && s[i] != '}') i++;
                    if (i < n) i++;
                }
                else
                {
                    while (i < n && (IsIdentPart(s[i]) || s[i] == ':')) i++;
                }
                tokens.Add(new SyntaxToken(start, i - start, TokenClass.Variable));
                continue;
            }

            // Identifiers / keywords
            if (IsIdentStart(c) || (c == '@' && g.Language == SyntaxLanguage.CSharp && i + 1 < n && IsIdentStart(s[i + 1])))
            {
                var start = i;
                i++;
                while (i < n && (IsIdentPart(s[i]) || (g.DashedIdentifiers && s[i] == '-' && i + 1 < n && char.IsLetter(s[i + 1]))))
                {
                    i++;
                }

                var word = s[start..i];
                if (g.ControlKeywords.GetAlternateLookup<ReadOnlySpan<char>>().Contains(word))
                {
                    tokens.Add(new SyntaxToken(start, i - start, TokenClass.ControlKeyword));
                }
                else if (g.Keywords.GetAlternateLookup<ReadOnlySpan<char>>().Contains(word))
                {
                    tokens.Add(new SyntaxToken(start, i - start, TokenClass.Keyword));
                }
                else if (g.Language is SyntaxLanguage.PowerShell && word.Contains('-'))
                {
                    tokens.Add(new SyntaxToken(start, i - start, TokenClass.Method));
                }
                else if (g.IdentifierHeuristics)
                {
                    var next = FirstNonSpace(s, i);
                    var prevIsDot = start > 0 && s[start - 1] == '.';
                    if (next < n && s[next] == '(')
                    {
                        tokens.Add(new SyntaxToken(start, i - start, TokenClass.Method));
                    }
                    else if (!prevIsDot && char.IsUpper(word[0]) && word.Length > 1 && !IsAllUpper(word))
                    {
                        tokens.Add(new SyntaxToken(start, i - start, TokenClass.Type));
                    }
                }
                continue;
            }

            i++;
        }
    }

    /// <summary>Handles C# regular, verbatim (@"), interpolated ($"), and raw (""") strings and char literals.</summary>
    private static bool TryCSharpString(ReadOnlySpan<char> s, List<SyntaxToken> tokens, ref LexState st, ref int i)
    {
        var n = s.Length;
        var j = i;
        var verbatim = false;
        while (j < n && j - i < 3 && (s[j] == '$' || s[j] == '@'))
        {
            if (s[j] == '@') verbatim = true;
            j++;
        }

        if (j >= n || s[j] != '"')
        {
            if (j == i && s[i] == '\'')
            {
                var end = ScanQuoted(s, i + 1, '\'', true);
                tokens.Add(new SyntaxToken(i, end - i, TokenClass.String));
                i = end;
                return true;
            }
            return false;
        }

        // Raw string literal: three or more quotes.
        var q = 0;
        while (j + q < n && s[j + q] == '"') q++;
        if (q >= 3)
        {
            st.Mode = Mode.RawString;
            st.RawQuoteCount = q;
            var bodyStart = j + q;
            var close = FindRawClose(s, bodyStart, q);
            if (close >= 0)
            {
                st.Mode = Mode.Normal;
                tokens.Add(new SyntaxToken(i, close - i, TokenClass.String));
                i = close;
            }
            else
            {
                tokens.Add(new SyntaxToken(i, n - i, TokenClass.String));
                i = n;
            }
            return true;
        }

        if (verbatim)
        {
            var end = ScanVerbatim(s, j + 1);
            if (end < 0)
            {
                st.Mode = Mode.VerbatimString;
                tokens.Add(new SyntaxToken(i, n - i, TokenClass.String));
                i = n;
            }
            else
            {
                tokens.Add(new SyntaxToken(i, end - i, TokenClass.String));
                i = end;
            }
            return true;
        }

        var stop = ScanQuoted(s, j + 1, '"', true);
        tokens.Add(new SyntaxToken(i, stop - i, TokenClass.String));
        i = stop;
        return true;
    }

    private static int ContinueMultiline(ReadOnlySpan<char> s, List<SyntaxToken> tokens, ref LexState st, Grammar g, int start, int startOffset = 0)
    {
        var n = s.Length;
        var from = Math.Min(n, start + startOffset);
        int end;
        switch (st.Mode)
        {
            case Mode.BlockComment:
                {
                    var closer = g.Language == SyntaxLanguage.PowerShell ? "#>" : "*/";
                    var idx = Find(s, from, closer);
                    end = idx < 0 ? n : idx + 2;
                    tokens.Add(new SyntaxToken(start, end - start, TokenClass.Comment));
                    if (idx >= 0) st.Mode = Mode.Normal;
                    return end;
                }
            case Mode.VerbatimString:
                {
                    var close = ScanVerbatim(s, from);
                    end = close < 0 ? n : close;
                    tokens.Add(new SyntaxToken(start, end - start, TokenClass.String));
                    if (close >= 0) st.Mode = Mode.Normal;
                    return end;
                }
            case Mode.RawString:
                {
                    var close = FindRawClose(s, from, st.RawQuoteCount);
                    end = close < 0 ? n : close;
                    tokens.Add(new SyntaxToken(start, end - start, TokenClass.String));
                    if (close >= 0) st.Mode = Mode.Normal;
                    return end;
                }
            case Mode.TemplateString:
                {
                    var close = ScanQuoted(s, from, '`', g.Language != SyntaxLanguage.Go, stopAtEol: false);
                    var closed = close <= n && close > from && s[close - 1] == '`' && (close - 1 >= from);
                    end = closed ? close : n;
                    tokens.Add(new SyntaxToken(start, end - start, TokenClass.String));
                    if (closed) st.Mode = Mode.Normal;
                    return end;
                }
            case Mode.TripleString:
                {
                    var closer = st.TripleQuote == '"' ? "\"\"\"" : "'''";
                    var idx = Find(s, from, closer);
                    end = idx < 0 ? n : idx + 3;
                    tokens.Add(new SyntaxToken(start, end - start, TokenClass.String));
                    if (idx >= 0) st.Mode = Mode.Normal;
                    return end;
                }
            default:
                return start;
        }
    }

    // ---------- XML / HTML ----------

    private static void LexXml(ReadOnlySpan<char> s, List<SyntaxToken> tokens, ref LexState st)
    {
        var n = s.Length;
        var i = 0;
        while (i < n)
        {
            if (st.Mode == Mode.XmlComment)
            {
                var idx = Find(s, i, "-->");
                var end = idx < 0 ? n : idx + 3;
                tokens.Add(new SyntaxToken(i, end - i, TokenClass.Comment));
                if (idx >= 0) st.Mode = Mode.Normal;
                i = end;
                continue;
            }

            if (st.Mode == Mode.XmlTag)
            {
                var c = s[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '>' || (c == '/' && i + 1 < n && s[i + 1] == '>') || (c == '?' && i + 1 < n && s[i + 1] == '>'))
                {
                    var len = c == '>' ? 1 : 2;
                    tokens.Add(new SyntaxToken(i, len, TokenClass.Tag));
                    i += len;
                    st.Mode = Mode.Normal;
                    continue;
                }
                if (c == '"' || c == '\'')
                {
                    var end = Find(s, i + 1, c);
                    end = end < 0 ? n : end + 1;
                    tokens.Add(new SyntaxToken(i, end - i, TokenClass.String));
                    i = end;
                    continue;
                }
                if (IsXmlNameChar(c))
                {
                    var start = i;
                    while (i < n && IsXmlNameChar(s[i])) i++;
                    tokens.Add(new SyntaxToken(start, i - start, TokenClass.Attribute));
                    continue;
                }
                i++;
                continue;
            }

            // Normal text
            var lt = Find(s, i, '<');
            if (lt < 0)
            {
                return;
            }
            i = lt;
            if (s[i..].StartsWith("<!--", StringComparison.Ordinal))
            {
                var idx = Find(s, i + 4, "-->");
                var end = idx < 0 ? n : idx + 3;
                tokens.Add(new SyntaxToken(i, end - i, TokenClass.Comment));
                if (idx < 0) st.Mode = Mode.XmlComment;
                i = end;
                continue;
            }
            if (s[i..].StartsWith("<![CDATA[", StringComparison.Ordinal))
            {
                var idx = Find(s, i, "]]>");
                var end = idx < 0 ? n : idx + 3;
                tokens.Add(new SyntaxToken(i, end - i, TokenClass.String));
                i = end;
                continue;
            }

            var tagStart = i;
            i++;
            if (i < n && (s[i] == '/' || s[i] == '?' || s[i] == '!')) i++;
            var nameStart = i;
            while (i < n && IsXmlNameChar(s[i])) i++;
            if (i == nameStart)
            {
                continue; // a bare '<' in text
            }
            tokens.Add(new SyntaxToken(tagStart, i - tagStart, s[tagStart + 1] == '?' ? TokenClass.Preprocessor : TokenClass.Tag));
            st.Mode = Mode.XmlTag;
        }
    }

    private static bool IsXmlNameChar(char c) => char.IsLetterOrDigit(c) || c is ':' or '-' or '_' or '.' or '@';

    // ---------- JSON / YAML ----------

    private static void LexData(ReadOnlySpan<char> s, List<SyntaxToken> tokens, SyntaxLanguage lang)
    {
        var n = s.Length;
        var i = 0;

        if (lang == SyntaxLanguage.Yaml)
        {
            var first = FirstNonSpace(s, 0);
            if (first < n && s[first] == '#')
            {
                tokens.Add(new SyntaxToken(first, n - first, TokenClass.Comment));
                return;
            }
            // key: value
            var k = first < n && s[first] == '-' ? FirstNonSpace(s, first + 1) : first;
            var colon = k < n ? Find(s, k, ':') : -1;
            if (k < n && colon > k && (colon + 1 == n || s[colon + 1] == ' ') && s[k] != '"' && s[k] != '\'')
            {
                tokens.Add(new SyntaxToken(k, colon - k, TokenClass.Attribute));
                i = colon + 1;
            }
        }

        while (i < n)
        {
            var c = s[i];
            if (c == '"' || (c == '\'' && lang == SyntaxLanguage.Yaml))
            {
                var end = ScanQuoted(s, i + 1, c, c == '"');
                var next = FirstNonSpace(s, end);
                var isKey = lang == SyntaxLanguage.Json && next < n && s[next] == ':';
                tokens.Add(new SyntaxToken(i, end - i, isKey ? TokenClass.Attribute : TokenClass.String));
                i = end;
                continue;
            }
            if (lang == SyntaxLanguage.Yaml && c == '#' && i > 0 && s[i - 1] == ' ')
            {
                tokens.Add(new SyntaxToken(i, n - i, TokenClass.Comment));
                return;
            }
            if (char.IsDigit(c) || (c == '-' && i + 1 < n && char.IsDigit(s[i + 1])))
            {
                var start = i++;
                while (i < n && (char.IsLetterOrDigit(s[i]) || s[i] is '.' or '+' or '-')) i++;
                tokens.Add(new SyntaxToken(start, i - start, TokenClass.Number));
                continue;
            }
            if (char.IsLetter(c))
            {
                var start = i;
                while (i < n && char.IsLetter(s[i])) i++;
                var w = s[start..i];
                if (w is "true" or "false" or "null" or "True" or "False" or "yes" or "no" or "~")
                {
                    tokens.Add(new SyntaxToken(start, i - start, TokenClass.Keyword));
                }
                continue;
            }
            i++;
        }
    }

    // ---------- helpers ----------

    private static int Find(ReadOnlySpan<char> s, int from, ReadOnlySpan<char> value)
    {
        int at = s[from..].IndexOf(value);
        return at < 0 ? -1 : from + at;
    }

    private static int Find(ReadOnlySpan<char> s, int from, char value)
    {
        int at = s[from..].IndexOf(value);
        return at < 0 ? -1 : from + at;
    }

    private static int ScanQuoted(ReadOnlySpan<char> s, int from, char quote, bool backslashEscapes, bool stopAtEol = true)
    {
        var i = from;
        while (i < s.Length)
        {
            var c = s[i];
            if (backslashEscapes && c == '\\')
            {
                i += 2;
                continue;
            }
            i++;
            if (c == quote)
            {
                return i;
            }
        }
        return stopAtEol ? s.Length : -1;
    }

    /// <summary>Returns index after the closing quote of a verbatim string body, or -1 if unclosed.</summary>
    private static int ScanVerbatim(ReadOnlySpan<char> s, int from)
    {
        var i = from;
        while (i < s.Length)
        {
            if (s[i] == '"')
            {
                if (i + 1 < s.Length && s[i + 1] == '"')
                {
                    i += 2;
                    continue;
                }
                return i + 1;
            }
            i++;
        }
        return -1;
    }

    private static int FindRawClose(ReadOnlySpan<char> s, int from, int quoteCount)
    {
        var run = 0;
        for (var i = from; i < s.Length; i++)
        {
            run = s[i] == '"' ? run + 1 : 0;
            if (run == quoteCount)
            {
                return i + 1;
            }
        }
        return -1;
    }

    private static int FirstNonSpace(ReadOnlySpan<char> s, int from)
    {
        var i = from;
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        return i;
    }

    private static bool IsIdentStart(char c) => char.IsLetter(c) || c == '_';
    private static bool IsIdentPart(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static bool IsAllUpper(ReadOnlySpan<char> w)
    {
        foreach (var ch in w)
        {
            if (char.IsLower(ch)) return false;
        }
        return true;
    }

    private sealed class Grammar
    {
        public required SyntaxLanguage Language { get; init; }
        public HashSet<string> Keywords { get; init; } = [];
        public HashSet<string> ControlKeywords { get; init; } = [];
        public string? LineComment { get; init; } = "//";
        public bool BlockComments { get; init; } = true;
        public bool HashComment { get; init; }
        public bool HashPreprocessor { get; init; }
        public bool SingleQuoteStrings { get; init; }
        public bool BackslashEscapes { get; init; } = true;
        public bool DollarVariables { get; init; }
        public bool DashedIdentifiers { get; init; }
        public bool IdentifierHeuristics { get; init; } = true;

        private static readonly Dictionary<SyntaxLanguage, Grammar> Cache = new();
        private static readonly object CacheLock = new();

        public static Grammar For(SyntaxLanguage lang)
        {
            lock (CacheLock)
            {
                if (!Cache.TryGetValue(lang, out var g))
                {
                    g = Create(lang);
                    Cache[lang] = g;
                }
                return g;
            }
        }

        private static HashSet<string> Set(string words, bool ci = false) =>
            new(words.Split(' ', StringSplitOptions.RemoveEmptyEntries), ci ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        private const string CommonControl = "if else for while do switch case default break continue return throw try catch finally goto";

        private static Grammar Create(SyntaxLanguage lang) => lang switch
        {
            SyntaxLanguage.CSharp => new Grammar
            {
                Language = lang,
                HashPreprocessor = true,
                ControlKeywords = Set(CommonControl + " foreach in await yield when"),
                Keywords = Set("abstract as base bool byte char checked class const decimal delegate double enum event explicit extern false fixed float implicit int interface internal is lock long namespace new null object operator out override params private protected public readonly ref sbyte sealed short sizeof stackalloc static string struct this true typeof uint ulong unchecked unsafe ushort using virtual void volatile var dynamic async get set init value record required file global nameof where select from orderby group into let join on equals by ascending descending not and or with scoped nint nuint partial add remove alias managed unmanaged notnull args")
            },
            SyntaxLanguage.JavaScript => new Grammar
            {
                Language = lang,
                SingleQuoteStrings = true,
                ControlKeywords = Set(CommonControl + " of in await yield"),
                Keywords = Set("var let const function class extends new this super null undefined true false typeof instanceof void delete import export from as default async static get set interface type enum implements private public protected readonly declare namespace module abstract keyof infer is any unknown never string number boolean symbol bigint object satisfies")
            },
            SyntaxLanguage.Java => new Grammar
            {
                Language = lang,
                ControlKeywords = Set(CommonControl + " when"),
                Keywords = Set("abstract boolean byte char class const double enum extends final float implements import instanceof int interface long native new null package private protected public short static strictfp super synchronized this throws transient true false void volatile var val fun object companion data sealed override open internal lateinit suspend let struct func init self import protocol extension guard")
            },
            SyntaxLanguage.Cpp => new Grammar
            {
                Language = lang,
                HashPreprocessor = true,
                ControlKeywords = Set(CommonControl + " co_await co_return co_yield"),
                Keywords = Set("auto bool char class const constexpr consteval delete double enum explicit extern false float friend inline int long mutable namespace new noexcept nullptr operator private protected public register short signed sizeof static static_cast dynamic_cast reinterpret_cast const_cast struct template this true typedef typename union unsigned using virtual void volatile override final")
            },
            SyntaxLanguage.Go => new Grammar
            {
                Language = lang,
                ControlKeywords = Set("if else for switch case default break continue return goto fallthrough select defer go range"),
                Keywords = Set("package import func var const type struct interface map chan nil true false iota bool byte rune int int8 int16 int32 int64 uint uint8 uint16 uint32 uint64 float32 float64 string error any")
            },
            SyntaxLanguage.Rust => new Grammar
            {
                Language = lang,
                ControlKeywords = Set("if else for while loop match break continue return in await"),
                Keywords = Set("as async const crate dyn enum extern false fn impl let mod move mut pub ref self Self static struct super trait true type unsafe use where i8 i16 i32 i64 i128 isize u8 u16 u32 u64 u128 usize f32 f64 bool char str")
            },
            SyntaxLanguage.Python => new Grammar
            {
                Language = lang,
                LineComment = null,
                BlockComments = false,
                HashComment = true,
                SingleQuoteStrings = true,
                ControlKeywords = Set("if elif else for while break continue return raise try except finally with yield await pass match case"),
                Keywords = Set("and as assert async class def del from global import in is lambda nonlocal not or None True False self")
            },
            SyntaxLanguage.Sql => new Grammar
            {
                Language = lang,
                LineComment = null,
                SingleQuoteStrings = true,
                BackslashEscapes = false,
                IdentifierHeuristics = false,
                ControlKeywords = Set("if else begin end while return case when then", ci: true),
                Keywords = Set("select from where and or not insert into values update set delete create alter drop table view index procedure function trigger as on join inner left right outer full cross group by order having distinct top limit offset union all exists in is null like between declare with primary key foreign references default constraint int bigint varchar nvarchar char text datetime date bit decimal float uniqueidentifier go exec execute merge output asc desc count sum avg min max cast convert coalesce isnull", ci: true)
            },
            SyntaxLanguage.PowerShell => new Grammar
            {
                Language = lang,
                LineComment = null,
                BlockComments = false,
                HashComment = true,
                SingleQuoteStrings = true,
                BackslashEscapes = false,
                DollarVariables = true,
                DashedIdentifiers = true,
                IdentifierHeuristics = false,
                ControlKeywords = Set("if elseif else foreach for while do until switch break continue return throw try catch finally trap exit", ci: true),
                Keywords = Set("function param begin process end filter class enum using module in", ci: true)
            },
            _ => new Grammar // Shell
            {
                Language = lang,
                LineComment = null,
                BlockComments = false,
                HashComment = true,
                SingleQuoteStrings = true,
                BackslashEscapes = true,
                DollarVariables = true,
                IdentifierHeuristics = false,
                ControlKeywords = Set("if then else elif fi for while until do done case esac in return exit break continue"),
                Keywords = Set("function local export readonly declare set unset echo source true false FROM RUN CMD COPY ADD ENV ARG WORKDIR ENTRYPOINT EXPOSE USER LABEL VOLUME")
            }
        };
    }
}
