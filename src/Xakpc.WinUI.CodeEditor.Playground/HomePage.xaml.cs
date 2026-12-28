using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Xakpc.WinUI.CodeEditor.Playground;

public sealed partial class HomePage : UserControl
{
    internal event Action<GalleryItem>? Selected;

    public HomePage()
    {
        InitializeComponent();
        Demos.ItemsSource = Gallery.FeaturedStrip.ToList();
        Recipes.ItemsSource = Gallery.RecipesAndTesting.ToList();
        Languages.ItemsSource = Gallery.Languages.ToList();
    }

    private void Choose(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: GalleryItem item }) Selected?.Invoke(item);
    }

    private void StripResized(object sender, SizeChangedEventArgs args)
    {
        // Fit whole cards between the two navigation buttons.
        double width = args.NewSize.Width + StripLayout.MinColumnSpacing;
        int count = Math.Clamp((int)(width / 224), 1, Gallery.FeaturedStrip.Length);
        StripLayout.MinItemWidth = width / count - StripLayout.MinColumnSpacing;
        Strip.ChangeView(0, null, null, true);
        UpdateArrows();
    }

    private void CardsResized(object sender, SizeChangedEventArgs args) => UpdateArrows();
    private void StripChanged(object sender, ScrollViewerViewChangedEventArgs args) => UpdateArrows();

    private void UpdateArrows()
    {
        Previous.Visibility = Strip.HorizontalOffset > 1 ? Visibility.Visible : Visibility.Collapsed;
        Next.Visibility = Strip.HorizontalOffset + 1 < Strip.ScrollableWidth ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ScrollDemos(object sender, RoutedEventArgs args)
    {
        double distance = StripLayout.MinItemWidth + StripLayout.MinColumnSpacing;
        Strip.ChangeView(Strip.HorizontalOffset + (ReferenceEquals(sender, Next) ? distance : -distance), null, null);
    }
}
