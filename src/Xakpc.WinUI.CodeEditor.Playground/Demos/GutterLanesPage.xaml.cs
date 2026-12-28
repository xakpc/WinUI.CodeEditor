using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class GutterLanesPage : Page
{
    private const string DiffSample =
        "public sealed class CachePolicy\n" +
        "{\n" +
        "    public TimeSpan Ttl => TimeSpan.FromMinutes(1);  // old line 12\n" +
        "    public TimeSpan Ttl => TimeSpan.FromMinutes(5);  // new line 12\n" +
        "    public int MaxEntries => 1024;\n" +
        "    public bool EvictOnLowMemory => true;\n" +
        "}";

    private const string ActionSample =
        "// Task 1: Fetch catalog\n" +
        "await client.GetAsync(\"/v1/catalog\");\n" +
        "\n" +
        "// Task 2: Publish release\n" +
        "await client.PostAsync(\"/v1/publish\", payload);\n" +
        "\n" +
        "// Task 3: Verify health\n" +
        "await client.GetAsync(\"/health\");";

    private readonly HashSet<int> _markedLines = [1, 4];

    public GutterLanesPage()
    {
        InitializeComponent();
        NumbersEditor.LoadText(DiffSample);
        MarkersEditor.LoadText(DiffSample);
        WidgetsEditor.LoadText(ActionSample);

        NumberModeBox.SelectionChanged += (_, _) => ApplyNumberMode();
        NumbersEditor.SelectionChanged += (_, _) =>
        {
            if (NumberModeBox.SelectedIndex == 1) NumbersEditor.RefreshGutter();
        };

        MarkerStyleBox.SelectionChanged += (_, _) => ApplyMarkerMode();
        ToggleLine3Button.Click += (_, _) =>
        {
            if (!_markedLines.Add(2)) _markedLines.Remove(2);
            MarkersEditor.RefreshGutter();
            MarkersOutput.Text = _markedLines.Contains(2)
                ? "Added marker on line 3."
                : "Removed marker on line 3.";
        };

        WidgetModeBox.SelectionChanged += (_, _) => ApplyWidgetMode();

        ApplyNumberMode();
        ApplyMarkerMode();
        ApplyWidgetMode();
    }

    private void ApplyNumberMode()
    {
        int mode = NumberModeBox.SelectedIndex;
        if (mode == 0)
        {
            NumbersEditor.SetGutterLanes(new GutterLane[]
            {
                new LineNumberGutterLane { Provider = new DualDiffLineNumberProvider() }
            });
            SubLaneSetup.Value =
                "Editor.SetGutterLanes(new GutterLane[]\n" +
                "{\n" +
                "    new LineNumberGutterLane { Provider = new DualDiffLineNumberProvider() }\n" +
                "});";
        }
        else if (mode == 1)
        {
            NumbersEditor.SetGutterLanes(new GutterLane[]
            {
                new LineNumberGutterLane { Provider = new RelativeLineNumberProvider(() => NumbersEditor.ActiveLine) }
            });
            SubLaneSetup.Value =
                "Editor.SetGutterLanes(new GutterLane[]\n" +
                "{\n" +
                "    new LineNumberGutterLane\n" +
                "    {\n" +
                "        Provider = new RelativeLineNumberProvider(() => Editor.ActiveLine)\n" +
                "    }\n" +
                "});";
        }
        else
        {
            NumbersEditor.SetGutterLanes(null);
            SubLaneSetup.Value = "Editor.SetGutterLanes(null); // restores default 1-based line numbers";
        }
    }

    private void ApplyMarkerMode()
    {
        var (glyph, width, fontSize, color, colorExpr) = MarkerStyleBox.SelectedIndex switch
        {
            1 => ("▎", 14.0, 14.0, Color.FromArgb(255, 34, 197, 94), "Color.FromArgb(255, 34, 197, 94)"),
            2 => ("◆", 20.0, 11.0, Color.FromArgb(255, 59, 130, 246), "Color.FromArgb(255, 59, 130, 246)"),
            _ => ("●", 20.0, 12.0, Color.FromArgb(255, 229, 20, 0), "Color.FromArgb(255, 229, 20, 0)")
        };

        var markerLane = new MarkerGutterLane(width)
        {
            MarkerProvider = line => _markedLines.Contains(line)
                ? new GutterMarker(glyph, color, FontSize: fontSize)
                : null
        };
        markerLane.MarkerClicked += (_, args) =>
        {
            MarkersOutput.Text = $"Clicked marker '{args.Marker.Glyph}' on line {args.LineIndex + 1}";
        };

        MarkersEditor.SetGutterLanes(new GutterLane[]
        {
            markerLane,
            new LineNumberGutterLane()
        });

        SubLaneWidth.Value = ((int)width).ToString();
        SubGlyph.Value = glyph;
        SubFontSize.Value = ((int)fontSize).ToString();
        SubColorExpr.Value = colorExpr;
    }

    private void ApplyWidgetMode()
    {
        bool hoverOverlay = WidgetModeBox.SelectedIndex == 1;
        if (!hoverOverlay)
        {
            var runLane = new WidgetGutterLane(28)
            {
                WidgetHeight = 20,
                HasWidget = line => line is 0 or 3 or 6,
                CreateWidget = () =>
                {
                    var btn = new Button
                    {
                        Width = 22,
                        Height = 20,
                        Padding = new Thickness(0),
                        FontSize = 10,
                        Content = "▶"
                    };
                    btn.Click += OnWidgetButtonClick;
                    return btn;
                },
                BindWidget = (line, el) => ((Button)el).Tag = line
            };

            WidgetsEditor.SetGutterLanes(new GutterLane[]
            {
                new LineNumberGutterLane(),
                runLane
            });

            SubShowOnlyOnHover.Value = false;
            SubOverlaysPreviousLane.Value = false;
            SubHasWidgetExpr.Value = "line is 0 or 3 or 6";
            SubWidgetGlyph.Value = "▶";
            SubLeadingLanes.Value = "new LineNumberGutterLane(),";
        }
        else
        {
            var markerLane = new MarkerGutterLane(24)
            {
                HideOnHoveredLine = true,
                MarkerProvider = line => line is 1 or 4
                    ? new GutterMarker("◆", Color.FromArgb(255, 59, 130, 246), FontSize: 11)
                    : null
            };
            var plusLane = new WidgetGutterLane(24)
            {
                ShowOnlyOnHover = true,
                OverlaysPreviousLane = true,
                WidgetHeight = 20,
                HasWidget = _ => true,
                CreateWidget = () =>
                {
                    var btn = new Button
                    {
                        Width = 20,
                        Height = 20,
                        Padding = new Thickness(0),
                        FontSize = 12,
                        Content = "+"
                    };
                    btn.Click += OnWidgetButtonClick;
                    return btn;
                },
                BindWidget = (line, el) => ((Button)el).Tag = line
            };

            WidgetsEditor.SetGutterLanes(new GutterLane[]
            {
                new LineNumberGutterLane(),
                markerLane,
                plusLane
            });

            SubShowOnlyOnHover.Value = true;
            SubOverlaysPreviousLane.Value = true;
            SubHasWidgetExpr.Value = "_ => true";
            SubWidgetGlyph.Value = "+";
            SubLeadingLanes.Value = "new LineNumberGutterLane(),\n    new MarkerGutterLane(24) { HideOnHoveredLine = true, MarkerProvider = ... },";
        }
    }

    private void OnWidgetButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int line } btn)
        {
            WidgetsOutput.Text = $"Clicked '{btn.Content}' widget on line {line + 1}.";
        }
    }

    private sealed class DualDiffLineNumberProvider : ILineNumberProvider
    {
        public int ColumnCount => 2;
        public int MinDigits => 2;

        public string? GetLineNumber(int lineIndex, int columnIndex) => (lineIndex, columnIndex) switch
        {
            (0, 0) => "10", (0, 1) => "10",
            (1, 0) => "11", (1, 1) => "11",
            (2, 0) => "12", (2, 1) => null,
            (3, 0) => null, (3, 1) => "12",
            (4, 0) => "13", (4, 1) => "13",
            (5, 0) => "14", (5, 1) => "14",
            (6, 0) => "15", (6, 1) => "15",
            _ => (lineIndex + 1).ToString()
        };
    }

    private sealed class RelativeLineNumberProvider(Func<int> getActiveLine) : ILineNumberProvider
    {
        public int ColumnCount => 1;
        public int MinDigits => 2;

        public string? GetLineNumber(int lineIndex, int columnIndex)
        {
            int active = getActiveLine();
            return lineIndex == active ? (lineIndex + 1).ToString() : Math.Abs(lineIndex - active).ToString();
        }
    }
}
