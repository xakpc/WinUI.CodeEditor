using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class ExtensionsShowcasePage : Page
{
    private readonly HashSet<int> _breakpoints = [5, 11];
    private readonly Dictionary<string, (string Signature, string Summary, string PeekSnippet)> _symbols = new(StringComparer.Ordinal)
    {
        ["OrderProcessor"] = (
            "public sealed class OrderProcessor",
            "Coordinates inventory reservation and idempotent payment capture for checkout requests.",
            "public sealed class OrderProcessor(IGateway gateway, IInventory inventory)\n{\n    private readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);\n}"),
        ["ChargeAsync"] = (
            "Task<Receipt> IGateway.ChargeAsync(string orderId, decimal amount, CancellationToken ct)",
            "Charges the payment gateway using an idempotent key derived from orderId.",
            "Task<Receipt> ChargeAsync(string orderId, decimal amount, CancellationToken ct);\n// Throws PaymentDeclinedException on terminal failure."),
        ["ReserveAsync"] = (
            "Task<bool> IInventory.ReserveAsync(string sku, int qty, CancellationToken ct)",
            "Places a soft hold on stock for 5 minutes before payment capture.",
            "Task<bool> ReserveAsync(string sku, int qty, CancellationToken ct);\n// Returns false when requested quantity exceeds available stock."),
        ["CheckoutOrder"] = (
            "public readonly record struct CheckoutOrder(string Id, string Sku, int Quantity, decimal Total)",
            "Immutable checkout payload passed from the API controller.",
            "public readonly record struct CheckoutOrder(\n    string Id,\n    string Sku,\n    int Quantity,\n    decimal Total);")
    };

    private int _debugLine = 5;
    private ViewZone? _peekZone;
    private ViewZone? _aiZone;

    internal CodeEditorControl Surface => Editor;

    public ExtensionsShowcasePage()
    {
        InitializeComponent();

        Editor.Language = SyntaxLanguage.CSharp;

        var bpLane = new MarkerGutterLane(width: 20)
        {
            MarkerProvider = GetGutterMarker
        };
        bpLane.MarkerClicked += (_, e) => ToggleBreakpoint(e.LineIndex);

        Editor.SetGutterLanes(new GutterLane[]
        {
            bpLane,
            new LineNumberGutterLane()
        });

        Editor.HoverRequested += OnHoverRequested;
        Editor.PointerPositionMoved += OnPointerPositionMoved;
        Editor.PreviewPositionPressed += OnPreviewPositionPressed;
        Editor.BeforePaste += OnBeforePaste;
        Editor.DocumentChanged += OnDocumentChanged;
        Editor.KeyDown += OnEditorKeyDown;

        SearchBox.TextChanged += (_, _) => ApplyDecorations();
        WrapSwitch.Toggled += (_, _) => Editor.WordWrap = WrapSwitch.IsOn;

        Editor.LoadText("""
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            public sealed class OrderProcessor(IGateway gateway, IInventory inventory)
            {
                public async Task<Receipt> ProcessAsync(CheckoutOrder order, CancellationToken ct)
                {
                    bool reserved = await inventory.ReserveAsync(order.Sku, order.Quantity, ct);
                    if (!reserved)
                        throw new InvalidOperationException("Out of stock");

                    // TODO: verify timeout budget before charging gateway
                    var receipt = await gateway.ChargeAsync(order.Id, order.Total, ct);
                    return receipt;
                }
            }
            """);

        ApplyDecorations();
    }

    private GutterMarker? GetGutterMarker(int lineIndex)
    {
        if (lineIndex == _debugLine)
            return new GutterMarker("▶", Color.FromArgb(255, 250, 204, 21), 11);
        if (_breakpoints.Contains(lineIndex))
            return new GutterMarker("●", Color.FromArgb(255, 239, 68, 68), 12);
        return null;
    }

    private void ToggleBreakpoint(int lineIndex)
    {
        if (!_breakpoints.Add(lineIndex))
            _breakpoints.Remove(lineIndex);
        Editor.RefreshGutter();
        StatusText.Text = _breakpoints.Contains(lineIndex)
            ? $"Added breakpoint on line {lineIndex + 1}."
            : $"Removed breakpoint on line {lineIndex + 1}.";
    }

    private void ApplyDecorations()
    {
        Editor.ClearLineDecorations();

        // Debugger current execution line (yellow highlight + amber left stripe).
        if (_debugLine >= 0 && _debugLine < Editor.LineCount)
        {
            Editor.SetLineDecoration(_debugLine, new LineDecoration(
                Background: Color.FromArgb(38, 250, 204, 21),
                GutterBackground: Color.FromArgb(56, 250, 204, 21),
                AccentBar: Color.FromArgb(255, 250, 204, 21),
                AccentBarWidth: 3));
        }

        // Git modified gutter bars on lines 8..10 and 13.
        for (int line = 8; line <= 10 && line < Editor.LineCount; line++)
        {
            if (line == _debugLine) continue;
            Editor.SetLineDecoration(line, new LineDecoration(
                GutterBackground: Color.FromArgb(48, 56, 189, 248),
                AccentBar: Color.FromArgb(255, 56, 189, 248),
                AccentBarWidth: 2));
        }

        var ranges = new List<RangeDecoration>();

        // Simulated LSP diagnostics: warning squiggle on TODO comment + error squiggle on "Out of stock".
        for (int i = 0; i < Editor.LineCount; i++)
        {
            string line = Editor.GetLine(i);
            int todo = line.IndexOf("TODO:", StringComparison.Ordinal);
            if (todo >= 0)
            {
                ranges.Add(new RangeDecoration(
                    new TextPosition(i, todo),
                    new TextPosition(i, line.Length),
                    DecorationKind.Squiggle,
                    Color.FromArgb(255, 245, 158, 11)));
            }
            int literal = line.IndexOf("\"Out of stock\"", StringComparison.Ordinal);
            if (literal >= 0)
            {
                ranges.Add(new RangeDecoration(
                    new TextPosition(i, literal),
                    new TextPosition(i, literal + "\"Out of stock\"".Length),
                    DecorationKind.Squiggle,
                    Color.FromArgb(255, 239, 68, 68)));
            }
        }

        // Live search match highlights.
        string query = SearchBox.Text;
        if (!string.IsNullOrEmpty(query))
        {
            var matchColor = Color.FromArgb(110, 234, 179, 8);
            for (int i = 0; i < Editor.LineCount; i++)
            {
                string line = Editor.GetLine(i);
                int idx = 0;
                while ((idx = line.IndexOf(query, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    ranges.Add(new RangeDecoration(
                        new TextPosition(i, idx),
                        new TextPosition(i, idx + query.Length),
                        DecorationKind.Highlight,
                        matchColor));
                    idx += query.Length;
                }
            }
        }

        Editor.SetRangeDecorations(ranges);
    }

    private void OnHoverRequested(object? sender, EditorHoverEventArgs e)
    {
        if (!TryGetSymbolAt(e.LineText, e.Position.Col, out string name, out var info)) return;
        var (start, end) = TextMetrics.GetWordRange(e.LineText, e.Position.Col);
        e.Range = (new(e.Position.Line, start), new(e.Position.Line, end));

        var panel = new StackPanel { Spacing = 4, MaxWidth = 380 };
        panel.Children.Add(new TextBlock
        {
            Text = info.Signature,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(new TextBlock
        {
            Text = info.Summary,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Ctrl+Click to peek definition",
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"]
        });
        e.Content = panel;
    }

    private void OnPointerPositionMoved(object? sender, EditorPointerEventArgs e)
    {
        if (e.IsInGutter) return;
        if ((e.Modifiers & VirtualKeyModifiers.Control) != 0 &&
            TryGetSymbolAt(Editor.GetLine(e.Position.Line), e.Position.Col, out _, out _))
        {
            e.CursorShape = InputSystemCursorShape.Hand;
        }
    }

    private void OnPreviewPositionPressed(object? sender, EditorPointerEventArgs e)
    {
        // Clicking empty breakpoint gutter toggles breakpoint directly.
        if (e.IsInGutter && e.ViewportPoint.X < 20)
        {
            ToggleBreakpoint(e.Position.Line);
            e.Handled = true;
            return;
        }

        if ((e.Modifiers & VirtualKeyModifiers.Control) != 0 &&
            TryGetSymbolAt(Editor.GetLine(e.Position.Line), e.Position.Col, out string name, out var info))
        {
            e.Handled = true;
            OpenPeekZone(e.Position.Line, name, info.PeekSnippet);
        }
    }

    private void OnBeforePaste(object? sender, BeforePasteEventArgs e)
    {
        if (CleanPasteCheck.IsChecked != true) return;
        string normalized = e.Text.Replace("\r\n", "\n");
        string[] lines = normalized.Split('\n');
        bool trimmed = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string clean = lines[i].TrimEnd(' ', '\t');
            if (clean.Length != lines[i].Length) trimmed = true;
            lines[i] = clean;
        }
        if (trimmed)
        {
            e.Text = string.Join("\n", lines);
            StatusText.Text = "BeforePaste trimmed trailing whitespace from pasted text.";
        }
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        ChangeTelemetry.Text = e.IsWholeDocumentLoad
            ? $"DocumentChanged: full load ({Editor.LineCount} lines)"
            : $"DocumentChanged: FirstLine={e.FirstLine}, OldEndLine={e.OldEndLine}, LineDelta={e.LineDelta:+#;-#;0}";
        ApplyDecorations();
    }

    private void OnEditorKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.I) return;
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control);
        if ((ctrl & Windows.UI.Core.CoreVirtualKeyStates.Down) == 0) return;
        e.Handled = true;
        OpenInlineAiZone(Editor.ActiveLine);
    }

    private void OnStepDebugger(object sender, RoutedEventArgs e)
    {
        _debugLine = (_debugLine + 1) % Math.Max(1, Editor.LineCount);
        ApplyDecorations();
        Editor.RefreshGutter();
        Editor.ScrollToLine(_debugLine, center: false);
        StatusText.Text = $"Debugger stepped to line {_debugLine + 1}.";
    }

    private void OnOpenPeekDefinition(object sender, RoutedEventArgs e) =>
        OpenPeekZone(Math.Min(13, Editor.LineCount - 1), "ChargeAsync", _symbols["ChargeAsync"].PeekSnippet);

    private void OnOpenInlineAi(object sender, RoutedEventArgs e) =>
        OpenInlineAiZone(Editor.ActiveLine);

    private void OpenPeekZone(int lineIndex, string symbolName, string snippet)
    {
        if (_peekZone is not null)
        {
            Editor.RemoveViewZone(_peekZone);
            _peekZone = null;
        }

        _peekZone = new ViewZone(ViewZoneAnchor.AfterLine, lineIndex, 112, z =>
        {
            var closeBtn = new Button { Content = "Close", FontSize = 11, Padding = new Thickness(8, 2, 8, 2) };
            closeBtn.Click += (_, _) =>
            {
                Editor.RemoveViewZone(z);
                if (ReferenceEquals(_peekZone, z)) _peekZone = null;
            };

            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(new TextBlock
            {
                Text = $"Peek Definition — {symbolName} (IGateway.cs)",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(closeBtn, 1);
            header.Children.Add(closeBtn);

            var code = new TextBlock
            {
                Text = snippet,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            };

            return new Border
            {
                Margin = new Thickness(6, 4, 16, 4),
                Padding = new Thickness(12, 8, 12, 10),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(3, 1, 1, 1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(255, 56, 189, 248)),
                Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
                Child = new StackPanel { Spacing = 6, Children = { header, code } }
            };
        })
        {
            AlignToCode = true
        };

        Editor.AddViewZone(_peekZone);
        Editor.ScrollToViewZone(_peekZone, center: false);
        StatusText.Text = $"Opened Peek Definition View Zone for {symbolName} after line {lineIndex + 1}.";
    }

    private void OpenInlineAiZone(int lineIndex)
    {
        if (_aiZone is not null)
        {
            Editor.RemoveViewZone(_aiZone);
            _aiZone = null;
        }

        _aiZone = new ViewZone(ViewZoneAnchor.AfterLine, lineIndex, 96, z =>
        {
            var promptBox = new TextBox
            {
                PlaceholderText = "Ask AI to edit at this line (e.g. 'Add guard clause for null order')...",
                Text = "Add ArgumentNullException guard for order",
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 100
            };

            var applyBtn = new Button { Content = "Apply (1 undo)", FontSize = 11 };
            var cancelBtn = new Button { Content = "Cancel", FontSize = 11 };

            applyBtn.Click += async (_, _) =>
            {
                string prompt = promptBox.Text.Trim();
                Editor.RemoveViewZone(z);
                if (ReferenceEquals(_aiZone, z)) _aiZone = null;
                await ApplyAnimatedAiEditAsync(lineIndex, prompt);
            };
            cancelBtn.Click += (_, _) =>
            {
                Editor.RemoveViewZone(z);
                if (ReferenceEquals(_aiZone, z)) _aiZone = null;
            };

            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            actions.Children.Add(applyBtn);
            actions.Children.Add(cancelBtn);

            return new Border
            {
                Margin = new Thickness(6, 4, 16, 4),
                Padding = new Thickness(12, 8, 12, 8),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(3, 1, 1, 1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(255, 168, 85, 247)),
                Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
                Child = new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = "✦ Inline AI Edit (ViewZone + BeginEditTransaction)",
                            FontSize = 12,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = new SolidColorBrush(Color.FromArgb(255, 168, 85, 247))
                        },
                        promptBox,
                        actions
                    }
                }
            };
        })
        {
            AlignToCode = true,
            KeepAlive = true
        };

        Editor.AddViewZone(_aiZone);
        Editor.ScrollToViewZone(_aiZone, center: false);
        StatusText.Text = $"Opened Inline AI prompt View Zone after line {lineIndex + 1}.";
    }

    private async Task ApplyAnimatedAiEditAsync(int targetLine, string prompt)
    {
        if (Editor.IsInputLocked) return;
        int line = Math.Clamp(targetLine, 0, Editor.LineCount - 1);
        string insertion = $"\n        // AI: {(string.IsNullOrEmpty(prompt) ? "guard clause" : prompt)}\n        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(order.Quantity);";

        Editor.IsInputLocked = true;
        Editor.BeginEditTransaction();
        StatusText.Text = "Streaming inline AI edit (single undo unit)...";
        try
        {
            var cursor = new TextPosition(line, Editor.GetLine(line).Length);
            for (int i = 0; i < insertion.Length; i += 5)
            {
                string chunk = insertion.Substring(i, Math.Min(5, insertion.Length - i));
                Editor.ReplaceRange(cursor, cursor, chunk, recordUndo: false);
                cursor = Editor.CaretPosition;
                await Task.Delay(16);
            }
        }
        finally
        {
            Editor.CommitEditTransaction();
            Editor.IsInputLocked = false;
            StatusText.Text = "Inline AI edit committed as ONE undo unit — press Ctrl+Z to revert.";
        }
    }

    private bool TryGetSymbolAt(string line, int col, out string name, out (string Signature, string Summary, string PeekSnippet) info)
    {
        name = string.Empty;
        info = default;
        if (line.Length == 0 || col < 0 || col > line.Length) return false;
        var (start, end) = TextMetrics.GetWordRange(line, Math.Min(col, line.Length - 1));
        if (end <= start) return false;
        string word = line[start..end];
        if (_symbols.TryGetValue(word, out info))
        {
            name = word;
            return true;
        }
        return false;
    }
}
