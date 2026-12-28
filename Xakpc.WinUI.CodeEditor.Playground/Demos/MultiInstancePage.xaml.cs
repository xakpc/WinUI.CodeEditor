using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class MultiInstancePage : Page
{
    private int _total, _loads, _unloads;
    internal CodeEditorControl Left => LeftEditor;
    internal CodeEditorControl Right => RightEditor;
    internal CodeEditorControl? ActiveTab => (Tabs.SelectedItem as TabViewItem)?.Content as CodeEditorControl;

    public MultiInstancePage()
    {
        InitializeComponent();
        LeftEditor.Language = SyntaxLanguage.CSharp;
        LeftEditor.LoadText(Samples.For(LeftEditor.Language));
        RightEditor.Language = SyntaxLanguage.Python;
        RightEditor.LoadText(Samples.For(RightEditor.Language));
        AddTab(Tabs, null);
        AddTab(Tabs, null);
    }

    private void SwitchMode(object sender, RoutedEventArgs args)
    {
        Split.Visibility = Mode.IsOn ? Visibility.Collapsed : Visibility.Visible;
        Tabs.Visibility = Mode.IsOn ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddTab(TabView sender, object? args)
    {
        var language = ++_total % 2 == 0 ? SyntaxLanguage.CSharp : SyntaxLanguage.JavaScript;
        var editor = new CodeEditorControl { Language = language };
        editor.LoadText(Samples.For(language));
        editor.Loaded += (_, _) => _loads++;
        editor.Unloaded += (_, _) => _unloads++;
        var tab = new TabViewItem { Header = $"{language} {_total}", Content = editor };
        sender.TabItems.Add(tab);
        sender.SelectedItem = tab;
    }

    private void CloseTab(TabView sender, TabViewTabCloseRequestedEventArgs args) => sender.TabItems.Remove(args.Tab);

    private async void Cycle(object sender, RoutedEventArgs args)
    {
        try { Result.Text = await CycleAsync(); }
        catch (Exception ex) { Result.Text = ex.Message; }
    }

    internal async Task<string> CycleAsync()
    {
        Mode.IsOn = true;
        while (Tabs.TabItems.Count < 2) AddTab(Tabs, null);
        CycleButton.IsEnabled = Mode.IsEnabled = Tabs.IsEnabled = false;
        try
        {
            UpdateLayout();
            await Task.Delay(100);
            int loads = _loads, unloads = _unloads;
            long before = GC.GetTotalMemory(true);
            for (int i = 0; i < 50; i++)
            {
                if (!IsLoaded) throw new OperationCanceledException();
                Tabs.SelectedIndex = (Tabs.SelectedIndex + 1) % Tabs.TabItems.Count;
                UpdateLayout();
                await Task.Delay(32);
            }
            long after = GC.GetTotalMemory(true);
            string report = $"Loaded {_loads - loads}   ·   Unloaded {_unloads - unloads}   ·   Managed memory {before / 1024:N0} → {after / 1024:N0} KiB";
            if (_loads - loads < 50 || _unloads - unloads < 50) throw new InvalidOperationException(report);
            return report;
        }
        finally { CycleButton.IsEnabled = Mode.IsEnabled = Tabs.IsEnabled = true; }
    }
}
