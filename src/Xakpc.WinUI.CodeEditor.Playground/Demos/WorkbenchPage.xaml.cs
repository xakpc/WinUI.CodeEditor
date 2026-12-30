using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class WorkbenchPage : Page
{
    internal CodeEditorControl Surface => Editor;
    internal FindBar Search => Finder;

    public WorkbenchPage()
    {
        InitializeComponent();
        foreach (var sample in Gallery.Languages) Languages.Items.Add(sample.Title);
        Languages.SelectionChanged += (_, _) =>
        {
            if (Languages.SelectedIndex < 0) return;
            var language = Gallery.Languages[Languages.SelectedIndex].Language!.Value;
            Editor.LoadText(Samples.For(language), language);
        };
        Theme.SelectionChanged += (_, _) =>
        {
            Editor.RequestedTheme = Theme.SelectedIndex switch
            {
                1 => ElementTheme.Dark,
                2 => ElementTheme.Light,
                _ => ElementTheme.Default
            };
            Editor.ContrastPreview = Theme.SelectedIndex == 3;
        };
        SizePicker.Value = Editor.FontSize;
        SizePicker.ValueChanged += (_, e) =>
        {
            if (double.IsFinite(e.NewValue)) Editor.FontSize = e.NewValue;
        };
        Tabs.SelectionChanged += (_, _) => Editor.TabSize = 2 << Tabs.SelectedIndex;
        Spaces.Click += (_, _) => Editor.InsertSpaces = Spaces.IsChecked == true;
        Numbers.Click += (_, _) => Editor.ShowLineNumbers = Numbers.IsChecked == true;
        Current.Click += (_, _) => Editor.HighlightCurrentLine = Current.IsChecked == true;
        Wrap.Click += (_, _) => Editor.WordWrap = Wrap.IsChecked == true;
        LineCursorMode.Click += (_, _) =>
            Editor.SelectionMode = LineCursorMode.IsChecked == true ? EditorSelectionMode.LineCursor : EditorSelectionMode.Caret;
        ReadOnly.Click += (_, _) => { Editor.IsReadOnly = ReadOnly.IsChecked == true; Bindings.Update(); };
        Finder.Attach(Editor);
        AddShortcut(VirtualKey.F, VirtualKeyModifiers.Control, Finder.Open);
        AddShortcut(VirtualKey.F3, VirtualKeyModifiers.None, Finder.FindNext);
        AddShortcut(VirtualKey.F3, VirtualKeyModifiers.Shift, Finder.FindPrevious);
        Ending.SelectionChanged += (_, _) => Editor.LineEnding = (LineEnding)Ending.SelectedIndex;
        Editor.SelectionChanged += (_, _) =>
        {
            var pos = Editor.CaretPosition;
            Position.Text = $"Ln {pos.Line + 1}, Col {pos.Col + 1}     {Editor.SelectionLength:N0} selected     {Languages.SelectedItem}";
        };
        Editor.TextChanged += (_, _) =>
        {
            Ending.SelectedIndex = (int)Editor.LineEnding;
            Bindings.Update();
        };
        Samples.ConnectHud(Editor, Performance);
        SelectLanguage(Editor.Language);
    }

    internal void SelectLanguage(SyntaxLanguage language) =>
        Languages.SelectedIndex = Array.FindIndex(Gallery.Languages, item => item.Language == language);

    private void AddShortcut(VirtualKey key, VirtualKeyModifiers modifiers, Action command)
    {
        // The scope keeps Ctrl+F for the gallery search while focus is outside this page.
        var shortcut = new KeyboardAccelerator { Key = key, Modifiers = modifiers, ScopeOwner = this };
        shortcut.Invoked += (_, args) =>
        {
            args.Handled = true;
            command();
        };
        KeyboardAccelerators.Add(shortcut);
    }

    private void SizeToolbar(object sender, SizeChangedEventArgs args)
    {
        bool compact = args.NewSize.Width < 460;
        Grid.SetRow(Actions, compact ? 1 : 0);
        Grid.SetColumn(Actions, compact ? 0 : 2);
        Grid.SetColumnSpan(Actions, compact ? 3 : 1);
        Actions.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Actions.Margin = compact ? new Thickness(0, 8, 0, 0) : default;
    }
}
