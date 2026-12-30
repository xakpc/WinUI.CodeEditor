using System.Runtime.CompilerServices;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Syntax;
using Xunit;

namespace Xakpc.WinUI.CodeEditor.Tests;

public sealed class ProjectionAndWrapTests
{
    [Theory]
    [InlineData(50_000)]
    [InlineData(500_000)]
    public void DenseJsonWindowMatchesFullTokensAndWrapBoundaries(int values)
    {
        string line = "[" + string.Join(',', Enumerable.Repeat("1", values)) + "]";
        var slices = new List<WrapSlice>();
        WordWrapMetrics.ComputeSlices(line, 81, 4, slices);
        Assert.Equal((line.Length + 80) / 81, slices.Count);
        Assert.Equal(slices.Count, WordWrapMetrics.CountWrappedRows(line, 81, 4));
        for (int i = 0; i < slices.Count; i++)
        {
            int width = Math.Min(81, line.Length - i * 81);
            Assert.Equal(new WrapSlice(i * 81, width, width), slices[i]);
            Assert.Equal((i, 0), WordWrapMetrics.FindSubRow(slices, i * 81));
        }

        var all = new List<SyntaxToken>();
        var visible = new List<SyntaxToken>();
        int start = slices[slices.Count / 2].Start;
        int end = start + 18 * 81;
        var lexer = BuiltInSyntaxHighlighter.For(SyntaxLanguage.Json);
        lexer.TokenizeLine(0, line, 0, all);
        lexer.TokenizeWindow(line, 0, visible, start, end);
        Assert.Equal(values, all.Count);
        Assert.Equal(all.Where(t => t.Start < end && t.Start + t.Length > start), visible);
    }

    [Fact]
    public void WrapRowCountMatchesSlicesForTabsUnicodeAndAscii()
    {
        var slices = new List<WrapSlice>();
        foreach (string text in new[] { "", "a\tb", "e\u0301漢字", "a 😀b c", "\t\t\t", "01234*()[]", "  a   bcde  f " })
        {
            for (int width = 1; width <= 24; width++)
            {
                WordWrapMetrics.ComputeSlices(text, width, 8, slices);
                Assert.Equal(slices.Count, WordWrapMetrics.CountWrappedRows(text, width, 8));
                for (int col = 0; col <= text.Length; col++)
                {
                    int expected = slices.FindLastIndex(s => s.Start <= col);
                    Assert.Equal((expected, col - slices[expected].Start), WordWrapMetrics.FindSubRow(slices, col));
                }
            }
        }
    }

    [Fact]
    public void SyntaxToken_PreservesCompactStructSize_AndDefaults()
    {
        Assert.True(Unsafe.SizeOf<SyntaxToken>() <= 12);

        var basic = new SyntaxToken(2, 5, TokenClass.Keyword);
        Assert.Equal(TokenStyle.None, basic.Style);
        Assert.Equal((byte)0, basic.PaletteSlot);

        var styled = new SyntaxToken(0, 3, TokenClass.Method, TokenStyle.Bold | TokenStyle.Underline, 7);
        Assert.Equal(TokenStyle.Bold | TokenStyle.Underline, styled.Style);
        Assert.Equal((byte)7, styled.PaletteSlot);
    }

    [Fact]
    public void WordWrapMetrics_EmptyAndShortLines_EmitSingleSlice()
    {
        var slices = new List<WrapSlice>();
        WordWrapMetrics.ComputeSlices("", 20, 4, slices);
        Assert.Single(slices);
        Assert.Equal(new WrapSlice(0, 0, 0), slices[0]);
        Assert.Equal(1, WordWrapMetrics.CountWrappedRows("", 20, 4));

        WordWrapMetrics.ComputeSlices("hello world", 20, 4, slices);
        Assert.Single(slices);
        Assert.Equal(new WrapSlice(0, 11, 11), slices[0]);
        Assert.Equal(1, WordWrapMetrics.CountWrappedRows("hello world", 20, 4));
    }

    [Fact]
    public void WordWrapMetrics_PrefersWordBoundary_AndHardBreaksLongTokens()
    {
        var slices = new List<WrapSlice>();
        string text = "alpha beta supercalifragilistic gamma";
        WordWrapMetrics.ComputeSlices(text, 12, 4, slices);

        Assert.Equal(slices.Count, WordWrapMetrics.CountWrappedRows(text, 12, 4));
        Assert.Equal("alpha beta ", text.Substring(slices[0].Start, slices[0].Length));
        Assert.Equal("supercalifra", text.Substring(slices[1].Start, slices[1].Length));
        Assert.Equal("gilistic ", text.Substring(slices[2].Start, slices[2].Length));
        Assert.Equal("gamma", text.Substring(slices[3].Start, slices[3].Length));

        // Contiguous full coverage
        int cursor = 0;
        foreach (var s in slices)
        {
            Assert.Equal(cursor, s.Start);
            Assert.True(s.VisualCols <= 12);
            cursor += s.Length;
        }
        Assert.Equal(text.Length, cursor);
    }

    [Fact]
    public void WordWrapMetrics_NeverSplitsSurrogatePairsOrEmoji()
    {
        string text = "a😀b👨‍👩‍👧‍👦c😀😀";
        var slices = new List<WrapSlice>();
        for (int width = 1; width <= 8; width++)
        {
            WordWrapMetrics.ComputeSlices(text, width, 4, slices);
            Assert.Equal(slices.Count, WordWrapMetrics.CountWrappedRows(text, width, 4));

            int cursor = 0;
            foreach (var s in slices)
            {
                Assert.Equal(cursor, s.Start);
                if (s.Start < text.Length)
                    Assert.False(char.IsLowSurrogate(text[s.Start]));
                int end = s.Start + s.Length;
                if (end < text.Length)
                    Assert.False(char.IsLowSurrogate(text[end]));
                cursor = end;
            }
            Assert.Equal(text.Length, cursor);
        }
    }

    [Fact]
    public void WordWrapMetrics_FindSubRow_CoversAllColumns()
    {
        string text = "one two three four";
        var slices = new List<WrapSlice>();
        WordWrapMetrics.ComputeSlices(text, 8, 4, slices);

        for (int col = 0; col <= text.Length; col++)
        {
            var (subRow, localCol) = WordWrapMetrics.FindSubRow(slices, col);
            Assert.InRange(subRow, 0, slices.Count - 1);
            Assert.Equal(col, slices[subRow].Start + localCol);
        }
    }

    [Fact]
    public void LayoutProjection_FastPath_WhenUnwrappedAndNoZones()
    {
        var proj = new LayoutProjection();
        proj.Reset(100, 20, wordWrap: false);

        Assert.True(proj.IsFastPath);
        Assert.Equal(2000, proj.TotalHeight);
        Assert.Equal(400, proj.GetLineTop(20));
        Assert.Equal(20, proj.GetFirstLineAtOrAfterY(405));

        proj.AddZone(new ProjectionZone(1, ViewZoneAnchor.AfterLine, 5, 60));
        Assert.False(proj.IsFastPath);
        Assert.Equal(2060, proj.TotalHeight);
        Assert.Equal(460, proj.GetLineTop(20));

        Assert.True(proj.RemoveZone(1));
        Assert.True(proj.IsFastPath);
        Assert.Equal(2000, proj.TotalHeight);
        Assert.Equal(400, proj.GetLineTop(20));
    }

    [Fact]
    public void LayoutProjection_BeforeAndAfterZones_HitTestAndResize()
    {
        var proj = new LayoutProjection();
        proj.Reset(5, 20, wordWrap: true);
        proj.SetVisualRowCount(1, 3); // line 1 code height = 60

        proj.AddZone(new ProjectionZone(10, ViewZoneAnchor.BeforeLine, 1, 30));
        proj.AddZone(new ProjectionZone(11, ViewZoneAnchor.AfterLine, 1, 45));
        proj.AddZone(new ProjectionZone(12, ViewZoneAnchor.AfterLine, 1, 25));

        // Layout:
        // Line 0: [0..20)
        // Line 1: Before Zone 10 [20..50), Code [50..110) (3 rows), After Zone 11 [110..155), After Zone 12 [155..180)
        // Line 2: [180..200)
        Assert.Equal(0, proj.GetLineTop(0));
        Assert.Equal(20, proj.GetSlotTop(1));
        Assert.Equal(50, proj.GetLineTop(1));
        Assert.Equal(180, proj.GetLineTop(2));
        Assert.Equal(240, proj.TotalHeight);

        Assert.True(proj.TryGetZoneBounds(10, out double z10Top, out double z10H, out int z10Line));
        Assert.Equal((20, 30, 1), (z10Top, z10H, z10Line));

        Assert.True(proj.TryGetZoneBounds(12, out double z12Top, out double z12H, out int z12Line));
        Assert.Equal((155, 25, 1), (z12Top, z12H, z12Line));

        var hitBefore = proj.HitTestY(35);
        Assert.True(hitBefore.IsViewZone);
        Assert.Equal(10, hitBefore.ViewZoneId);
        Assert.Equal(15, hitBefore.LocalY);

        var hitSubRow = proj.HitTestY(95); // 50 + 45 => subRow 2, localY 5
        Assert.False(hitSubRow.IsViewZone);
        Assert.Equal(1, hitSubRow.LineIndex);
        Assert.Equal(2, hitSubRow.SubRow);
        Assert.Equal(5, hitSubRow.LocalY);

        var hitAfter = proj.HitTestY(160);
        Assert.True(hitAfter.IsViewZone);
        Assert.Equal(12, hitAfter.ViewZoneId);
        Assert.Equal(5, hitAfter.LocalY);

        // Resize zone 11 from 45 -> 95 (+50)
        double delta = proj.UpdateZoneHeight(11, 95);
        Assert.Equal(50, delta);
        Assert.Equal(230, proj.GetLineTop(2));
        Assert.Equal(290, proj.TotalHeight);

        var visible = new List<VisibleProjectionZone>();
        proj.GetVisibleZones(100, 220, visible);
        Assert.Equal(2, visible.Count);
        Assert.Equal(11, visible[0].ZoneId);
        Assert.Equal(12, visible[1].ZoneId);
    }

    [Fact]
    public void LayoutProjection_ApplyLineDelta_ShiftsZonesAndWrappedRows()
    {
        var proj = new LayoutProjection();
        proj.Reset(10, 20, wordWrap: true);
        proj.SetVisualRowCount(6, 4);
        proj.AddZone(new ProjectionZone(1, ViewZoneAnchor.BeforeLine, 6, 50));

        // Insert 3 lines at line 2
        proj.ApplyLineDelta(firstLine: 2, oldEndLine: 2, lineDelta: 3);
        Assert.Equal(13, proj.LineCount);
        Assert.Equal(4, proj.GetVisualRowCount(9));
        Assert.True(proj.TryGetZoneBounds(1, out double top, out _, out int lineIndex));
        Assert.Equal(9, lineIndex);
        Assert.Equal(9 * 20, top);

        // Delete 2 lines at lines 3..5
        proj.ApplyLineDelta(firstLine: 3, oldEndLine: 5, lineDelta: -2);
        Assert.Equal(11, proj.LineCount);
        Assert.Equal(4, proj.GetVisualRowCount(7));
        Assert.True(proj.TryGetZoneBounds(1, out _, out _, out lineIndex));
        Assert.Equal(7, lineIndex);
    }

    [Fact]
    public void LayoutProjection_OrdersZonesAndKeepsInsertionOrderForTies()
    {
        var projection = new LayoutProjection();
        projection.Reset(5, 20, wordWrap: false);
        projection.AddZone(new(1, ViewZoneAnchor.AfterLine, 2, 10));
        projection.AddZone(new(2, ViewZoneAnchor.AfterLine, 2, 10, Order: 2));
        projection.AddZone(new(3, ViewZoneAnchor.AfterLine, 2, 10, Order: 1));
        projection.AddZone(new(4, ViewZoneAnchor.AfterLine, 2, 10, Order: 1));
        projection.AddZone(new(5, ViewZoneAnchor.AfterLine, 3, 10));

        var visible = new List<VisibleProjectionZone>();
        projection.GetVisibleZones(0, 1000, visible);
        Assert.Equal([1, 3, 4, 2, 5], visible.Select(z => z.ZoneId));

        // Removing line 3 moves its zone onto the last line without breaking the order there.
        projection.AddZone(new(6, ViewZoneAnchor.AfterLine, 4, 10, Order: -1));
        projection.ApplyLineDelta(2, 4, -2);
        projection.GetVisibleZones(0, 1000, visible);
        Assert.Equal([6, 1, 5], visible.Where(z => z.ZoneId is 1 or 5 or 6).Select(z => z.ZoneId));
    }

    [Fact]
    public void LayoutProjection_MoveCursor_WalksLinesAndStopsInBothDirections()
    {
        var projection = new LayoutProjection();
        projection.Reset(3, 20, wordWrap: false);
        projection.AddZone(new(1, ViewZoneAnchor.BeforeLine, 0, 10, IsCursorStop: true));
        projection.AddZone(new(2, ViewZoneAnchor.AfterLine, 0, 10, Order: 2, IsCursorStop: true));
        projection.AddZone(new(3, ViewZoneAnchor.AfterLine, 0, 10, Order: 1, IsCursorStop: true));
        projection.AddZone(new(4, ViewZoneAnchor.BeforeLine, 1, 10)); // A separator is not a stop.
        projection.AddZone(new(5, ViewZoneAnchor.AfterLine, 2, 10, IsCursorStop: true));

        (int, int)[] expected = [(0, 1), (0, -1), (0, 3), (0, 2), (1, -1), (2, -1), (2, 5)];
        var at = expected[0];
        foreach (var next in expected[1..]) Assert.Equal(next, at = projection.MoveCursor(at.Item1, at.Item2, 1));
        Assert.Equal(at, projection.MoveCursor(at.Item1, at.Item2, 1));
        foreach (var next in expected[..^1].Reverse()) Assert.Equal(next, at = projection.MoveCursor(at.Item1, at.Item2, -1));
        Assert.Equal(at, projection.MoveCursor(at.Item1, at.Item2, -1));

        // A host can activate a zone that is not a stop. The cursor leaves it in display order.
        Assert.Equal((1, -1), projection.MoveCursor(1, 4, 1));
        Assert.Equal((0, 2), projection.MoveCursor(1, 4, -1));
    }

    [Fact]
    public void LayoutProjection_RandomizedStress_MatchesNaiveReference()
    {
        var rng = new Random(42);
        const int lineCount = 200;
        const double pitch = 20;
        var rows = new int[lineCount];
        var before = new double[lineCount];
        var after = new double[lineCount];

        var proj = new LayoutProjection();
        proj.Reset(lineCount, pitch, wordWrap: true);

        int nextId = 1;
        for (int i = 0; i < lineCount; i++)
        {
            rows[i] = rng.Next(1, 5);
            proj.SetVisualRowCount(i, rows[i]);
            if (rng.Next(4) == 0)
            {
                double h = rng.Next(20, 120);
                before[i] += h;
                proj.AddZone(new ProjectionZone(nextId++, ViewZoneAnchor.BeforeLine, i, h));
            }
            if (rng.Next(3) == 0)
            {
                double h = rng.Next(20, 160);
                after[i] += h;
                proj.AddZone(new ProjectionZone(nextId++, ViewZoneAnchor.AfterLine, i, h));
            }
        }

        double acc = 0;
        for (int i = 0; i < lineCount; i++)
        {
            Assert.Equal(acc, proj.GetSlotTop(i), 6);
            Assert.Equal(acc + before[i], proj.GetLineTop(i), 6);
            int found = proj.GetFirstLineAtOrAfterY(acc + before[i] + 1);
            Assert.Equal(i, found);
            acc += before[i] + rows[i] * pitch + after[i];
        }
        Assert.Equal(acc, proj.TotalHeight, 6);
    }
}
