using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class NavigationPage : Page
{
    private const int TargetLine = 249;

    private static readonly string ReviewCode = string.Join('\n', Enumerable.Range(1, 12).Select(i =>
        $"public decimal Step{i}(Order order)\n{{\n    return order.Total * {i};\n}}\n"));
    private static readonly string LongCode = string.Join('\n', Enumerable.Range(1, 500).Select(i =>
        $"int value{i} = Compute({i}); // line {i}"));

    private const string FindCode = """
        // Star catalog
        var star = new Star("Vega", 0.03);
        var stars = new List<Star> { star };

        foreach (var star in stars)
        {
            Console.WriteLine($"{star.Name} is a bright star.");
        }

        // starlight and stardust also contain the word.
        """;

    // Top to bottom. The two cards on line 3 use Order, not the order in which they are added.
    private readonly List<ViewZone> _cards = [];
    private int _reloads;
    private IReadOnlyList<TextRange> _matches = [];

    internal CodeEditorControl CursorSurface => CursorEditor;
    internal CodeEditorControl ScrollSurface => ScrollEditor;
    internal CodeEditorControl FindSurface => FindEditor;

    public NavigationPage()
    {
        InitializeComponent();
        CursorEditor.LoadText(ReviewCode);
        ScrollEditor.LoadText(LongCode);
        RebuildCards();

        CursorStopToggle.Toggled += (_, _) => RebuildCards();
        NextCardButton.Click += (_, _) => JumpToCard(1);
        PreviousCardButton.Click += (_, _) => JumpToCard(-1);
        CursorEditor.LineCursorChanged += (_, e) => CursorOutput.Text = e.CurrentZone is { Tag: string title }
            ? $"Cursor: {title}"
            : $"Cursor: line {e.CurrentLine + 1}";
        CursorEditor.PreviewEditorKeyDown += OnPreviewKey;

        ReloadButton.Click += (_, _) => Reload();
        RevealButton.Click += (_, _) => ScrollEditor.RevealLine(TargetLine);
        CenterButton.Click += (_, _) => ScrollEditor.ScrollToLine(TargetLine, center: true);
        ScrollEditor.ViewChanged += (_, _) => UpdateScrollOutput();
        ScrollEditor.SelectionChanged += (_, _) => UpdateScrollOutput();
        UpdateScrollOutput();

        FindBox.TextChanged += (_, _) => Search();
        MatchCaseBox.Click += (_, _) => Search();
        WholeWordBox.Click += (_, _) => Search();
        FindNextButton.Click += (_, _) => FindMatch(1);
        FindPreviousButton.Click += (_, _) => FindMatch(-1);
        ReplaceAllButton.Click += (_, _) => ReplaceAll();
        UndoReplaceButton.Click += (_, _) => FindEditor.Undo();
        FindEditor.TextChanged += (_, _) => Search();
        FindEditor.LoadText(FindCode);
    }

    private void RebuildCards()
    {
        SubCursorStop.Value = CursorStopToggle.IsOn;
        CursorEditor.ClearViewZones();
        _cards.Clear();
        foreach (var (line, order, title) in new[]
        {
            (2, 1, "Reply on line 3"),
            (2, 0, "Comment on line 3"),
            (12, 0, "Comment on line 13"),
            (42, 0, "Comment on line 43")
        })
        {
            var card = new ViewZone(ViewZoneAnchor.AfterLine, line, estimatedHeight: 44, _ => CreateCard(title))
            {
                Order = order,
                IsCursorStop = CursorStopToggle.IsOn,
                Tag = title
            };
            _cards.Add(card);
            CursorEditor.AddViewZone(card);
        }
        _cards.Sort((a, b) => (a.LineIndex, a.Order).CompareTo((b.LineIndex, b.Order)));
    }

    private void OnPreviewKey(object? sender, EditorKeyEventArgs e)
    {
        if (e.Modifiers != VirtualKeyModifiers.None) return;
        bool page = e.Key is VirtualKey.PageUp or VirtualKey.PageDown;
        if (e.Key == VirtualKey.N) JumpToCard(1);
        else if (e.Key == VirtualKey.P) JumpToCard(-1);
        else if (page && PageKeysBox.SelectedIndex == 1)
        {
            double distance = CursorEditor.ViewportHeight * 0.9;
            CursorEditor.ScrollToVerticalOffset(CursorEditor.VerticalOffset + (e.Key == VirtualKey.PageDown ? distance : -distance));
        }
        else
        {
            e.PassThrough = page && PageKeysBox.SelectedIndex == 2;
            KeyOutput.Text = e.PassThrough ? $"{e.Key}: left to the page" : $"{e.Key}: editor default";
            return;
        }
        e.Handled = true;
        KeyOutput.Text = $"{e.Key}: handled by this page";
    }

    internal void JumpToCard(int direction)
    {
        int index = CursorEditor.ActiveViewZone is { } active ? _cards.IndexOf(active) + direction
            : direction > 0 ? _cards.FindIndex(card => card.LineIndex >= CursorEditor.ActiveLine)
            : _cards.FindLastIndex(card => card.LineIndex < CursorEditor.ActiveLine);
        if (index >= 0 && index < _cards.Count) CursorEditor.ActiveViewZone = _cards[index];
    }

    internal void Reload()
    {
        double offset = ScrollEditor.VerticalOffset;
        ScrollEditor.LoadText($"// Reload {++_reloads}\n{LongCode}");
        if (KeepPositionToggle.IsOn) ScrollEditor.ScrollToVerticalOffset(offset);
    }

    private void UpdateScrollOutput()
    {
        ScrollOutput.Text = $"VerticalOffset {ScrollEditor.VerticalOffset:F0} of {ScrollEditor.ScrollableHeight:F0}";
        var caret = ScrollEditor.CaretPosition;
        OffsetOutput.Text = $"Caret line {caret.Line + 1}, column {caret.Col + 1}. GetOffset: {ScrollEditor.GetOffset(caret)}";
    }

    private void Search()
    {
        var options = FindOptions.None;
        if (MatchCaseBox.IsChecked == true) options |= FindOptions.MatchCase;
        if (WholeWordBox.IsChecked == true) options |= FindOptions.WholeWord;
        SubFindOptions.Value = string.Join(" | ", options.ToString().Split(", ").Select(name => $"FindOptions.{name}"));

        _matches = FindEditor.FindAll(FindBox.Text, options);
        FindEditor.SetRangeDecorations("find", _matches.Select(match => new RangeDecoration(
            match.Start, match.End, DecorationKind.Highlight, Color.FromArgb(110, 234, 179, 8))).ToArray());
        FindOutput.Text = $"{_matches.Count} found";
        FindNextButton.IsEnabled = FindPreviousButton.IsEnabled = ReplaceAllButton.IsEnabled = _matches.Count > 0;
        UndoReplaceButton.IsEnabled = FindEditor.CanUndo;
    }

    internal void FindMatch(int direction)
    {
        if (_matches.Count == 0) return;
        var matches = _matches.ToList();
        int index = direction > 0
            ? matches.FindIndex(match => match.Start >= FindEditor.SelectionEnd)
            : matches.FindLastIndex(match => match.End <= FindEditor.SelectionStart);
        if (index < 0) index = direction > 0 ? 0 : matches.Count - 1;
        FindEditor.Select(matches[index].Start, matches[index].End);
        FindOutput.Text = $"{index + 1} of {matches.Count}";
    }

    internal void ReplaceAll()
    {
        var matches = _matches;
        FindEditor.BeginEditTransaction();
        foreach (var match in matches.Reverse())
            FindEditor.ReplaceRange(match.Start, match.End, ReplaceBox.Text);
        FindEditor.CommitEditTransaction();
        FindOutput.Text = $"Replaced {matches.Count}";
    }

    private static Border CreateCard(string title) => new()
    {
        Margin = new Thickness(6, 4, 8, 4),
        Padding = new Thickness(12, 8, 12, 8),
        CornerRadius = new CornerRadius(6),
        BorderThickness = new Thickness(1),
        BorderBrush = new SolidColorBrush(Color.FromArgb(140, 59, 130, 246)),
        Background = new SolidColorBrush(Color.FromArgb(28, 59, 130, 246)),
        Child = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap }
    };
}
