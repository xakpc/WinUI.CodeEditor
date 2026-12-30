using System.Text.RegularExpressions;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Xakpc.WinUI.CodeEditor.Controls;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class HttpRunnerPage : Page
{
    private readonly record struct RunnableBlock(int LineIndex, int RequestIndex, string Method, string Url);

    private readonly List<RunnableBlock> _blocks = [];
    private readonly Dictionary<int, bool> _results = [];
    private readonly Dictionary<string, string> _vars = new(StringComparer.OrdinalIgnoreCase);
    private int _runningBlock = -1;
    private int _lastRunBlock = -1;
    private CancellationTokenSource? _runCts;

    internal CodeEditorControl Surface => Editor;

    public HttpRunnerPage()
    {
        InitializeComponent();

        Editor.Highlighter = new KarveStyleHttpHighlighter();
        Editor.SetGutterLanes(new GutterLane[]
        {
            new LineNumberGutterLane(),
            new WidgetGutterLane(width: 66)
            {
                WidgetHeight = 22,
                HasWidget = line => FindBlockAtLine(line) is not null,
                CreateWidget = CreateRunButton,
                BindWidget = BindRunButton
            }
        });

        Editor.DocumentChanged += OnDocumentChanged;
        Editor.HoverRequested += OnHoverRequested;
        Editor.PointerPositionMoved += OnPointerPositionMoved;
        Editor.PreviewPositionPressed += OnPreviewPositionPressed;
        Editor.BeforePaste += OnBeforePaste;
        Editor.KeyDown += OnEditorKeyDown;

        Editor.LoadText("""
            @host = https://api.example.org
            @api_token = demo-token-98765

            ### 1. List catalog stars
            GET {{host}}/v1/stars?limit=25 HTTP/1.1
            Authorization: Bearer {{api_token}}
            Accept: application/json

            ### 2. Create a star entry
            POST {{host}}/v1/stars HTTP/1.1
            Authorization: Bearer {{api_token}}
            Content-Type: application/json

            {
              "name": "Vega",
              "constellation": "Lyra",
              "magnitude": 0.03
            }

            ### 3. Check service health (simulates failure)
            DELETE {{host}}/v1/health/reset
            """);

        RescanBlocks();
    }

    private Button CreateRunButton()
    {
        var btn = new Button
        {
            Width = 60,
            Height = 22,
            FontSize = 11,
            Padding = new Thickness(6, 0, 6, 0),
            Margin = new Thickness(2, 0, 0, 0)
        };
        if (Application.Current.Resources.TryGetValue("SubtleButtonStyle", out object? styleObj) && styleObj is Style style)
            btn.Style = style;
        btn.Click += OnRunButtonClick;
        return btn;
    }

    private void BindRunButton(int lineIndex, UIElement element)
    {
        if (element is not Button btn) return;
        var block = FindBlockAtLine(lineIndex);
        if (block is null) return;

        int reqIdx = block.Value.RequestIndex;
        bool isRunning = reqIdx == _runningBlock;
        bool anyRunning = _runningBlock != -1;

        if (isRunning)
        {
            btn.Content = "■ Stop";
            btn.Foreground = new SolidColorBrush(Colors.Goldenrod);
        }
        else if (_results.TryGetValue(reqIdx, out bool ok))
        {
            btn.Content = ok ? "✓ Run" : "✗ Run";
            btn.Foreground = new SolidColorBrush(ok ? Colors.MediumSeaGreen : Colors.IndianRed);
        }
        else
        {
            btn.Content = "▶ Run";
            btn.ClearValue(ForegroundProperty);
        }

        btn.Tag = reqIdx;
        btn.IsEnabled = !anyRunning || isRunning;

        if (reqIdx == _lastRunBlock &&
            Application.Current.Resources.TryGetValue("AccentFillColorDefaultBrush", out object? accentObj) &&
            accentObj is Brush accentBrush)
        {
            btn.BorderBrush = accentBrush;
            btn.BorderThickness = new Thickness(1);
        }
        else
        {
            btn.ClearValue(BorderBrushProperty);
            btn.ClearValue(BorderThicknessProperty);
        }
    }

    private void OnRunButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: int reqIdx }) return;
        if (reqIdx == _runningBlock)
        {
            _runCts?.Cancel();
            return;
        }
        _ = RunBlockAsync(reqIdx);
    }

    private void OnEditorKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control);
        if ((ctrl & Windows.UI.Core.CoreVirtualKeyStates.Down) == 0) return;

        e.Handled = true;
        if (_blocks.Count == 0 || _runningBlock != -1) return;
        int caretLine = Editor.CaretPosition.Line;
        int target = _blocks[0].RequestIndex;
        foreach (var b in _blocks)
        {
            if (b.LineIndex <= caretLine) target = b.RequestIndex;
            else break;
        }
        _ = RunBlockAsync(target);
    }

    private async Task RunBlockAsync(int requestIndex)
    {
        if (requestIndex < 0 || requestIndex >= _blocks.Count) return;
        Editor.FlushTextSync();
        var block = _blocks[requestIndex];
        _runningBlock = requestIndex;
        _lastRunBlock = requestIndex;
        Editor.RefreshGutter();
        StatusText.Text = $"Running #{requestIndex + 1}: {block.Method} {ResolveVars(block.Url)} ...";

        _runCts?.Cancel();
        _runCts = new CancellationTokenSource();
        try
        {
            await Task.Delay(450, _runCts.Token);
            bool ok = !block.Method.Equals("DELETE", StringComparison.OrdinalIgnoreCase);
            _results[requestIndex] = ok;
            StatusText.Text = ok
                ? $"200 OK — #{requestIndex + 1} {block.Method} {ResolveVars(block.Url)}"
                : $"403 Forbidden — #{requestIndex + 1} {block.Method} {ResolveVars(block.Url)}";
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = $"Cancelled #{requestIndex + 1}";
        }
        finally
        {
            _runningBlock = -1;
            Editor.RefreshGutter();
        }
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        _results.Clear();
        _lastRunBlock = -1;
        RescanBlocks();
    }

    private void RescanBlocks()
    {
        _blocks.Clear();
        _vars.Clear();
        int reqIdx = 0;
        bool blockHasMethod = false;

        for (int i = 0; i < Editor.LineCount; i++)
        {
            string line = Editor.GetLine(i);
            var trimmed = line.Trim();
            if (trimmed.Length == 0) continue;

            if (trimmed.StartsWith("###", StringComparison.Ordinal))
            {
                blockHasMethod = false;
                continue;
            }
            if (trimmed.StartsWith('@'))
            {
                int eq = trimmed.IndexOf('=');
                if (eq > 1)
                {
                    string name = trimmed[1..eq].Trim();
                    string val = trimmed[(eq + 1)..].Trim();
                    if (name.Length > 0) _vars[name] = val;
                }
                continue;
            }
            if (!blockHasMethod && TryParseRequestLine(line, out string method, out string url, out _, out _))
            {
                _blocks.Add(new RunnableBlock(i, reqIdx++, method, url));
                blockHasMethod = true;
            }
        }

        Editor.RefreshGutter();
    }

    private RunnableBlock? FindBlockAtLine(int lineIndex)
    {
        foreach (var b in _blocks)
        {
            if (b.LineIndex == lineIndex) return b;
            if (b.LineIndex > lineIndex) break;
        }
        return null;
    }

    private void OnHoverRequested(object? sender, EditorHoverEventArgs e)
    {
        if (!TryHitVariable(e.LineText, e.Position.Col, out string varName, out int start, out int end)) return;
        e.Range = (new(e.Position.Line, start), new(e.Position.Line, end));
        bool found = _vars.TryGetValue(varName, out string? value);
        bool secret = varName.Contains("token", StringComparison.OrdinalIgnoreCase) ||
                      varName.Contains("secret", StringComparison.OrdinalIgnoreCase);

        string display = !found
            ? "(undefined variable)"
            : secret ? "•••••••••••• (masked secret)" : value!;

        var stack = new StackPanel { Spacing = 2, MaxWidth = 320 };
        stack.Children.Add(new TextBlock
        {
            Text = $"@{varName}",
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        stack.Children.Add(new TextBlock
        {
            Text = display,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap
        });
        e.Content = stack;
    }

    private void OnPointerPositionMoved(object? sender, EditorPointerEventArgs e)
    {
        if ((e.Modifiers & VirtualKeyModifiers.Control) == 0 || e.IsInGutter) return;
        if (TryParseRequestLine(Editor.GetLine(e.Position.Line), out _, out _, out int urlStart, out int urlLen) &&
            e.Position.Col >= urlStart && e.Position.Col <= urlStart + urlLen)
        {
            e.CursorShape = InputSystemCursorShape.Hand;
        }
    }

    private void OnPreviewPositionPressed(object? sender, EditorPointerEventArgs e)
    {
        if ((e.Modifiers & VirtualKeyModifiers.Control) == 0 || e.IsInGutter) return;
        if (TryParseRequestLine(Editor.GetLine(e.Position.Line), out _, out string url, out int urlStart, out int urlLen) &&
            e.Position.Col >= urlStart && e.Position.Col <= urlStart + urlLen)
        {
            e.Handled = true;
            StatusText.Text = $"Ctrl+Click intercepted URL: {ResolveVars(url)}";
        }
    }

    private void OnBeforePaste(object? sender, BeforePasteEventArgs e)
    {
        string converted = TryConvertCurl(e.Text);
        if (!ReferenceEquals(converted, e.Text))
        {
            e.Text = converted;
            StatusText.Text = "Converted pasted cURL command into an .http request block.";
        }
    }

    private void OnJumpSecond(object sender, RoutedEventArgs e)
    {
        if (_blocks.Count < 2) return;
        int line = _blocks[1].LineIndex;
        Editor.CaretPosition = new TextPosition(line, 0);
        Editor.ScrollToLine(line, center: true);
        Editor.Focus(FocusState.Programmatic);
    }

    private void OnSimulateCurlPaste(object sender, RoutedEventArgs e)
    {
        const string sampleCurl = "curl -X POST https://api.example.org/v1/stars -H \"Accept: application/json\"";
        string converted = TryConvertCurl(sampleCurl);
        var end = new TextPosition(Editor.LineCount - 1, Editor.GetLine(Editor.LineCount - 1).Length);
        Editor.ReplaceRange(end, end, "\n\n" + converted, recordUndo: true);
        StatusText.Text = "Inserted converted cURL request as a single undoable edit.";
    }

    private async void OnAnimateEdit(object sender, RoutedEventArgs e)
    {
        if (Editor.IsInputLocked) return;
        const string addition = "\n\n### 4. MCP animated request\nGET {{host}}/v1/status HTTP/1.1\nAccept: application/json";
        Editor.ShowCaretWhenInputLocked = true;
        Editor.IsInputLocked = true;
        Editor.BeginEditTransaction();
        StatusText.Text = "Animating programmatic edit (single Ctrl+Z undo unit)...";
        try
        {
            for (int i = 0; i < addition.Length; i += 4)
            {
                string chunk = addition.Substring(i, Math.Min(4, addition.Length - i));
                var end = new TextPosition(Editor.LineCount - 1, Editor.GetLine(Editor.LineCount - 1).Length);
                Editor.ReplaceRange(end, end, chunk, recordUndo: false);
                await Task.Delay(16);
            }
        }
        finally
        {
            Editor.CommitEditTransaction();
            Editor.IsInputLocked = false;
            StatusText.Text = "Animated edit committed as one undo unit — press Ctrl+Z to revert all of it.";
        }
    }

    private string ResolveVars(string raw) =>
        TemplateVarRegex().Replace(raw, m =>
        {
            string name = m.Groups[1].Value.Trim();
            return _vars.TryGetValue(name, out string? v) ? v : m.Value;
        });

    private static string TryConvertCurl(string input)
    {
        string trimmed = input.Trim();
        if (!trimmed.StartsWith("curl ", StringComparison.OrdinalIgnoreCase)) return input;
        var methodMatch = CurlMethodRegex().Match(trimmed);
        var urlMatch = CurlUrlRegex().Match(trimmed);
        if (!urlMatch.Success) return input;
        string method = methodMatch.Success ? methodMatch.Groups[1].Value.ToUpperInvariant() : "GET";
        string url = urlMatch.Value.Trim('"', '\'');
        return $"### Converted from cURL\n{method} {url}\nAccept: application/json";
    }

    private static bool TryHitVariable(string line, int col, out string name, out int start, out int end)
    {
        foreach (Match m in TemplateVarRegex().Matches(line))
        {
            if (col >= m.Index && col <= m.Index + m.Length)
            {
                name = m.Groups[1].Value.Trim();
                (start, end) = (m.Index, m.Index + m.Length);
                return name.Length > 0;
            }
        }
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith('@'))
        {
            int eq = trimmed.IndexOf('=');
            int lead = line.Length - trimmed.Length;
            if (eq > 1 && col >= lead && col <= lead + eq)
            {
                name = trimmed[1..eq].Trim();
                (start, end) = (lead, lead + eq);
                return name.Length > 0;
            }
        }
        name = string.Empty;
        (start, end) = (0, 0);
        return false;
    }

    internal static bool TryParseRequestLine(string line, out string method, out string url, out int urlStart, out int urlLength)
    {
        method = string.Empty;
        url = string.Empty;
        urlStart = 0;
        urlLength = 0;
        var m = RequestLineRegex().Match(line);
        if (!m.Success) return false;
        method = m.Groups[1].Value;
        url = m.Groups[2].Value;
        urlStart = m.Groups[2].Index;
        urlLength = m.Groups[2].Length;
        return true;
    }

    [GeneratedRegex(@"^\s*(GET|POST|PUT|DELETE|PATCH|HEAD|OPTIONS)\s+(\S+)(?:\s+(HTTP/\d(?:\.\d)?))?\s*$")]
    internal static partial Regex RequestLineRegex();

    [GeneratedRegex(@"\{\{([^}]+)\}\}")]
    internal static partial Regex TemplateVarRegex();

    [GeneratedRegex(@"-X\s+(GET|POST|PUT|DELETE|PATCH)", RegexOptions.IgnoreCase)]
    private static partial Regex CurlMethodRegex();

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex CurlUrlRegex();
}

internal sealed class KarveStyleHttpHighlighter : ISyntaxHighlighter, ISyntaxStylePalette
{
    private const int Headers = 0, Body = 1;
    private const byte SlotTemplateVar = 1;
    private const byte SlotMethod = 2;

    public bool TryGetColor(byte paletteSlot, bool isDark, bool isHighContrast, out uint argb)
    {
        if (isHighContrast)
        {
            argb = 0;
            return false;
        }
        argb = paletteSlot switch
        {
            SlotTemplateVar => isDark ? 0xFFDCDCAAu : 0xFF795E26u,
            SlotMethod => isDark ? 0xFF4EC9B0u : 0xFF0070C1u,
            _ => 0u
        };
        return argb != 0;
    }

    public int TokenizeLine(int lineIndex, ReadOnlySpan<char> line, int stateIn, List<SyntaxToken> tokens)
    {
        if (line.IsEmpty) return Body;
        string str = line.ToString();
        var trimmed = line.TrimStart();

        if (trimmed.StartsWith("###"))
        {
            tokens.Add(new(0, line.Length, TokenClass.Preprocessor, TokenStyle.Bold));
            return Headers;
        }
        if (trimmed.StartsWith("#") || trimmed.StartsWith("//"))
        {
            tokens.Add(new(0, line.Length, TokenClass.Comment));
            return stateIn;
        }
        if (trimmed.StartsWith("@"))
        {
            int eq = str.IndexOf('=');
            if (eq > 0) tokens.Add(new(0, eq, TokenClass.Variable, TokenStyle.Bold));
            EmitTemplateVars(str, tokens);
            return Headers;
        }

        var req = HttpRunnerPage.RequestLineRegex().Match(str);
        if (req.Success)
        {
            tokens.Add(new(req.Groups[1].Index, req.Groups[1].Length, TokenClass.Keyword, TokenStyle.Bold, SlotMethod));
            tokens.Add(new(req.Groups[2].Index, req.Groups[2].Length, TokenClass.String, TokenStyle.Underline));
            if (req.Groups[3].Success)
                tokens.Add(new(req.Groups[3].Index, req.Groups[3].Length, TokenClass.Type));
            EmitTemplateVars(str, tokens);
            return Headers;
        }

        if (stateIn == Body)
        {
            SyntaxLexer.TokenizeLine(line, SyntaxLanguage.Json, 0, tokens);
            EmitTemplateVars(str, tokens);
            return Body;
        }

        int colon = str.IndexOf(':');
        if (colon > 0)
        {
            tokens.Add(new(0, colon, TokenClass.Attribute));
            EmitTemplateVars(str, tokens);
        }
        return Headers;
    }

    private static void EmitTemplateVars(string line, List<SyntaxToken> tokens)
    {
        foreach (Match m in HttpRunnerPage.TemplateVarRegex().Matches(line))
            tokens.Add(new(m.Index, m.Length, TokenClass.Variable, TokenStyle.None, SlotTemplateVar));
    }
}
