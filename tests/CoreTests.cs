using Xunit;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Editor.Tests;

public sealed class CoreTests
{
    [Fact]
    public void EndingsAndUndoShareNormalizedOffsets()
    {
        var doc = new EditorDocument();
        doc.SetText("a\r\nb\rc\n");
        Assert.Equal("a\r\nb\r\nc\r\n", doc.GetText());
        Assert.Equal("a\nb\nc\n", doc.GetTextNormalized());
        for (int i = 0; i <= doc.TextLength(); i++)
            Assert.Equal(i, doc.OffsetOf(doc.PositionAt(i)));
        var history = new EditHistory();
        history.RecordStandaloneEdit(2, "b\n", "x", 4, 2, 3, 3);
        doc.ApplyDelta(2, 2, "x");
        Assert.Equal("a\r\nxc\r\n", doc.GetText());
        var undo = history.Undo()!.Value;
        doc.ApplyDelta(undo.Offset, undo.RemoveLength, undo.InsertText);
        Assert.Equal("a\r\nb\r\nc\r\n", doc.GetText());
        Assert.Equal(new TextPosition(2, 0), doc.PositionAt(undo.Anchor));
        Assert.True(history.CanRedo);
        doc.SetText("a\nb\r\n");
        Assert.Equal(LineEnding.Lf, doc.LineEnding);
    }

    [Fact]
    public void HistoryBoundsAndRedoBranch()
    {
        var h = new EditHistory(maxDepth: 2);
        for (int i = 0; i < 4; i++)
            h.RecordStandaloneEdit(i, "", "a", i, i, i+1, i+1);
        Assert.Equal(2, h.UndoCount);
        Assert.Equal(3, h.Undo()!.Value.Offset);
        h.RecordEdit(3, "", "x", 3, 3, 4, 4, timestampMs: 0);
        h.RecordEdit(4, "", "y", 4, 4, 5, 5, timestampMs: 10);
        Assert.False(h.CanRedo);
        Assert.Equal(2, h.Undo()!.Value.RemoveLength);
    }

    [Theory]
    [InlineData("👨‍👩‍👧‍👦")]
    [InlineData("🇺🇦")]
    [InlineData("e\u0301")]
    [InlineData("✈️")]
    public void MovementRespectsClusters(string cluster)
    {
        string line = "x" + cluster + "y";
        int end = 1 + cluster.Length;
        Assert.Equal(end, TextMetrics.NextGraphemeCol(line, 1));
        Assert.Equal(1, TextMetrics.PrevGraphemeCol(line, end));
        for (int i = 1; i < end; i++) Assert.Equal(1, TextMetrics.SnapToGraphemeStart(line, i));
        Assert.Equal(cluster[0] == 'e' ? 2 : 1, TextMetrics.BackspaceGraphemeCol(line, end));
    }

    [Fact]
    public void WindowsAndWordBoundaries()
    {
        const string line = "\t var_1.. a";
        Assert.Equal(5, TextMetrics.ColToVisualCol(line, 2, 4));
        Assert.Equal(2, TextMetrics.VisualColToCol(line, 5, 4));
        Assert.Equal((2, 7), TextMetrics.GetWordRange(line, 5));
        Assert.Equal(7, TextMetrics.PrevWordCol(line, 10));
        Assert.Equal(10, TextMetrics.NextWordCol(line, 7));
        Assert.Equal(0, TextMetrics.GetSmartHomeCol(line, 2));
        Assert.Equal(2, TextMetrics.GetSmartHomeCol(line, 0));
        string huge = "\t" + new string('x', 99999);
        Assert.Equal((49933, 228, 49936), TextMetrics.ComputeHorizontalWindow(huge, 50000, 100, 4));
    }

    [Fact]
    public void LargeFileConvergesAndDefersOffscreenWork()
    {
        var doc = new EditorDocument();
        doc.SetText(string.Join('\n', Enumerable.Repeat("public int Value => 42;", 50000)));
        var cache = new SyntaxStateCache();
        var lexer = BuiltInSyntaxHighlighter.For(SyntaxLanguage.CSharp);
        cache.Reset(doc.LineCount);
        cache.EnsureValidThrough(49999, doc, lexer);
        doc.InsertText(default, "/*");
        cache.Edited(0, 0, 0, 40, doc, lexer);
        Assert.NotEqual(0, cache.StateAt(40, lexer));
        cache.EnsureValidThrough(49999, doc, lexer);
        Assert.NotEqual(0, cache.StateAt(49999, lexer));
        doc.InsertText(new(20, 0), "\n*/\n");
        cache.Edited(20, 20, 2, 30, doc, lexer);
        Assert.Equal(0, cache.StateAt(22, lexer));
        cache.EnsureValidThrough(50001, doc, lexer);
        Assert.Equal(0, cache.StateAt(50001, lexer));
    }

    [Fact]
    public void IndexSensitivePluginCannotReuseShiftedStates()
    {
        var doc = new EditorDocument();
        doc.SetText("a\nb\nc\nd");
        var cache = new SyntaxStateCache();
        var lexer = new IndexedLexer();
        cache.Reset(doc.LineCount);
        cache.EnsureValidThrough(3, doc, lexer);
        doc.InsertText(default, "\n");
        cache.Edited(0, 0, 1, 3, doc, lexer);
        cache.EnsureValidThrough(4, doc, lexer);
        Assert.Equal(3, cache.StateAt(4, lexer));
    }

    [Fact]
    public void SnapPreservesFlagsAndLongCombiningSequences()
    {
        string marks = "e" + new string('\u0301', 1000);
        Assert.Equal(0, TextMetrics.PrevGraphemeCol(marks, marks.Length));
        string flags = string.Concat(Enumerable.Repeat("🇺🇦", 301));
        for (int i = 0; i < flags.Length; i++)
            Assert.Equal(i - i % 4, TextMetrics.SnapToGraphemeStart(flags, i));
        Assert.Equal(301, TextMetrics.PrevGraphemeCol(new string('가', 302), 302));
    }

    [Fact]
    public void EditCacheMatchesFullScan()
    {
        var random = new Random(42);
        var doc = new EditorDocument();
        doc.SetText(string.Join('\n', Enumerable.Repeat("int x = 1;", 100)));
        var cache = new SyntaxStateCache();
        var lexer = BuiltInSyntaxHighlighter.For(SyntaxLanguage.CSharp);
        cache.Reset(doc.LineCount);
        string[] edits = ["/*", "*/", "\n", "/*\n*/", "\n/*\n", "x", "", "\"\"\""];
        for (int trial = 0; trial < 500; trial++)
        {
            int start = random.Next(doc.TextLength() + 1);
            var first = doc.PositionAt(start);
            var end = doc.PositionAt(start + random.Next(8));
            int count = doc.LineCount;
            doc.DeleteRange(first, end);
            doc.InsertText(first, edits[random.Next(edits.Length)]);
            cache.Edited(first.Line, end.Line, doc.LineCount - count, random.Next(doc.LineCount), doc, lexer);
            int last = random.Next(doc.LineCount);
            cache.EnsureValidThrough(last, doc, lexer);
            int state = 0;
            for (int i = 0; i <= last; i++)
            {
                Assert.Equal(state, cache.StateAt(i, lexer));
                state = lexer.TokenizeLine(i, doc.Lines[i], state, []);
            }
        }
    }

    [Fact]
    public void PluginsMatchBatchAcrossAllLanguages()
    {
        string[] lines = ["/*", "SELECT * FROM table", "*/", "<tag", " attr=\"text\">", "value: 10", "#region"];
        foreach (var lang in Enum.GetValues<SyntaxLanguage>())
        {
            var expected = SyntaxLexer.Tokenize(lines, lang);
            var lexer = BuiltInSyntaxHighlighter.For(lang);
            Assert.Same(lexer, BuiltInSyntaxHighlighter.For(lang));
            int state = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                List<SyntaxToken> tokens = [];
                state = lexer.TokenizeLine(i, lines[i], state, tokens);
                Assert.Equal(expected[i], tokens);
            }
        }
        var sql = SyntaxLexer.Tokenize(["SELECT value"], SyntaxLanguage.Sql);
        Assert.Equal(TokenClass.Keyword, sql[0][0].Class);
    }

    private sealed class IndexedLexer : ISyntaxHighlighter
    {
        public int TokenizeLine(int lineIndex, ReadOnlySpan<char> line, int stateIn, List<SyntaxToken> tokens) => lineIndex;
    }

    [Theory]
    [InlineData(SyntaxLanguage.CSharp, "\"\"\"", "\"\"\"")]
    [InlineData(SyntaxLanguage.Python, "'''", "'''")]
    [InlineData(SyntaxLanguage.Xml, "<!--", "-->")]
    [InlineData(SyntaxLanguage.PowerShell, "<#", "#>")]
    [InlineData(SyntaxLanguage.JavaScript, "`", "`")]
    public void DelimitersRoundTrip(SyntaxLanguage lang, string open, string close)
    {
        int state = SyntaxLexer.TokenizeLine(open, lang, 0, []);
        Assert.NotEqual(0, state);
        Assert.Equal(state, SyntaxLexer.TokenizeLine("body", lang, state, []));
        Assert.Equal(0, SyntaxLexer.TokenizeLine(close, lang, state, []));
    }
}
