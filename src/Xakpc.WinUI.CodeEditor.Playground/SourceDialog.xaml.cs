using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Xakpc.WinUI.CodeEditor.Playground.Demos;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground;

public sealed partial class SourceDialog : ContentDialog
{
    internal SourceDialog(Page page)
    {
        InitializeComponent();
        string name = page.GetType().Name;
        Files.Items.Add($"{name}.xaml");
        Files.Items.Add($"{name}.xaml.cs");
        if (page is WorkbenchPage or StressBenchPage or MultiInstancePage) Files.Items.Add("Samples.cs");
        Files.SelectionChanged += (_, _) => LoadSource((string)Files.SelectedItem);
        Files.SelectedIndex = 0;
    }

#if EDITOR_PERF
    internal void CheckFiles()
    {
        foreach (var file in Files.Items)
        {
            Files.SelectedItem = file;
            if (Source.LineCount < 2) throw new InvalidOperationException($"Empty source for {file}");
        }
    }
#endif

    private void LoadSource(string file)
    {
        using var stream = typeof(SourceDialog).Assembly.GetManifestResourceStream($"Demos/{file}")
            ?? throw new InvalidOperationException($"Missing source file {file}.");
        using var reader = new StreamReader(stream);
        Source.Language = file.EndsWith(".cs", StringComparison.Ordinal) ? SyntaxLanguage.CSharp : SyntaxLanguage.Xml;
        Source.LoadText(reader.ReadToEnd());
        Message.Text = string.Empty;
    }

    private void SizeViewer(object sender, SizeChangedEventArgs args)
    {
        Viewer.Width = Math.Clamp(args.NewSize.Width - 112, 264, 824);
        Source.Height = Math.Clamp(args.NewSize.Height - 288, 100, 480);
    }

    private void CopyCode(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true;
        try
        {
            var package = new DataPackage();
            package.SetText(Source.GetText());
            Clipboard.SetContent(package);
            Message.Text = "Copied to the clipboard.";
        }
        catch (Exception ex)
        {
            Message.Text = $"Could not copy the code. {ex.Message}";
        }
    }
}
