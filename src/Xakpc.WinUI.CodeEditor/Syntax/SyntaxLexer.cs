using System.Buffers;
using System.Runtime.CompilerServices;
using static Xakpc.WinUI.CodeEditor.Syntax.SyntaxGrammars;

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

/// <summary>Optional font and text-decoration flags for a syntax token.</summary>
[Flags]
public enum TokenStyle : byte
{
    /// <summary>Use default styling for the token class (comments render italic by default).</summary>
    None = 0,
    /// <summary>Render the token with bold font weight.</summary>
    Bold = 1,
    /// <summary>Render the token with italic font style.</summary>
    Italic = 2,
    /// <summary>Render the token with an underline.</summary>
    Underline = 4,
    /// <summary>Explicitly force normal upright style even for roles that default to italic.</summary>
    Regular = 8
}

/// <summary>UTF-16 span within one logical line.</summary>
/// <param name="Start">Zero-based UTF-16 start column within the line.</param>
/// <param name="Length">Span length in UTF-16 code units.</param>
/// <param name="Class">Semantic token role for default theme color lookup.</param>
/// <param name="Style">Optional font weight, italic, and underline flags.</param>
/// <param name="PaletteSlot">Optional custom palette slot (1..255) resolved via <see cref="ISyntaxStylePalette"/>; 0 uses <paramref name="Class"/>.</param>
public readonly record struct SyntaxToken(
    int Start,
    int Length,
    TokenClass Class,
    TokenStyle Style = TokenStyle.None,
    byte PaletteSlot = 0);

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
    Shell,
    /// <summary>Markdown grammar.</summary>
    Markdown,
    /// <summary>Blood grammar.</summary>
    Blood
}

/// <summary>
/// Allocation-light, SIMD-accelerated lexical highlighter. Classifies keywords, strings,
/// comments, numbers, preprocessor lines, tags, and identifier heuristics (method = identifier
/// followed by '(', type = PascalCase identifier not after '.').
/// Cross-line state (block comments, verbatim/raw/template/triple strings, XML comments/tags/CDATA,
/// Markdown fences) is packed into a single <see cref="int"/>.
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
            ".md" or ".markdown" or ".mdown" or ".mkd" => SyntaxLanguage.Markdown,
            ".blood" => SyntaxLanguage.Blood,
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
        if (language == SyntaxLanguage.Plain) return 0;
        if (language == SyntaxLanguage.Markdown) return MarkdownLexer.TokenizeLine(line, stateIn, tokens);
        if (language == SyntaxLanguage.Blood) return BloodLexer.TokenizeLine(line, stateIn, tokens);
        if (line.IsEmpty) return stateIn;

        if (language == SyntaxLanguage.Json)
        {
            LexJson(line, tokens, 0, int.MaxValue);
            return 0;
        }
        if (language == SyntaxLanguage.Yaml)
        {
            LexYaml(line, tokens, 0, int.MaxValue);
            return 0;
        }

        var state = Unpack(stateIn);
        if (language == SyntaxLanguage.Xml)
        {
            LexXml(line, tokens, ref state, 0, int.MaxValue);
        }
        else
        {
            LexCode(line, tokens, ref state, SyntaxGrammars.For(language), 0, int.MaxValue);
        }
        return Pack(state);
    }

    /// <summary>
    /// Computes the packed end-of-line state without emitting any tokens.
    /// Guaranteed to match the return value of <see cref="TokenizeLine"/>.
    /// </summary>
    public static int ScanLineState(ReadOnlySpan<char> line, SyntaxLanguage language, int stateIn)
    {
        if (language is SyntaxLanguage.Plain or SyntaxLanguage.Json or SyntaxLanguage.Yaml or SyntaxLanguage.Shell)
            return 0;
        if (language == SyntaxLanguage.Markdown)
            return MarkdownLexer.ScanLineState(line, stateIn);
        if (language == SyntaxLanguage.Blood)
            return BloodLexer.ScanLineState(line, stateIn);
        if (line.IsEmpty)
            return stateIn;

        var state = Unpack(stateIn);
        if (language == SyntaxLanguage.Xml)
        {
            ScanXmlState(line, ref state);
        }
        else
        {
            ScanCodeState(line, ref state, SyntaxGrammars.For(language));
        }
        return Pack(state);
    }

    /// <summary>
    /// Emits only tokens overlapping [<paramref name="clipStart"/>, <paramref name="clipEnd"/>)
    /// and stops scanning once past <paramref name="clipEnd"/>. Used for horizontally windowed long lines.
    /// </summary>
    internal static void TokenizeWindow(
        ReadOnlySpan<char> line, SyntaxLanguage language, int stateIn, List<SyntaxToken> tokens, int clipStart, int clipEnd)
    {
        if (language == SyntaxLanguage.Plain || line.IsEmpty || clipStart >= clipEnd) return;
        if (language == SyntaxLanguage.Markdown)
        {
            MarkdownLexer.TokenizeLine(line, stateIn, tokens, clipStart, clipEnd);
            return;
        }
        if (language == SyntaxLanguage.Blood)
        {
            BloodLexer.TokenizeLine(line, stateIn, tokens, clipStart, clipEnd);
            return;
        }
        if (language == SyntaxLanguage.Json)
        {
            LexJson(line, tokens, clipStart, clipEnd);
            return;
        }
        if (language == SyntaxLanguage.Yaml)
        {
            LexYaml(line, tokens, clipStart, clipEnd);
            return;
        }

        var state = Unpack(stateIn);
        if (language == SyntaxLanguage.Xml)
            LexXml(line, tokens, ref state, clipStart, clipEnd);
        else
            LexCode(line, tokens, ref state, SyntaxGrammars.For(language), clipStart, clipEnd);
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
        XmlTag,
        XmlCdata
    }

    private struct LexState
    {
        public Mode Mode;
        public int Count; // RawQuoteCount (C# quotes / Rust hashes) or nested BlockComment depth (Rust)
        public char TripleQuote;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static LexState Unpack(int stateIn) => new()
    {
        Mode = (Mode)(stateIn & 255),
        Count = (stateIn >> 8) & 255,
        TripleQuote = (char)(stateIn >> 16)
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Pack(in LexState state) => state.Mode switch
    {
        Mode.RawString or Mode.BlockComment => (int)state.Mode | (Math.Min(255, state.Count) << 8),
        Mode.TripleString => (int)state.Mode | (state.TripleQuote << 16),
        _ => (int)state.Mode
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddToken(List<SyntaxToken> tokens, int start, int length, TokenClass kind, int clipStart, int clipEnd)
    {
        if (start < clipEnd && start + length > clipStart)
        {
            tokens.Add(new SyntaxToken(start, length, kind));
        }
    }

    // ---------- C-like / script languages: full tokenization ----------

    private static void LexCode(
        ReadOnlySpan<char> s, List<SyntaxToken> tokens, ref LexState st, Grammar g, int clipStart, int clipEnd)
    {
        var i = 0;
        var n = s.Length;
        var lut = Ascii;
        var dispatch = CodeDispatch;
        var lang = g.Language;

        if (st.Mode != Mode.Normal)
        {
            i = ContinueMultiline(s, tokens, ref st, g, i, 0, clipStart, clipEnd);
            if (i >= clipEnd) return;
        }

        if (st.Mode == Mode.Normal && g.HashPreprocessor)
        {
            var first = FirstNonSpace(s, i);
            if (first < n && s[first] == '#')
            {
                AddToken(tokens, first, n - first, TokenClass.Preprocessor, clipStart, clipEnd);
                return;
            }
            i = first;
        }

        int limit = Math.Min(n, clipEnd);
        while (i < limit && st.Mode == Mode.Normal)
        {
            var c = s[i];
            byte action = c < 128 ? dispatch[c] : (char.IsLetter(c) ? ActIdent : char.IsWhiteSpace(c) ? ActSpace : ActSkip);

            if (action == ActSkip)
            {
                i++;
                continue;
            }

            if (action == ActSpace)
            {
                i++;
                while (i < limit && s[i] == ' ') i++;
                continue;
            }

            if (action == ActIdent)
            {
                // Language-specific prefixed strings that start with letters (Rust r"/r#"/br#", Python r"/f"/b"/u").
                if (lang == SyntaxLanguage.Rust && (c == 'r' || c == 'b') &&
                    TryRustRawString(s, tokens, ref st, ref i, clipStart, clipEnd))
                {
                    continue;
                }
                if (lang == SyntaxLanguage.Python && IsPythonStringPrefix(c) &&
                    TryPythonPrefixedString(s, tokens, ref st, ref i, clipStart, clipEnd))
                {
                    continue;
                }

                int start = i;
                i++;
                if (!g.DashedIdentifiers)
                {
                    while (i < n)
                    {
                        char ch = s[i];
                        if (ch < 128)
                        {
                            if ((lut[ch] & FlagIdentPart) == 0) break;
                        }
                        else if (!char.IsLetterOrDigit(ch))
                        {
                            break;
                        }
                        i++;
                    }
                }
                else
                {
                    while (i < n)
                    {
                        char ch = s[i];
                        if (IsIdentPart(ch))
                        {
                            i++;
                        }
                        else if (ch == '-' && i + 1 < n && IsAsciiOrUnicodeLetter(s[i + 1]))
                        {
                            i++;
                        }
                        else
                        {
                            break;
                        }
                    }
                }

                if (i <= clipStart) continue;

                var word = s[start..i];
                if (g.TryClassifyKeyword(word, out var kwRole))
                {
                    AddToken(tokens, start, i - start, kwRole, clipStart, clipEnd);
                }
                else if (lang == SyntaxLanguage.PowerShell && word.Contains('-'))
                {
                    AddToken(tokens, start, i - start, TokenClass.Method, clipStart, clipEnd);
                }
                else if (g.IdentifierHeuristics)
                {
                    int next = FirstNonSpace(s, i);
                    bool prevIsDot = start > 0 && s[start - 1] == '.';
                    if (next < n && s[next] == '(')
                    {
                        AddToken(tokens, start, i - start, TokenClass.Method, clipStart, clipEnd);
                    }
                    else if (!prevIsDot && word.Length > 1 && IsUpperStartNotAllUpper(word))
                    {
                        AddToken(tokens, start, i - start, TokenClass.Type, clipStart, clipEnd);
                    }
                }
                continue;
            }

            if (action == ActDigit)
            {
                int start = i;
                i = ScanNumber(s, i, g.DigitSeparators);
                AddToken(tokens, start, i - start, TokenClass.Number, clipStart, clipEnd);
                continue;
            }

            // ActSpecial: '/', '#', '-', '<', '"', '\'', '`', '@', '$', '.'
            switch (c)
            {
                case '/':
                    if (i + 1 < n)
                    {
                        char next = s[i + 1];
                        if (g.SlashLineComment && next == '/')
                        {
                            AddToken(tokens, i, n - i, TokenClass.Comment, clipStart, clipEnd);
                            return;
                        }
                        if (g.BlockComments && next == '*')
                        {
                            st.Mode = Mode.BlockComment;
                            st.Count = g.NestedBlockComments ? 1 : 0;
                            i = ContinueMultiline(s, tokens, ref st, g, i, 2, clipStart, clipEnd);
                            continue;
                        }
                    }
                    i++;
                    continue;

                case '#':
                    if (g.HashComment)
                    {
                        AddToken(tokens, i, n - i, TokenClass.Comment, clipStart, clipEnd);
                        return;
                    }
                    i++;
                    continue;

                case '-':
                    if (g.DoubleDashComment && i + 1 < n && s[i + 1] == '-')
                    {
                        AddToken(tokens, i, n - i, TokenClass.Comment, clipStart, clipEnd);
                        return;
                    }
                    i++;
                    continue;

                case '<':
                    if (lang == SyntaxLanguage.PowerShell && i + 1 < n && s[i + 1] == '#')
                    {
                        st.Mode = Mode.BlockComment;
                        st.Count = 0;
                        i = ContinueMultiline(s, tokens, ref st, g, i, 2, clipStart, clipEnd);
                        continue;
                    }
                    i++;
                    continue;

                case '.':
                    if (i + 1 < n && (uint)(s[i + 1] - '0') <= 9u && (i == 0 || !IsIdentPart(s[i - 1])))
                    {
                        int start = i;
                        i = ScanNumber(s, i, g.DigitSeparators);
                        AddToken(tokens, start, i - start, TokenClass.Number, clipStart, clipEnd);
                        continue;
                    }
                    i++;
                    continue;

                case '`':
                    if (g.BacktickTemplateStrings)
                    {
                        st.Mode = Mode.TemplateString;
                        i = ContinueMultiline(s, tokens, ref st, g, i, 1, clipStart, clipEnd);
                        continue;
                    }
                    i++;
                    continue;

                case '@':
                    if (lang == SyntaxLanguage.CSharp)
                    {
                        if (TryCSharpString(s, tokens, ref st, ref i, clipStart, clipEnd)) continue;
                        if (i + 1 < n && IsIdentStart(s[i + 1]))
                        {
                            int start = i;
                            i += 2;
                            while (i < n && IsIdentPart(s[i])) i++;
                            if (i > clipStart && g.IdentifierHeuristics)
                            {
                                int next = FirstNonSpace(s, i);
                                if (next < n && s[next] == '(')
                                    AddToken(tokens, start, i - start, TokenClass.Method, clipStart, clipEnd);
                            }
                            continue;
                        }
                    }
                    i++;
                    continue;

                case '$':
                    if (lang == SyntaxLanguage.CSharp && TryCSharpString(s, tokens, ref st, ref i, clipStart, clipEnd))
                    {
                        continue;
                    }
                    if (g.DollarVariables && i + 1 < n && (IsIdentStart(s[i + 1]) || s[i + 1] == '{'))
                    {
                        int start = i;
                        i++;
                        if (s[i] == '{')
                        {
                            int rel = s[i..].IndexOf('}');
                            i = rel < 0 ? n : i + rel + 1;
                        }
                        else
                        {
                            while (i < n && (IsIdentPart(s[i]) || s[i] == ':')) i++;
                        }
                        AddToken(tokens, start, i - start, TokenClass.Variable, clipStart, clipEnd);
                        continue;
                    }
                    i++;
                    continue;

                case '"':
                    if (lang == SyntaxLanguage.CSharp && TryCSharpString(s, tokens, ref st, ref i, clipStart, clipEnd))
                    {
                        continue;
                    }
                    if (lang == SyntaxLanguage.Python && i + 2 < n && s[i + 1] == '"' && s[i + 2] == '"')
                    {
                        st.Mode = Mode.TripleString;
                        st.TripleQuote = '"';
                        i = ContinueMultiline(s, tokens, ref st, g, i, 3, clipStart, clipEnd);
                        continue;
                    }
                    {
                        int end = lang == SyntaxLanguage.PowerShell
                            ? ScanQuotedWithEscape(s, i + 1, '"', '`', stopAtEol: true)
                            : ScanQuoted(s, i + 1, '"', g.BackslashEscapes, stopAtEol: true);
                        AddToken(tokens, i, end - i, TokenClass.String, clipStart, clipEnd);
                        i = end;
                    }
                    continue;

                case '\'':
                    if (lang == SyntaxLanguage.CSharp && TryCSharpString(s, tokens, ref st, ref i, clipStart, clipEnd))
                    {
                        continue;
                    }
                    if (lang == SyntaxLanguage.Python && i + 2 < n && s[i + 1] == '\'' && s[i + 2] == '\'')
                    {
                        st.Mode = Mode.TripleString;
                        st.TripleQuote = '\'';
                        i = ContinueMultiline(s, tokens, ref st, g, i, 3, clipStart, clipEnd);
                        continue;
                    }
                    if (g.SingleQuoteStrings)
                    {
                        int end = g.DoubledSingleQuoteEscapes
                            ? ScanDoubledQuote(s, i + 1, '\'')
                            : ScanQuoted(s, i + 1, '\'', g.BackslashEscapes, stopAtEol: true);
                        AddToken(tokens, i, end - i, TokenClass.String, clipStart, clipEnd);
                        i = end;
                        continue;
                    }
                    {
                        int maxLen = lang == SyntaxLanguage.Rust ? 12 : 8;
                        int endChar = ScanCharLiteral(s, i + 1, maxLen);
                        if (endChar > 0)
                        {
                            AddToken(tokens, i, endChar - i, TokenClass.String, clipStart, clipEnd);
                            i = endChar;
                            continue;
                        }
                    }
                    i++;
                    continue;

                default:
                    i++;
                    continue;
            }
        }
    }

    // ---------- C-like / script languages: SIMD state-only fast path ----------

    private static void ScanCodeState(ReadOnlySpan<char> s, ref LexState st, Grammar g)
    {
        if (!g.HasCrossLineState)
        {
            st.Mode = Mode.Normal;
            return;
        }

        int i = 0;
        int n = s.Length;
        var lang = g.Language;

        if (st.Mode != Mode.Normal)
        {
            i = ContinueMultilineStateOnly(s, ref st, g, i, 0);
        }

        if (st.Mode == Mode.Normal && g.HashPreprocessor)
        {
            int first = FirstNonSpace(s, i);
            if (first < n && s[first] == '#')
            {
                return;
            }
            i = first;
        }

        var triggers = g.StateTriggers!;
        while (i < n && st.Mode == Mode.Normal)
        {
            int rel = s[i..].IndexOfAny(triggers);
            if (rel < 0) return;
            i += rel;
            char c = s[i];

            if (c == '/')
            {
                if (i + 1 < n)
                {
                    char next = s[i + 1];
                    if (g.SlashLineComment && next == '/') return;
                    if (g.BlockComments && next == '*')
                    {
                        st.Mode = Mode.BlockComment;
                        st.Count = g.NestedBlockComments ? 1 : 0;
                        i = ContinueMultilineStateOnly(s, ref st, g, i, 2);
                        continue;
                    }
                }
                i++;
                continue;
            }

            if (c == '#' && g.HashComment) return;

            if (c == '-' && g.DoubleDashComment)
            {
                if (i + 1 < n && s[i + 1] == '-') return;
                i++;
                continue;
            }

            if (c == '<' && lang == SyntaxLanguage.PowerShell)
            {
                if (i + 1 < n && s[i + 1] == '#')
                {
                    st.Mode = Mode.BlockComment;
                    st.Count = 0;
                    i = ContinueMultilineStateOnly(s, ref st, g, i, 2);
                    continue;
                }
                i++;
                continue;
            }

            if (lang == SyntaxLanguage.CSharp && (c is '"' or '\'' or '@' or '$'))
            {
                if (TryCSharpStringStateOnly(s, ref st, ref i)) continue;
                i++;
                continue;
            }

            if (lang == SyntaxLanguage.Rust && c == '"')
            {
                // Detect Rust raw strings (r"...", r#"..."#, br#"..."#) by looking backward from '"',
                // keeping 'r' out of StateTriggers so normal Rust code scans at full SIMD speed.
                int p = i - 1;
                int hashes = 0;
                while (p >= 0 && s[p] == '#') { hashes++; p--; }
                if (p >= 0 && s[p] == 'r' &&
                    (p == 0 || !IsIdentPart(s[p - 1]) || (s[p - 1] == 'b' && (p == 1 || !IsIdentPart(s[p - 2])))))
                {
                    int close = FindHashRawClose(s, i + 1, hashes);
                    if (close >= 0)
                    {
                        i = close;
                    }
                    else
                    {
                        st.Mode = Mode.RawString;
                        st.Count = hashes;
                        return;
                    }
                    continue;
                }
                i = ScanQuoted(s, i + 1, '"', g.BackslashEscapes, stopAtEol: true);
                continue;
            }

            if (lang == SyntaxLanguage.Python && (c == '"' || c == '\'') && i + 2 < n && s[i + 1] == c && s[i + 2] == c)
            {
                st.Mode = Mode.TripleString;
                st.TripleQuote = c;
                i = ContinueMultilineStateOnly(s, ref st, g, i, 3);
                continue;
            }

            if (c == '`' && g.BacktickTemplateStrings)
            {
                st.Mode = Mode.TemplateString;
                i = ContinueMultilineStateOnly(s, ref st, g, i, 1);
                continue;
            }

            if (c == '"')
            {
                i = lang == SyntaxLanguage.PowerShell
                    ? ScanQuotedWithEscape(s, i + 1, '"', '`', stopAtEol: true)
                    : ScanQuoted(s, i + 1, '"', g.BackslashEscapes, stopAtEol: true);
                continue;
            }

            if (c == '\'')
            {
                if (g.SingleQuoteStrings)
                {
                    i = g.DoubledSingleQuoteEscapes
                        ? ScanDoubledQuote(s, i + 1, '\'')
                        : ScanQuoted(s, i + 1, '\'', g.BackslashEscapes, stopAtEol: true);
                }
                else
                {
                    int maxLen = lang == SyntaxLanguage.Rust ? 12 : 8;
                    int endChar = ScanCharLiteral(s, i + 1, maxLen);
                    i = endChar > 0 ? endChar : i + 1;
                }
                continue;
            }

            i++;
        }
    }

    // ---------- Language-specific string scanners ----------

    /// <summary>Handles C# regular, verbatim (@"), interpolated ($"), and raw (""" / $$""") strings and char literals.</summary>
    private static bool TryCSharpString(
        ReadOnlySpan<char> s, List<SyntaxToken> tokens, ref LexState st, ref int i, int clipStart, int clipEnd)
    {
        var n = s.Length;
        var j = i;
        var verbatim = false;
        int dollars = 0;

        while (j < n)
        {
            char ch = s[j];
            if (ch == '$') { dollars++; j++; }
            else if (ch == '@' && !verbatim && dollars <= 1) { verbatim = true; j++; }
            else break;
        }

        if (j >= n || s[j] != '"')
        {
            if (j == i && s[i] == '\'')
            {
                int end = ScanQuoted(s, i + 1, '\'', true, stopAtEol: true);
                AddToken(tokens, i, end - i, TokenClass.String, clipStart, clipEnd);
                i = end;
                return true;
            }
            return false;
        }

        // Multiple '$' prefixes are only valid for raw strings ("""...).
        int q = 0;
        while (j + q < n && s[j + q] == '"') q++;
        if (q >= 3 && !verbatim)
        {
            st.Mode = Mode.RawString;
            st.Count = q;
            int close = FindRawClose(s, j + q, q);
            if (close >= 0)
            {
                st.Mode = Mode.Normal;
                AddToken(tokens, i, close - i, TokenClass.String, clipStart, clipEnd);
                i = close;
            }
            else
            {
                AddToken(tokens, i, n - i, TokenClass.String, clipStart, clipEnd);
                i = n;
            }
            return true;
        }

        if (dollars > 1) return false;

        if (verbatim)
        {
            int end = ScanVerbatim(s, j + 1);
            if (end < 0)
            {
                st.Mode = Mode.VerbatimString;
                AddToken(tokens, i, n - i, TokenClass.String, clipStart, clipEnd);
                i = n;
            }
            else
            {
                AddToken(tokens, i, end - i, TokenClass.String, clipStart, clipEnd);
                i = end;
            }
            return true;
        }

        int stop = ScanQuoted(s, j + 1, '"', true, stopAtEol: true);
        AddToken(tokens, i, stop - i, TokenClass.String, clipStart, clipEnd);
        i = stop;
        return true;
    }

    private static bool TryCSharpStringStateOnly(ReadOnlySpan<char> s, ref LexState st, ref int i)
    {
        var n = s.Length;
        var j = i;
        var verbatim = false;
        int dollars = 0;

        while (j < n)
        {
            char ch = s[j];
            if (ch == '$') { dollars++; j++; }
            else if (ch == '@' && !verbatim && dollars <= 1) { verbatim = true; j++; }
            else break;
        }

        if (j >= n || s[j] != '"')
        {
            if (j == i && s[i] == '\'')
            {
                i = ScanQuoted(s, i + 1, '\'', true, stopAtEol: true);
                return true;
            }
            return false;
        }

        int q = 0;
        while (j + q < n && s[j + q] == '"') q++;
        if (q >= 3 && !verbatim)
        {
            st.Mode = Mode.RawString;
            st.Count = q;
            int close = FindRawClose(s, j + q, q);
            if (close >= 0)
            {
                st.Mode = Mode.Normal;
                i = close;
            }
            else
            {
                i = n;
            }
            return true;
        }

        if (dollars > 1) return false;

        if (verbatim)
        {
            int end = ScanVerbatim(s, j + 1);
            if (end < 0)
            {
                st.Mode = Mode.VerbatimString;
                i = n;
            }
            else
            {
                i = end;
            }
            return true;
        }

        i = ScanQuoted(s, j + 1, '"', true, stopAtEol: true);
        return true;
    }

    private static bool TryRustRawString(
        ReadOnlySpan<char> s, List<SyntaxToken> tokens, ref LexState st, ref int i, int clipStart, int clipEnd)
    {
        int start = i;
        int rPos = s[i] == 'r' ? i : (i + 1 < s.Length && s[i + 1] == 'r' ? i + 1 : -1);
        if (rPos < 0) return false;
        return TryRustRawStringFromR(s, tokens, ref st, ref i, rPos, clipStart, clipEnd, start);
    }

    private static bool TryRustRawStringFromR(
        ReadOnlySpan<char> s, List<SyntaxToken>? tokens, ref LexState st, ref int i, int rPos,
        int clipStart, int clipEnd, int tokenStart = -1)
    {
        int n = s.Length;
        int j = rPos + 1;
        int hashes = 0;
        while (j < n && s[j] == '#') { hashes++; j++; }
        if (j >= n || s[j] != '"') return false;

        int start = tokenStart >= 0 ? tokenStart : rPos;
        int close = FindHashRawClose(s, j + 1, hashes);
        if (close >= 0)
        {
            if (tokens is not null)
                AddToken(tokens, start, close - start, TokenClass.String, clipStart, clipEnd);
            i = close;
        }
        else
        {
            st.Mode = Mode.RawString;
            st.Count = hashes;
            if (tokens is not null)
                AddToken(tokens, start, n - start, TokenClass.String, clipStart, clipEnd);
            i = n;
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPythonStringPrefix(char c) => c is 'r' or 'R' or 'f' or 'F' or 'b' or 'B' or 'u' or 'U';

    private static bool TryPythonPrefixedString(
        ReadOnlySpan<char> s, List<SyntaxToken> tokens, ref LexState st, ref int i, int clipStart, int clipEnd)
    {
        int n = s.Length;
        int j = i + 1;
        if (j < n && IsPythonStringPrefix(s[j])) j++;
        if (j >= n || (s[j] != '"' && s[j] != '\'')) return false;

        char q = s[j];
        if (j + 2 < n && s[j + 1] == q && s[j + 2] == q)
        {
            st.Mode = Mode.TripleString;
            st.TripleQuote = q;
            i = ContinueMultiline(s, tokens, ref st, SyntaxGrammars.For(SyntaxLanguage.Python), i, j - i + 3, clipStart, clipEnd);
            return true;
        }

        int end = ScanQuoted(s, j + 1, q, backslashEscapes: true, stopAtEol: true);
        AddToken(tokens, i, end - i, TokenClass.String, clipStart, clipEnd);
        i = end;
        return true;
    }

    private static int ContinueMultiline(
        ReadOnlySpan<char> s, List<SyntaxToken> tokens, ref LexState st, Grammar g,
        int start, int startOffset, int clipStart, int clipEnd)
    {
        var n = s.Length;
        var from = Math.Min(n, start + startOffset);
        TokenClass kind = st.Mode == Mode.BlockComment ? TokenClass.Comment : TokenClass.String;
        int end = ContinueMultilineStateOnly(s, ref st, g, start, startOffset);
        AddToken(tokens, start, end - start, kind, clipStart, clipEnd);
        return end;
    }

    private static int ContinueMultilineStateOnly(
        ReadOnlySpan<char> s, ref LexState st, Grammar g, int start, int startOffset)
    {
        var n = s.Length;
        var from = Math.Min(n, start + startOffset);
        switch (st.Mode)
        {
            case Mode.BlockComment:
                {
                    if (g.NestedBlockComments)
                    {
                        int depth = Math.Max(1, st.Count);
                        int pos = from;
                        while (pos < n)
                        {
                            int rel = s[pos..].IndexOfAny('/', '*');
                            if (rel < 0)
                            {
                                st.Count = depth;
                                return n;
                            }
                            pos += rel;
                            if (pos + 1 < n)
                            {
                                if (s[pos] == '/' && s[pos + 1] == '*')
                                {
                                    depth++;
                                    pos += 2;
                                    continue;
                                }
                                if (s[pos] == '*' && s[pos + 1] == '/')
                                {
                                    depth--;
                                    pos += 2;
                                    if (depth == 0)
                                    {
                                        st.Mode = Mode.Normal;
                                        st.Count = 0;
                                        return pos;
                                    }
                                    continue;
                                }
                            }
                            pos++;
                        }
                        st.Count = depth;
                        return n;
                    }

                    ReadOnlySpan<char> closer = g.Language == SyntaxLanguage.PowerShell ? "#>" : "*/";
                    int idx = Find(s, from, closer);
                    if (idx >= 0)
                    {
                        st.Mode = Mode.Normal;
                        st.Count = 0;
                        return idx + 2;
                    }
                    return n;
                }
            case Mode.VerbatimString:
                {
                    int close = ScanVerbatim(s, from);
                    if (close >= 0)
                    {
                        st.Mode = Mode.Normal;
                        return close;
                    }
                    return n;
                }
            case Mode.RawString:
                {
                    int close = g.Language == SyntaxLanguage.Rust
                        ? FindHashRawClose(s, from, st.Count)
                        : FindRawClose(s, from, st.Count);
                    if (close >= 0)
                    {
                        st.Mode = Mode.Normal;
                        st.Count = 0;
                        return close;
                    }
                    return n;
                }
            case Mode.TemplateString:
                {
                    int close = ScanQuoted(s, from, '`', g.BacktickEscapesInTemplate, stopAtEol: false);
                    if (close > 0)
                    {
                        st.Mode = Mode.Normal;
                        return close;
                    }
                    return n;
                }
            case Mode.TripleString:
                {
                    int close = FindTripleClose(s, from, st.TripleQuote);
                    if (close >= 0)
                    {
                        st.Mode = Mode.Normal;
                        st.TripleQuote = '\0';
                        return close;
                    }
                    return n;
                }
            default:
                return start;
        }
    }

    // ---------- XML / HTML ----------

    private static void LexXml(
        ReadOnlySpan<char> s, List<SyntaxToken> tokens, ref LexState st, int clipStart, int clipEnd)
    {
        var n = s.Length;
        var i = 0;
        while (i < n && i < clipEnd)
        {
            if (st.Mode == Mode.XmlComment)
            {
                int idx = Find(s, i, "-->");
                int end = idx < 0 ? n : idx + 3;
                AddToken(tokens, i, end - i, TokenClass.Comment, clipStart, clipEnd);
                if (idx >= 0) st.Mode = Mode.Normal;
                i = end;
                continue;
            }

            if (st.Mode == Mode.XmlCdata)
            {
                int idx = Find(s, i, "]]>");
                int end = idx < 0 ? n : idx + 3;
                AddToken(tokens, i, end - i, TokenClass.String, clipStart, clipEnd);
                if (idx >= 0) st.Mode = Mode.Normal;
                i = end;
                continue;
            }

            if (st.Mode == Mode.XmlTag)
            {
                while (i < n && s[i] <= ' ') i++;
                if (i >= n || i >= clipEnd) return;

                char c = s[i];
                if (c == '>' || ((c == '/' || c == '?') && i + 1 < n && s[i + 1] == '>'))
                {
                    int len = c == '>' ? 1 : 2;
                    AddToken(tokens, i, len, TokenClass.Tag, clipStart, clipEnd);
                    i += len;
                    st.Mode = Mode.Normal;
                    continue;
                }
                if (c == '"' || c == '\'')
                {
                    int end = Find(s, i + 1, c);
                    end = end < 0 ? n : end + 1;
                    AddToken(tokens, i, end - i, TokenClass.String, clipStart, clipEnd);
                    i = end;
                    continue;
                }
                if (IsXmlNameChar(c))
                {
                    int start = i;
                    i++;
                    while (i < n && IsXmlNameChar(s[i])) i++;
                    AddToken(tokens, start, i - start, TokenClass.Attribute, clipStart, clipEnd);
                    continue;
                }
                i++;
                continue;
            }

            // Normal text: SIMD jump straight to '<'
            int lt = Find(s, i, '<');
            if (lt < 0 || lt >= clipEnd) return;
            i = lt;

            if (s[i..].StartsWith("<!--", StringComparison.Ordinal))
            {
                int idx = Find(s, i + 4, "-->");
                int end = idx < 0 ? n : idx + 3;
                AddToken(tokens, i, end - i, TokenClass.Comment, clipStart, clipEnd);
                if (idx < 0) st.Mode = Mode.XmlComment;
                i = end;
                continue;
            }
            if (s[i..].StartsWith("<![CDATA[", StringComparison.Ordinal))
            {
                int idx = Find(s, i + 9, "]]>");
                int end = idx < 0 ? n : idx + 3;
                AddToken(tokens, i, end - i, TokenClass.String, clipStart, clipEnd);
                if (idx < 0) st.Mode = Mode.XmlCdata;
                i = end;
                continue;
            }

            int tagStart = i;
            i++;
            if (i < n && (s[i] == '/' || s[i] == '?' || s[i] == '!')) i++;
            int nameStart = i;
            while (i < n && IsXmlNameChar(s[i])) i++;
            if (i == nameStart) continue;

            var tagKind = s[tagStart + 1] is '?' or '!' ? TokenClass.Preprocessor : TokenClass.Tag;
            AddToken(tokens, tagStart, i - tagStart, tagKind, clipStart, clipEnd);
            st.Mode = Mode.XmlTag;
        }
    }

    private static void ScanXmlState(ReadOnlySpan<char> s, ref LexState st)
    {
        int n = s.Length;
        int i = 0;
        while (i < n)
        {
            if (st.Mode == Mode.XmlComment)
            {
                int idx = Find(s, i, "-->");
                if (idx < 0) return;
                st.Mode = Mode.Normal;
                i = idx + 3;
                continue;
            }

            if (st.Mode == Mode.XmlCdata)
            {
                int idx = Find(s, i, "]]>");
                if (idx < 0) return;
                st.Mode = Mode.Normal;
                i = idx + 3;
                continue;
            }

            if (st.Mode == Mode.XmlTag)
            {
                int rel = s[i..].IndexOfAny(XmlTagStateTriggers);
                if (rel < 0) return;
                i += rel;
                char c = s[i];
                if (c == '>')
                {
                    st.Mode = Mode.Normal;
                    i++;
                }
                else
                {
                    int end = Find(s, i + 1, c);
                    if (end < 0) return;
                    i = end + 1;
                }
                continue;
            }

            int lt = Find(s, i, '<');
            if (lt < 0) return;
            i = lt;

            if (s[i..].StartsWith("<!--", StringComparison.Ordinal))
            {
                int idx = Find(s, i + 4, "-->");
                if (idx < 0)
                {
                    st.Mode = Mode.XmlComment;
                    return;
                }
                i = idx + 3;
                continue;
            }
            if (s[i..].StartsWith("<![CDATA[", StringComparison.Ordinal))
            {
                int idx = Find(s, i + 9, "]]>");
                if (idx < 0)
                {
                    st.Mode = Mode.XmlCdata;
                    return;
                }
                i = idx + 3;
                continue;
            }

            i++;
            if (i < n && (s[i] == '/' || s[i] == '?' || s[i] == '!')) i++;
            int nameStart = i;
            while (i < n && IsXmlNameChar(s[i])) i++;
            if (i == nameStart) continue;

            st.Mode = Mode.XmlTag;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsXmlNameChar(char c) =>
        c < 128 ? (Ascii[c] & FlagXmlName) != 0 : char.IsLetterOrDigit(c);

    // ---------- JSON / YAML ----------

    private static void LexJson(ReadOnlySpan<char> s, List<SyntaxToken> tokens, int clipStart, int clipEnd)
    {
        int n = s.Length;
        int limit = Math.Min(n, clipEnd);
        int i = 0;

        while (i < limit)
        {
            char c = s[i];
            if (c == '"')
            {
                int end = ScanQuoted(s, i + 1, '"', backslashEscapes: true, stopAtEol: true);
                if (end > clipStart)
                {
                    int next = end;
                    while (next < n && (s[next] == ' ' || s[next] == '\t')) next++;
                    bool isKey = next < n && s[next] == ':';
                    AddToken(tokens, i, end - i, isKey ? TokenClass.Attribute : TokenClass.String, clipStart, clipEnd);
                }
                i = end;
                continue;
            }

            if ((uint)(c - '0') <= 9u || (c == '-' && i + 1 < n && (uint)(s[i + 1] - '0') <= 9u))
            {
                int start = i++;
                while (i < n)
                {
                    char ch = s[i];
                    if ((uint)(ch - '0') <= 9u || ch is '.' or 'e' or 'E' or '+' or '-') i++;
                    else break;
                }
                AddToken(tokens, start, i - start, TokenClass.Number, clipStart, clipEnd);
                continue;
            }

            if (c == 't' && i + 4 <= n && s[i + 1] == 'r' && s[i + 2] == 'u' && s[i + 3] == 'e' &&
                (i == 0 || !IsIdentPart(s[i - 1])) && (i + 4 == n || !IsIdentPart(s[i + 4])))
            {
                AddToken(tokens, i, 4, TokenClass.Keyword, clipStart, clipEnd);
                i += 4;
                continue;
            }
            if (c == 'f' && i + 5 <= n && s[i + 1] == 'a' && s[i + 2] == 'l' && s[i + 3] == 's' && s[i + 4] == 'e' &&
                (i == 0 || !IsIdentPart(s[i - 1])) && (i + 5 == n || !IsIdentPart(s[i + 5])))
            {
                AddToken(tokens, i, 5, TokenClass.Keyword, clipStart, clipEnd);
                i += 5;
                continue;
            }
            if (c == 'n' && i + 4 <= n && s[i + 1] == 'u' && s[i + 2] == 'l' && s[i + 3] == 'l' &&
                (i == 0 || !IsIdentPart(s[i - 1])) && (i + 4 == n || !IsIdentPart(s[i + 4])))
            {
                AddToken(tokens, i, 4, TokenClass.Keyword, clipStart, clipEnd);
                i += 4;
                continue;
            }

            i++;
        }
    }

    private static void LexYaml(ReadOnlySpan<char> s, List<SyntaxToken> tokens, int clipStart, int clipEnd)
    {
        int n = s.Length;
        int i = 0;

        int first = FirstNonSpace(s, 0);
        if (first >= n) return;
        if (s[first] == '#')
        {
            AddToken(tokens, first, n - first, TokenClass.Comment, clipStart, clipEnd);
            return;
        }

        // key: value
        int k = s[first] == '-' ? FirstNonSpace(s, first + 1) : first;
        int colon = k < n ? Find(s, k, ':') : -1;
        if (k < n && colon > k && (colon + 1 == n || s[colon + 1] == ' ') && s[k] != '"' && s[k] != '\'')
        {
            AddToken(tokens, k, colon - k, TokenClass.Attribute, clipStart, clipEnd);
            i = colon + 1;
        }

        while (i < n && i < clipEnd)
        {
            char c = s[i];
            if (c == ' ' || c == '\t')
            {
                i++;
                continue;
            }
            if (c == '"' || c == '\'')
            {
                int end = c == '"'
                    ? ScanQuoted(s, i + 1, '"', backslashEscapes: true, stopAtEol: true)
                    : ScanDoubledQuote(s, i + 1, '\'');
                AddToken(tokens, i, end - i, TokenClass.String, clipStart, clipEnd);
                i = end;
                continue;
            }
            if (c == '#' && i > 0 && (s[i - 1] == ' ' || s[i - 1] == '\t'))
            {
                AddToken(tokens, i, n - i, TokenClass.Comment, clipStart, clipEnd);
                return;
            }
            if ((uint)(c - '0') <= 9u || (c == '-' && i + 1 < n && (uint)(s[i + 1] - '0') <= 9u))
            {
                int start = i++;
                while (i < n && (IsIdentPart(s[i]) || s[i] is '.' or '+' or '-')) i++;
                AddToken(tokens, start, i - start, TokenClass.Number, clipStart, clipEnd);
                continue;
            }
            if (c == '~' && (i + 1 == n || IsSpace(s[i + 1])))
            {
                AddToken(tokens, i, 1, TokenClass.Keyword, clipStart, clipEnd);
                i++;
                continue;
            }
            if (IsAsciiOrUnicodeLetter(c))
            {
                int start = i++;
                while (i < n && IsAsciiOrUnicodeLetter(s[i])) i++;
                var w = s[start..i];
                if (w is "true" or "false" or "null" or "True" or "False" or "yes" or "no")
                {
                    AddToken(tokens, start, i - start, TokenClass.Keyword, clipStart, clipEnd);
                }
                continue;
            }
            i++;
        }
    }

    // ---------- SIMD-accelerated primitive helpers ----------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Find(ReadOnlySpan<char> s, int from, ReadOnlySpan<char> value)
    {
        int at = s[from..].IndexOf(value);
        return at < 0 ? -1 : from + at;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Find(ReadOnlySpan<char> s, int from, char value)
    {
        int at = s[from..].IndexOf(value);
        return at < 0 ? -1 : from + at;
    }

    internal static int ScanQuoted(ReadOnlySpan<char> s, int from, char quote, bool backslashEscapes, bool stopAtEol)
    {
        if (!backslashEscapes)
        {
            int idx = s[from..].IndexOf(quote);
            return idx >= 0 ? from + idx + 1 : (stopAtEol ? s.Length : -1);
        }

        int i = from;
        while (i < s.Length)
        {
            int rel = s[i..].IndexOfAny(quote, '\\');
            if (rel < 0) return stopAtEol ? s.Length : -1;
            i += rel;
            if (s[i] == '\\')
            {
                i += 2;
                continue;
            }
            return i + 1;
        }
        return stopAtEol ? s.Length : -1;
    }

    private static int ScanQuotedWithEscape(ReadOnlySpan<char> s, int from, char quote, char escape, bool stopAtEol)
    {
        int i = from;
        while (i < s.Length)
        {
            int rel = s[i..].IndexOfAny(quote, escape);
            if (rel < 0) return stopAtEol ? s.Length : -1;
            i += rel;
            if (s[i] == escape)
            {
                i += 2;
                continue;
            }
            return i + 1;
        }
        return stopAtEol ? s.Length : -1;
    }

    /// <summary>Scans a single-line string where doubled quotes ('') escape a literal quote.</summary>
    private static int ScanDoubledQuote(ReadOnlySpan<char> s, int from, char quote)
    {
        int i = from;
        while (i < s.Length)
        {
            int rel = s[i..].IndexOf(quote);
            if (rel < 0) return s.Length;
            i += rel;
            if (i + 1 < s.Length && s[i + 1] == quote)
            {
                i += 2;
                continue;
            }
            return i + 1;
        }
        return s.Length;
    }

    /// <summary>Returns index after the closing quote of a C# verbatim string body, or -1 if unclosed.</summary>
    private static int ScanVerbatim(ReadOnlySpan<char> s, int from)
    {
        int i = from;
        while (i < s.Length)
        {
            int rel = s[i..].IndexOf('"');
            if (rel < 0) return -1;
            i += rel;
            if (i + 1 < s.Length && s[i + 1] == '"')
            {
                i += 2;
                continue;
            }
            return i + 1;
        }
        return -1;
    }

    private static int FindRawClose(ReadOnlySpan<char> s, int from, int quoteCount)
    {
        int i = from;
        while (i < s.Length)
        {
            int rel = s[i..].IndexOf('"');
            if (rel < 0) return -1;
            i += rel;
            int run = 1;
            while (i + run < s.Length && s[i + run] == '"')
            {
                run++;
                if (run == quoteCount) return i + run;
            }
            if (run == quoteCount) return i + run;
            i += run;
        }
        return -1;
    }

    internal static int FindHashRawClose(ReadOnlySpan<char> s, int from, int hashCount)
    {
        int i = from;
        while (i < s.Length)
        {
            int rel = s[i..].IndexOf('"');
            if (rel < 0) return -1;
            i += rel + 1;
            int matched = 0;
            while (matched < hashCount && i + matched < s.Length && s[i + matched] == '#')
                matched++;
            if (matched == hashCount) return i + matched;
        }
        return -1;
    }

    private static int FindTripleClose(ReadOnlySpan<char> s, int from, char quote)
    {
        int i = from;
        while (i < s.Length)
        {
            int rel = s[i..].IndexOfAny(quote, '\\');
            if (rel < 0) return -1;
            i += rel;
            if (s[i] == '\\')
            {
                i += 2;
                continue;
            }
            if (i + 2 < s.Length && s[i + 1] == quote && s[i + 2] == quote)
            {
                return i + 3;
            }
            i++;
        }
        return -1;
    }

    /// <summary>Scans a char literal ('a', '🌟', '\n', '\u{1F600}'); returns end index or -1 for lifetimes ('a, 'static).</summary>
    private static int ScanCharLiteral(ReadOnlySpan<char> s, int from, int maxLen)
    {
        if (from >= s.Length) return -1;
        char first = s[from];
        if (first == '\'') return -1; // empty '' is not a valid char literal

        if (first != '\\')
        {
            if (from + 1 < s.Length && s[from + 1] == '\'') return from + 2;
            if (from + 2 < s.Length && char.IsHighSurrogate(first) && s[from + 2] == '\'') return from + 3;
            return -1;
        }

        // Escape sequence starting with '\'
        int limit = Math.Min(s.Length, from - 1 + maxLen);
        int i = from + 2;
        while (i < limit)
        {
            if (s[i] == '\'') return i + 1;
            if (s[i] == '\\') return -1;
            i++;
        }
        return -1;
    }

    internal static int ScanNumber(ReadOnlySpan<char> s, int start, bool digitSeparators)
    {
        int n = s.Length;
        int i = start + 1;
        var lut = Ascii;
        while (i < n)
        {
            char ch = s[i];
            if (ch < 128)
            {
                byte f = lut[ch];
                if ((f & FlagIdentPart) != 0)
                {
                    if ((ch == 'e' || ch == 'E' || ch == 'p' || ch == 'P') &&
                        i + 1 < n && (s[i + 1] == '+' || s[i + 1] == '-') &&
                        i + 2 < n && (uint)(s[i + 2] - '0') <= 9u)
                    {
                        i += 2;
                        continue;
                    }
                    i++;
                    continue;
                }
                if (ch == '.')
                {
                    if (i + 1 < n && (uint)(s[i + 1] - '0') <= 9u)
                    {
                        i++;
                        continue;
                    }
                    break;
                }
                if (digitSeparators && ch == '\'' && i + 1 < n && (lut[s[i + 1]] & (FlagDigit | FlagUpper | FlagLower)) != 0)
                {
                    i++;
                    continue;
                }
                break;
            }
            if (!char.IsLetterOrDigit(ch)) break;
            i++;
        }
        return i;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int FirstNonSpace(ReadOnlySpan<char> s, int from)
    {
        var lut = Ascii;
        int i = from;
        while (i < s.Length)
        {
            char c = s[i];
            if (c < 128)
            {
                if ((lut[c] & FlagSpace) == 0) return i;
            }
            else if (!char.IsWhiteSpace(c))
            {
                return i;
            }
            i++;
        }
        return i;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsSpace(char c) => c < 128 ? (Ascii[c] & FlagSpace) != 0 : char.IsWhiteSpace(c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsIdentStart(char c) => c < 128 ? (Ascii[c] & FlagIdentStart) != 0 : char.IsLetter(c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsIdentPart(char c) => c < 128 ? (Ascii[c] & FlagIdentPart) != 0 : char.IsLetterOrDigit(c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsAsciiOrUnicodeLetter(char c) =>
        c < 128 ? (Ascii[c] & (FlagUpper | FlagLower)) != 0 : char.IsLetter(c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsUpperStartNotAllUpper(ReadOnlySpan<char> w)
    {
        char c0 = w[0];
        if (c0 < 128 ? (uint)(c0 - 'A') > 25u : !char.IsUpper(c0)) return false;
        for (int i = 1; i < w.Length; i++)
        {
            char ch = w[i];
            if (ch < 128 ? (uint)(ch - 'a') <= 25u : char.IsLower(ch)) return true;
        }
        return false;
    }
}
