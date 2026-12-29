namespace Xakpc.WinUI.CodeEditor.Syntax;

// Blood has line-aligned block strings, raw identifiers and interpolation in ordinary strings.
// See https://github.com/anomalyco/blood/blob/dev/editors/textmate/blood.tmLanguage.json
internal ref struct BloodLexer(ReadOnlySpan<char> line, List<SyntaxToken>? tokens, int clipStart, int clipEnd)
{
    // Zero means code. A positive state is one plus the raw string's hash count.
    private const int BlockString = -1;
    private const int MaxInterpolationDepth = 16;
    private readonly ReadOnlySpan<char> _line = line;
    private readonly int _limit = Math.Min(line.Length, clipEnd);
    private int _pos;

    internal static int ScanLineState(ReadOnlySpan<char> line, int stateIn) =>
        line.Contains('"') ? TokenizeLine(line, stateIn, null) : stateIn;

    internal static int TokenizeLine(
        ReadOnlySpan<char> line, int stateIn, List<SyntaxToken>? tokens, int clipStart = 0, int clipEnd = int.MaxValue)
    {
        var scanner = new BloodLexer(line, tokens, clipStart, clipEnd);
        if (stateIn == BlockString)
        {
            int first = SyntaxLexer.FirstNonSpace(line, 0);
            if (!line[first..].StartsWith("\"\"\"") || line[first..].StartsWith("\"\"\"\""))
            {
                if (tokens is not null) scanner.ScanString(0, block: true, depth: 0);
                return BlockString;
            }
            scanner._pos = first + 3;
            scanner.Emit(0, TokenClass.String);
        }
        else if (stateIn > 0 && !scanner.ScanRaw(0, stateIn - 1))
        {
            return stateIn;
        }

        return scanner.ScanCode(0);
    }

    private int ScanCode(int depth)
    {
        int braces = 0;
        while (_pos < _limit)
        {
            int start = _pos;
            char c = _line[_pos++];
            if (char.IsWhiteSpace(c)) continue;

            if ((c == '/' && At('/')) || (start == 0 && c == '#' && At('!')))
            {
                _pos = _line.Length;
                Emit(start, TokenClass.Comment);
                break;
            }
            if (c == 'r' && (At('#') || At('"')))
            {
                int afterHashes = _pos;
                while (afterHashes < _line.Length && _line[afterHashes] == '#') afterHashes++;
                int hashes = afterHashes - _pos;
                if (afterHashes < _line.Length && _line[afterHashes] == '"')
                {
                    _pos = afterHashes + 1;
                    if (!ScanRaw(start, hashes)) return hashes + 1;
                    continue;
                }
                if (hashes == 1 && HasName(afterHashes))
                {
                    _pos = afterHashes;
                    SkipName();
                    Emit(start, TokenClass.Variable);
                    continue;
                }
            }
            if (c == '\'' || (c is 'b' or 'c' && At('"')))
            {
                if (c != '\'') _pos++; // Skip the opening quote after b or c.
                _pos = SyntaxLexer.ScanQuoted(_line, _pos, _line[_pos - 1], backslashEscapes: true, stopAtEol: true);
                Emit(start, TokenClass.String);
            }
            else if (c == '"')
            {
                if (depth == 0 && _line[_pos..].StartsWith("\"\"") && _line[(_pos + 2)..].Trim().IsEmpty)
                {
                    _pos = _line.Length;
                    Emit(start, TokenClass.String);
                    return BlockString;
                }
                ScanString(start, block: false, depth);
            }
            else if (c == '@')
            {
                if (At('#')) _pos++;
                if (!HasName(_pos)) continue;
                SkipName();
                while (At('.') && HasName(_pos + 1))
                {
                    _pos++;
                    SkipName();
                }
                Emit(start, TokenClass.Attribute);
            }
            else if (c == '$' && HasName(_pos))
            {
                SkipName();
                Emit(start, TokenClass.Variable);
            }
            else if (char.IsAsciiDigit(c))
            {
                _pos = SyntaxLexer.ScanNumber(_line, start, digitSeparators: false);
                Emit(start, TokenClass.Number);
            }
            else if (IsNameStart(c))
            {
                SkipName();
                if (tokens is not null && _pos > clipStart) Emit(start, Classify(start));
            }
            else if (depth > 0)
            {
                if (c == '{') braces++;
                if (c == '}' && braces-- == 0)
                {
                    Emit(start, TokenClass.Preprocessor);
                    break;
                }
            }
        }
        return 0;
    }

    private TokenClass Classify(int start)
    {
        var word = _line[start.._pos];
        bool member = start > 0 && _line[start - 1] == '.';
        if (!member && SyntaxGrammars.For(SyntaxLanguage.Blood).TryClassifyKeyword(word, out var role))
            return role;

        int next = SyntaxLexer.FirstNonSpace(_line, _pos);
        char following = next < _line.Length ? _line[next] : '\0';
        if (!member)
        {
            if (word is "simd" or "buf" && following == '<') return TokenClass.Type;
            if (word is "scope" or "fork" or "all" or "race" or "race_ok" && following == '{')
                return TokenClass.ControlKeyword;
            if (following == '(' && (word is "with_timeout" ||
                word is "scope" && _line[(next + 1)..].TrimStart().StartsWith("max_concurrency")))
                return TokenClass.ControlKeyword;
        }
        if (char.IsAsciiLetterUpper(word[0])) return member ? TokenClass.Variable : TokenClass.Type;
        return following == '(' ? TokenClass.Method : TokenClass.Variable;
    }

    private bool ScanRaw(int start, int hashes)
    {
        int end = SyntaxLexer.FindHashRawClose(_line, _pos, hashes);
        _pos = end < 0 ? _line.Length : end;
        Emit(start, TokenClass.String);
        return end >= 0;
    }

    private void ScanString(int start, bool block, int depth)
    {
        while (_pos < _line.Length && start < _limit)
        {
            char c = _line[_pos++];
            if (!block && c == '"') break;
            if (c == '\\' || (c == '$' && At('$')))
            {
                if (_pos < _line.Length) _pos++;
                continue;
            }
            if (c != '$' || (!At('{') && !HasName(_pos)) || depth >= MaxInterpolationDepth) continue;

            int dollar = _pos - 1;
            Emit(start, TokenClass.String, dollar);
            if (At('{'))
            {
                _pos++;
                Emit(dollar, TokenClass.Preprocessor);
                ScanCode(depth + 1);
            }
            else
            {
                SkipName();
                Emit(dollar, TokenClass.Variable);
            }
            start = _pos;
        }
        Emit(start, TokenClass.String);
    }

    private readonly bool At(char c) => _pos < _line.Length && _line[_pos] == c;
    private static bool IsNameStart(char c) => c == '_' || char.IsAsciiLetter(c);
    private readonly bool HasName(int index) => index < _line.Length && IsNameStart(_line[index]);

    private void SkipName()
    {
        while (_pos < _line.Length && (_line[_pos] == '_' || char.IsAsciiLetterOrDigit(_line[_pos]))) _pos++;
    }

    private readonly void Emit(int start, TokenClass role, int? end = null)
    {
        int stop = end ?? _pos;
        if (tokens is null || start >= stop || start >= _limit || stop <= clipStart) return;
        tokens.Add(new SyntaxToken(start, stop - start, role, PaletteSlot: (byte)role));
    }

    // Each nonzero slot uses its semantic role so contrast themes can use the system brushes.
    internal static uint Color(TokenClass role, bool dark) => role switch
    {
        TokenClass.Keyword        => dark ? 0xFFFF5C67 : 0xFFAE001C,
        TokenClass.ControlKeyword => dark ? 0xFFFF778D : 0xFFCF0037,
        TokenClass.Type           => dark ? 0xFFFF9BBE : 0xFF8A174C,
        TokenClass.Method         => dark ? 0xFFFFAA8A : 0xFFA42B0A,
        TokenClass.Variable       => dark ? 0xFFFFDBDB : 0xFF520D1D,
        TokenClass.String         => dark ? 0xFFFF9090 : 0xFFBD241C,
        TokenClass.Number         => dark ? 0xFFFFCBA5 : 0xFF874100,
        TokenClass.Comment        => dark ? 0xFFD38E97 : 0xFF92535C,
        TokenClass.Attribute      => dark ? 0xFFFF77AA : 0xFFAB0059,
        TokenClass.Preprocessor   => dark ? 0xFFFF6852 : 0xFFCF0037,
        _ => 0
    };
}
