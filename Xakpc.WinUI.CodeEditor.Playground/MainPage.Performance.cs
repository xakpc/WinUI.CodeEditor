#if EDITOR_PERF
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Playground.Demos;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground;

public sealed partial class MainPage
{
    // Like Verdict, use the live UI, an isolated report and one warm-up.
    // Draw completion measures CPU submission, not compositor presentation.
    private async void RunChecks(object sender, RoutedEventArgs args)
    {
        Loaded -= RunChecks;
        if (!Environment.GetCommandLineArgs().Contains("--editor-perf")) return;
        string report = Path.Combine(Path.GetTempPath(), $"editor-perf-{Environment.ProcessId}.txt");
        void Log(string text) => File.AppendAllText(report, text + Environment.NewLine);
        try
        {
            await Task.Delay(350);
            Require(IsLoaded, "Shell did not load");
            Log($"Viewport {ActualWidth} x {ActualHeight} DIP, scale {XamlRoot.RasterizationScale}");
            var bench = new StressBenchPage();
            Host.Content = bench;
            UpdateLayout();
            var editor = bench.Surface;
            await WaitForDraw(editor, 0);
            Log($"Font {editor.FontSource}");
            var metrics = editor.Metrics;
            var opens = new List<double>();
            var fixture = StressBenchPage.Code(50000);
            for (int i = 0; i < 6; i++)
            {
                long frame = metrics.Frames;
                long before = GC.GetAllocatedBytesForCurrentThread();
                editor.LoadText(fixture);
                UpdateLayout();
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                await WaitForDraw(editor, frame);
                Require(editor.LineCount == 50000 && editor.LayoutCapacity is > 0 and < 1000, "Expected a virtualized viewport");
                Log($"Open {i} = {metrics.Open:F2} ms, synchronous allocation {allocated / 1048576.0:F2} MiB, slots {editor.LayoutCapacity}");
                if (i > 0) opens.Add(metrics.Open);
            }
            opens.Sort();
            metrics.Draw.Reset();
            long hits = metrics.Hits, misses = metrics.Misses;
            for (int line = 1; line <= 120; line++)
            {
                long previous = metrics.Frames;
                editor.ScrollToLine(line);
                await WaitForDraw(editor, previous);
                Require(editor.VisibleStart == line, $"Expected viewport at {line}");
            }
            double draw = metrics.Draw.P99;
            Log($"Cached scroll p99 {draw:F3} ms, hits {metrics.Hits - hits}, misses {metrics.Misses - misses}");
            Require(metrics.Hits - hits > metrics.Misses - misses, "Layout cache did not reuse rows");
            long start = metrics.Frames;
            editor.ScrollToLine(49900);
            await WaitForDraw(editor, start);
            Require(editor.VisibleStart >= 49000, "End of large file unreachable");
            editor.CaretPosition = new(49900, 8);
            metrics.Commit.Reset();
            for (int i = 0; i < 256; i++) editor.Insert("x", false);
            double edit = metrics.Commit.P99;
            Log($"Edit p99 {edit:F3} ms");
            editor.Undo();
            Require(editor.GetText() == fixture, "Typing coalescing or undo failed");
            editor.Redo();
            Require(editor.CaretPosition == new TextPosition(49900, 264), "Redo caret mismatch");
            Log(StressBenchPage.Burst(editor));
            Require(editor.CaretPosition.Col == 1000, "Burst did not restore the caret");

            string json = StressBenchPage.LongJson();
            long old = metrics.Frames;
            editor.Language = SyntaxLanguage.Json;
            editor.LoadText(json);
            editor.CaretPosition = new(0, 50000);
            await WaitForDraw(editor, old);
            Require(json.Length == 100000 && editor.ScrollX > 0 && editor.WidestLayout is > 0 and < 4096, "JSON viewport not windowed");
            old = metrics.Frames;
            editor.Insert("Z");
            await WaitForDraw(editor, old);
            Require(editor.GetText()[50000] == 'Z', "Mid-line insertion failed");
            Log($"100k JSON layout {editor.WidestLayout} chars, edit {metrics.Commit.Last:F3} ms, draw {metrics.Draw.Last:F3} ms");
            editor.Undo();
            Require(editor.GetText() == json, "JSON undo mismatch");

            editor.Language = SyntaxLanguage.CSharp;
            editor.LoadText(StressBenchPage.Code(20000));
            old = metrics.Frames;
            editor.Insert("/*");
            await WaitForDraw(editor, old);
            editor.Undo();
            Require(editor.LineCount == 20000 && !editor.FirstLine.StartsWith("/*"), "Comment toggle failed");
            editor.LoadText("one\r\ntwo\r\n");
            editor.SelectAll();
            editor.Indent(false);
            Require(editor.GetText() == "    one\r\n    two\r\n", "Range indentation failed");
            editor.Undo();
            Require(editor.HasSelection && editor.GetText() == "one\r\ntwo\r\n", "Selection restore failed");
            editor.IsReadOnly = true;
            editor.Insert("blocked");
            editor.Redo();
            Require(editor.GetText() == "one\r\ntwo\r\n", "Read-only mutation");
            editor.IsReadOnly = false;
            editor.LoadText("👨‍👩‍👧‍👦e\u0301");
            editor.Delete(false, false);
            Require(editor.GetText() == "e\u0301", "Split ZWJ sequence");
            await Task.Delay(250);
            Require(editor.Text == editor.GetText(), "Debounced synchronization failed");
            var dark = editor.SurfaceColor;
            foreach (ElementTheme theme in new[] { ElementTheme.Dark, ElementTheme.Light, ElementTheme.Default })
            {
                old = metrics.Frames;
                editor.RequestedTheme = theme;
                editor.ContrastPreview = theme == ElementTheme.Default;
                await WaitForDraw(editor, old);
                if (theme == ElementTheme.Dark) dark = editor.SurfaceColor;
                if (theme == ElementTheme.Light && !new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast)
                    Require(!dark.Equals(editor.SurfaceColor), "Light and dark palettes are identical");
                Log($"Theme {theme} contrast preview {editor.ContrastPreview}, background {editor.SurfaceColor}");
            }
            for (int i = 0; i < 20; i++)
            {
                old = metrics.Frames;
                await bench.ReloadAsync();
                Require(bench.IsLoaded && editor.IsLoaded, $"Detached during reload {i + 1}. Host={Host.Content?.GetType().Name}");
                await WaitForDraw(editor, old, $"reload {i + 1}");
            }
            Log("20 viewport reloads");
            Host.Content = new CustomPluginPage();
            UpdateLayout();
            await Task.Delay(100);
            Host.Content = new EdgeCasesPage();
            UpdateLayout();
            await Task.Delay(100);
            var multi = new MultiInstancePage();
            Host.Content = multi;
            UpdateLayout();
            await WaitForDraw(multi.Left, 0);
            multi.Left.Insert("test");
            Require(multi.Left.CanUndo && !multi.Right.CanUndo, "Undo histories are shared");
            Log(await multi.CycleAsync());
            Log($"Median open {opens[2]:F2} ms, scroll p99 {draw:F3} ms, edit p99 {edit:F3} ms");
            Require(opens[2] <= 50 && draw <= 2 && edit <= 2, "Latency target exceeded");
            Log("PASS");
        }
        catch (Exception ex)
        {
            Log(ex.ToString());
            Log("FAIL");
        }
        finally
        {
            Host.Content = null;
            UpdateLayout();
            await Task.Delay(100);
            ((App)Application.Current).CloseWindow();
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static async Task WaitForDraw(CodeEditorControl editor, long previous, string step = "draw")
    {
        var timeout = Stopwatch.StartNew();
        while (editor.Metrics.Frames <= previous && timeout.ElapsedMilliseconds < 5000) await Task.Delay(8);
        Require(editor.IsLoaded && editor.Metrics.Frames > previous, $"Timed out during {step}. Loaded={editor.IsLoaded}, resources={editor.HasRenderResources}, size={editor.ActualWidth}x{editor.ActualHeight}, frames={editor.Metrics.Frames}");
    }
}
#endif
