using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

/// <summary>A find bar for one editor. Copy the two FindBar files to your app and call <see cref="Attach"/>.</summary>
public sealed partial class FindBar : UserControl
{
    private const string Layer = "find";
    private const int MaxMatches = 10_000;
    private static readonly Color MatchColor = Color.FromArgb(110, 234, 179, 8);

    private CodeEditorControl? _editor;
    private IReadOnlyList<TextRange> _matches = [];

    public FindBar() => InitializeComponent();

    public bool IsOpen => Visibility == Visibility.Visible;

    internal string Status => Count.Text;

    /// <summary>Connects the bar to its editor. Call this method once.</summary>
    public void Attach(CodeEditorControl editor)
    {
        _editor = editor;
        // An edit makes the match positions invalid. Search again, but do not move the caret of the user.
        editor.TextChanged += (_, _) => { if (IsOpen) Search(); };
        editor.SelectionChanged += (_, _) => { if (IsOpen) ShowCount(); };
    }

    /// <summary>Shows the bar and uses the selected word or phrase as the query.</summary>
    public void Open()
    {
        if (_editor is not { } editor) return;
        Visibility = Visibility.Visible;
        var (start, end) = (editor.SelectionStart, editor.SelectionEnd);
        if (editor.HasSelection && start.Line == end.Line)
            Query.Text = editor.GetLine(start.Line)[start.Col..end.Col];
        Search();
        UpdateLayout();
        Query.Focus(FocusState.Programmatic);
        Query.SelectAll();
    }

    /// <summary>Hides the bar, removes the highlights and returns focus to the editor.</summary>
    public void Close()
    {
        if (!IsOpen) return;
        _matches = [];
        _editor?.ClearRangeDecorations(Layer);
        _editor?.Focus(FocusState.Programmatic);
        Visibility = Visibility.Collapsed;
    }

    public void FindNext()
    {
        if (!Prepare(out var editor)) return;
        int index = FirstAtOrAfter(editor.SelectionEnd);
        Go(index == _matches.Count ? 0 : index);
    }

    public void FindPrevious()
    {
        if (!Prepare(out var editor)) return;
        int index = FirstAtOrAfter(editor.SelectionStart) - 1;
        // The caret can be inside a match. That match does not end before the caret.
        if (index >= 0 && _matches[index].End > editor.SelectionStart) index--;
        Go(index < 0 ? _matches.Count - 1 : index);
    }

    private bool Prepare(out CodeEditorControl editor)
    {
        editor = _editor!;
        if (editor is null) return false;
        if (!IsOpen) Open();
        return _matches.Count > 0;
    }

    private void Go(int index) => _editor!.Select(_matches[index].Start, _matches[index].End);

    private void Search()
    {
        if (_editor is not { } editor) return;
        var options = FindOptions.None;
        if (MatchCase.IsChecked == true) options |= FindOptions.MatchCase;
        if (WholeWord.IsChecked == true) options |= FindOptions.WholeWord;
        _matches = editor.FindAll(Query.Text, options, MaxMatches);
        editor.SetRangeDecorations(Layer, _matches
            .Select(match => new RangeDecoration(match.Start, match.End, DecorationKind.Highlight, MatchColor)).ToArray());
        Previous.IsEnabled = Next.IsEnabled = _matches.Count > 0;
        ShowCount();
    }

    private void ShowCount()
    {
        string text = string.Empty;
        if (_matches.Count > 0)
        {
            int index = FirstAtOrAfter(_editor!.SelectionStart);
            bool selected = index < _matches.Count &&
                _matches[index] == new TextRange(_editor.SelectionStart, _editor.SelectionEnd);
            string total = _matches.Count == MaxMatches ? $"{MaxMatches:N0}+" : $"{_matches.Count:N0}";
            text = selected ? $"{index + 1:N0} of {total}" : $"{total} found";
        }
        else if (Query.Text.Length > 0)
        {
            text = "No results";
        }
        if (Count.Text == text) return;
        Count.Text = text;
        FrameworkElementAutomationPeer.FromElement(Count)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>Returns the index of the first match that starts at or after a position, or the number of matches.</summary>
    private int FirstAtOrAfter(TextPosition position)
    {
        int low = 0, high = _matches.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (_matches[middle].Start < position) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    // Start at the current match, so that it stays selected while the user types more of the word.
    private void SearchFromSelection()
    {
        Search();
        if (_matches.Count == 0) return;
        int index = FirstAtOrAfter(_editor!.SelectionStart);
        Go(index == _matches.Count ? 0 : index);
    }

    private void QueryChanged(object sender, TextChangedEventArgs args)
    {
        // Open sets the text and searches. Only text from the user moves the selection.
        if (IsOpen && Query.FocusState != FocusState.Unfocused) SearchFromSelection();
    }

    private void OptionsChanged(object sender, RoutedEventArgs args) => SearchFromSelection();

    private void QueryKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key != VirtualKey.Enter) return;
        bool shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
        if (shift) FindPrevious();
        else FindNext();
        args.Handled = true;
    }

    protected override void OnKeyDown(KeyRoutedEventArgs args)
    {
        if (args.Key == VirtualKey.Escape)
        {
            Close();
            args.Handled = true;
        }
        base.OnKeyDown(args);
    }
}
