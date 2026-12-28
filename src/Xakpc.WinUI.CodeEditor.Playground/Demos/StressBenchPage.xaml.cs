using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class StressBenchPage : Page
{
    internal CodeEditorControl Surface => Editor;

    public StressBenchPage()
    {
        InitializeComponent();
        Samples.ConnectHud(Editor, Performance);
        LoadCode(this, new RoutedEventArgs());
    }

    internal static string Code(int count) => string.Join('\n', Enumerable.Range(0, count)
        .Select(i => $"public static int Value{i:D5} => {i} * 2; // sample {i}"));

    internal static string LongJson() => "{\"data\":\"" + new string('a', 99989) + "\"}";

    private void LoadCode(object sender, RoutedEventArgs args)
    {
        Editor.Language = SyntaxLanguage.CSharp;
        Editor.LoadText(Code(50000));
    }

    private void LoadLong(object sender, RoutedEventArgs args)
    {
        Editor.Language = SyntaxLanguage.Json;
        Editor.LoadText(LongJson());
        Editor.CaretPosition = new(0, 50000);
        Editor.Focus(FocusState.Programmatic);
    }

    private void LoadState(object sender, RoutedEventArgs args)
    {
        Editor.Language = SyntaxLanguage.CSharp;
        Editor.LoadText(Code(20000));
    }

    private void ToggleComment(object sender, RoutedEventArgs args)
    {
        if (Editor.LineCount != 20000) LoadState(sender, args);
        Editor.CaretPosition = default;
        if (Editor.HasSelection) Editor.LoadText(Code(20000));
        if (Editor.FirstLine.StartsWith("/*", StringComparison.Ordinal))
        {
            Editor.Delete(false, true);
        }
        else Editor.Insert("/*");
    }

    private async void Reload(object sender, RoutedEventArgs args)
    {
        try { await ReloadAsync(); }
        catch (Exception ex) { Result.Text = ex.Message; }
    }

    internal async Task ReloadAsync()
    {
        var editor = Editor;
        if (!Container.Children.Contains(editor)) return;
        var removed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnUnload(object sender, RoutedEventArgs args) => removed.TrySetResult();
        void OnLoad(object sender, RoutedEventArgs args) => attached.TrySetResult();
        editor.Unloaded += OnUnload;
        editor.Loaded += OnLoad;
        try
        {
            Container.Children.Remove(editor);
            await removed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (!IsLoaded) return;
            if (editor.HasRenderResources) throw new InvalidOperationException("Viewport retained drawing resources");
            // Let XAML complete the detach before starting another layout pass.
            await Task.Delay(50);
            if (!IsLoaded) return;
            Container.Children.Add(editor);
            await attached.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            editor.Unloaded -= OnUnload;
            editor.Loaded -= OnLoad;
        }
    }

    private void RunBurst(object sender, RoutedEventArgs args)
    {
        LoadCode(sender, args);
        Result.Text = Burst(Editor);
    }

    internal static string Burst(CodeEditorControl editor)
    {
        editor.CaretPosition = new(editor.LineCount / 2, 0);
        double[] edits = new double[1000], history = new double[500];
        long before = GC.GetTotalMemory(false);
        for (int i = 0; i < edits.Length; i++)
        {
            long tick = Stopwatch.GetTimestamp();
            editor.Insert("x");
            edits[i] = Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
        }
        for (int i = 0; i < history.Length; i++)
        {
            long tick = Stopwatch.GetTimestamp();
            if (i % 2 == 0) editor.Undo();
            else editor.Redo();
            history[i] = Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
        }
        long bytes = GC.GetTotalMemory(false) - before;
        static string Describe(double[] values)
        {
            Array.Sort(values);
            return $"{values[0]:F3} / {values.Average():F3} / {values[(int)(values.Length * 0.99) - 1]:F3} ms";
        }
        return $"Min / avg / p99   ·   1,000 edits {Describe(edits)}   ·   500 undo/redo {Describe(history)}   ·   Managed Δ {bytes / 1024:N0} KiB";
    }
}
