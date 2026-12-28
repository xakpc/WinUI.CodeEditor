using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Xakpc.WinUI.CodeEditor.Playground;

public sealed partial class GalleryBanner : UserControl
{
    public GalleryBanner()
    {
        InitializeComponent();
        SizeChanged += (_, args) => Illustration.Visibility = args.NewSize.Width >= 640
            ? Visibility.Visible : Visibility.Collapsed;
    }
}
