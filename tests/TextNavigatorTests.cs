using Xakpc.WinUI.CodeEditor.Core;
using Xunit;

namespace Xakpc.WinUI.CodeEditor.Tests;

public sealed class TextNavigatorTests
{
    private const string Sample = "  int x = 1;\n\n\tfoo_bar(e\u0301, \U0001F469\u200D\U0001F4BB);  \nlast";

    private static (EditorDocument Document, TextNavigator Navigator) Create(string text, int wrap = 0)
    {
        var document = new EditorDocument();
        document.SetText(text);
        return (document, new TextNavigator(document) { WrapColumns = wrap });
    }

    private static List<string> ReadUnits(string text, NavigationUnit unit, int wrap = 0)
    {
        var (_, navigator) = Create(text, wrap);
        var (start, end) = navigator.Expand(default, unit);
        var units = new List<string> { navigator.GetText(start, end) };
        while (true)
        {
            int moved;
            (start, end, moved) = navigator.MoveRange(start, end, unit, 1);
            if (moved == 0) return units;
            units.Add(navigator.GetText(start, end));
            Assert.True(units.Count <= text.Length + 1, "The range did not advance.");
        }
    }

    [Fact]
    public void WordsIncludeTrailingSpaceAndLineBreaksAreSeparate() =>
        Assert.Equal(["  ", "int ", "x ", "= ", "1", ";", "\n", "\n", "y"],
            ReadUnits("  int x = 1;\n\ny", NavigationUnit.Word));

    [Fact]
    public void CharactersKeepTextElementsTogether() =>
        Assert.Equal(["e\u0301", "\U0001F469\u200D\U0001F4BB", "\n", "a"],
            ReadUnits("e\u0301\U0001F469\u200D\U0001F4BB\na", NavigationUnit.Character));

    [Fact]
    public void LinesFollowWrappedRowsAndParagraphsDoNot()
    {
        Assert.Equal(["abcd", "ef\n", "gh"], ReadUnits("abcdef\ngh", NavigationUnit.Line, wrap: 4));
        Assert.Equal(["abcdef\n", "gh"], ReadUnits("abcdef\ngh", NavigationUnit.Line));
        Assert.Equal(["abcdef\n", "gh"], ReadUnits("abcdef\ngh", NavigationUnit.Paragraph, wrap: 4));
    }

    [Fact]
    public void AnEmptyLastLineIsReachable() =>
        Assert.Equal(["a\n", "\n", ""], ReadUnits("a\n\n", NavigationUnit.Line));

    [Theory]
    [InlineData((int)NavigationUnit.Character, 0)]
    [InlineData((int)NavigationUnit.Word, 0)]
    [InlineData((int)NavigationUnit.Line, 0)]
    [InlineData((int)NavigationUnit.Line, 5)]
    [InlineData((int)NavigationUnit.Paragraph, 5)]
    [InlineData((int)NavigationUnit.Document, 0)]
    public void UnitsCoverTheDocumentAndMovesAreReversible(int value, int wrap)
    {
        var unit = (NavigationUnit)value;
        Assert.Equal(Sample, string.Concat(ReadUnits(Sample, unit, wrap)));

        var (document, navigator) = Create(Sample, wrap);
        var boundaries = new List<TextPosition> { default };
        while (navigator.Move(boundaries[^1], unit, 1) is { Moved: 1 } step) boundaries.Add(step.Position);
        Assert.Equal(document.EndPosition(), boundaries[^1]);
        for (int i = 0; i < boundaries.Count; i++)
        {
            Assert.Equal((boundaries[i], i), navigator.Move(default, unit, i));
            Assert.Equal((boundaries[i], i - boundaries.Count + 1),
                navigator.Move(boundaries[^1], unit, i - boundaries.Count + 1));
        }
        Assert.Equal((boundaries[^1], boundaries.Count - 1), navigator.Move(default, unit, int.MaxValue));
        Assert.Equal((default, 1 - boundaries.Count), navigator.Move(boundaries[^1], unit, int.MinValue));
    }

    [Fact]
    public void AnEmptyDocumentAndOldPositionsAreSafe()
    {
        var (_, navigator) = Create("");
        var stale = new TextPosition(90, 90);
        foreach (var unit in Enum.GetValues<NavigationUnit>())
        {
            Assert.Equal((default, default), navigator.Expand(stale, unit));
            Assert.Equal((default, 0), navigator.Move(stale, unit, 5));
            Assert.Equal((default, 0), navigator.Move(stale, unit, -5));
        }
        Assert.Equal("", navigator.GetText(stale, stale, 10));
        Assert.Null(navigator.Find(default, stale, "x", false, false));
    }

    [Fact]
    public void WrappedLinesFollowEditsAndWidthChanges()
    {
        var (document, navigator) = Create("abcdef", wrap: 4);
        Assert.Equal(new TextPosition(0, 4), navigator.Expand(default, NavigationUnit.Line).End);
        document.InsertText(default, "x y ");
        Assert.Equal(new TextPosition(0, 4), navigator.Expand(new(0, 5), NavigationUnit.Line).Start);
        navigator.WrapColumns = 20;
        Assert.Equal(new TextPosition(0, 10), navigator.Expand(default, NavigationUnit.Line).End);
    }

    [Fact]
    public void TextLimitMatchesPrefix()
    {
        var (document, navigator) = Create("ab\n\ncd");
        var end = document.EndPosition();
        for (int limit = 0; limit <= 8; limit++)
            Assert.Equal("ab\n\ncd"[..Math.Min(limit, 6)], navigator.GetText(default, end, limit));
        Assert.Equal("ab\n\ncd", navigator.GetText(default, end));
        Assert.Equal("", navigator.GetText(end, default));
    }

    [Fact]
    public void TextLimitDoesNotExportTheDocument()
    {
        var (document, navigator) = Create(string.Join('\n', Enumerable.Repeat("some text", 50_000)));
        var end = document.EndPosition();
        navigator.GetText(default, end, 100);
        long before = GC.GetAllocatedBytesForCurrentThread();
        navigator.GetText(default, end, 100);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 4096);
    }

    [Fact]
    public void FindHonorsDirectionCaseBoundsAndLineBreaks()
    {
        var (document, navigator) = Create("Foo foo\nfoo");
        var end = document.EndPosition();
        Assert.Equal((new(0, 4), new(0, 7)), navigator.Find(default, end, "foo", false, false));
        Assert.Equal((new(0, 0), new(0, 3)), navigator.Find(default, end, "foo", false, true));
        Assert.Equal((new(1, 0), new(1, 3)), navigator.Find(default, end, "foo", true, false));
        Assert.Equal((new(0, 4), new(1, 3)), navigator.Find(default, end, "foo\r\nfoo", false, false));
        Assert.Null(navigator.Find(new(0, 5), new(1, 2), "foo", false, false));
        Assert.Null(navigator.Find(default, end, "", false, false));
    }
}
