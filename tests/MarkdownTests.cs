using Xunit;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Editor.Tests;

public sealed class MarkdownTests
{
    [Theory]
    [InlineData("docs/README.md")]
    [InlineData("notes.MARKDOWN")]
    [InlineData("notes.mdown")]
    [InlineData("notes.mkd")]
    public void DetectsMarkdownFiles(string path) =>
        Assert.Equal(SyntaxLanguage.Markdown, SyntaxLexer.Detect(path));

    [Fact]
    public void UnknownFilesRemainPlain()
    {
        Assert.Equal(SyntaxLanguage.Plain, SyntaxLexer.Detect("notes.txt"));
        Assert.Empty(SyntaxLexer.Tokenize(["# Heading"], SyntaxLanguage.Plain)[0]);
    }

    [Theory]
    [InlineData("  ## Stars", "## Stars", TokenClass.Keyword)]
    [InlineData("> Look up", "> Look up", TokenClass.Comment)]
    [InlineData("  ---", "---", TokenClass.Preprocessor)]
    [InlineData("12. Write", "12.", TokenClass.ControlKeyword)]
    [InlineData("- [x] Read", "- [x]", TokenClass.ControlKeyword)]
    [InlineData("    # Code", "# Code", TokenClass.String)]
    [InlineData("See ``a`b``", "``a`b``", TokenClass.String)]
    [InlineData("Try ~~later~~", "~~later~~", TokenClass.Comment)]
    public void ColorsMarkdownSpans(string line, string span, TokenClass role)
    {
        var token = Assert.Single(SyntaxLexer.Tokenize([line], SyntaxLanguage.Markdown)[0]);
        Assert.Equal(new SyntaxToken(line.IndexOf(span, StringComparison.Ordinal), span.Length, role), token);
    }

    [Fact]
    public void InlineSpansUseUtf16OffsetsAndDoNotOverlap()
    {
        const string line = "- 🌟 **Vega** _Lyra_ `*code*` [map](sky(1).md) ![star](v.png)";
        var tokens = SyntaxLexer.Tokenize([line], SyntaxLanguage.Markdown)[0];
        (string Text, TokenClass Role)[] expected =
        [
            ("-", TokenClass.ControlKeyword), ("**Vega**", TokenClass.Type), ("_Lyra_", TokenClass.ControlKeyword),
            ("`*code*`", TokenClass.String), ("[map]", TokenClass.Method), ("(sky(1).md)", TokenClass.String),
            ("![star]", TokenClass.Method), ("(v.png)", TokenClass.String)
        ];
        Assert.Equal(expected, tokens.Select(t => (line.Substring(t.Start, t.Length), t.Class)));
    }

    [Theory]
    [InlineData("#tag and star_name_here")]
    [InlineData("####### Too many")]
    [InlineData(@"\*plain\* 2 * 3")]
    [InlineData("**unfinished [label](unfinished `")]
    [InlineData("1.5 + 2.5")]
    public void LeavesProseAndUnmatchedMarkersPlain(string line) =>
        Assert.Empty(SyntaxLexer.Tokenize([line], SyntaxLanguage.Markdown)[0]);

    [Theory]
    [InlineData("````", "~~~", "```", "`````")]
    [InlineData("~~~~", "```", "~~~", "~~~~")]
    public void FencesRequireTheSameMarkerAndAtLeastTheOpeningLength(
        string open, string other, string shorter, string close)
    {
        var lexer = BuiltInSyntaxHighlighter.For(SyntaxLanguage.Markdown);
        int state = lexer.TokenizeLine(0, "  " + open + "cs", 0, []);
        Assert.NotEqual(0, state);
        Assert.Equal(state, lexer.TokenizeLine(1, "", state, []));
        string[] body = [other, shorter, close + " text", "    " + close, "# **code**"];
        for (int i = 0; i < body.Length; i++)
        {
            List<SyntaxToken> tokens = [];
            Assert.Equal(state, lexer.TokenizeLine(i + 2, body[i], state, tokens));
            Assert.Equal(TokenClass.String, Assert.Single(tokens).Class);
        }
        Assert.Equal(0, lexer.TokenizeLine(body.Length + 2, close + "  ", state, []));
    }

    [Fact]
    public void EditingAFenceUpdatesLaterLines()
    {
        var doc = new EditorDocument();
        doc.SetText("```\ntext\n```\n# Heading");
        var lexer = BuiltInSyntaxHighlighter.For(SyntaxLanguage.Markdown);
        var cache = new SyntaxStateCache();
        cache.Reset(doc.LineCount);
        cache.EnsureValidThrough(3, doc, lexer);
        Assert.Equal(0, cache.StateAt(3, lexer));

        doc.InsertText(default, "`");
        cache.Edited(0, 0, 0, 3, doc, lexer);
        Assert.NotEqual(0, cache.StateAt(3, lexer));
        doc.InsertText(new(2, 0), "`");
        cache.Edited(2, 2, 0, 3, doc, lexer);
        Assert.Equal(0, cache.StateAt(3, lexer));
    }
}
