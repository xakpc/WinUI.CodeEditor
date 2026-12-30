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

    // Top to bottom. The two cards on line 3 use Order, not the order in which they are added.
    private readonly List<ViewZone> _cards = [];
    private int _reloads;

    internal CodeEditorControl CursorSurface => CursorEditor;
    internal CodeEditorControl ScrollSurface => ScrollEditor;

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
