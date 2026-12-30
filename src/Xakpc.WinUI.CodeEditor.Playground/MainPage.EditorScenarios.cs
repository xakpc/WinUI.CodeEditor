#if EDITOR_PERF
using System.Diagnostics;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Automation.Text;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Windows.System;
using Windows.UI;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;
using Xakpc.WinUI.CodeEditor.Playground.Demos;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground;

public sealed partial class MainPage
{
    private static async Task CheckEditorScenarios(CodeEditorControl editor, string fixture, Action<string> log)
    {
        editor.Language = SyntaxLanguage.CSharp;
        CheckTransactionsAndWidths(editor);
        log("Verified CRLF history, transaction bounds, text sync and horizontal extent");
        await CheckHostNavigation(editor);
        log("Verified scroll position, zone order, zone cursor, key preview and copy options");
        await CheckSearch(editor);
        log("Verified find, selection reveal, decoration layers and replace in one undo entry");
        await CheckHoverAndGutter(editor);
        log("Verified hover range, gutter widget focus policy and line number width");

        await CheckAutomation(editor);
        log("Verified UI Automation text, caret, selection, wrapped rows and read-only state");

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

    // The embedded copies of the demo files prove that each link names a file in the Demos folder.
    private void CheckGitHubLinks(GalleryItem item)
    {
        Require(item.CreatePage is null ? GitHubMenu.Items.Count == 0 : GitHubMenu.Items.Count >= 2, $"Wrong GitHub links for {item.Title}");
        foreach (MenuFlyoutItem link in GitHubMenu.Items.Cast<MenuFlyoutItem>())
        {
            Require(typeof(MainPage).Assembly.GetManifestResourceInfo($"Demos/{link.Text}") is not null, $"Missing source file {link.Text}");
            Require(link.Tag is Uri uri && uri.AbsoluteUri.EndsWith($"/Demos/{link.Text}", StringComparison.Ordinal), $"Wrong GitHub address for {link.Text}");
        }
    }

    private static async Task CheckNavigationPage(NavigationPage page)
    {
        await WaitForDraw(page.ScrollSurface, 0, "scroll example");
        foreach (string title in new[] { "Comment on line 3", "Reply on line 3", "Comment on line 13", "Comment on line 43" })
        {
            page.JumpToCard(1);
            Require(page.CursorSurface.ActiveViewZone?.Tag as string == title, $"Expected the cursor on {title}");
        }
        await Task.Delay(100);
        Require(page.CursorSurface.GetViewZoneElement(page.CursorSurface.ActiveViewZone!) is not null, "Jump did not reveal the card");

        page.ScrollSurface.ScrollToVerticalOffset(1234);
        page.Reload();
        Require(page.ScrollSurface.VerticalOffset == 1234, "Reload lost the scroll position");

        var editor = page.FindSurface;
        string text = editor.GetText();
        page.FindMatch(1);
        Require(editor.SelectionStart == new TextPosition(0, 3) && editor.SelectionEnd == new TextPosition(0, 7), "Find example did not select");
        page.FindMatch(-1);
        Require(editor.SelectionStart.Line == editor.LineCount - 1, "Find example did not wrap");
        page.ReplaceAll();
        Require(!editor.GetText().Contains("star", StringComparison.OrdinalIgnoreCase), "Replace example left a match");
        editor.Undo();
        Require(editor.GetText() == text && !editor.CanUndo, "Replace example needs one undo entry");
    }

    // The contracts that a request editor and a diff review host need.
    private static async Task CheckHostNavigation(CodeEditorControl editor)
    {
        async Task Settle(string step)
        {
            long frame = editor.Metrics.Frames;
            editor.RefreshGutter();
            await WaitForDraw(editor, frame, step);
            await Task.Delay(50); // Zone measurements commit on the dispatcher after layout.
        }

        editor.LoadText("ab\r\ncd");
        Require(editor.GetOffset(new(1, 1)) == 4 && editor.GetPosition(4) == new TextPosition(1, 1), "CRLF offset mapping");

        string text = string.Join('\n', Enumerable.Range(0, 1000).Select(i => $"line {i}"));
        editor.LoadText(text);
        int views = 0;
        void CountView(object? sender, EventArgs e) => views++;
        editor.ViewChanged += CountView;
        editor.ScrollToVerticalOffset(5003);
        editor.ViewChanged -= CountView;
        Require(editor.VerticalOffset == 5003 && views == 1, "Scroll offset or ViewChanged");
        editor.LoadText(text);
        Require(editor.VerticalOffset == 0, "Load must reset the offset");
        editor.ScrollToVerticalOffset(5003);
        Require(editor.VerticalOffset == 5003, "Restore offset after a load");
        editor.ScrollToVerticalOffset(double.MaxValue);
        Require(editor.VerticalOffset == editor.ScrollableHeight, "Offset clamp");

        editor.ScrollToLine(100);
        double before = editor.VerticalOffset;
        editor.RevealLine(101);
        Require(editor.VerticalOffset == before, "Revealing a visible line must not scroll");
        editor.RevealLine(99);
        Require(editor.VerticalOffset < before, "Reveal above");
        editor.RevealLine(500);
        var bounds = editor.GetPositionBounds(new(500, 0));
        Require(Math.Abs(bounds.Bottom - editor.ViewportHeight) < 1.5, "Reveal below must stop at the bottom edge");

        editor.LoadText(text);
        bool wasReadOnly = editor.IsReadOnly;
        editor.IsReadOnly = true;
        editor.SelectionMode = EditorSelectionMode.LineCursor;
        ViewZone Card(int order, bool stop = true) => new(ViewZoneAnchor.AfterLine, 3, 20, _ => new Border { Height = 48 })
        {
            Order = order, IsCursorStop = stop
        };
        ViewZone first = Card(0), last = Card(2), composer = Card(1), separator = Card(3, stop: false);
        foreach (var zone in new[] { first, last, composer, separator }) editor.AddViewZone(zone);
        await Settle("ordered zones");
        double Top(ViewZone zone) => (editor.GetViewZoneElement(zone) ?? throw new InvalidOperationException("Zone is not live"))
            .TransformToVisual(editor).TransformPoint(new Point()).Y;
        Require(Top(first) < Top(composer) && Top(composer) < Top(last) && Top(last) < Top(separator), "Zone order on screen");
        Require(composer.Height == 48, "Zone measurement");

        var moves = new List<LineCursorChangedEventArgs>();
        void Record(object? sender, LineCursorChangedEventArgs e) => moves.Add(e);
        editor.LineCursorChanged += Record;
        editor.CaretPosition = new(3, 0);
        foreach (var expected in new[] { first, composer, last, null })
        {
            Require(editor.SendKey(VirtualKey.Down, default) && ReferenceEquals(editor.ActiveViewZone, expected), "Down through zones");
            Require(ReferenceEquals(moves[^1].CurrentZone, expected), "Zone cursor event");
        }
        Require(editor.ActiveLine == 4 && moves.Count == 5, "Cursor after the zones");
        editor.SendKey(VirtualKey.Up, default);
        Require(ReferenceEquals(editor.ActiveViewZone, last) && editor.ActiveLine == 3, "Up into the last zone");
        await Settle("active zone");
        editor.RemoveViewZone(last);
        Require(editor.ActiveViewZone is null && editor.ActiveLine == 3 && moves[^1].CurrentZone is null, "Removing the active zone");

        editor.ScrollToVerticalOffset(10_000);
        editor.ActiveViewZone = first;
        await Settle("activate offscreen zone");
        Require(editor.VerticalOffset < 200 && editor.GetViewZoneElement(first) is not null, "Active zone must be revealed");
        var card = (Border)editor.GetViewZoneElement(first)!;
        Require(editor.GetZoneAnnouncement(first) == "", "Empty zone text");
        card.Child = new StackPanel { Children = { new TextBlock { Text = "Ann" }, new TextBlock { Text = "Please rename" } } };
        editor.UpdateLayout();
        Require(editor.GetZoneAnnouncement(first) == "Ann, Please rename", "Zone text for a screen reader");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(card, "Comment from Ann");
        Require(editor.GetZoneAnnouncement(first) == "Comment from Ann", "Zone name for a screen reader");
        editor.LineCursorChanged -= Record;

        // A host can replace a command or keep a key for the page.
        var keys = new List<VirtualKey>();
        void Preview(object? sender, EditorKeyEventArgs e)
        {
            keys.Add(e.Key);
            if (e.Key == VirtualKey.PageDown)
            {
                editor.ScrollToVerticalOffset(editor.VerticalOffset + editor.ViewportHeight * 0.9);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Down) e.PassThrough = true;
        }
        editor.ActiveViewZone = null;
        editor.CaretPosition = new(10, 0);
        double start = editor.VerticalOffset;
        editor.PreviewEditorKeyDown += Preview;
        Require(editor.SendKey(VirtualKey.PageDown, default) && editor.ActiveLine == 10 && editor.VerticalOffset > start, "Replaced key");
        Require(!editor.SendKey(VirtualKey.Down, default) && editor.ActiveLine == 10, "Key for the page");
        editor.IsInputLocked = true;
        editor.SendKey(VirtualKey.Enter, VirtualKeyModifiers.Control);
        Require(keys[^1] == VirtualKey.Enter, "Preview while input is locked");
        editor.IsInputLocked = false;
        editor.PreviewEditorKeyDown -= Preview;

        editor.SelectionMode = EditorSelectionMode.Caret;
        editor.IsReadOnly = wasReadOnly;
        editor.ClearViewZones();
        Require(editor.CanCopy && editor.CanCut, "Line copy is the default");
        editor.CopyLineWithoutSelection = false;
        Require(!editor.CanCopy && !editor.CanCut, "Copy needs a selection");
        editor.SelectAll();
        Require(editor.CanCopy && editor.CanCut, "Copy with a selection");
        editor.CopyLineWithoutSelection = true;

        editor.IsInputLocked = true;
        Require(!editor.CanShowCaret, "Locked caret is hidden by default");
        editor.ShowCaretWhenInputLocked = true;
        Require(editor.CanShowCaret, "Caret for animated edits");
        editor.ShowCaretWhenInputLocked = editor.IsInputLocked = false;
    }

    private static async Task CheckHoverAndGutter(CodeEditorControl editor)
    {
        editor.LoadText("get {{host}} now\nend");
        int requests = 0;
        bool useRange = true;
        void Hover(object? sender, EditorHoverEventArgs e)
        {
            requests++;
            if (e.Position.Line != 0 || e.Position.Col is < 4 or > 12) return;
            if (useRange) e.Range = (new(0, 4), new(0, 12));
            e.Content = new TextBlock { Text = "host" };
        }
        async Task MoveTo(int line, int col)
        {
            editor.ScheduleHover(new(line, col));
            await Task.Delay(editor.HoverDelayMs + 80);
        }
        editor.HoverRequested += Hover;
        await MoveTo(0, 8);
        Require(requests == 1 && editor.IsHoverCardVisible, "Hover card did not open");
        Require(Math.Abs(editor.HoverCardLeft - editor.GetPositionBounds(new(0, 4)).X) < 1, "Hover card is not at the range start");
        await MoveTo(0, 12);
        await MoveTo(0, 4);
        Require(requests == 1 && editor.IsHoverCardVisible, "Hover restarted inside its range");
        editor.ScheduleHover(new(1, 1));
        await MoveTo(0, 6);
        Require(requests == 1 && editor.IsHoverCardVisible, "Short exit replaced the hover");
        await MoveTo(1, 1);
        Require(requests == 2 && !editor.IsHoverCardVisible, "Hover stayed open outside its range");
        useRange = false;
        await MoveTo(0, 8);
        await MoveTo(0, 9);
        Require(requests == 4, "Hover without a range must follow the position");
        editor.HoverRequested -= Hover;
        editor.DismissHover();

        var widgets = new List<Button>();
        var lane = new WidgetGutterLane(40)
        {
            HasWidget = line => line < 2,
            CreateWidget = () =>
            {
                var button = new Button { Content = "Run" };
                if (widgets.Count == 1) button.AllowFocusOnInteraction = true;
                widgets.Add(button);
                return button;
            }
        };
        editor.SetGutterLanes(new GutterLane[] { new LineNumberGutterLane(), lane });
        editor.UpdateLayout();
        await Task.Delay(50);
        Require(widgets.Count == 2 && !widgets[0].AllowFocusOnInteraction && widgets[1].AllowFocusOnInteraction,
            "Gutter widgets must leave focus in the editor unless the host changes the property");

        double TextLeft(int lines)
        {
            editor.LoadText(string.Join('\n', Enumerable.Repeat("x", lines)));
            editor.UpdateLayout();
            return editor.GetPositionBounds(new(0, 0)).X;
        }
        Require(TextLeft(9) == TextLeft(10) && TextLeft(100) > TextLeft(99), "Line number lane needs two digits");
        editor.SetGutterLanes(null);
    }

    private static async Task CheckAutomation(CodeEditorControl editor)
    {
        editor.LoadText("int x = 1;\r\nnext\r\n" + string.Join("\r\n", Enumerable.Repeat("row", 500)));
        editor.UpdateLayout();
        await Task.Delay(50);
        var peer = FrameworkElementAutomationPeer.CreatePeerForElement(editor);
        Require(peer.GetPattern(PatternInterface.Text2) is ITextProvider2, "Text pattern is missing");
        var text = (ITextProvider2)peer.GetPattern(PatternInterface.Text2);
        var value = (IValueProvider)peer.GetPattern(PatternInterface.Value);

        editor.CaretPosition = new(0, 4);
        var range = text.GetCaretRange(out _);
        range.ExpandToEnclosingUnit(TextUnit.Word);
        Require(range.GetText(-1) == "x ", "Wrong word at the caret");
        range.GetBoundingRectangles(out var word);
        Require(word.Length == 4 && word[2] > 0 && word[3] > 0, "The word has no rectangle");
        Require(range.Move(TextUnit.Line, 1) == 1 && range.GetText(-1) == "next\n", "Line movement failed");
        range.Select();
        Require(editor.SelectionStart == new TextPosition(1, 0) && editor.SelectionEnd == new TextPosition(2, 0),
            "The range did not select");
        Require(text.GetSelection()[0].Compare(range), "Selection differs from the range");
        Require(text.DocumentRange.FindText("X =", false, true)?.GetText(-1) == "x =", "Search failed");

        text.DocumentRange.GetBoundingRectangles(out var rows);
        Require(rows.Length > 4 && rows.Length / 4 < 200, "Rectangles must stop at the viewport");
        int allRows = text.GetVisibleRanges()[0].GetText(-1).Split((char)10).Length;
        Require(Math.Abs(allRows - rows.Length / 4) <= 1, "Visible text and rectangles disagree");

        // A range from before an edit must stay safe.
        var old = text.DocumentRange;
        editor.LoadText("");
        Require(old.GetText(-1) == "" && old.Move(TextUnit.Character, 5) == 0, "Old range failed");
        old.GetBoundingRectangles(out var none);
        Require(none.Length == 0, "Empty text has rectangles");

        value.SetValue("a\nb");
        Require(editor.GetText() == "a\nb" && value.Value == "a\nb" && editor.CanUndo, "SetValue failed");
        editor.IsReadOnly = true;
        value.SetValue("lost");
        Require(value.IsReadOnly && editor.GetText() == "a\nb", "SetValue ignored read-only mode");
        editor.IsReadOnly = false;

        editor.LoadText(string.Join((char)32, Enumerable.Repeat("word", 200)));
        editor.WordWrap = true;
        editor.UpdateLayout();
        await Task.Delay(50);
        range = text.DocumentRange;
        range.ExpandToEnclosingUnit(TextUnit.Line);
        Require(range.GetText(-1).Length < 999, "A wrapped row must be one line");
        range.GetBoundingRectangles(out var wrapped);
        Require(wrapped.Length == 4, "A wrapped row needs one rectangle");
        editor.WordWrap = false;
    }

    private static async Task CheckSearch(CodeEditorControl editor)
    {
        editor.LoadText(string.Join("\r\n", Enumerable.Range(0, 1000).Select(i =>
            i == 700 ? new string(' ', 600) + "Needle needles" : "row")));
        editor.UpdateLayout();
        await Task.Delay(50);
        var matches = editor.FindAll("needle");
        Require(matches.Count == 2 && editor.FindAll("needle", FindOptions.WholeWord).Count == 1 &&
            editor.FindAll("row\nrow", maxCount: 5).Count == 5, "Wrong search results");

        editor.Select(matches[0].Start, matches[0].End);
        Require(editor.SelectionStart == matches[0].Start && editor.CaretPosition == matches[0].End, "Match is not selected");
        foreach (var position in new[] { matches[0].Start, matches[0].End })
        {
            var bounds = editor.GetPositionBounds(position);
            Require(bounds.Y >= 0 && bounds.Y < editor.ViewportHeight && bounds.X >= 0 && bounds.X < editor.ActualWidth,
                "Match is not visible");
        }
        // From the far right, a match at the line start must scroll back completely.
        editor.Select(new(700, 0), new(700, 3));
        Require(editor.HorizontalOffset == 0, "Selection start is not visible");
        editor.LoadText("e\u0301x");
        editor.Select(new(0, 1), new(0, 0));
        Require(editor.CaretPosition == default(TextPosition) && editor.SelectionEnd == new TextPosition(0, 2),
            "Selection split a character");

        // Replace from the end, so that the earlier positions stay valid.
        editor.LoadText("a b a\r\na");
        editor.BeginEditTransaction();
        foreach (var match in editor.FindAll("a").Reverse()) editor.ReplaceRange(match.Start, match.End, "long");
        editor.CommitEditTransaction();
        Require(editor.GetText() == "long b long\r\nlong", "Replace all failed");
        editor.Undo();
        Require(editor.GetText() == "a b a\r\na" && !editor.CanUndo, "Replace all needs one undo entry");
    }

    private static async Task CheckFindBar(WorkbenchPage page)
    {
        var editor = page.Surface;
        var bar = page.Search;
        editor.LoadText("star one\nStar two\nstarlight");
        editor.Select(new(1, 0), new(1, 4));
        bar.Open();
        await Task.Delay(50);
        Require(bar.IsOpen && bar.Status == "2 of 3", $"Find bar did not use the selection: {bar.Status}");
        bar.FindNext();
        Require(editor.SelectionStart == new TextPosition(2, 0), "Next match");
        bar.FindNext();
        Require(editor.SelectionStart == default(TextPosition) && bar.Status == "1 of 3", "Next did not wrap");
        bar.FindPrevious();
        Require(editor.SelectionStart == new TextPosition(2, 0), "Previous did not wrap");
        editor.CaretPosition = new(1, 2);
        bar.FindPrevious();
        Require(editor.SelectionStart == default(TextPosition), "Previous selected the match at the caret");
        editor.ReplaceRange(default, new(0, 4), "x");
        Require(bar.Status == "2 found", $"Edit did not refresh the matches: {bar.Status}");
        bar.Close();
        Require(!bar.IsOpen && editor.FocusState != Microsoft.UI.Xaml.FocusState.Unfocused, "Close did not return focus");
    }

    // Call = the command on the UI thread. Drawn = from the command to the end of the next draw callback.
    private static async Task MeasureFind(WorkbenchPage page, Action<string> log)
    {
        var editor = page.Surface;
        var bar = page.Search;
        foreach (var (name, text, query) in new[]
        {
            ("sample", Samples.For(SyntaxLanguage.Markdown), "the"),
            ("50k lines, near matches", StressBenchPage.Code(50000), "int"),
            ("50k lines, far matches", StressBenchPage.Code(50000), "999 *")
        })
        {
            editor.LoadText(text);
            editor.Select(editor.FindAll(query)[0].Start, editor.FindAll(query)[0].End);
            long open = Stopwatch.GetTimestamp();
            bar.Open();
            double opened = Stopwatch.GetElapsedTime(open).TotalMilliseconds;
            await Task.Delay(100);
            foreach (bool next in new[] { true, false })
            {
                var calls = new List<double>();
                var drawn = new List<double>();
                for (int i = 0; i < 24; i++)
                {
                    await Task.Delay(20 + i % 5);
                    long frame = editor.Metrics.Frames;
                    editor.Metrics.Draw.Reset();
                    long start = Stopwatch.GetTimestamp();
                    if (next) bar.FindNext();
                    else bar.FindPrevious();
                    double call = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    await WaitForDraw(editor, frame, "find");
                    if (i < 2) continue;
                    calls.Add(call);
                    drawn.Add(Stopwatch.GetElapsedTime(start, editor.Metrics.Draw.FirstTimestamp).TotalMilliseconds);
                }
                log($"Find {(next ? "next" : "previous")}, {name}: call median {Median(calls):F3} max {calls.Max():F3} ms, " +
                    $"drawn median {Median(drawn):F2} max {drawn.Max():F2} ms, bar opened in {opened:F1} ms, {bar.Status}");
            }
            bar.Close();
        }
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
        // The layers must not remove the marks of each other.
        editor.SetRangeDecorations("test", new[] { foreground });
        await CheckMisses(2);
        editor.ClearRangeDecorations("test");
        await CheckMisses(2, underline);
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
