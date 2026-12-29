using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Editor.Tests;

public sealed class PerformanceBenchmarks(ITestOutputHelper output)
{
    private static string[] RepeatLines(string[] pattern, int totalLines)
    {
        var lines = new string[totalLines];
        for (int i = 0; i < totalLines; i++)
            lines[i] = pattern[i % pattern.Length];
        return lines;
    }

    private static (double Ms, double MbPerSec, int Tokens) MeasureTokenize(string[] lines, SyntaxLanguage language, int iterations = 5)
    {
        var tokens = new List<SyntaxToken>(64);
        long totalChars = 0;
        foreach (var line in lines) totalChars += line.Length + 1;

        // Warm-up
        int state = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            tokens.Clear();
            state = SyntaxLexer.TokenizeLine(lines[i], language, state, tokens);
        }

        double bestMs = double.MaxValue;
        int lastCount = 0;
        for (int iter = 0; iter < iterations; iter++)
        {
            long start = Stopwatch.GetTimestamp();
            state = 0;
            int count = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                tokens.Clear();
                state = SyntaxLexer.TokenizeLine(lines[i], language, state, tokens);
                count += tokens.Count;
            }
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (ms < bestMs) bestMs = ms;
            lastCount = count;
        }

        double mb = (totalChars * 2.0) / (1024.0 * 1024.0); // UTF-16 bytes
        return (bestMs, mb / (bestMs / 1000.0), lastCount);
    }

    private static double MeasureStateCache(string text, SyntaxLanguage language, int iterations = 5)
    {
        var doc = new EditorDocument();
        doc.SetText(text);
        var cache = new SyntaxStateCache();
        var lexer = BuiltInSyntaxHighlighter.For(language);

        // Warm-up
        cache.Reset(doc.LineCount);
        cache.EnsureValidThrough(doc.LineCount - 1, doc, lexer);

        double bestMs = double.MaxValue;
        for (int iter = 0; iter < iterations; iter++)
        {
            cache.Reset(doc.LineCount);
            long start = Stopwatch.GetTimestamp();
            cache.EnsureValidThrough(doc.LineCount - 1, doc, lexer);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (ms < bestMs) bestMs = ms;
        }
        return bestMs;
    }

    [Fact]
    public void ReportLexerAndBurstMetrics()
    {
        var csharpLines = RepeatLines(
        [
            "public static int Value00042 => 42 * 2; // sample comment for throughput",
            "    if (string.IsNullOrEmpty(name)) return default;",
            "    var message = $\"Hello {user.DisplayName}, count={items.Count}\";",
            "    /* block comment start",
            "       still inside block comment */",
            "    #pragma warning disable CS0168",
            "    private readonly Dictionary<string, SyntaxToken> _cache = new();"
        ], 50_000);

        var jsLines = RepeatLines(
        [
            "export async function fetchStars(limit = 100) { // fetch catalog",
            "  const query = `SELECT * FROM stars WHERE mag < ${limit}`;",
            "  return await client.execute(query, { timeout: 2500, retry: true });",
            "}"
        ], 50_000);

        var rustLines = RepeatLines(
        [
            "pub fn parse_header<'a>(input: &'a str) -> Option<&'a str> {",
            "    let marker = 'x'; // char literal vs lifetime",
            "    if input.starts_with(\"HTTP/\") { return Some(input); }",
            "    None /* fallback */",
            "}"
        ], 50_000);

        var xmlLines = RepeatLines(
        [
            "<!-- Configuration section -->",
            "<CodeEditorControl x:Name=\"Editor\" ShowLineNumbers=\"True\" TabSize=\"4\">",
            "  <Border CornerRadius=\"4\" Padding=\"8,4\" />",
            "</CodeEditorControl>"
        ], 50_000);

        var jsonLines = RepeatLines(
        [
            "  {\"id\": 12345, \"name\": \"Sirius\", \"visible\": true, \"magnitude\": -1.46, \"tags\": [\"star\", \"bright\"]},"
        ], 50_000);

        var mdLines = RepeatLines(
        [
            "## Observing **Vega** and _Lyra_ with `telescope.exe`",
            "- [x] Check [catalog](stars(1).md) and ![chart](sky.png) ~~old~~",
            "> Clear night with 0.03 magnitude visibility",
            "```csharp",
            "var star = new Star(\"Vega\", 0.03);",
            "```"
        ], 50_000);

        var cases = new (string Name, string[] Lines, SyntaxLanguage Lang)[]
        {
            ("CSharp 50k", csharpLines, SyntaxLanguage.CSharp),
            ("JavaScript 50k", jsLines, SyntaxLanguage.JavaScript),
            ("Rust 50k", rustLines, SyntaxLanguage.Rust),
            ("Xml 50k", xmlLines, SyntaxLanguage.Xml),
            ("Json 50k", jsonLines, SyntaxLanguage.Json),
            ("Markdown 50k", mdLines, SyntaxLanguage.Markdown),
        };

        foreach (var (name, lines, lang) in cases)
        {
            var (ms, mbps, tok) = MeasureTokenize(lines, lang);
            double stateMs = MeasureStateCache(string.Join('\n', lines), lang);
            output.WriteLine($"{name,-15} | Full: {ms,6:F2} ms ({mbps,7:F1} MB/s, {tok,7:N0} toks) | StateCache: {stateMs,6:F2} ms");
        }

        // 100k minified JSON line
        string minified = "{\"data\":\"" + new string('a', 99989) + "\"}";
        var (minMs, minMbps, minTok) = MeasureTokenize([minified], SyntaxLanguage.Json, iterations: 20);
        output.WriteLine($"Minified 100k   | Full: {minMs,6:F3} ms ({minMbps,7:F1} MB/s, {minTok} toks)");

        // Pure-C# mirror of StressBenchPage.Burst (50k lines, caret at line 25,000)
        var doc = new EditorDocument();
        doc.SetText(string.Join('\n', Enumerable.Range(0, 50_000)
            .Select(i => $"public static int Value{i:D5} => {i} * 2; // sample {i}")));
        var history = new EditHistory();
        var cache = new SyntaxStateCache();
        var csLexer = BuiltInSyntaxHighlighter.For(SyntaxLanguage.CSharp);
        cache.Reset(doc.LineCount);
        cache.EnsureValidThrough(doc.LineCount - 1, doc, csLexer);
        doc.Caret = new TextPosition(25_000, 0);
        doc.Anchor = doc.Caret;

        // Warm-up edit & undo/redo path before timing
        for (int i = 0; i < 16; i++)
        {
            var s = doc.SelectionStart;
            int off = doc.OffsetOf(s);
            var a = doc.InsertText(s, "x");
            doc.Caret = doc.Anchor = a;
            history.RecordStandaloneEdit(off, "", "x", off, off, off + 1, off + 1);
            cache.Edited(s.Line, s.Line, 0, s.Line + 40, doc, csLexer);
            var d = history.Undo()!.Value;
            var ds = doc.PositionAt(d.Offset);
            var de = d.RemoveLength == 0 ? ds : doc.PositionAt(d.Offset + d.RemoveLength);
            if (d.RemoveLength > 0) doc.DeleteRange(ds, de);
            if (d.InsertText.Length > 0) doc.InsertText(ds, d.InsertText);
            doc.Caret = doc.Anchor = doc.PositionAt(d.Caret);
            cache.Edited(ds.Line, de.Line, 0, ds.Line + 40, doc, csLexer);
        }
        history.Clear();

        int documentSize = doc.TextLength();
        var editTimes = new double[1000];
        var historyTimes = new double[500];
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long editStart = Stopwatch.GetTimestamp();
        for (int i = 0; i < editTimes.Length; i++)
        {
            long tick = Stopwatch.GetTimestamp();
            var start = doc.SelectionStart;
            int offset = doc.OffsetOf(start);
            var after = doc.InsertText(start, "x");
            doc.Caret = after;
            doc.Anchor = after;
            history.RecordStandaloneEdit(offset, "", "x", offset, offset, offset + 1, offset + 1);
            cache.Edited(start.Line, start.Line, 0, start.Line + 40, doc, csLexer);
            editTimes[i] = Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
        }
        double burstInsertMs = Stopwatch.GetElapsedTime(editStart).TotalMilliseconds;

        long undoStart = Stopwatch.GetTimestamp();
        for (int i = 0; i < historyTimes.Length; i++)
        {
            long tick = Stopwatch.GetTimestamp();
            var delta = (i % 2 == 0 ? history.Undo() : history.Redo())!.Value;
            var start = doc.PositionAt(delta.Offset);
            var end = delta.RemoveLength == 0 ? start : doc.PositionAt(delta.Offset + delta.RemoveLength);
            if (delta.RemoveLength > 0) doc.DeleteRange(start, end);
            if (delta.InsertText.Length > 0) doc.InsertText(start, delta.InsertText);
            var caret = doc.PositionAt(delta.Caret);
            doc.Caret = caret;
            doc.Anchor = delta.Anchor == delta.Caret ? caret : doc.PositionAt(delta.Anchor);
            cache.Edited(start.Line, end.Line, 0, start.Line + 40, doc, csLexer);
            historyTimes[i] = Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
        }
        double burstUndoMs = Stopwatch.GetElapsedTime(undoStart).TotalMilliseconds;

        long burstBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        static double P99(double[] samples)
        {
            Array.Sort(samples);
            return samples[(int)Math.Ceiling(samples.Length * 0.99) - 1];
        }

        double editP99 = P99(editTimes), historyP99 = P99(historyTimes);
        output.WriteLine($"Burst Core 50k  | 1,000 inserts {burstInsertMs:F2} ms (p99 {editP99:F4} ms) | 500 undo/redo {burstUndoMs:F2} ms (p99 {historyP99:F4} ms)");
        // The portable part alone must fit inside the desktop edit budget.
        Assert.InRange(editP99, 0, 2.0);
        Assert.InRange(historyP99, 0, 2.0);
        // Fail if a single whole-buffer export slips into the measured burst.
        Assert.True(burstBytes < 2L * documentSize, $"Burst allocated {burstBytes:N0} bytes");
        Assert.Equal(documentSize + 1_000, doc.TextLength());
        Assert.Equal(new TextPosition(25_000, 1_000), doc.Caret);
        Assert.Equal(200, history.UndoCount);
        Assert.Equal(0, history.RedoCount);
    }
}
