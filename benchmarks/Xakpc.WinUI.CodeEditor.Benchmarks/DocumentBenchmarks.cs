using BenchmarkDotNet.Attributes;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Benchmarks;

[MemoryDiagnoser]
public class DocumentBenchmarks
{
    private const int Middle = 25_000;
    private readonly EditorDocument _doc = new();
    private readonly EditorDocument _loaded = new();
    private readonly EditHistory _history = new();
    private readonly LayoutProjection _projection = new();
    private readonly TextPosition _at = new(Middle, 8);
    private string _lf = "", _crlf = "", _paste = "";

    [GlobalSetup]
    public void Setup()
    {
        _lf = string.Join('\n', Enumerable.Range(0, 50_000)
            .Select(i => $"public static int Value{i:D5} => {i} * 2; // sample {i}"));
        _crlf = _lf.Replace("\n", "\r\n");
        _paste = string.Concat(Enumerable.Repeat("long line of text with spaces\n", 1_000));
        _doc.SetText(_lf);
        _doc.Caret = _doc.Anchor = _at;
        _doc.OffsetOf(_at);
        _projection.Reset(_doc.LineCount, 20, wordWrap: true);
        _projection.SetAllVisualRowCounts(_doc.Lines.Select(line => WordWrapMetrics.CountWrappedRows(line, 16, 4)).ToArray());
        _projection.AddZone(new(1, ViewZoneAnchor.AfterLine, Middle + 1, 40));
    }

    [Benchmark]
    public int LoadLf()
    {
        _loaded.SetText(_lf);
        return _loaded.LineCount;
    }

    [Benchmark]
    public int LoadCrLf()
    {
        _loaded.SetText(_crlf);
        return _loaded.LineCount;
    }

    [Benchmark]
    public int CountWrapRows80()
    {
        int count = 0;
        for (int i = 0; i < _doc.LineCount; i++)
            count += WordWrapMetrics.CountWrappedRows(_doc.Lines[i], 80, 4);
        return count;
    }

    [Benchmark]
    public int InsertCharacterAndRestore() => InsertAndRestore("x");

    [Benchmark]
    public int InsertLineBreakAndRestore() => InsertAndRestore("\n");

    private int InsertAndRestore(string text)
    {
        var end = _doc.InsertText(_at, text);
        int offset = _doc.OffsetOf(end);
        _doc.DeleteRange(_at, end);
        return offset - _doc.OffsetOf(_at);
    }

    [Benchmark]
    public int PasteAndRestoreWithWrapAndZone()
    {
        var end = _doc.InsertText(_at, _paste);
        _projection.ApplyLineDelta(Middle, Middle, end.Line - Middle);
        for (int i = Middle; i <= end.Line; i++)
            _projection.SetVisualRowCount(i, WordWrapMetrics.CountWrappedRows(_doc.Lines[i], 16, 4));
        int offset = _doc.OffsetOf(end);
        _doc.DeleteRange(_at, end);
        _projection.ApplyLineDelta(Middle, end.Line, Middle - end.Line);
        _projection.SetVisualRowCount(Middle, WordWrapMetrics.CountWrappedRows(_doc.Lines[Middle], 16, 4));
        return offset - _doc.OffsetOf(_at);
    }

    [Benchmark]
    public int SmallTransactionAndUndo()
    {
        var tx = new EditTransaction(_doc);
        var next = tx.Replace(_doc, _at, _at, "a");
        _doc.Caret = _doc.Anchor = tx.Replace(_doc, next, next, "b");
        tx.Commit(_doc, _history);
        Apply(_history.Undo()!.Value);
        return _doc.Caret.Col;
    }

    [GlobalSetup(Target = nameof(UndoAndRedo200DistinctEdits))]
    public void SetupHistory()
    {
        Setup();
        for (int i = 0; i < 200; i++)
        {
            var pos = new TextPosition(Middle + i, 0);
            int offset = _doc.OffsetOf(pos);
            _doc.InsertText(pos, "x");
            _history.RecordStandaloneEdit(offset, "", "x", offset, offset, offset + 1, offset + 1);
        }
    }

    [Benchmark]
    public int UndoAndRedo200DistinctEdits()
    {
        while (_history.CanUndo) Apply(_history.Undo()!.Value);
        while (_history.CanRedo) Apply(_history.Redo()!.Value);
        return _history.UndoCount;
    }

    private void Apply(EditDelta delta)
    {
        _doc.ApplyDelta(delta.Offset, delta.RemoveLength, delta.InsertText);
        _doc.Anchor = _doc.Caret = _doc.PositionAt(delta.Caret);
    }
}

[MemoryDiagnoser]
public class DenseJsonBenchmarks
{
    private readonly List<SyntaxToken> _tokens = [];
    private readonly List<WrapSlice> _slices = [];
    private string _line = "";

    [Params(50_000, 500_000)]
    public int Values { get; set; }

    [GlobalSetup]
    public void Setup() => _line = "[" + string.Join(',', Enumerable.Repeat("1", Values)) + "]";

    [Benchmark]
    public int TokenizeMiddleWindow()
    {
        _tokens.Clear();
        BuiltInSyntaxHighlighter.For(SyntaxLanguage.Json)
            .TokenizeWindow(_line, 0, _tokens, Values, Values + 18 * 81);
        return _tokens.Count;
    }

    [Benchmark]
    public int ComputeWrapSlices()
    {
        WordWrapMetrics.ComputeSlices(_line, 81, 4, _slices);
        return WordWrapMetrics.FindSubRow(_slices, Values).SubRow;
    }
}
