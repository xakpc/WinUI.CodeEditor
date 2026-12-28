using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class WorkbenchPage : Page
{
    public WorkbenchPage()
    {
        InitializeComponent();
        foreach (string name in Enum.GetNames<SyntaxLanguage>()) Languages.Items.Add(name);
        Languages.SelectionChanged += (_, _) =>
        {
            if (Languages.SelectedIndex < 0) return;
            Editor.Language = (SyntaxLanguage)Languages.SelectedIndex;
            Editor.LoadText(Samples.For(Editor.Language));
        };
        Theme.SelectionChanged += (_, _) =>
        {
            RequestedTheme = Theme.SelectedIndex switch
            {
                1 => ElementTheme.Dark,
                2 => ElementTheme.Light,
                _ => ElementTheme.Default
            };
            Editor.ContrastPreview = Theme.SelectedIndex == 3;
        };
        SizePicker.ValueChanged += (_, e) =>
        {
            if (double.IsFinite(e.NewValue)) Editor.FontSize = e.NewValue;
        };
        Tabs.SelectionChanged += (_, _) => Editor.TabSize = 2 << Tabs.SelectedIndex;
        Spaces.Click += (_, _) => Editor.InsertSpaces = Spaces.IsChecked == true;
        Numbers.Click += (_, _) => Editor.ShowLineNumbers = Numbers.IsChecked == true;
        Current.Click += (_, _) => Editor.HighlightCurrentLine = Current.IsChecked == true;
        ReadOnly.Click += (_, _) => { Editor.IsReadOnly = ReadOnly.IsChecked == true; Bindings.Update(); };
        Ending.SelectionChanged += (_, _) => Editor.LineEnding = (LineEnding)Ending.SelectedIndex;
        Editor.SelectionChanged += (_, _) =>
        {
            var pos = Editor.CaretPosition;
            Position.Text = $"Ln {pos.Line + 1}, Col {pos.Col + 1}     {Editor.SelectionLength:N0} selected     {Editor.Language}";
        };
        Editor.TextChanged += (_, _) =>
        {
            Ending.SelectedIndex = (int)Editor.LineEnding;
            Bindings.Update();
        };
        Samples.ConnectHud(Editor, Performance);
        Languages.SelectedIndex = (int)SyntaxLanguage.CSharp;
    }
}
