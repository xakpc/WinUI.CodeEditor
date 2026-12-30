using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Xakpc.WinUI.CodeEditor.Playground.Demos;

namespace Xakpc.WinUI.CodeEditor.Playground;

public sealed partial class MainPage : Page
{
    private readonly Dictionary<GalleryItem, NavigationViewItem> _menu = [];
    private readonly Stack<GalleryItem> _history = [];
    private GalleryItem _current = Gallery.Home;
    private WorkbenchPage? _workbench;

    internal TitleBar WindowTitleBar => AppTitleBar;

    public MainPage()
    {
        InitializeComponent();
        AddItem(Gallery.Home);
        AddGroup("Fundamentals", Gallery.Fundamentals);
        AddGroup("Feature examples", Gallery.Features);
        AddGroup("Recipes", Gallery.Recipes);
        AddGroup("Testing", Gallery.Testing);
        Shell.SelectedItem = _menu[Gallery.Home];
        Home.Selected += Open;
#if EDITOR_PERF
        Loaded += RunChecks;
#endif
    }

    private void AddGroup(string header, GalleryItem[] items)
    {
        Shell.MenuItems.Add(new NavigationViewItemHeader { Content = header });
        foreach (var item in items) AddItem(item);
    }

    private void AddItem(GalleryItem item)
    {
        var link = new NavigationViewItem { Content = item.Title, Tag = item, Icon = new FontIcon { Glyph = item.Icon } };
        _menu.Add(item, link);
        Shell.MenuItems.Add(link);
    }

    private void ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.IsSettingsInvoked) Open(Gallery.Settings);
        else if (args.InvokedItemContainer is NavigationViewItem { Tag: GalleryItem item }) Open(item);
    }

    private void TogglePane(TitleBar sender, object args) => Shell.IsPaneOpen = !Shell.IsPaneOpen;

    private void BackRequested(TitleBar sender, object args) => Back();

    private void GoBack(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => args.Handled = Back();

    private bool Back()
    {
        if (!_history.TryPop(out var previous)) return false;
        Show(previous);
        return true;
    }

    private void Open(GalleryItem item)
    {
        var destination = item.Language is null ? item : Gallery.Workbench;
        if (destination != _current)
        {
            _history.Push(_current);
            Show(destination);
        }
        if (item.Language is { } language) _workbench!.SelectLanguage(language);
        if (Shell.DisplayMode != NavigationViewDisplayMode.Expanded) Shell.IsPaneOpen = false;
    }

    private void Show(GalleryItem item)
    {
        _current = item;
        AppTitleBar.IsBackButtonVisible = _history.Count > 0;
        Shell.SelectedItem = item == Gallery.Settings ? Shell.SettingsItem : _menu[item];
        Home.Visibility = item == Gallery.Home ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = item == Gallery.Settings ? Visibility.Visible : Visibility.Collapsed;
        DemoScroll.Visibility = item.CreatePage is null ? Visibility.Collapsed : Visibility.Visible;
        Heading.Text = item.Title;
        Description.Text = item.Description;

        bool scrollable = item.IsScrollableGallery;
        SourceButton.Visibility = scrollable ? Visibility.Collapsed : Visibility.Visible;
        SampleCardBorder.Visibility = scrollable ? Visibility.Collapsed : Visibility.Visible;
        GalleryHost.Visibility = scrollable ? Visibility.Visible : Visibility.Collapsed;
        DemoLayout.Height = scrollable ? double.NaN : (DemoScroll.ActualHeight > 0 ? DemoScroll.ActualHeight : double.NaN);

        Page? page = item == Gallery.Workbench && _workbench is not null
            ? _workbench
            : item.CreatePage?.Invoke();

        if (scrollable)
        {
            Host.Content = null;
            GalleryHost.Content = page;
        }
        else
        {
            GalleryHost.Content = null;
            Host.Content = page;
        }

        if (page is WorkbenchPage workbench) _workbench = workbench;
        GitHubMenu.Items.Clear();
        if (page is not null)
        {
            foreach (string file in Gallery.SourceFiles(page))
            {
                var link = new MenuFlyoutItem { Text = file, Tag = Gallery.GitHubUri(file) };
                link.Click += OpenOnGitHub;
                GitHubMenu.Items.Add(link);
            }
        }
        DemoScroll.ChangeView(null, 0, null, disableAnimation: true);
    }

    private void SizeDemo(object sender, SizeChangedEventArgs args)
    {
        DemoLayout.Height = _current.IsScrollableGallery ? double.NaN : args.NewSize.Height;
    }

    private void SizeShell(object sender, SizeChangedEventArgs args)
    {
        bool compact = args.NewSize.Width < 720;
        AppTitleBar.Title = compact ? string.Empty : "Code Editor Playground";
        SearchBox.PlaceholderText = compact ? "Search" : "Search features, recipes, and languages...";
        DemoLayout.Padding = compact ? new Thickness(16) : new Thickness(32, 24, 32, 32);
        SourceLabel.Visibility = GitHubLabel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
    }

    private void FocusSearch(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        args.Handled = SearchBox.Focus(FocusState.Keyboard);

    private void SearchChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        Suggest(sender.Text.Trim());
    }

    private void Suggest(string query)
    {
        if (query.Length == 0)
        {
            SearchBox.ItemsSource = null;
            return;
        }
        var results = Gallery.Search(query).Select(item => item.Title).ToList();
        if (results.Count == 0) results.Add("No matching samples");
        SearchBox.ItemsSource = results;
    }

    private void SearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        string query = (args.ChosenSuggestion as string ?? args.QueryText).Trim();
        if (query.Length == 0 || Gallery.Search(query).FirstOrDefault() is not { } item) return;
        sender.Text = string.Empty;
        SearchBox.ItemsSource = null;
        Open(item);
    }

    private void ThemeChanged(object sender, SelectionChangedEventArgs args)
    {
        RequestedTheme = ((ComboBox)sender).SelectedIndex switch
        {
            1 => ElementTheme.Light,
            2 => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
    }

    private async void OpenOnGitHub(object sender, RoutedEventArgs args) =>
        await Windows.System.Launcher.LaunchUriAsync((Uri)((MenuFlyoutItem)sender).Tag);

    private async void ViewSource(object sender, RoutedEventArgs args)
    {
        if (Host.Content is not Page page) return;
        var button = (Button)sender;
        button.IsEnabled = false;
        try
        {
            var dialog = new SourceDialog(page) { XamlRoot = XamlRoot, RequestedTheme = ActualTheme };
            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            if (IsLoaded) Description.Text = $"Cannot display the sample source. {ex.Message}";
        }
        finally
        {
            if (IsLoaded) button.IsEnabled = true;
        }
    }
}
