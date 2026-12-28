using Xunit;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Editor.Tests;

public sealed class SyntaxLexerTests
{
    private static (string Text, TokenClass Role)[] LexOne(string line, SyntaxLanguage language, int stateIn = 0)
    {
        var tokens = new List<SyntaxToken>();
        SyntaxLexer.TokenizeLine(line, language, stateIn, tokens);
        return tokens.Select(t => (line.Substring(t.Start, t.Length), t.Class)).ToArray();
    }

    [Fact]
    public void CSharpStringsRawVerbatimNumbersAndKeywords()
    {
        // Multi-dollar raw string literal across lines
        string[] rawLines =
        [
            "var s = $$\"\"\"",
            "  hello \"\" not closed yet {{name}}",
            "\"\"\"; int n = 0xFF_FF;"
        ];
        var rawTokens = SyntaxLexer.Tokenize(rawLines, SyntaxLanguage.CSharp);
        Assert.Contains(rawTokens[0], t => t.Class == TokenClass.String && rawLines[0].Substring(t.Start, t.Length) == "$$\"\"\"");
        Assert.Equal(TokenClass.String, Assert.Single(rawTokens[1]).Class);
        Assert.Equal(
            [("\"\"\"", TokenClass.String), ("int", TokenClass.Keyword), ("0xFF_FF", TokenClass.Number)],
            rawTokens[2].Select(t => (rawLines[2].Substring(t.Start, t.Length), t.Class)));

        // Verbatim string with doubled quotes across lines
        string[] verbatim = ["var p = @\"a \"\"b\"\"", "c\"; return 1.5e-3f;"];
        var vTokens = SyntaxLexer.Tokenize(verbatim, SyntaxLanguage.CSharp);
        Assert.Equal(TokenClass.String, vTokens[0][^1].Class);
        Assert.Equal(
            [("c\"", TokenClass.String), ("return", TokenClass.ControlKeyword), ("1.5e-3f", TokenClass.Number)],
            vTokens[1].Select(t => (verbatim[1].Substring(t.Start, t.Length), t.Class)));

        // Preprocessor, char literal, escaped @identifier, Type vs ALL_CAPS vs Method
        Assert.Equal([("#pragma warning disable", TokenClass.Preprocessor)], LexOne("  #pragma warning disable", SyntaxLanguage.CSharp));
        var mixed = LexOne("char c = '\\''; int @class = MAX_VAL + FooBar.Run();", SyntaxLanguage.CSharp);
        Assert.Contains(("'\\''", TokenClass.String), mixed);
        Assert.Contains(("FooBar", TokenClass.Type), mixed);
        Assert.Contains(("Run", TokenClass.Method), mixed);
        Assert.DoesNotContain(mixed, x => x.Text == "MAX_VAL");
        Assert.DoesNotContain(mixed, x => x.Text == "@class" && x.Role == TokenClass.Keyword);
    }

    [Fact]
    public void RustNestedCommentsRawStringsLifetimesAndChars()
    {
        // Nested block comments /* /* */ */
        string[] nested =
        [
            "/* outer /* inner",
            "   closing inner */ still comment",
            "   closing outer */ fn main() {}"
        ];
        var states = new int[3];
        int st = 0;
        for (int i = 0; i < nested.Length; i++)
        {
            var toks = new List<SyntaxToken>();
            st = SyntaxLexer.TokenizeLine(nested[i], SyntaxLanguage.Rust, st, toks);
            states[i] = st;
            if (i < 2)
            {
                Assert.NotEqual(0, st);
                Assert.Equal(TokenClass.Comment, Assert.Single(toks).Class);
            }
            else
            {
                Assert.Equal(0, st);
                Assert.Contains(toks, t => t.Class == TokenClass.Keyword && nested[2].Substring(t.Start, t.Length) == "fn");
                Assert.Contains(toks, t => t.Class == TokenClass.Method && nested[2].Substring(t.Start, t.Length) == "main");
            }
        }

        // Raw strings r#"..."# and br##"..."## across lines
        string[] raw =
        [
            "let a = r#\"has \"quote\" inside\"#;",
            "let b = br##\"multi",
            "\"# not end \"##;"
        ];
        var rawTokens = SyntaxLexer.Tokenize(raw, SyntaxLanguage.Rust);
        Assert.Contains(rawTokens[0], t => t.Class == TokenClass.String && raw[0].Substring(t.Start, t.Length) == "r#\"has \"quote\" inside\"#");
        Assert.Contains(rawTokens[1], t => t.Class == TokenClass.String && raw[1].Substring(t.Start, t.Length) == "br##\"multi");
        Assert.Contains(rawTokens[2], t => t.Class == TokenClass.String && raw[2].Substring(t.Start, t.Length) == "\"# not end \"##");

        // Lifetimes vs char literals (including unicode escape)
        var line = "fn f<'a, 'static>(x: &'a str) -> char { let c = '\\u{1F600}'; '\\'' }";
        var items = LexOne(line, SyntaxLanguage.Rust);
        Assert.Contains(("'\\u{1F600}'", TokenClass.String), items);
        Assert.Contains(("'\\''", TokenClass.String), items);
        Assert.DoesNotContain(items, x => x.Text.Contains("'a") && x.Role == TokenClass.String);
        Assert.DoesNotContain(items, x => x.Text.Contains("'static") && x.Role == TokenClass.String);
    }

    [Fact]
    public void PythonPrefixesEscapedTripleQuotesAndComments()
    {
        var single = LexOne("x = fr\"hello {name}\" + b'bytes' # note", SyntaxLanguage.Python);
        Assert.Contains(("fr\"hello {name}\"", TokenClass.String), single);
        Assert.Contains(("b'bytes'", TokenClass.String), single);
        Assert.Contains(("# note", TokenClass.Comment), single);

        // Escaped triple quote inside triple string does not close it early
        string[] triple =
        [
            "doc = f\"\"\"start \\\"\"\" still inside",
            "end \\\\\"\"\" + 42"
        ];
        var tok = SyntaxLexer.Tokenize(triple, SyntaxLanguage.Python);
        Assert.Equal(TokenClass.String, tok[0][^1].Class);
        Assert.Equal(
            [("end \\\\\"\"\"", TokenClass.String), ("42", TokenClass.Number)],
            tok[1].Select(t => (triple[1].Substring(t.Start, t.Length), t.Class)));
    }

    [Fact]
    public void JavaScriptAndGoTemplateStrings()
    {
        // JS escapes backticks inside template strings
        string[] js = ["const s = `a \\` b", "c`; return true;"];
        var jsTok = SyntaxLexer.Tokenize(js, SyntaxLanguage.JavaScript);
        Assert.Equal(TokenClass.String, jsTok[0][^1].Class);
        Assert.Equal(
            [("c`", TokenClass.String), ("return", TokenClass.ControlKeyword), ("true", TokenClass.Keyword)],
            jsTok[1].Select(t => (js[1].Substring(t.Start, t.Length), t.Class)));

        // Go raw backtick strings do NOT interpret backslash escapes
        var go = LexOne("s := `C:\\path\\` + \"ok\"", SyntaxLanguage.Go);
        Assert.Contains(("`C:\\path\\`", TokenClass.String), go);
        Assert.Contains(("\"ok\"", TokenClass.String), go);
    }

    [Fact]
    public void CppPreprocessorDigitSeparatorsAndHexFloats()
    {
        Assert.Equal([("#include <vector>", TokenClass.Preprocessor)], LexOne("#include <vector>", SyntaxLanguage.Cpp));
        var items = LexOne("constexpr auto x = 1'000'000 + 0x1.8p+3; // ok", SyntaxLanguage.Cpp);
        Assert.Contains(("constexpr", TokenClass.Keyword), items);
        Assert.Contains(("1'000'000", TokenClass.Number), items);
        Assert.Contains(("0x1.8p+3", TokenClass.Number), items);
        Assert.Contains(("// ok", TokenClass.Comment), items);
    }

    [Fact]
    public void SqlDoubledQuotesCaseInsensitiveAndComments()
    {
        string[] sql =
        [
            "select 'it''s ok', /* block",
            "comment */ 42 from Users -- tail"
        ];
        var tok = SyntaxLexer.Tokenize(sql, SyntaxLanguage.Sql);
        Assert.Equal(
            [("select", TokenClass.Keyword), ("'it''s ok'", TokenClass.String), ("/* block", TokenClass.Comment)],
            tok[0].Select(t => (sql[0].Substring(t.Start, t.Length), t.Class)));
        Assert.Equal(
            [("comment */", TokenClass.Comment), ("42", TokenClass.Number), ("from", TokenClass.Keyword), ("-- tail", TokenClass.Comment)],
            tok[1].Select(t => (sql[1].Substring(t.Start, t.Length), t.Class)));
    }

    [Fact]
    public void PowerShellBacktickEscapesCmdletsVariablesAndBlockComments()
    {
        string[] ps =
        [
            "<# block",
            "end #> Get-ChildItem \"C:\\path\\`\"quoted`\"\" 'it''s' ${env:PATH} $name"
        ];
        var tok = SyntaxLexer.Tokenize(ps, SyntaxLanguage.PowerShell);
        Assert.Equal(TokenClass.Comment, Assert.Single(tok[0]).Class);
        var row = tok[1].Select(t => (ps[1].Substring(t.Start, t.Length), t.Class)).ToArray();
        Assert.Contains(("end #>", TokenClass.Comment), row);
        Assert.Contains(("Get-ChildItem", TokenClass.Method), row);
        Assert.Contains(("\"C:\\path\\`\"quoted`\"\"", TokenClass.String), row);
        Assert.Contains(("'it''s'", TokenClass.String), row);
        Assert.Contains(("${env:PATH}", TokenClass.Variable), row);
        Assert.Contains(("$name", TokenClass.Variable), row);
    }

    [Fact]
    public void XmlCommentsCdataDoctypeAndMultilineTags()
    {
        string[] xml =
        [
            "<?xml version=\"1.0\"?>",
            "<!DOCTYPE html>",
            "<!-- start",
            "end --><root",
            "  a=\"1\" b='2'><![CDATA[raw <tag>",
            "done]]></root>"
        ];
        var tok = SyntaxLexer.Tokenize(xml, SyntaxLanguage.Xml);
        Assert.Equal(TokenClass.Preprocessor, tok[0][0].Class);
        Assert.Equal(TokenClass.Preprocessor, tok[1][0].Class);
        Assert.Equal(TokenClass.Comment, Assert.Single(tok[2]).Class);
        Assert.Contains(tok[3], t => t.Class == TokenClass.Tag && xml[3].Substring(t.Start, t.Length) == "<root");
        Assert.Contains(tok[4], t => t.Class == TokenClass.Attribute && xml[4].Substring(t.Start, t.Length) == "a");
        Assert.Contains(tok[4], t => t.Class == TokenClass.String && xml[4].Substring(t.Start, t.Length) == "<![CDATA[raw <tag>");
        Assert.Contains(tok[5], t => t.Class == TokenClass.String && xml[5].Substring(t.Start, t.Length) == "done]]>");
        Assert.Contains(tok[5], t => t.Class == TokenClass.Tag && xml[5].Substring(t.Start, t.Length) == "</root");
    }

    [Fact]
    public void JsonAndYamlEdgeCases()
    {
        var json = LexOne("{\"k\\\"1\": -1.5e+10, \"flag\": true, \"other\": false, \"empty\": null}", SyntaxLanguage.Json);
        Assert.Equal(
        [
            ("\"k\\\"1\"", TokenClass.Attribute),
            ("-1.5e+10", TokenClass.Number),
            ("\"flag\"", TokenClass.Attribute),
            ("true", TokenClass.Keyword),
            ("\"other\"", TokenClass.Attribute),
            ("false", TokenClass.Keyword),
            ("\"empty\"", TokenClass.Attribute),
            ("null", TokenClass.Keyword)
        ], json);

        // Do not match true/false/null inside longer identifiers
        Assert.Empty(LexOne("trueValue falseFlag nullable", SyntaxLanguage.Json));

        var yaml = LexOne("  - title: 'it''s' # comment", SyntaxLanguage.Yaml);
        Assert.Equal(
        [
            ("title", TokenClass.Attribute),
            ("'it''s'", TokenClass.String),
            ("# comment", TokenClass.Comment)
        ], yaml);
        Assert.Equal([("nil", TokenClass.Attribute), ("~", TokenClass.Keyword)], LexOne("nil: ~", SyntaxLanguage.Yaml));
    }

    [Fact]
    public void ShellAndDockerfileTokens()
    {
        Assert.Equal(SyntaxLanguage.Shell, SyntaxLexer.Detect("Dockerfile"));
        Assert.Equal(SyntaxLanguage.Shell, SyntaxLexer.Detect("Makefile"));
        var items = LexOne("FROM ubuntu:24.04 && echo \"${HOME}\" $USER # build", SyntaxLanguage.Shell);
        Assert.Contains(("FROM", TokenClass.Keyword), items);
        Assert.Contains(("echo", TokenClass.Keyword), items);
        Assert.Contains(("\"${HOME}\"", TokenClass.String), items);
        Assert.Contains(("$USER", TokenClass.Variable), items);
        Assert.Contains(("# build", TokenClass.Comment), items);
    }

    [Fact]
    public void ScanLineStateAlwaysMatchesTokenizeLineAndTokensAreValidAcrossAllLanguages()
    {
        var rng = new Random(1337);
        string[] fragments =
        [
            " ", "\t", "int ", "if ", "return ", "foo()", "FooBar ", "MAX ", "42 ", "0x1F ",
            "//", "/*", "*/", "#", "--", "<#", "#>", "\"", "'", "`", "\\", "\\\"", "\\'",
            "\"\"\"", "'''", "@\"", "$\"", "$$\"\"\"", "r#\"", "\"#", "br##\"", "\"##",
            "<!--", "-->", "<![CDATA[", "]]>", "<tag ", "attr=\"v\"", "/>", "```", "~~~",
            "~", "**bold**", "_em_", "[a](b)", "$var", "${x}", "🌟", "日本語", "a < b"
        ];

        var tokens = new List<SyntaxToken>(64);
        foreach (var lang in Enum.GetValues<SyntaxLanguage>())
        {
            int stateFull = 0;
            int stateFast = 0;
            for (int lineIdx = 0; lineIdx < 250; lineIdx++)
            {
                int parts = rng.Next(0, 10);
                string line = parts == 0 ? "" : string.Concat(Enumerable.Range(0, parts).Select(_ => fragments[rng.Next(fragments.Length)]));

                tokens.Clear();
                stateFull = SyntaxLexer.TokenizeLine(line, lang, stateFull, tokens);
                stateFast = SyntaxLexer.ScanLineState(line, lang, stateFast);

                Assert.True(stateFull == stateFast,
                    $"State mismatch for {lang} at line {lineIdx}: full={stateFull}, fast={stateFast}, line={line}");

                // Invariant: all tokens in-bounds, non-empty, sorted, non-overlapping.
                int prevEnd = 0;
                foreach (var tok in tokens)
                {
                    Assert.True(tok.Start >= prevEnd, $"Overlapping/unsorted token in {lang}: {tok} after {prevEnd} on {line}");
                    Assert.True(tok.Length > 0, $"Empty token in {lang}: {tok}");
                    Assert.True(tok.Start + tok.Length <= line.Length, $"Out of bounds token in {lang}: {tok} len={line.Length}");
                    prevEnd = tok.Start + tok.Length;
                }
            }
        }
    }

    [Fact]
    public void TokenizeWindowMatchesClippedFullTokenizationAcrossAllLanguages()
    {
        string[] samples =
        [
            "public static int Compute(string name) => name.Length + 42; // trailing comment",
            "{\"a\":\"hello \\\"world\\\"\",\"b\":12345,\"c\":true,\"d\":false,\"e\":null,\"f\":\"tail\"}",
            "<!-- comment --><Grid x:Name=\"Root\" Padding=\"8\" Margin=\"4\"><TextBlock Text=\"Hi\" /></Grid>",
            "- [x] **Vega** _Lyra_ `code` [link](url) ![img](a.png) ~~strike~~",
            "let s = r#\"raw string\"#; /* nested /* block */ comment */ let c = '\\u{1F600}';"
        ];

        var full = new List<SyntaxToken>();
        var clipped = new List<SyntaxToken>();

        foreach (var lang in Enum.GetValues<SyntaxLanguage>())
        {
            foreach (var line in samples)
            {
                full.Clear();
                SyntaxLexer.TokenizeLine(line, lang, 0, full);

                for (int start = 0; start < line.Length; start += 17)
                {
                    int end = Math.Min(line.Length, start + 23);
                    clipped.Clear();
                    SyntaxLexer.TokenizeWindow(line, lang, 0, clipped, start, end);

                    var expected = full.Where(t => t.Start < end && t.Start + t.Length > start).ToList();
                    Assert.Equal(expected, clipped);
                }
            }
        }
    }

    [Fact]
    public void EditorDocumentFenwickIndexMatchesLinearScanUnderRandomEdits()
    {
        var rng = new Random(99);
        var doc = new EditorDocument();
        doc.SetText(string.Join('\n', Enumerable.Range(0, 200).Select(i => $"line_{i}_payload")));
        string[] payloads = ["x", "hello", "", "\n", "a\nb\nc", "\n\n", "0123456789"];

        for (int step = 0; step < 300; step++)
        {
            int len = doc.TextLength();
            int startOff = rng.Next(len + 1);
            int removeLen = rng.Next(Math.Min(40, len - startOff + 1));
            string insert = payloads[rng.Next(payloads.Length)];

            doc.ApplyDelta(startOff, removeLen, insert);

            // Recompute ground truth linearly
            int expectedLen = doc.Lines.Count - 1;
            int running = 0;
            for (int line = 0; line < doc.Lines.Count; line++)
            {
                Assert.Equal(running, doc.OffsetOf(new TextPosition(line, 0)));
                Assert.Equal(new TextPosition(line, 0), doc.PositionAt(running));
                int lineLen = doc.Lines[line].Length;
                if (lineLen > 0)
                {
                    int mid = lineLen / 2;
                    Assert.Equal(running + mid, doc.OffsetOf(new TextPosition(line, mid)));
                    Assert.Equal(new TextPosition(line, mid), doc.PositionAt(running + mid));
                    Assert.Equal(new TextPosition(line, lineLen), doc.PositionAt(running + lineLen));
                }
                running += lineLen + 1;
                expectedLen += lineLen;
            }
            Assert.Equal(expectedLen, doc.TextLength());
        }
    }
}
