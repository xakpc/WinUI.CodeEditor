using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class CodeReviewPage : Page
{
    private enum DiffKind : byte { Context, Removed, Added }
    private readonly record struct DiffLineMeta(int? OldLine, int? NewLine, DiffKind Kind, string Text);

    private readonly List<DiffLineMeta> _diffLines = [];
    private readonly Dictionary<int, GutterMarker> _markers = [];
    private readonly Dictionary<int, ViewZone> _activeComposers = [];
    private bool _threadCollapsed;
    private ViewZone? _threadZone;
    private readonly List<ViewZone> _cards = [];

    internal CodeEditorControl Surface => Editor;

    public CodeReviewPage()
    {
        InitializeComponent();

        SeedSampleDiff();

        Editor.Language = SyntaxLanguage.CSharp;
        Editor.IsReadOnly = true;
        Editor.WordWrap = true;
        Editor.SelectionMode = EditorSelectionMode.LineCursor;

        var markerLane = new MarkerGutterLane(width: 18)
        {
            HideOnHoveredLine = true,
            MarkerProvider = line => _markers.TryGetValue(line, out var m) ? m : null
        };
        markerLane.MarkerClicked += (_, e) =>
            StatusText.Text = $"Clicked marker {e.Marker.Glyph} on line {e.LineIndex + 1}";

        var hoverAddLane = new WidgetGutterLane(width: 18)
        {
            OverlaysPreviousLane = true,
            ShowOnlyOnHover = true,
            WidgetHeight = 18,
            CreateWidget = CreateHoverPlusButton,
            BindWidget = BindHoverPlusButton
        };

        Editor.SetGutterLanes(new GutterLane[]
        {
            new LineNumberGutterLane { Provider = new DiffNumberProvider(_diffLines) },
            markerLane,
            hoverAddLane
        });

        Editor.LineCursorChanged += (_, e) =>
        {
            var meta = _diffLines[Math.Clamp(e.CurrentLine, 0, _diffLines.Count - 1)];
            StatusText.Text = e.CurrentZone is null
                ? $"Line cursor moved to row {e.CurrentLine + 1} (old={meta.OldLine?.ToString() ?? "—"}, new={meta.NewLine?.ToString() ?? "—"})"
                : $"Cursor is on the card below row {e.CurrentLine + 1}";
        };
        Editor.PreviewEditorKeyDown += OnPreviewKey;

        Editor.LoadText(string.Join("\n", _diffLines.Select(d => d.Text)));
        ApplyDiffDecorations();
        InstallInitialViewZones();

        WrapToggle.Toggled += OnWrapToggled;
        GutterTintToggle.Toggled += OnTintModeToggled;
    }

    // Review shortcuts: C comments at the cursor, N and P jump between cards.
    private void OnPreviewKey(object? sender, EditorKeyEventArgs e)
    {
        if (e.Modifiers != VirtualKeyModifiers.None) return;
        switch (e.Key)
        {
            case VirtualKey.C: OpenComposer(Editor.ActiveLine); break;
            case VirtualKey.N: JumpToCard(1); break;
            case VirtualKey.P: JumpToCard(-1); break;
            default: return;
        }
        e.Handled = true;
    }

    private void JumpToCard(int direction)
    {
        var cards = _cards.OrderBy(z => z.LineIndex).ThenBy(z => z.Order).ToList();
        int current = Editor.ActiveViewZone is { } active ? cards.IndexOf(active) : -1;
        var next = current >= 0
            ? cards.ElementAtOrDefault(current + direction)
            : direction > 0
                ? cards.Find(z => z.LineIndex >= Editor.ActiveLine)
                : cards.FindLast(z => z.LineIndex < Editor.ActiveLine);
        if (next is not null) Editor.ActiveViewZone = next;
    }

    private void AddCard(ViewZone zone)
    {
        _cards.Add(zone);
        Editor.AddViewZone(zone);
    }

    private void SeedSampleDiff()
    {
        _diffLines.AddRange(new DiffLineMeta[]
        {
            new(11, 11, DiffKind.Context, "public async Task<CaptureResult> CaptureAsync(PaymentIntent intent, CancellationToken ct)"),
            new(12, 12, DiffKind.Context, "{"),
            new(13, null, DiffKind.Removed, "    if (intent.Amount <= 0) return CaptureResult.Failed(\"invalid\");"),
            new(14, null, DiffKind.Removed, "    return await _gateway.ChargeAsync(intent.Id, intent.Amount, ct);"),
            new(null, 13, DiffKind.Added, "    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(intent.Amount);"),
            new(null, 14, DiffKind.Added, "    var key = IdempotencyKey.From(intent.Id, intent.Attempt);"),
            new(null, 15, DiffKind.Added, "    return await _retryPolicy.ExecuteAsync(token => _gateway.ChargeAsync(intent.Id, intent.Amount, key, token), ct);"),
            new(15, 16, DiffKind.Context, "}"),
            new(80, 81, DiffKind.Context, "private static TimeSpan ComputeBackoff(int attempt, TimeSpan baseDelay)"),
            new(81, 82, DiffKind.Context, "{"),
            new(82, null, DiffKind.Removed, "    return TimeSpan.FromMilliseconds(baseDelay.TotalMilliseconds * attempt);"),
            new(null, 83, DiffKind.Added, "    double factor = Math.Pow(2, Math.Clamp(attempt, 0, 6));"),
            new(null, 84, DiffKind.Added, "    return TimeSpan.FromMilliseconds(Math.Min(30_000, baseDelay.TotalMilliseconds * factor));"),
            new(83, 85, DiffKind.Context, "}")
        });

        _markers[6] = new GutterMarker("●", Color.FromArgb(255, 55, 148, 255), 10);
        _markers[11] = new GutterMarker("◆", Color.FromArgb(255, 224, 159, 62), 10);
    }

    private void ApplyDiffDecorations()
    {
        Editor.ClearLineDecorations();
        bool gutterOnly = GutterTintToggle.IsOn;
        var addedBg = Color.FromArgb(36, 46, 160, 67);
        var addedGutter = Color.FromArgb(72, 46, 160, 67);
        var removedBg = Color.FromArgb(38, 248, 81, 73);
        var removedGutter = Color.FromArgb(72, 248, 81, 73);

        for (int i = 0; i < _diffLines.Count; i++)
        {
            var kind = _diffLines[i].Kind;
            if (kind == DiffKind.Added)
            {
                Editor.SetLineDecoration(i, gutterOnly
                    ? new LineDecoration(Background: null, GutterBackground: addedGutter)
                    : new LineDecoration(Background: addedBg, GutterBackground: addedGutter));
            }
            else if (kind == DiffKind.Removed)
            {
                Editor.SetLineDecoration(i, gutterOnly
                    ? new LineDecoration(Background: null, GutterBackground: removedGutter)
                    : new LineDecoration(Background: removedBg, GutterBackground: removedGutter));
            }
        }

        // Highlight an intra-line word diff on line 6 ("_retryPolicy.ExecuteAsync") and squiggle on line 12.
        Editor.SetRangeDecorations(new RangeDecoration[]
        {
            new(new TextPosition(6, 17), new TextPosition(6, 42), DecorationKind.Highlight, Color.FromArgb(70, 46, 160, 67)),
            new(new TextPosition(12, 47), new TextPosition(12, 53), DecorationKind.Squiggle, Color.FromArgb(255, 224, 159, 62))
        });
    }

    private void InstallInitialViewZones()
    {
        // File section header before line 0 (full width).
        Editor.AddViewZone(new ViewZone(ViewZoneAnchor.BeforeLine, 0, 38, _ => BuildFileHeader())
        {
            AlignToCode = false
        });

        // Hunk separator before line 8 (full width).
        Editor.AddViewZone(new ViewZone(ViewZoneAnchor.BeforeLine, 8, 28, _ => BuildHunkSeparator())
        {
            AlignToCode = false
        });

        // Collapsible review thread after line 6.
        _threadZone = new ViewZone(ViewZoneAnchor.AfterLine, 6, 98, _ => BuildThreadCard())
        {
            IsCursorStop = true
        };
        AddCard(_threadZone);

        // AI finding card after line 11.
        AddCard(new ViewZone(ViewZoneAnchor.AfterLine, 11, 78, BuildFindingCard) { IsCursorStop = true });
    }

    private UIElement BuildFileHeader()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = "PaymentRetry.cs", FontWeight = FontWeights.SemiBold, FontSize = 13 });
        panel.Children.Add(new TextBlock
        {
            Text = "src/Payments",
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        });
        panel.Children.Add(new TextBlock
        {
            Text = "+5 −3",
            FontSize = 12,
            Foreground = new SolidColorBrush(Colors.MediumSeaGreen),
            VerticalAlignment = VerticalAlignment.Center
        });

        return new Border
        {
            Padding = new Thickness(12, 8, 12, 8),
            BorderThickness = new Thickness(0, 0, 0, 1),
            BorderBrush = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"],
            Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
            Child = panel
        };
    }

    private UIElement BuildHunkSeparator() => new Border
    {
        Padding = new Thickness(12, 4, 12, 4),
        Margin = new Thickness(0, 2, 0, 2),
        Background = (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"],
        Child = new TextBlock
        {
            Text = "⋯ 64 unchanged lines   @@ -80,4 +81,5 @@",
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"]
        }
    };

    private UIElement BuildThreadCard()
    {
        var stack = new StackPanel { Spacing = 6 };
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        header.Children.Add(new TextBlock { Text = "Anna · 2h", FontWeight = FontWeights.SemiBold, FontSize = 12 });
        header.Children.Add(new TextBlock
        {
            Text = _threadCollapsed ? "Active (collapsed — click to expand)" : "● Active",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromArgb(255, 55, 148, 255))
        });

        var toggleBtn = new Button
        {
            Content = _threadCollapsed ? "Expand" : "Collapse",
            FontSize = 11,
            Padding = new Thickness(8, 2, 8, 2)
        };
        toggleBtn.Click += (_, _) =>
        {
            _threadCollapsed = !_threadCollapsed;
            if (_threadZone is not null) Editor.InvalidateViewZone(_threadZone);
        };
        header.Children.Add(toggleBtn);
        stack.Children.Add(header);

        if (!_threadCollapsed)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "Is _gateway.ChargeAsync guaranteed idempotent when the first attempt times out right after committing?",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12.5
            });
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var reply = new Button { Content = "Reply", FontSize = 11, Padding = new Thickness(10, 3, 10, 3) };
            reply.Click += (_, _) => OpenComposer(6);
            actions.Children.Add(reply);
            stack.Children.Add(actions);
        }

        return new Border
        {
            Margin = new Thickness(8, 4, 16, 4),
            Padding = new Thickness(12, 8, 12, 8),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(3, 1, 1, 1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(255, 55, 148, 255)),
            Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
            Child = stack
        };
    }

    private UIElement BuildFindingCard(ViewZone zone)
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(new TextBlock
        {
            Text = "◆ Finding · Backoff jitter missing",
            FontWeight = FontWeights.SemiBold,
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromArgb(255, 224, 159, 62))
        });
        stack.Children.Add(new TextBlock
        {
            Text = "Deterministic exponential backoff can synchronize retries across callers after a gateway outage. Add bounded jitter.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12.5
        });

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var commentBtn = new Button { Content = "Comment", FontSize = 11, Padding = new Thickness(10, 3, 10, 3) };
        commentBtn.Click += (_, _) => OpenComposer(11);
        var dismissBtn = new Button { Content = "Dismiss", FontSize = 11, Padding = new Thickness(10, 3, 10, 3) };
        dismissBtn.Click += (_, _) =>
        {
            _cards.Remove(zone);
            Editor.RemoveViewZone(zone);
            _markers.Remove(11);
            Editor.RefreshGutter();
            StatusText.Text = "Dismissed finding View Zone.";
        };
        actions.Children.Add(commentBtn);
        actions.Children.Add(dismissBtn);
        stack.Children.Add(actions);

        return new Border
        {
            Margin = new Thickness(8, 4, 16, 4),
            Padding = new Thickness(12, 8, 12, 8),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(3, 1, 1, 1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(255, 224, 159, 62)),
            Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
            Child = stack
        };
    }

    private Button CreateHoverPlusButton()
    {
        var btn = new Button
        {
            Content = "+",
            Width = 18,
            Height = 18,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(0),
            FontSize = 11,
            FontWeight = FontWeights.Bold
        };
        if (Application.Current.Resources.TryGetValue("AccentButtonStyle", out object? styleObj) && styleObj is Style style)
            btn.Style = style;
        ToolTipService.SetToolTip(btn, "Add review comment");
        btn.Click += (_, _) =>
        {
            if (btn.Tag is int line) OpenComposer(line);
        };
        return btn;
    }

    private static void BindHoverPlusButton(int lineIndex, UIElement element)
    {
        if (element is Button btn)
            btn.Tag = lineIndex;
    }

    private void OpenComposer(int lineIndex)
    {
        if (_activeComposers.TryGetValue(lineIndex, out var existing))
        {
            Editor.RevealViewZone(existing);
            return;
        }

        ViewZone? composerZone = null;
        composerZone = new ViewZone(ViewZoneAnchor.AfterLine, lineIndex, 108, z =>
        {
            var box = new TextBox
            {
                PlaceholderText = "Write a review comment (supports multiline typing — zone resizes dynamically)...",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 160
            };
            var post = new Button { Content = "Post comment", FontSize = 11 };
            var cancel = new Button { Content = "Cancel", FontSize = 11 };

            post.Click += (_, _) =>
            {
                string body = box.Text.Trim();
                if (body.Length == 0) return;
                _activeComposers.Remove(lineIndex);
                Editor.RemoveViewZone(z);
                _markers[lineIndex] = new GutterMarker("✎", Colors.MediumPurple, 10);
                Editor.RefreshGutter();
                AddCard(new ViewZone(ViewZoneAnchor.AfterLine, lineIndex, 64, _ => BuildPostedNote(body))
                {
                    Order = 1,
                    IsCursorStop = true
                });
                StatusText.Text = $"Posted draft note on row {lineIndex + 1}.";
            };
            cancel.Click += (_, _) =>
            {
                _activeComposers.Remove(lineIndex);
                Editor.RemoveViewZone(z);
            };

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.Add(post);
            buttons.Children.Add(cancel);

            var stack = new StackPanel { Spacing = 8 };
            stack.Children.Add(box);
            stack.Children.Add(buttons);

            return new Border
            {
                Margin = new Thickness(8, 4, 16, 4),
                Padding = new Thickness(12, 8, 12, 8),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(3, 1, 1, 1),
                BorderBrush = new SolidColorBrush(Colors.MediumPurple),
                Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
                Child = stack
            };
        })
        {
            Order = 2, // Below the cards that are already on the line.
            KeepAlive = true
        };

        _activeComposers[lineIndex] = composerZone;
        Editor.AddViewZone(composerZone);
        Editor.RevealViewZone(composerZone);
        StatusText.Text = $"Opened live composer on row {lineIndex + 1}.";
    }

    private UIElement BuildPostedNote(string body) => new Border
    {
        Margin = new Thickness(8, 4, 16, 4),
        Padding = new Thickness(12, 8, 12, 8),
        CornerRadius = new CornerRadius(6),
        BorderThickness = new Thickness(3, 1, 1, 1),
        BorderBrush = new SolidColorBrush(Colors.MediumPurple),
        Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
        Child = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = "✎ Your draft · pending", FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = new SolidColorBrush(Colors.MediumPurple) },
                new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, FontSize = 12.5 }
            }
        }
    };

    private void OnWrapToggled(object sender, RoutedEventArgs e)
    {
        if (Editor is null) return;
        Editor.WordWrap = WrapToggle.IsOn;
    }

    private void OnTintModeToggled(object sender, RoutedEventArgs e)
    {
        if (Editor is null) return;
        ApplyDiffDecorations();
    }

    private void OnAddComposerAtCursor(object sender, RoutedEventArgs e) => OpenComposer(Editor.ActiveLine);

    private sealed class DiffNumberProvider(List<DiffLineMeta> lines) : ILineNumberProvider
    {
        public int ColumnCount => 2;
        public int MinDigits => 3;
        public string? GetLineNumber(int lineIndex, int columnIndex)
        {
            if (lineIndex < 0 || lineIndex >= lines.Count) return null;
            var meta = lines[lineIndex];
            int? num = columnIndex == 0 ? meta.OldLine : meta.NewLine;
            return num?.ToString();
        }
    }
}
