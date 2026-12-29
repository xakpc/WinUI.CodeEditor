#if EDITOR_PERF
using System.Diagnostics;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground;

public sealed partial class MainPage
{
    private static async Task CheckEditorScenarios(CodeEditorControl editor, string fixture, Action<string> log)
    {
        editor.Language = SyntaxLanguage.CSharp;
        CheckTransactionsAndWidths(editor);
        log("Verified CRLF history, transaction bounds, text sync and horizontal extent");

        var metrics = editor.Metrics;
        var alternate = fixture.Replace("Value", "Field");
        foreach (bool crlf in new[] { false, true })
        {
            string a = crlf ? fixture.Replace("\n", "\r\n") : fixture;
            string b = crlf ? alternate.Replace("\n", "\r\n") : alternate;
            var times = new List<double>();
            var allocations = new List<double>();
            for (int i = 0; i < 6; i++)
            {
                long frame = metrics.Frames;
                long before = GC.GetAllocatedBytesForCurrentThread();
                editor.LoadText(i % 2 == 0 ? a : b);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                await WaitForDraw(editor, frame, "distinct file");
                if (i == 0) continue;
                times.Add(metrics.Open);
                allocations.Add(bytes / 1048576.0);
            }
            log($"Distinct {editor.LineEnding} 50k median open {Median(times):F3} ms, load allocation {Median(allocations):F2} MiB");
            Require(Median(allocations) < fixture.Length * 4.0 / 1048576, "Load allocated two full text buffers");
        }

        long previous = metrics.Frames;
        editor.LoadText(fixture);
        await WaitForDraw(editor, previous);
        foreach (int line in new[] { 49900, 31000 })
        {
            metrics.Draw.Reset();
            previous = metrics.Frames;
            long misses = metrics.DrawMisses;
            editor.ScrollToLine(line);
            await WaitForDraw(editor, previous, "distant jump");
            log($"Jump to {line} draw {metrics.Draw.First:F3} ms, misses {metrics.DrawMisses - misses}");
        }

        await CheckDecorations(editor, log);
        CheckLargeEdits(editor, fixture, log);
        await CheckWrappedJson(editor, log);
    }

    private static void CheckTransactionsAndWidths(CodeEditorControl editor)
    {
        editor.LoadText("A\r\nBC");
        editor.CaretPosition = new(1, 1);
        editor.BeginEditTransaction();
        editor.ReplaceRange(new(1, 0), new(1, 1), "X", recordUndo: false);
        editor.CommitEditTransaction();
        Require(editor.Text == "A\r\nXC", "Transaction did not flush the property");
        editor.Undo();
        Require(editor.GetText() == "A\r\nBC" && editor.CaretPosition == new TextPosition(1, 1), "CRLF transaction undo");
        editor.Redo();
        Require(editor.GetText() == "A\r\nXC", "CRLF transaction redo");

        var changes = new List<DocumentChangedEventArgs>();
        void Record(object? sender, DocumentChangedEventArgs change) => changes.Add(change);
        editor.DocumentChanged += Record;
        try
        {
            editor.BeginEditTransaction();
            editor.ReplaceRange(new(1, 1), new(1, 1), "\r\n");
            editor.ReplaceRange(new(2, 0), new(2, 0), "abc");
            editor.CommitEditTransaction();
            Require(changes.Count == 1 && changes[0] is { FirstLine: 1, OldEndLine: 1, LineDelta: 1, NewEndLine: 2 },
                "Insertion transaction bounds");
            editor.BeginEditTransaction();
            editor.ReplaceRange(new(1, 1), new(2, 3), "");
            editor.CommitEditTransaction();
            Require(changes.Count == 2 && changes[1] is { FirstLine: 1, OldEndLine: 2, LineDelta: -1, NewEndLine: 1 },
                "Deletion transaction bounds");
        }
        finally
        {
            editor.DocumentChanged -= Record;
        }

        editor.LoadText("a\nb\n" + new string('w', 500) + "\nz");
        Require(editor.HorizontalMaximum > 0, "Missing initial scroll extent");
        editor.ReplaceRange(new(0, 1), new(1, 1), "");
        editor.ReplaceRange(new(1, 0), new(1, 500), "q");
        Require(editor.HorizontalMaximum == 0 && editor.GetText() == "a\nq\nz", "Stale scroll extent after line join");
        editor.Undo();
        Require(editor.HorizontalMaximum > 0, "Undo did not restore scroll extent");
        editor.Redo();
        editor.LineEnding = LineEnding.CrLf;
        Require(editor.GetText() == "a\r\nq\r\nz", "Pending export used wrong line endings");
        editor.Insert("!");
        editor.FlushTextSync();
        Require(editor.HorizontalMaximum == 0 && editor.Text == "a\r\nq!\r\nz", "Stale pending export");
    }

    private static async Task CheckDecorations(CodeEditorControl editor, Action<string> log)
    {
        var color = Color.FromArgb(110, 234, 179, 8);
        RangeDecoration Mark(int line, DecorationKind kind) => new(new(line, 0), new(line, 6), kind, color);
        var metrics = editor.Metrics;
        var times = new List<double>();
        int first = editor.VisibleStart;
        long misses = metrics.DrawMisses;
        for (int i = 0; i < 32; i++)
        {
            long frame = metrics.Frames;
            metrics.Draw.Reset();
            editor.SetRangeDecorations(new[] { Mark(first + i % 10, DecorationKind.Highlight) });
            await WaitForDraw(editor, frame, "highlight");
            if (i > 0) times.Add(metrics.Draw.First);
        }
        log($"Moving highlight median draw {Median(times):F3} ms, misses {metrics.DrawMisses - misses}");
        Require(metrics.DrawMisses == misses, "Highlight invalidated text layouts");

        async Task CheckMisses(int expected, params RangeDecoration[] marks)
        {
            long frame = metrics.Frames;
            long before = metrics.DrawMisses;
            if (marks.Length == 0) editor.ClearRangeDecorations();
            else editor.SetRangeDecorations(marks);
            await WaitForDraw(editor, frame, "decoration change");
            Require(metrics.DrawMisses - before == expected, $"Expected {expected} layout misses, got {metrics.DrawMisses - before}");
        }

        var underline = Mark(first, DecorationKind.Underline);
        var foreground = Mark(first + 1, DecorationKind.Foreground);
        await CheckMisses(0, Mark(first, DecorationKind.Squiggle));
        await CheckMisses(0);
        await CheckMisses(2, underline, foreground);
        await CheckMisses(0, underline, foreground, Mark(first, DecorationKind.Highlight));
        await CheckMisses(1, underline);
        await CheckMisses(1);
    }

    private static void CheckLargeEdits(CodeEditorControl editor, string fixture, Action<string> log)
    {
        editor.CaretPosition = new(25000, 0);
        var wrap = new List<double>();
        for (int i = 0; i < 16; i++)
        {
            long start = Stopwatch.GetTimestamp();
            editor.WordWrap = true;
            if (i > 0) wrap.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            editor.WordWrap = false;
        }
        log($"Enable wrap 50k median {Median(wrap):F4} ms");

        foreach (bool transaction in new[] { false, true })
        {
            var times = new List<double>();
            var bytes = new List<double>();
            for (int i = 0; i < 14; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                if (transaction) editor.BeginEditTransaction();
                editor.ReplaceRange(new(25000, 0), new(25000, 1), i % 2 == 0 ? "A" : "B");
                if (transaction) editor.CommitEditTransaction();
                else editor.FlushTextSync();
                double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (i == 0) continue;
                times.Add(elapsed);
                bytes.Add(allocated);
            }
            log($"One change with {(transaction ? "transaction" : "flush")} median {Median(times):F3} ms, {Median(bytes) / 1048576:F2} MiB");
            Require(Median(bytes) < 3L * fixture.Length, "Extra full text export for a one-character change");
        }

        editor.LoadText(fixture);
        editor.WordWrap = true;
        var zone = new ViewZone(ViewZoneAnchor.AfterLine, 25001, 24, _ => new Border { Height = 24 });
        editor.AddViewZone(zone);
        editor.CaretPosition = new(25000, 0);
        string paste = string.Concat(Enumerable.Repeat("inserted text\n", 1000));
        long tick = Stopwatch.GetTimestamp();
        editor.Insert(paste);
        Require(zone.LineIndex == 26001 && editor.LineCount == 51000, "Paste zone shift");
        editor.Undo();
        Require(zone.LineIndex == 25001 && editor.LineCount == 50000, "Paste undo zone shift");
        editor.Redo();
        Require(zone.LineIndex == 26001 && editor.LineCount == 51000, "Paste redo zone shift");
        log($"Wrapped 1k-line paste, undo and redo with a zone {Stopwatch.GetElapsedTime(tick).TotalMilliseconds:F3} ms");
        editor.RemoveViewZone(zone);
    }

    private static async Task CheckWrappedJson(CodeEditorControl editor, Action<string> log)
    {
        var metrics = editor.Metrics;
        editor.Language = SyntaxLanguage.Json;
        foreach (int values in new[] { 50_000, 500_000 })
        {
            string line = "[" + string.Join(',', Enumerable.Repeat("1", values)) + "]";
            var draws = new List<double>();
            var opens = new List<double>();
            for (int i = 0; i < 12; i++)
            {
                long frame = metrics.Frames;
                long scans = metrics.Tokenizations;
                metrics.Draw.Reset();
                editor.LoadText(line);
                editor.CaretPosition = new(0, values);
                await WaitForDraw(editor, frame, "dense wrapped JSON");
                Require(editor.WrappedLayoutCount > 1 && metrics.Tokenizations - scans == 1,
                    "Wrapped line needs one token pass for the viewport");
                if (i == 0) continue;
                draws.Add(metrics.Draw.First);
                opens.Add(metrics.Open);
            }
            log($"Wrapped JSON {line.Length} chars median draw {Median(draws):F3} ms, load to draw {Median(opens):F3} ms");
            if (values != 50_000) continue;

            draws.Clear();
            var edits = new List<double>();
            var toDraw = new List<double>();
            for (int j = 1; j <= 35; j++)
            {
                int col = j * 2700 + 1;
                long frame = metrics.Frames;
                metrics.Draw.Reset();
                long start = Stopwatch.GetTimestamp();
                editor.ReplaceRange(new(0, col), new(0, col + 1), "2");
                edits.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                await WaitForDraw(editor, frame, "wrapped edit");
                draws.Add(metrics.Draw.First);
                toDraw.Add(Stopwatch.GetElapsedTime(start, metrics.Draw.FirstTimestamp).TotalMilliseconds);
                Require(editor.WrappedLayoutCount <= editor.LayoutCapacity + 8, "Wrapped cache grew beyond viewport");
            }
            log($"35 wrapped edits median call {Median(edits):F3} ms, draw {Median(draws):F3} ms, edit to draw {Median(toDraw):F3} ms, retained rows {editor.WrappedLayoutCount}");
        }
        editor.WordWrap = false;
        Require(editor.WrappedLayoutCount == 0, "Wrapped layouts retained with wrap off");
    }

    private static double Median(List<double> samples)
    {
        samples.Sort();
        return samples[samples.Count / 2];
    }
}
#endif
