using Microsoft.UI.Xaml.Controls;
using Xakpc.WinUI.CodeEditor.Playground.Demos;

namespace Xakpc.WinUI.CodeEditor.Playground;

public sealed partial class MainPage : Page
{
    public MainPage()
    {
        InitializeComponent();
        Shell.SelectedItem = Shell.MenuItems[0];
#if EDITOR_PERF
        Loaded += RunChecks;
#endif
    }

    private void Navigate(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item) return;
        sender.Header = item.Content;
        Host.Content = sender.MenuItems.IndexOf(item) switch
        {
            1 => new StressBenchPage(),
            2 => new CustomPluginPage(),
            3 => new MultiInstancePage(),
            4 => new EdgeCasesPage(),
            _ => new WorkbenchPage()
        };
    }
}
