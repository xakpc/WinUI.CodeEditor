using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class EdgeCasesPage : Page
{
    public EdgeCasesPage()
    {
        InitializeComponent();
        Editor.SelectionChanged += (_, _) =>
        {
            var pos = Editor.CaretPosition;
            Status.Text = $"Line {pos.Line + 1}   ·   Col {pos.Col}   ·   VisualCol {Editor.VisualColumn}   ·   {Editor.LineEnding}";
        };
        Editor.TextChanged += (_, _) => Escaped.Text = Editor.GetText().Replace("\r", "\\r").Replace("\n", "\\n");
        Unicode(this, new RoutedEventArgs());
    }

    private void Show(string hint, string text)
    {
        Hint.Text = hint;
        Editor.LoadText(text);
        Editor.Focus(FocusState.Programmatic);
    }

    private void Unicode(object sender, RoutedEventArgs args) =>
        Show("Step with the arrow keys. Compare Backspace with Delete on an accent or emoji.",
             "Family   👨‍👩‍👧‍👦\nFlag     🇺🇦\nAccent   e\u0301\nMixed    가나다 ABC 漢字");

    private void Mixed(object sender, RoutedEventArgs args) =>
        Show("Move up and down across a short line. Watch the zero-based visual column.",
             "\tfirst\n    second\nx\n\t\tthird\n  \tfourth");

    private void WindowsLines(object sender, RoutedEventArgs args) =>
        Show("Edit and undo. Check the escaped separators below.", "first\r\nsecond\r\nthird\r\n");

    private void UnixLines(object sender, RoutedEventArgs args) =>
        Show("Edit and undo. Check the escaped separators below.", "first\nsecond\nthird\n");

    private void Lab(object sender, RoutedEventArgs args) =>
        Show("Try Home twice, Tab and Shift+Tab, Ctrl+C or Ctrl+X with no selection, double and triple clicks, and dragging beyond the gutter.",
             StressBenchPage.Code(150).Replace("public", "    public"));
}
