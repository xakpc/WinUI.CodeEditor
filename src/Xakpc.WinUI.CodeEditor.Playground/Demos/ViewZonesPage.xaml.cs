using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class ViewZonesPage : Page
{
    private const string SampleCode =
        "public sealed class OrderService\n" +
        "{\n" +
        "    public decimal ComputeTotal(Order order)\n" +
        "    {\n" +
        "        decimal subtotal = order.Items.Sum(i => i.Price * i.Quantity);\n" +
        "        decimal tax = subtotal * order.TaxRate;\n" +
        "        return subtotal + tax;\n" +
        "    }\n" +
        "\n" +
        "    public bool IsEligibleForFreeShipping(Order order) =>\n" +
        "        ComputeTotal(order) >= 50m;\n" +
        "\n" +
        "    public string FormatReceipt(Order order) =>\n" +
        "        $\"Order #{order.Id}: {ComputeTotal(order):C}\";\n" +
        "}";

    private ViewZone? _staticZone;
    private bool _staticVisible = true;
    private ViewZone? _composerZone;

    public ViewZonesPage()
    {
        InitializeComponent();
        StaticEditor.LoadText(SampleCode);
        InteractiveEditor.LoadText(SampleCode);

        AnchorBox.SelectionChanged += (_, _) => RebuildStaticZone();
        AlignToCodeToggle.Toggled += (_, _) => RebuildStaticZone();
        AnchorLineBox.SelectionChanged += (_, _) => RebuildStaticZone();
        ToggleStaticButton.Click += (_, _) =>
        {
            _staticVisible = !_staticVisible;
            RebuildStaticZone();
        };

        KeepAliveToggle.Toggled += (_, _) =>
        {
            SubKeepAlive.Value = KeepAliveToggle.IsOn;
            if (_composerZone is not null) MountComposerZone();
        };
        OpenComposerButton.Click += (_, _) => MountComposerZone();
        ScrollToZoneButton.Click += (_, _) =>
        {
            if (_composerZone is not null) InteractiveEditor.ScrollToViewZone(_composerZone, center: true);
        };
        CloseComposerButton.Click += (_, _) =>
        {
            if (_composerZone is null) return;
            InteractiveEditor.RemoveViewZone(_composerZone);
            _composerZone = null;
            ZoneOutput.Text = "Removed interactive View Zone.";
        };

        RebuildStaticZone();
        MountComposerZone();
    }

    private void RebuildStaticZone()
    {
        if (_staticZone is not null)
        {
            StaticEditor.RemoveViewZone(_staticZone);
            _staticZone = null;
        }

        var anchor = AnchorBox.SelectedIndex == 1 ? ViewZoneAnchor.BeforeLine : ViewZoneAnchor.AfterLine;
        bool alignToCode = AlignToCodeToggle.IsOn;
        int line = AnchorLineBox.SelectedIndex switch { 0 => 0, 2 => 4, _ => 2 };

        SubAnchor.Value = anchor.ToString();
        SubAlignToCode.Value = alignToCode;
        SubAnchorLine.Value = line;
        SubAnchorLineDisplay.Value = line + 1;

        if (!_staticVisible) return;

        _staticZone = new ViewZone(anchor, line, estimatedHeight: 48, _ => new Border
        {
            Margin = new Thickness(0, 4, 8, 4),
            Padding = new Thickness(12, 8, 12, 8),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(140, 59, 130, 246)),
            Background = new SolidColorBrush(Color.FromArgb(28, 59, 130, 246)),
            Child = new TextBlock
            {
                Text = $"ViewZone ({anchor}, AlignToCode={alignToCode}) attached to line {line + 1}.",
                TextWrapping = TextWrapping.Wrap
            }
        })
        {
            AlignToCode = alignToCode
        };

        StaticEditor.AddViewZone(_staticZone);
    }

    private void MountComposerZone()
    {
        if (_composerZone is not null)
        {
            InteractiveEditor.RemoveViewZone(_composerZone);
            _composerZone = null;
        }

        bool keepAlive = KeepAliveToggle.IsOn;
        SubKeepAlive.Value = keepAlive;

        _composerZone = new ViewZone(ViewZoneAnchor.AfterLine, 3, estimatedHeight: 112, zone =>
        {
            var box = new TextBox
            {
                PlaceholderText = "Write an inline note or prompt (Enter adds lines, zone grows automatically)...",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 52
            };
            var post = new Button { Content = "Post note" };
            var close = new Button { Content = "Close" };
            post.Click += (_, _) =>
            {
                string text = box.Text.Trim();
                ZoneOutput.Text = text.Length == 0
                    ? "Enter some text first."
                    : $"Posted ({DateTime.Now:HH:mm:ss}): \"{text}\"";
                box.Text = string.Empty;
            };
            close.Click += (_, _) =>
            {
                InteractiveEditor.RemoveViewZone(zone);
                if (ReferenceEquals(_composerZone, zone)) _composerZone = null;
                ZoneOutput.Text = "Closed interactive View Zone.";
            };

            return new Border
            {
                Margin = new Thickness(0, 4, 8, 4),
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(140, 16, 185, 129)),
                Background = new SolidColorBrush(Color.FromArgb(24, 16, 185, 129)),
                Child = new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        box,
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 8,
                            Children = { post, close }
                        }
                    }
                }
            };
        })
        {
            AlignToCode = true,
            KeepAlive = keepAlive
        };

        InteractiveEditor.AddViewZone(_composerZone);
        ZoneOutput.Text = $"Mounted interactive View Zone (KeepAlive={keepAlive}).";
    }
}
