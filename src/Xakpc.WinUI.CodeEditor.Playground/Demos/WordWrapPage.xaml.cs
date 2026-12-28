using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class WordWrapPage : Page
{
    private const string WrapSample =
        "public sealed class LayoutEngine\n" +
        "{\n" +
        "\t// Long lines wrap cleanly at word boundaries (and break safely on long identifiers or emoji 👨‍👩‍👧‍👦) without losing O(1) fast-path performance when WordWrap is false.\n" +
        "\tpublic string FormatSummary(string workspace, string branch, int filesChanged, int additions, int deletions) =>\n" +
        "\t\t$\"Workspace '{workspace}' on branch '{branch}' updated {filesChanged} files (+{additions} / -{deletions}) ready for verification.\";\n" +
        "\n" +
        "\tpublic void ValidateTabs()\n" +
        "\t{\n" +
        "\t\t// Toggle TabSize (2, 4, 8) to see tab-stop alignment update immediately.\n" +
        "\t\tConsole.WriteLine(\"Tab aligned\");\n" +
        "\t}\n" +
        "}";

    private const string SelectionSample =
        "using System;\n" +
        "\n" +
        "public static class ReviewSample\n" +
        "{\n" +
        "    public static int RetryDelayMs(int attempt)\n" +
        "    {\n" +
        "        ArgumentOutOfRangeException.ThrowIfNegative(attempt);\n" +
        "        return Math.Min(30_000, 250 * (1 << Math.Min(attempt, 8)));\n" +
        "    }\n" +
        "}";

    public WordWrapPage()
    {
        InitializeComponent();
        WrapEditor.LoadText(WrapSample);
        SelectionEditor.LoadText(SelectionSample);

        WordWrapToggle.Toggled += (_, _) => ApplyLayoutOptions();
        LineNumbersToggle.Toggled += (_, _) => ApplyLayoutOptions();
        CurrentLineToggle.Toggled += (_, _) => ApplyLayoutOptions();
        ReadOnlyToggle.Toggled += (_, _) => ApplyLayoutOptions();
        TabSizeBox.SelectionChanged += (_, _) => ApplyLayoutOptions();
        FontSizeSlider.ValueChanged += OnFontSizeChanged;

        SelectionModeBox.SelectionChanged += (_, _) => ApplySelectionMode();
        JumpLineButton.Click += (_, _) =>
        {
            SelectionEditor.CaretPosition = new TextPosition(3, 0);
            SelectionEditor.ScrollToLine(3, center: true);
        };
        SelectionEditor.LineCursorChanged += (_, args) =>
            SelectionOutput.Text = $"LineCursorChanged: line {args.PreviousLine + 1} -> {args.CurrentLine + 1}";
        SelectionEditor.SelectionChanged += (_, _) =>
        {
            if (SelectionEditor.SelectionMode == EditorSelectionMode.Caret)
            {
                var pos = SelectionEditor.CaretPosition;
                SelectionOutput.Text = $"Caret: line {pos.Line + 1}, col {pos.Col + 1}";
            }
        };

        ApplyLayoutOptions();
        ApplySelectionMode();
    }

    private void OnFontSizeChanged(object sender, RangeBaseValueChangedEventArgs e) => ApplyLayoutOptions();

    private void ApplyLayoutOptions()
    {
        int tabSize = TabSizeBox.SelectedIndex switch { 0 => 2, 2 => 8, _ => 4 };
        int fontSize = (int)Math.Round(FontSizeSlider.Value);

        WrapEditor.WordWrap = WordWrapToggle.IsOn;
        WrapEditor.ShowLineNumbers = LineNumbersToggle.IsOn;
        WrapEditor.HighlightCurrentLine = CurrentLineToggle.IsOn;
        WrapEditor.IsReadOnly = ReadOnlyToggle.IsOn;
        WrapEditor.TabSize = tabSize;
        WrapEditor.FontSize = fontSize;

        SubWordWrap.Value = WordWrapToggle.IsOn;
        SubLineNumbers.Value = LineNumbersToggle.IsOn;
        SubCurrentLine.Value = CurrentLineToggle.IsOn;
        SubReadOnly.Value = ReadOnlyToggle.IsOn;
        SubTabSize.Value = tabSize;
        SubFontSize.Value = fontSize;
    }

    private void ApplySelectionMode()
    {
        var mode = SelectionModeBox.SelectedIndex == 0 ? EditorSelectionMode.Caret : EditorSelectionMode.LineCursor;
        SelectionEditor.SelectionMode = mode;
        SubSelectionMode.Value = mode.ToString();
        SelectionOutput.Text = mode == EditorSelectionMode.LineCursor
            ? $"LineCursor active on line {SelectionEditor.ActiveLine + 1}"
            : $"Caret active at line {SelectionEditor.CaretPosition.Line + 1}, col {SelectionEditor.CaretPosition.Col + 1}";
    }
}
