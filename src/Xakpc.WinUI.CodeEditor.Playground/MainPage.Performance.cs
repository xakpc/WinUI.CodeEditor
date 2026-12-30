#if EDITOR_PERF
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Playground.Controls;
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
            Require(Home.IsLoaded && Home.ActualWidth > 0 && _current == Gallery.Home, "Home did not load");
            var languages = Gallery.Languages.Select(item => item.Language).ToHashSet();
            Require(languages.Count == Gallery.Languages.Length && languages.SetEquals(
                Enum.GetValues<SyntaxLanguage>().Select(language => (SyntaxLanguage?)language)), "Language gallery mismatch");
            Open(Gallery.Workbench);
            UpdateLayout();
            var workbench = (WorkbenchPage)Host.Content;
            await WaitForDraw(workbench.Surface, 0);
            Require(workbench.Surface.Language == SyntaxLanguage.Markdown && workbench.Surface.FirstLine.StartsWith("# "),
                "Workbench did not start with the Markdown sample");
            Require(Gallery.Search(".md").First().Language == SyntaxLanguage.Markdown, "Missing Markdown suggestion");
            long markdownFrame = workbench.Surface.Metrics.Frames;
            Open(Gallery.Search(".blood").First());
            UpdateLayout();
            await WaitForDraw(workbench.Surface, markdownFrame, "Blood sample");
            Require(workbench.Surface.Language == SyntaxLanguage.Blood &&
                workbench.Surface.GetText() == Samples.For(SyntaxLanguage.Blood), "Blood sample did not load");
            long bloodFrame = workbench.Surface.Metrics.Frames;
            Suggest("python");
            Require(SearchBox.Items.Count > 0 && SearchBox.Items[0] is "Python", "Missing Python suggestion");
            Open(Gallery.Search("python").First());
            UpdateLayout();
            await WaitForDraw(workbench.Surface, bloodFrame);
            Require(workbench.Surface.Language == SyntaxLanguage.Python, "Search did not select the requested language");
            await CheckFindBar(workbench);
            Log("Verified find bar");
            await MeasureFind(workbench, Log);
            workbench.Surface.Insert("# sample");
            new SourceDialog(workbench).CheckFiles();
            Open(Gallery.Settings);
            UpdateLayout();
            Require(Back() && ReferenceEquals(Host.Content, workbench) && workbench.Surface.CanUndo, "Workbench history lost");
            Require(Back() && _current == Gallery.Home && _history.Count == 0, "Back navigation failed");
            Log("Gallery navigation, language search and Workbench history");

            T OpenDemo<T>(GalleryItem item) where T : Microsoft.UI.Xaml.Controls.Page
            {
                Open(item);
                UpdateLayout();
                if (Host.Content is not T page) throw new InvalidOperationException($"Failed to open {item.Title}");
                new SourceDialog(page).CheckFiles();
                return page;
            }

            var bench = OpenDemo<StressBenchPage>(Gallery.Stress);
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

            await CheckEditorScenarios(editor, fixture, Log);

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
            var accent = new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
            bool systemHighContrast = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
            foreach (ElementTheme theme in new[] { ElementTheme.Dark, ElementTheme.Light, ElementTheme.Default })
            {
                old = metrics.Frames;
                editor.RequestedTheme = theme;
                editor.ContrastPreview = theme == ElementTheme.Default;
                await WaitForDraw(editor, old);
                Log($"Theme {theme} (actual {editor.ActualTheme}) contrast preview {editor.ContrastPreview}, background {editor.SurfaceColor}, selection {editor.SelectionColor}, text {editor.TextColor}");
                Require(editor.UsesClearType && editor.SurfaceColor.A == 255, $"Default surface is not opaque ClearType in {theme}");
                if (theme == ElementTheme.Dark)
                {
                    dark = editor.SurfaceColor;
                    if (!systemHighContrast)
                        Require(dark.R < 80 && dark.G < 80 && dark.B < 80, $"Dark surface is too bright: {dark}");
                }
                if (theme != ElementTheme.Default && !systemHighContrast)
                {
                    var sel = editor.SelectionColor;
                    Require(sel.R == accent.R && sel.G == accent.G && sel.B == accent.B && sel.A is > 0 and < 255,
                        $"Selection color {sel} does not match system accent {accent}");
                }
                if (theme == ElementTheme.Light && !systemHighContrast)
                {
                    Require(!dark.Equals(editor.SurfaceColor), "Light and dark palettes are identical");
                    Require(editor.SurfaceColor.R > 200 && editor.SurfaceColor.G > 200 && editor.SurfaceColor.B > 200,
                        $"Light surface is too dark: {editor.SurfaceColor}");
                }
            }
            editor.ContrastPreview = false;
            old = metrics.Frames;
            editor.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            await WaitForDraw(editor, old);
            Require(!editor.UsesClearType && editor.SurfaceColor.A == 0, "Transparent background did not switch to Grayscale");
            old = metrics.Frames;
            editor.Background = null;
            await WaitForDraw(editor, old);
            Require(editor.UsesClearType && editor.SurfaceColor.A == 255, "Clearing Background did not restore opaque ClearType");

            Require(editor.CornerRadius.TopLeft > 0 && editor.BorderThickness.Left > 0, "System control corner radius or border thickness not applied");
            var enabledText = editor.TextColor;
            old = metrics.Frames;
            editor.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Orange);
            await WaitForDraw(editor, old);
            Require(editor.TextColor.Equals(Microsoft.UI.Colors.Orange), "Local Foreground override was not applied");
            editor.ClearValue(CodeEditorControl.ForegroundProperty);
            old = metrics.Frames;
            editor.IsEnabled = false;
            await WaitForDraw(editor, old);
            Require(!editor.TextColor.Equals(enabledText) && editor.SelectionColor.A == 0, "Disabled state did not apply system disabled brushes");
            old = metrics.Frames;
            editor.IsEnabled = true;
            await WaitForDraw(editor, old);
            string defaultFont = editor.FontSource ?? string.Empty;
            old = metrics.Frames;
            editor.FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas");
            await WaitForDraw(editor, old);
            Require(editor.FontSource == "Consolas", $"FontFamily override failed: {editor.FontSource}");
            old = metrics.Frames;
            editor.ClearValue(CodeEditorControl.FontFamilyProperty);
            await WaitForDraw(editor, old);
            Require(editor.FontSource == defaultFont, "Clearing FontFamily did not restore default font");
            double defaultAdvance = editor.GetPositionBounds(new TextPosition(0, 1)).X;
            foreach (var (list, expected) in new[]
            {
                ("ms-appx:///Xakpc.WinUI.CodeEditor/Assets/Fonts/Hack-Regular.ttf#Hack, Cascadia Mono, Consolas", defaultFont),
                ("ms-appx:///Missing.ttf#Missing, No Such Font, consolas", "consolas"),
                ("No Such Font", defaultFont)
            })
            {
                old = metrics.Frames;
                editor.FontFamily = new Microsoft.UI.Xaml.Media.FontFamily(list);
                await WaitForDraw(editor, old);
                Require(editor.FontSource == expected, $"Font list {list} selected {editor.FontSource}");
                Require(expected != defaultFont || editor.GetPositionBounds(new TextPosition(0, 1)).X == defaultAdvance, $"Font list {list} changed the character width");
            }
            old = metrics.Frames;
            editor.ClearValue(CodeEditorControl.FontFamilyProperty);
            await WaitForDraw(editor, old);
            Log("Verified font fallback lists");
            Log("Verified system frame, Foreground, IsEnabled, FontFamily, and ClearType/Grayscale switching");
            for (int i = 0; i < 20; i++)
            {
                old = metrics.Frames;
                await bench.ReloadAsync();
                Require(bench.IsLoaded && editor.IsLoaded, $"Detached during reload {i + 1}. Host={Host.Content?.GetType().Name}");
                await WaitForDraw(editor, old, $"reload {i + 1}");
            }
            Log("20 viewport reloads");
            OpenDemo<CustomPluginPage>(Gallery.Plugin);
            await Task.Delay(100);
            var extDemo = OpenDemo<ExtensionsShowcasePage>(Gallery.Extensions);
            await WaitForDraw(extDemo.Surface, 0, "Extensions & IDE demo");
            var httpRunner = OpenDemo<HttpRunnerPage>(Gallery.HttpRunner);
            await WaitForDraw(httpRunner.Surface, 0, "HTTP runner demo");
            var codeReview = OpenDemo<CodeReviewPage>(Gallery.CodeReview);
            await WaitForDraw(codeReview.Surface, 0, "Code review diff demo");
            // Stress ViewZone lifecycle, wrap toggle, and rapid scrolling in CodeReviewPage.
            for (int i = 0; i < 6; i++)
            {
                codeReview.Surface.WordWrap = (i % 2) == 0;
                codeReview.Surface.ScrollToLine(i % codeReview.Surface.LineCount, center: true);
                await Task.Delay(30);
            }
            codeReview.Surface.WordWrap = true;
            await WaitForDraw(codeReview.Surface, codeReview.Surface.Metrics.Frames, "Code review stress");
            OpenDemo<EdgeCasesPage>(Gallery.Edges);
            await Task.Delay(100);

            // Click every NavigationView item across every category (Fundamentals, Feature examples, Recipes, Testing) + Settings.
            Shell.IsPaneOpen = true;
            UpdateLayout();
            await Task.Delay(50);
            int clickedItems = 0;
            int verifiedExamples = 0;
            int categoryHeaders = 0;
            foreach (object menuObj in Shell.MenuItems)
            {
                if (menuObj is NavigationViewItemHeader)
                {
                    categoryHeaders++;
                    continue;
                }
                if (menuObj is not NavigationViewItem { Tag: GalleryItem navItem } container) continue;

                Shell.IsPaneOpen = true;
                UpdateLayout();
                if (FrameworkElementAutomationPeer.CreatePeerForElement(container) is { } peer &&
                    peer.GetPattern(PatternInterface.Invoke) is IInvokeProvider invoker)
                {
                    invoker.Invoke();
                }
                else
                {
                    Open(navItem);
                }
                UpdateLayout();
                await Task.Delay(60);
                Require(_current == navItem, $"Clicking NavigationViewItem '{navItem.Title}' did not activate it (current={_current.Title})");
                clickedItems++;
                CheckGitHubLinks(navItem);

                if (navItem.IsScrollableGallery)
                {
                    if (GalleryHost.Content is not Page featurePage)
                        throw new InvalidOperationException($"GalleryHost did not load {navItem.Title}");
                    var examples = FindDescendants<ControlExample>(featurePage);
                    Require(examples.Count > 0, $"No ControlExample cards on {navItem.Title}");
                    foreach (var ex in examples)
                    {
                        await ex.VerifySourcePanelAsync();
                        verifiedExamples++;
                    }
                    var editors = FindDescendants<CodeEditorControl>(featurePage);
                    if (editors.Count > 0) await WaitForDraw(editors[0], 0, navItem.Title);
                    if (featurePage is NavigationPage navigation) await CheckNavigationPage(navigation);
                }
                else if (navItem.CreatePage is not null)
                {
                    if (Host.Content is not Page demoPage)
                        throw new InvalidOperationException($"Host did not load {navItem.Title}");
                    new SourceDialog(demoPage).CheckFiles();
                    var editors = FindDescendants<CodeEditorControl>(demoPage);
                    if (editors.Count > 0) await WaitForDraw(editors[0], 0, navItem.Title);
                }
            }
            if (Shell.SettingsItem is NavigationViewItem settingsNav &&
                FrameworkElementAutomationPeer.CreatePeerForElement(settingsNav) is { } settingsPeer &&
                settingsPeer.GetPattern(PatternInterface.Invoke) is IInvokeProvider settingsInvoker)
            {
                settingsInvoker.Invoke();
                UpdateLayout();
                await Task.Delay(40);
                Require(_current == Gallery.Settings, "Clicking Settings item did not open Settings");
                clickedItems++;
            }
            Log($"Clicked {clickedItems} NavigationView items across {categoryHeaders} categories and verified {verifiedExamples} ControlExample source panels");

            var multi = OpenDemo<MultiInstancePage>(Gallery.Multiple);
            await WaitForDraw(multi.Left, 0);
            Log("Verified XAML and C# sources for all eight demos");
            multi.Left.Insert("test");
            Require(multi.Left.CanUndo && !multi.Right.CanUndo, "Undo histories are shared");
            double splitHeight = multi.Left.ActualHeight;
            Log(await multi.CycleAsync());
            var tab = multi.ActiveTab ?? throw new InvalidOperationException("Active tab editor missing");
            await WaitForDraw(tab, 0, "tabbed editor");
            Require(tab.ActualHeight > splitHeight * 0.5 && tab.ActualHeight > 150,
                $"Tabbed editor collapsed to {tab.ActualHeight:F0} DIP (split {splitHeight:F0} DIP)");
            Log($"Tabbed editor {tab.ActualWidth:F0} x {tab.ActualHeight:F0} DIP");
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
            GalleryHost.Content = null;
            UpdateLayout();
            await Task.Delay(100);
            ((App)Application.Current).CloseWindow();
        }
    }

    private static List<T> FindDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        var results = new List<T>();
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            int count = VisualTreeHelper.GetChildrenCount(current);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(current, i);
                if (child is T match) results.Add(match);
                stack.Push(child);
            }
        }
        return results;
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
