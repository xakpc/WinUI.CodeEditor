using Xakpc.WinUI.CodeEditor.Core;
using Xunit;

namespace Xakpc.WinUI.CodeEditor.Tests;

public sealed class TextSearchTests
{
    private static string Find(string document, string text, FindOptions options = FindOptions.None, int max = int.MaxValue)
    {
        var doc = new EditorDocument();
        doc.SetText(document);
        return string.Join(' ', TextSearch.FindAll(doc.Lines, text, options, max)
            .Select(m => $"{m.Start.Line}:{m.Start.Col}-{m.End.Line}:{m.End.Col}"));
    }

    [Theory]
    [InlineData("Foo foo\nxfoo", "foo", FindOptions.None, "0:0-0:3 0:4-0:7 1:1-1:4")]
    [InlineData("Foo foo\nxfoo", "foo", FindOptions.MatchCase, "0:4-0:7 1:1-1:4")]
    [InlineData("Foo foo\nxfoo", "foo", FindOptions.WholeWord, "0:0-0:3 0:4-0:7")]
    [InlineData("Foo foo\nxfoo", "foo", FindOptions.WholeWord | FindOptions.MatchCase, "0:4-0:7")]
    [InlineData("aaaaa", "aa", FindOptions.None, "0:0-0:2 0:2-0:4")]
    [InlineData("abc", "", FindOptions.None, "")]
    [InlineData("", "a", FindOptions.None, "")]
    [InlineData("abc", "abcd", FindOptions.None, "")]
    public void FindsMatchesInOrder(string document, string text, FindOptions options, string expected) =>
        Assert.Equal(expected, Find(document, text, options));

    [Theory]
    [InlineData("foo_bar foo2 foo.x", "foo", "0:13-0:16")]
    [InlineData("a->b", "->", "0:1-0:3")]
    [InlineData("cafe\u0301 cafe", "cafe", "0:6-0:10")]
    [InlineData("\U00020000a a", "a", "0:4-0:5")]
    [InlineData("xaa aa", "aa", "0:4-0:6")]
    public void WholeWordUsesWordEdges(string document, string text, string expected) =>
        Assert.Equal(expected, Find(document, text, FindOptions.WholeWord));

    [Theory]
    [InlineData("a\r\nb\r\na\r\nb", "A\nb", "0:0-1:1 2:0-3:1")]
    [InlineData("a\nb", "a\r\nb", "0:0-1:1")]
    [InlineData("xa\nmid\nbx", "a\nmid\nb", "0:1-2:1")]
    [InlineData("a\n\n\n", "\n", "0:1-1:0 1:0-2:0 2:0-3:0")]
    [InlineData("a\n\n\n", "\n\n", "0:1-2:0")]
    [InlineData("a\na\na", "a\na", "0:0-1:1")]
    [InlineData("a", "a\n", "")]
    public void MatchesCanCrossLines(string document, string text, string expected) =>
        Assert.Equal(expected, Find(document, text));

    [Fact]
    public void StopsAtTheLimit() => Assert.Equal("0:0-0:1 0:1-0:2", Find("aaaa\naaaa", "a", max: 2));
}
