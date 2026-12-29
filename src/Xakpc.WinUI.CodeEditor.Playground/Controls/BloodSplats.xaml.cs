using Microsoft.UI.Xaml.Controls;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Controls;

// Playground only. Remove the two <controls:BloodSplats/> tags, the PNG content entry and BloodSplats.* together.
public sealed partial class BloodSplats : UserControl
{
    public BloodSplats() => InitializeComponent();

    public static bool ShowFor(SyntaxLanguage language, int themeIndex) =>
        language == SyntaxLanguage.Blood && themeIndex != 3; // Workbench's contrast preview
}
