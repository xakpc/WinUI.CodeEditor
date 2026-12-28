using Microsoft.UI.Xaml;

namespace Xakpc.WinUI.CodeEditor.Playground;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(GalleryPage.WindowTitleBar);
        AppWindow.SetIcon("Assets/AppIcon.ico");
    }
}
