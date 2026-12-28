using Microsoft.UI.Xaml.Controls;
using Windows.UI;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class DecorationsPage : Page
{
    private const string LineSample =
        "public async Task<Response> SendAsync(Request request)\n" +
        "{\n" +
        "    var timeout = TimeSpan.FromSeconds(5);   // removed\n" +
        "    var timeout = TimeSpan.FromSeconds(30);  // added\n" +
        "    using var cts = new CancellationTokenSource(timeout);\n" +
        "    return await _client.ExecuteAsync(request, cts.Token);\n" +
        "}";

    private const string RangeSample =
        "public string ValidateToken(string token)\n" +
        "{\n" +
        "    if (string.IsNullOrWhiteSpace(token))\n" +
        "        throw new ArgumentException(\"Missing token\", nameof(token));\n" +
        "\n" +
        "    return token.Trim();\n" +
        "}";

    public DecorationsPage()
    {
        InitializeComponent();
        LineEditor.LoadText(LineSample);
        RangeEditor.LoadText(RangeSample);

        GutterOnlyToggle.Toggled += (_, _) => ApplyLineDecorations();
        AccentBarToggle.Toggled += (_, _) => ApplyLineDecorations();

        KindBox.SelectionChanged += (_, _) => ApplyRangeDecorations();
        QueryBox.TextChanged += (_, _) => ApplyRangeDecorations();
        RangeEditor.DocumentChanged += (_, _) => ApplyRangeDecorations();

        ApplyLineDecorations();
        ApplyRangeDecorations();
    }

    private void ApplyLineDecorations()
    {
        bool gutterOnly = GutterOnlyToggle.IsOn;
        bool accent = AccentBarToggle.IsOn;

        Color removedTint = Color.FromArgb(44, 239, 68, 68);
        Color addedTint = Color.FromArgb(44, 34, 197, 94);
        Color removedAccent = Color.FromArgb(255, 239, 68, 68);
        Color addedAccent = Color.FromArgb(255, 34, 197, 94);

        LineEditor.ClearLineDecorations();
        LineEditor.SetLineDecoration(2, new LineDecoration(
            Background: gutterOnly ? null : removedTint,
            GutterBackground: gutterOnly ? removedTint : null,
            AccentBar: accent ? removedAccent : null,
            AccentBarWidth: 3));
        LineEditor.SetLineDecoration(3, new LineDecoration(
            Background: gutterOnly ? null : addedTint,
            GutterBackground: gutterOnly ? addedTint : null,
            AccentBar: accent ? addedAccent : null,
            AccentBarWidth: 3));

        SubRemovedBg.Value = gutterOnly ? "null" : "Color.FromArgb(44, 239, 68, 68)";
        SubRemovedGutterBg.Value = gutterOnly ? "Color.FromArgb(44, 239, 68, 68)" : "null";
        SubAddedBg.Value = gutterOnly ? "null" : "Color.FromArgb(44, 34, 197, 94)";
        SubAddedGutterBg.Value = gutterOnly ? "Color.FromArgb(44, 34, 197, 94)" : "null";
        SubAccentRemoved.Value = accent ? "Color.FromArgb(255, 239, 68, 68)" : "null";
        SubAccentAdded.Value = accent ? "Color.FromArgb(255, 34, 197, 94)" : "null";
    }

    private void ApplyRangeDecorations()
    {
        var kind = KindBox.SelectedIndex switch
        {
            1 => DecorationKind.Squiggle,
            2 => DecorationKind.Underline,
            3 => DecorationKind.Foreground,
            _ => DecorationKind.Highlight
        };
        var (color, colorExpr) = kind switch
        {
            DecorationKind.Squiggle => (Color.FromArgb(255, 239, 68, 68), "Color.FromArgb(255, 239, 68, 68)"),
            DecorationKind.Underline => (Color.FromArgb(255, 59, 130, 246), "Color.FromArgb(255, 59, 130, 246)"),
            DecorationKind.Foreground => (Color.FromArgb(255, 217, 119, 6), "Color.FromArgb(255, 217, 119, 6)"),
            _ => (Color.FromArgb(90, 245, 158, 11), "Color.FromArgb(90, 245, 158, 11)")
        };

        string query = QueryBox.Text ?? string.Empty;
        var list = new List<RangeDecoration>();
        if (query.Length > 0)
        {
            for (int line = 0; line < RangeEditor.LineCount; line++)
            {
                string text = RangeEditor.GetLine(line);
                int index = 0;
                while ((index = text.IndexOf(query, index, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    list.Add(new RangeDecoration(
                        new TextPosition(line, index),
                        new TextPosition(line, index + query.Length),
                        kind,
                        color));
                    index += query.Length;
                }
            }
        }

        RangeEditor.SetRangeDecorations(list);
        RangeOutput.Text = query.Length == 0
            ? "Type a query to decorate matches."
            : $"{list.Count} {kind} match(es) for \"{query}\"";

        SubKind.Value = kind.ToString();
        SubQuery.Value = query.Replace("\"", "\\\"");
        SubColorExpr.Value = colorExpr;
    }
}
