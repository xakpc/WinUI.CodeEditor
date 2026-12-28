using BenchmarkDotNet.Attributes;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Benchmarks;

[MemoryDiagnoser]
public class LexerBenchmarks
{
    private readonly List<SyntaxToken> _tokens = new(64);
    private string[] _csharpLines = [];
    private string[] _jsLines = [];
    private string[] _rustLines = [];
    private string[] _xmlLines = [];
    private string[] _jsonLines = [];
    private string[] _markdownLines = [];
    private string _minifiedJson = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        _csharpLines = Repeat(
        [
            "public static int Value00042 => 42 * 2; // sample comment for throughput",
            "    if (string.IsNullOrEmpty(name)) return default;",
            "    var message = $\"Hello {user.DisplayName}, count={items.Count}\";",
            "    /* block comment start",
            "       still inside block comment */",
            "    #pragma warning disable CS0168",
            "    private readonly Dictionary<string, SyntaxToken> _cache = new();"
        ], 10_000);

        _jsLines = Repeat(
        [
            "export async function fetchStars(limit = 100) { // fetch catalog",
            "  const query = `SELECT * FROM stars WHERE mag < ${limit}`;",
            "  return await client.execute(query, { timeout: 2500, retry: true });",
            "}"
        ], 10_000);

        _rustLines = Repeat(
        [
            "pub fn parse_header<'a>(input: &'a str) -> Option<&'a str> {",
            "    let marker = 'x'; // char literal vs lifetime",
            "    if input.starts_with(\"HTTP/\") { return Some(input); }",
            "    None /* fallback */",
            "}"
        ], 10_000);

        _xmlLines = Repeat(
        [
            "<!-- Configuration section -->",
            "<CodeEditorControl x:Name=\"Editor\" ShowLineNumbers=\"True\" TabSize=\"4\">",
            "  <Border CornerRadius=\"4\" Padding=\"8,4\" />",
            "</CodeEditorControl>"
        ], 10_000);

        _jsonLines = Repeat(
        [
            "  {\"id\": 12345, \"name\": \"Sirius\", \"visible\": true, \"magnitude\": -1.46, \"tags\": [\"star\", \"bright\"]},"
        ], 10_000);

        _markdownLines = Repeat(
        [
            "## Observing **Vega** and _Lyra_ with `telescope.exe`",
            "- [x] Check [catalog](stars(1).md) and ![chart](sky.png) ~~old~~",
            "> Clear night with 0.03 magnitude visibility",
            "```csharp",
            "var star = new Star(\"Vega\", 0.03);",
            "```"
        ], 10_000);

        _minifiedJson = "{\"data\":\"" + new string('a', 99_989) + "\"}";
    }

    private static string[] Repeat(string[] pattern, int count)
    {
        var result = new string[count];
        for (int i = 0; i < count; i++) result[i] = pattern[i % pattern.Length];
        return result;
    }

    private int RunFull(string[] lines, SyntaxLanguage language)
    {
        int state = 0, total = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            _tokens.Clear();
            state = SyntaxLexer.TokenizeLine(lines[i], language, state, _tokens);
            total += _tokens.Count;
        }
        return total ^ state;
    }

    private static int RunStateOnly(string[] lines, SyntaxLanguage language)
    {
        int state = 0;
        for (int i = 0; i < lines.Length; i++)
            state = SyntaxLexer.ScanLineState(lines[i], language, state);
        return state;
    }

    [Benchmark] public int CSharp_Full_10k() => RunFull(_csharpLines, SyntaxLanguage.CSharp);
    [Benchmark] public int CSharp_StateOnly_10k() => RunStateOnly(_csharpLines, SyntaxLanguage.CSharp);
    [Benchmark] public int JavaScript_Full_10k() => RunFull(_jsLines, SyntaxLanguage.JavaScript);
    [Benchmark] public int Rust_Full_10k() => RunFull(_rustLines, SyntaxLanguage.Rust);
    [Benchmark] public int Rust_StateOnly_10k() => RunStateOnly(_rustLines, SyntaxLanguage.Rust);
    [Benchmark] public int Xml_Full_10k() => RunFull(_xmlLines, SyntaxLanguage.Xml);
    [Benchmark] public int Json_Full_10k() => RunFull(_jsonLines, SyntaxLanguage.Json);
    [Benchmark] public int Markdown_Full_10k() => RunFull(_markdownLines, SyntaxLanguage.Markdown);
    [Benchmark] public int Markdown_StateOnly_10k() => RunStateOnly(_markdownLines, SyntaxLanguage.Markdown);

    [Benchmark]
    public int MinifiedJson_100k_Full()
    {
        _tokens.Clear();
        SyntaxLexer.TokenizeLine(_minifiedJson, SyntaxLanguage.Json, 0, _tokens);
        return _tokens.Count;
    }
}

[MemoryDiagnoser]
public class BurstBenchmarks
{
    private string _fixture = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        _fixture = string.Join('\n', Enumerable.Range(0, 50_000)
            .Select(i => $"public static int Value{i:D5} => {i} * 2; // sample {i}"));
    }

    [Benchmark]
    public int Burst_1000Edits_500UndoRedo_AtLine25k()
    {
        var doc = new EditorDocument();
        doc.SetText(_fixture);
        var history = new EditHistory();
        var cache = new SyntaxStateCache();
        var lexer = BuiltInSyntaxHighlighter.For(SyntaxLanguage.CSharp);
        cache.Reset(doc.LineCount);
        cache.EnsureValidThrough(doc.LineCount - 1, doc, lexer);
        doc.Caret = new TextPosition(25_000, 0);
        doc.Anchor = doc.Caret;

        for (int i = 0; i < 1000; i++)
        {
            var start = doc.SelectionStart;
            int offset = doc.OffsetOf(start);
            var after = doc.InsertText(start, "x");
            doc.Caret = doc.Anchor = after;
            history.RecordStandaloneEdit(offset, "", "x", offset, offset, offset + 1, offset + 1);
            cache.Edited(start.Line, start.Line, 0, start.Line + 40, doc, lexer);
        }

        for (int i = 0; i < 500; i++)
        {
            var delta = (i % 2 == 0 ? history.Undo() : history.Redo())!.Value;
            var start = doc.PositionAt(delta.Offset);
            var end = delta.RemoveLength == 0 ? start : doc.PositionAt(delta.Offset + delta.RemoveLength);
            if (delta.RemoveLength > 0) doc.DeleteRange(start, end);
            if (delta.InsertText.Length > 0) doc.InsertText(start, delta.InsertText);
            var caret = doc.PositionAt(delta.Caret);
            doc.Caret = caret;
            doc.Anchor = delta.Anchor == delta.Caret ? caret : doc.PositionAt(delta.Anchor);
            cache.Edited(start.Line, end.Line, 0, start.Line + 40, doc, lexer);
        }

        return doc.Caret.Col;
    }
}
