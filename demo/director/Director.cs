using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;
using Xakpc.WinUI.CodeEditor.Playground.Demos;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground;

/// <summary>
/// Plays scripted takes against the live Playground and records each one with ffmpeg.
/// Usage: Playground.exe --direct OUTDIR FFMPEG [scene,scene]
/// </summary>
public sealed partial class MainPage
{
    private bool _directorStarted;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!_directorStarted)
        {
            _directorStarted = true;
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "--direct");
            if (at >= 0)
            {
                string outDir = args[at + 1], ffmpeg = args[at + 2];
                string[]? only = args.Length > at + 3 ? args[at + 3].Split(',') : null;
                DispatcherQueue.TryEnqueue(async () => await new Director(this, outDir, ffmpeg).RunAsync(only));
            }
        }
        return base.MeasureOverride(availableSize);
    }

    private sealed class Director(MainPage page, string outDir, string ffmpeg)
    {
        private const int Width = 2240, Height = 1260;
        private readonly Random _random = new(7);
        private readonly Stopwatch _clock = new();
        private readonly List<string> _marks = [];
        private AppWindow _window = null!;
        private Process? _recorder;

        public async Task RunAsync(string[]? only)
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Directory.CreateDirectory(outDir);
            string log = Path.Combine(outDir, "director.log");
            File.WriteAllText(log, "");
            try
            {
                _window = AppWindow.GetFromWindowId(page.XamlRoot.ContentIslandEnvironment.AppWindowId);
                if (_window.Presenter is OverlappedPresenter presenter)
                {
                    presenter.Restore(false);
                    presenter.IsAlwaysOnTop = true;
                }
                _window.MoveAndResize(new RectInt32(4, 60, Width, Height));
                page.RequestedTheme = ElementTheme.Dark;
                await Task.Delay(1200);

                (string Name, Func<Task> Play)[] scenes =
                [
                    ("home", Home), ("typing", Typing), ("languages", Languages), ("scroll", ScrollFile),
                    ("wrap", Wrap), ("find", FindText), ("ide", Ide), ("review", Review), ("http", Http), ("themes", Themes),
                    ("blood", Blood)
                ];
                foreach (var (name, play) in scenes)
                {
                    // The film does not use the blood take. Record it only by name.
                    if (only is null ? name == "blood" : !only.Contains(name)) continue;
                    _marks.Clear();
                    try { await play(); }
                    finally { await StopAsync(name); }
                    File.AppendAllText(log, $"{name} ok\n");
                }
                File.AppendAllText(log, "DONE\n");
            }
            catch (Exception ex)
            {
                File.AppendAllText(log, $"FAIL {ex}\n");
            }
            Application.Current.Exit();
        }

        // ---------- scenes ----------

        private async Task Home()
        {
            page.Open(Gallery.Home);
            await Task.Delay(600);
            await RecordAsync("home");
            await Task.Delay(900);
            var strip = Find<ScrollViewer>(page.Home, v => v.Name == "Strip");
            strip?.ChangeView(700, null, null);
            await Task.Delay(1600);
            Mark("open");
            page.Open(Gallery.Decorations);
            await Task.Delay(1100);
            // An option changes the live editor and the source code below it.
            var example = Find<Controls.ControlExample>(page.GalleryHost, _ => true)!;
            var option = Find<ToggleSwitch>(example, t => t.Name == "GutterOnlyToggle")!;
            var source = Find<Expander>(example, _ => true)!;
            source.IsExpanded = true;
            page.UpdateLayout();
            var tabs = Find<SelectorBar>(source, _ => true)!;
            tabs.SelectedItem = tabs.Items[1];
            Mark("source");
            await Task.Delay(1300);
            MarkBounds("option", option, new Rect(0, 0, option.ActualWidth, option.ActualHeight));
            option.IsOn = true;
            await Task.Delay(1000);
            Mark("optionOff");
            option.IsOn = false;
            await Task.Delay(1200);
        }

        private async Task Typing()
        {
            var editor = OpenWorkbench(SyntaxLanguage.CSharp, 20);
            editor.LoadText("");
            await Task.Delay(500);
            ShowCaret(editor);
            await RecordAsync("typing", editor);
            await Task.Delay(700);
            Mark("type");
            const string code = """
                using Xakpc.WinUI.CodeEditor.Controls;
                using Xakpc.WinUI.CodeEditor.Syntax;

                // No browser. No JavaScript. Just your app.
                public sealed class NotesPage : Page
                {
                    private readonly CodeEditorControl _editor = new()
                    {
                        Language = SyntaxLanguage.CSharp,
                        WordWrap = true
                    };

                    public void Open(string path)
                    {
                        _editor.LoadText(File.ReadAllText(path));
                    }
                }
                """;
            await TypeAsync(editor, code.Replace("\r\n", "\n"), 15, 1);
            Mark("typed");
            await Task.Delay(1500);
        }

        private async Task Languages()
        {
            OpenWorkbench(SyntaxLanguage.Plain, 26);
            var editor = OpenWorkbench(SyntaxLanguage.CSharp, 26);
            await Task.Delay(400);
            await RecordAsync("languages", editor);
            await Task.Delay(500);
            foreach (var item in Gallery.Languages)
            {
                if (item.Language is not { } language || language == SyntaxLanguage.Plain) continue;
                page._workbench!.SelectLanguage(language);
                Mark($"lang:{item.Title}");
                // Blood is the last one. Keep it until the splat fades.
                await Task.Delay(language == SyntaxLanguage.Blood ? 3000 : 520);
            }
            page._workbench!.SelectLanguage(SyntaxLanguage.CSharp);
            await Task.Delay(400);
        }

        private async Task ScrollFile()
        {
            page.Open(Gallery.Stress);
            page.UpdateLayout();
            var editor = ((StressBenchPage)page.Host.Content).Surface;
            editor.FontSize = 18;
            await Task.Delay(1200);
            await RecordAsync("scroll", editor);
            await Task.Delay(500);
            var bar = VerticalBar(editor);
            Mark("scroll");
            await AnimateAsync(6.5, t => bar.Value = bar.Maximum * Math.Pow(t, 3.2) / (Math.Pow(t, 3.2) + Math.Pow(1 - t, 2.2)));
            Mark("bottom");
            await Task.Delay(500);
            ShowCaret(editor);
            editor.CaretPosition = new(49999, editor.GetLine(49999).Length);
            Mark("type");
            await TypeAsync(editor, " // still instant", 40, 1);
            await Task.Delay(900);
        }

        private async Task Wrap()
        {
            var editor = OpenWorkbench(SyntaxLanguage.Markdown, 20);
            editor.WordWrap = true;
            editor.LoadText("""
                # Word wrap that keeps up

                Resize the window and every line **reflows on the spot**. The caret, the selection and the line numbers stay in agreement with the text, because one *layout projection* owns them all.

                ## What wraps

                - Long paragraphs such as this one, which would otherwise run far past the right edge of the viewport
                - Links like the [layout projection](layout.md) and `inline code`, with their colors intact on every row
                - Lists, quotes and tables of any length

                > A wrapped line is measured once and drawn from cache. Only the rows you can see cost anything.

                ```json
                { "wrap": true, "viewport": "virtualized", "renderer": "Win2D" }
                ```
                """.Replace("\r\n", "\n"));
            editor.HorizontalAlignment = HorizontalAlignment.Left;
            page.UpdateLayout();
            double full = ((FrameworkElement)editor.Parent).ActualWidth - 32;
            editor.Width = full;
            await Task.Delay(500);
            await RecordAsync("wrap", editor);
            await Task.Delay(500);
            Mark("narrow");
            await AnimateAsync(1.9, t => editor.Width = full + (full * 0.42 - full) * Ease(t));
            await Task.Delay(150);
            Mark("wide");
            await AnimateAsync(1.6, t => editor.Width = full * 0.42 + (full * 0.8 - full * 0.42) * Ease(t));
            await Task.Delay(700);
            editor.WordWrap = false;
            editor.Width = double.NaN;
            editor.HorizontalAlignment = HorizontalAlignment.Stretch;
        }

        private async Task FindText()
        {
            var editor = OpenWorkbench(SyntaxLanguage.CSharp, 19);
            const string method = """
                public async Task<Receipt> ChargeOrder{0}Async(Order order)
                {
                    var receipt = await _gateway.ChargeAsync(order.Id, order.Total);
                    _log.Write("order {0} charged");
                    return receipt;
                }

                """;
            string block = method.Replace("\r\n", "\n");
            editor.LoadText(string.Join('\n', Enumerable.Range(1, 7142)
                .Select(i => block.Replace("{0}", i.ToString(CultureInfo.InvariantCulture)))));
            editor.CaretPosition = new(0, 0);
            var finder = page._workbench!.Search;
            finder.Open();
            var query = Find<TextBox>(finder, b => b.Name == "Query")!;
            query.Text = "";
            await Task.Delay(700);
            await RecordAsync("find", editor);
            MarkBounds("bar", finder, new Rect(0, 0, finder.ActualWidth, finder.ActualHeight));
            await Task.Delay(500);
            Mark("type");
            const string word = "gateway";
            for (int i = 1; i <= word.Length; i++)
            {
                query.Text = word[..i];
                query.SelectionStart = i;
                await Task.Delay(110);
            }
            await Task.Delay(500);
            for (int i = 0; i < 9; i++)
            {
                Mark("next");
                finder.FindNext();
                await Task.Delay(190);
            }
            Mark("status:" + finder.Status);
            await Task.Delay(1200);
            finder.Close();
        }

        private async Task Ide()
        {
            page.Open(Gallery.Extensions);
            page.UpdateLayout();
            var demo = (ExtensionsShowcasePage)page.Host.Content;
            var editor = demo.Surface;
            editor.FontSize = 19;
            await Task.Delay(700);
            editor.CaretPosition = new(8, 0);
            await RecordAsync("ide", editor);
            await Task.Delay(700);
            for (int i = 0; i < 4; i++)
            {
                Mark("step");
                Click(demo, "Step ▶");
                await Task.Delay(480);
            }
            var charge = At(editor, "ChargeAsync");
            MarkRect("hover", editor, charge);
            PendingHover(editor) = charge;
            HoverTick(editor);
            await Task.Delay(1900);
            editor.DismissHover();
            await Task.Delay(250);
            Mark("peek");
            Click(demo, "Peek def");
            await Task.Delay(1700);
            Click(editor, "Close");
            await Task.Delay(350);
            editor.CaretPosition = new(7, 5);
            Mark("ai");
            Click(demo, "Inline AI (Ctrl+I)");
            if (Find<TextBox>(editor, _ => true) is { } prompt) prompt.Text = "Guard against a zero quantity";
            await Task.Delay(1500);
            Mark("apply");
            Click(editor, "Apply (1 undo)");
            await Task.Delay(1900);
            Mark("undo");
            editor.Undo();
            await Task.Delay(900);
        }

        private async Task Review()
        {
            page.Open(Gallery.CodeReview);
            page.UpdateLayout();
            var editor = ((CodeReviewPage)page.Host.Content).Surface;
            editor.FontSize = 17;
            await Task.Delay(900);
            await RecordAsync("review", editor);
            await Task.Delay(500);
            for (int line = 1; line <= 5; line++)
            {
                Mark("cursor");
                editor.CaretPosition = new(line, 0);
                await Task.Delay(190);
            }
            await Task.Delay(300);
            Mark("composer");
            Click(page, "Add composer");
            await Task.Delay(500);
            editor.ScrollToLine(1);
            await Task.Delay(120);
            var box = Find<TextBox>(editor, _ => true) ?? throw new InvalidOperationException("No composer");
            Mark("write");
            const string note = "Nice. A retry can no longer charge twice.";
            for (int i = 1; i <= note.Length; i++)
            {
                box.Text = note[..i];
                await Task.Delay(26);
            }
            await Task.Delay(450);
            Mark("post");
            Click(editor, "Post comment");
            await Task.Delay(1500);
        }

        private async Task Http()
        {
            page.Open(Gallery.HttpRunner);
            page.UpdateLayout();
            var editor = ((HttpRunnerPage)page.Host.Content).Surface;
            editor.FontSize = 18;
            await Task.Delay(900);
            await RecordAsync("http", editor);
            await Task.Delay(600);
            for (int i = 0; i < 3; i++)
            {
                Mark("run");
                Click(editor, "▶ Run");
                await Task.Delay(780);
            }
            Mark("animate");
            Click(page, "Animate edit");
            await Task.Delay(1900);
        }

        private async Task Themes()
        {
            page.Open(Gallery.Extensions);
            page.UpdateLayout();
            var demo = (ExtensionsShowcasePage)page.Host.Content;
            demo.Surface.FontSize = 19;
            demo.Surface.CaretPosition = new(6, 0);
            await Task.Delay(700);
            await Task.Delay(500);
            await RecordAsync("themes", demo.Surface);
            await Task.Delay(900);
            Mark("light");
            page.RequestedTheme = ElementTheme.Light;
            await Task.Delay(1200);
            Mark("dark");
            page.RequestedTheme = ElementTheme.Dark;
            await Task.Delay(700);
        }

        private async Task Blood()
        {
            var editor = OpenWorkbench(SyntaxLanguage.CSharp, 20);
            var picker = Find<ComboBox>(page._workbench!, c => c.Name == "Languages")!;
            // The capture sees one window. Keep the drop-down list inside it.
            Find<Popup>(picker, _ => true)!.ShouldConstrainToRootBounds = true;
            await Task.Delay(600);
            // A drawn pointer leaves the real mouse alone.
            var arrow = new Microsoft.UI.Xaml.Shapes.Polygon
            {
                Points = [new(0, 0), new(0, 17), new(4, 13.2), new(6.6, 19.2), new(9.2, 18), new(6.7, 12.2), new(12, 12)],
                Fill = new SolidColorBrush(Microsoft.UI.Colors.White),
                Stroke = new SolidColorBrush(Microsoft.UI.Colors.Black),
                StrokeThickness = 1, IsHitTestVisible = false
            };
            var pointer = new Popup { XamlRoot = page.XamlRoot, Child = arrow, IsHitTestVisible = false };
            Point at = default;
            void Place(Point p) { at = p; pointer.HorizontalOffset = p.X; pointer.VerticalOffset = p.Y; }
            Point Center(FrameworkElement e, double x) =>
                e.TransformToVisual(null).TransformPoint(new Point(x, e.ActualHeight / 2));
            Task Glide(Point to, double seconds)
            {
                var from = at;
                return AnimateAsync(seconds, t => Place(new(from.X + (to.X - from.X) * Ease(t), from.Y + (to.Y - from.Y) * Ease(t))));
            }

            Place(new(760, 420));
            pointer.IsOpen = true;
            await RecordAsync("blood", editor);
            MarkBounds("picker", picker, new Rect(0, 0, picker.ActualWidth, picker.ActualHeight));
            await Task.Delay(700);
            await Glide(Center(picker, 90), 0.8);
            await Task.Delay(200);
            Mark("open");
            picker.IsDropDownOpen = true;
            // Reopen the pointer so it stays above the drop-down list.
            pointer.IsOpen = false;
            pointer.IsOpen = true;
            await Task.Delay(600);

            int target = Array.FindIndex(Gallery.Languages, l => l.Language == SyntaxLanguage.Blood);
            var items = Enumerable.Range(0, picker.Items.Count)
                .Select(picker.ContainerFromIndex).OfType<ComboBoxItem>().ToArray();
            var item = (ComboBoxItem)picker.ContainerFromIndex(target);
            DependencyObject parent = item;
            while (parent is not ScrollViewer) parent = VisualTreeHelper.GetParent(parent);
            var list = (ScrollViewer)parent;
            MarkBounds("list", list, new Rect(0, 0, list.ActualWidth, list.ActualHeight));
            var hover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            hover.Tick += (_, _) =>
            {
                foreach (var entry in items)
                {
                    double y = entry.TransformToVisual(null).TransformPoint(default).Y;
                    bool over = at.Y >= y && at.Y < y + entry.ActualHeight;
                    VisualStateManager.GoToState(entry,
                        entry.IsSelected ? over ? "SelectedPointerOver" : "Selected" : over ? "PointerOver" : "Normal", false);
                }
            };
            hover.Start();
            await Glide(Center(list, 70), 0.7);
            Mark("scroll");
            list.ChangeView(null, list.ScrollableHeight, null);
            await Task.Delay(650);
            MarkBounds("item", item, new Rect(0, 0, item.ActualWidth, item.ActualHeight));
            await Glide(Center(item, 70), 0.8);
            await Task.Delay(550);
            hover.Stop();
            Mark("pick");
            picker.SelectedIndex = target;
            picker.IsDropDownOpen = false;
            await Task.Delay(3600);
            Mark("end");
            pointer.IsOpen = false;
        }

        // ---------- stage hands ----------

        private CodeEditorControl OpenWorkbench(SyntaxLanguage language, double fontSize)
        {
            page.Open(Gallery.Workbench);
            page._workbench!.SelectLanguage(language);
            page.UpdateLayout();
            var editor = page._workbench.Surface;
            editor.FontSize = fontSize;
            return editor;
        }

        private async Task TypeAsync(CodeEditorControl editor, string text, int baseMs, int chunk)
        {
            for (int i = 0; i < text.Length; i += chunk)
            {
                char c = text[i];
                // Indentation arrives with the line break, like auto indent.
                int take = 1;
                if (c == '\n') while (i + take < text.Length && text[i + take] == ' ') take++;
                editor.Insert(text.Substring(i, take), false);
                i += take - 1;
                await Task.Delay(c == '\n' ? baseMs * 3 : baseMs + _random.Next(baseMs));
            }
        }

        private static async Task AnimateAsync(double seconds, Action<double> step)
        {
            var done = new TaskCompletionSource();
            long start = Stopwatch.GetTimestamp();
            void Tick(object? sender, object args)
            {
                double t = Math.Min(1, Stopwatch.GetElapsedTime(start).TotalSeconds / seconds);
                step(t);
                if (t >= 1)
                {
                    CompositionTarget.Rendering -= Tick;
                    done.TrySetResult();
                }
            }
            CompositionTarget.Rendering += Tick;
            await done.Task;
        }

        private static double Ease(double t) => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;

        private static TextPosition At(CodeEditorControl editor, string word)
        {
            for (int i = 0; i < editor.LineCount; i++)
            {
                int col = editor.GetLine(i).IndexOf(word, StringComparison.Ordinal);
                if (col >= 0) return new(i, col + 1);
            }
            throw new InvalidOperationException($"No {word}");
        }

        private static void Click(DependencyObject root, string content)
        {
            var button = Find<Button>(root, b => b.Content is string text && text == content)
                ?? throw new InvalidOperationException($"No button {content}");
            ((IInvokeProvider)new ButtonAutomationPeer(button)).Invoke();
        }

        private static T? Find<T>(DependencyObject root, Func<T, bool> match) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T hit && match(hit)) return hit;
                if (Find(child, match) is { } nested) return nested;
            }
            return null;
        }

        // The window records in the background, so the editor needs its caret without real keyboard focus.
        private static void ShowCaret(CodeEditorControl editor)
        {
            Focused(editor) = true;
            ResetBlink(editor, true);
        }

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_focused")]
        private static extern ref bool Focused(CodeEditorControl editor);
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ResetBlink")]
        private static extern void ResetBlink(CodeEditorControl editor, bool positionCaret);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_pendingHoverPos")]
        private static extern ref TextPosition? PendingHover(CodeEditorControl editor);
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnHoverTick")]
        private static extern void HoverTick(CodeEditorControl editor);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "Vertical")]
        private static extern ref ScrollBar VerticalBar(CodeEditorControl editor);

        // ---------- camera ----------

        private async Task RecordAsync(string name, FrameworkElement? subject = null)
        {
            string file = Path.Combine(outDir, name + ".mkv");
            var info = new ProcessStartInfo(ffmpeg)
            {
                RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true
            };
            string source = $"gfxcapture=hwnd={_window.Id.Value}:max_framerate=60:capture_cursor=0:width=-2:height=-2,fps=60";
            foreach (string arg in new[]
            {
                "-hide_banner", "-y", "-filter_complex", source, "-c:v", "h264_amf", "-usage", "transcoding",
                "-quality", "quality", "-rc", "cqp", "-qp_i", "12", "-qp_p", "14", "-g", "30", "-stats_period", "0.05", file
            }) info.ArgumentList.Add(arg);
            _recorder = Process.Start(info)!;
            var rolling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var recorderLog = new StringBuilder();
            _recorder.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                lock (recorderLog) recorderLog.AppendLine(e.Data);
                if (e.Data.Contains("Press [q]", StringComparison.Ordinal)) rolling.TrySetResult();
            };
            _recorder.BeginErrorReadLine();
            await Task.WhenAny(rolling.Task, Task.Delay(5000));
            _clock.Restart();
            File.WriteAllText(Path.Combine(outDir, name + ".ffmpeg.log"), recorderLog.ToString());
            if (_recorder.HasExited) throw new InvalidOperationException($"Recorder failed\n{recorderLog}");
            if (subject is not null) MarkBounds("editor", subject, new Rect(0, 0, subject.ActualWidth, subject.ActualHeight));
        }

        private async Task StopAsync(string name)
        {
            if (_recorder is null) return;
            _recorder.StandardInput.Write('q');
            _recorder.StandardInput.Flush();
            // The capture only wakes on a new frame. Keep repainting so ffmpeg reads the quit key on a still scene.
            var exit = _recorder.WaitForExitAsync();
            for (int i = 0; i < 300 && !exit.IsCompleted; i++)
            {
                page.Opacity = i % 2 == 0 ? 0.99 : 1;
                await Task.Delay(16);
            }
            page.Opacity = 1;
            if (!exit.IsCompleted) _recorder.Kill();
            await exit;
            _recorder.Dispose();
            _recorder = null;
            File.WriteAllText(Path.Combine(outDir, name + ".json"), "[\n" + string.Join(",\n", _marks) + "\n]\n");
        }

        private void Mark(string label) => _marks.Add(string.Create(CultureInfo.InvariantCulture,
            $"{{\"t\":{_clock.Elapsed.TotalSeconds:F3},\"label\":\"{label}\"}}"));

        private void MarkRect(string label, CodeEditorControl editor, TextPosition pos) =>
            MarkBounds(label, editor, editor.GetPositionBounds(pos));

        private void MarkBounds(string label, FrameworkElement element, Rect rect)
        {
            var r = element.TransformToVisual(null).TransformBounds(rect);
            double s = page.XamlRoot.RasterizationScale;
            _marks.Add(string.Create(CultureInfo.InvariantCulture,
                $"{{\"t\":{_clock.Elapsed.TotalSeconds:F3},\"label\":\"{label}\",\"x\":{r.X * s:F0},\"y\":{r.Y * s:F0},\"w\":{r.Width * s:F0},\"h\":{r.Height * s:F0}}}"));
        }
    }
}
