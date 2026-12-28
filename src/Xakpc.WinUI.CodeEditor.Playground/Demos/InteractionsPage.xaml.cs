using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Playground.Demos;

public sealed partial class InteractionsPage : Page
{
    private const string HoverSample =
        "public sealed class RetryPolicy\n" +
        "{\n" +
        "    public int MaxAttempts { get; } = 3;\n" +
        "    public TimeSpan BaseDelay { get; } = TimeSpan.FromMilliseconds(250);\n" +
        "    public bool ShouldRetry(int statusCode) => statusCode is 429 or >= 500;\n" +
        "}";

    private const string PointerSample =
        "# Useful References\n" +
        "- WinUI Gallery: https://github.com/microsoft/WinUI-Gallery\n" +
        "- WinUI 3 Docs: https://learn.microsoft.com/windows/apps/winui/winui3/\n" +
        "- Win2D Repo: https://github.com/microsoft/Win2D";

    private const string TransactionSample =
        "public static int Add(int left, int right)\n" +
        "{\n" +
        "    return left + right;\n" +
        "}";

    public InteractionsPage()
    {
        InitializeComponent();
        HoverEditor.LoadText(HoverSample);
        PointerEditor.LoadText(PointerSample);
        TransactionEditor.LoadText(TransactionSample);

        HoverEnabledToggle.Toggled += (_, _) => ApplyHoverOptions();
        HoverDelayBox.SelectionChanged += (_, _) => ApplyHoverOptions();
        HoverEditor.HoverRequested += OnHoverRequested;
        HoverEditor.HoverDismissed += (_, _) => HoverOutput.Text = "Hover dismissed.";

        RequireCtrlToggle.Toggled += (_, _) => ApplyPointerOptions();
        HandCursorToggle.Toggled += (_, _) => ApplyPointerOptions();
        PointerEditor.PointerPositionMoved += OnPointerPositionMoved;
        PointerEditor.PreviewPositionPressed += OnPreviewPositionPressed;

        TrimPasteToggle.Toggled += (_, _) => SubTrimOnPaste.Value = TrimPasteToggle.IsOn;
        TransactionEditor.BeforePaste += OnBeforePaste;
        TransactionEditor.DocumentChanged += OnDocumentChanged;
        RunTransactionButton.Click += (_, _) => RunMultiEditTransaction();
        UndoButton.Click += (_, _) => TransactionEditor.Undo();

        ApplyHoverOptions();
        ApplyPointerOptions();
    }

    private void ApplyHoverOptions()
    {
        int delay = HoverDelayBox.SelectedIndex switch { 0 => 120, 2 => 500, _ => 220 };
        HoverEditor.HoverDelayMs = delay;
        if (!HoverEnabledToggle.IsOn) HoverEditor.DismissHover();
        SubHoverDelayMs.Value = delay;
    }

    private void OnHoverRequested(object? sender, EditorHoverEventArgs args)
    {
        if (!HoverEnabledToggle.IsOn) return;
        string word = ExtractWord(args.LineText, args.Position.Col);
        if (word.Length == 0) return;

        HoverOutput.Text = $"HoverRequested: \"{word}\" at line {args.Position.Line + 1}, col {args.Position.Col + 1}";
        args.Content = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = word, FontWeight = FontWeights.SemiBold },
                new TextBlock
                {
                    Text = $"Line {args.Position.Line + 1}, Col {args.Position.Col + 1}",
                    Opacity = 0.75
                }
            }
        };
    }

    private void ApplyPointerOptions()
    {
        SubRequireCtrl.Value = RequireCtrlToggle.IsOn;
        SubCursorExpr.Value = HandCursorToggle.IsOn ? "InputSystemCursorShape.Hand" : "null";
    }

    private void OnPointerPositionMoved(object? sender, EditorPointerEventArgs args)
    {
        if (args.IsInGutter) return;
        bool modifierOk = !RequireCtrlToggle.IsOn || args.Modifiers.HasFlag(VirtualKeyModifiers.Control);
        if (modifierOk && TryGetUrlAt(PointerEditor.GetLine(args.Position.Line), args.Position.Col, out _))
        {
            args.CursorShape = HandCursorToggle.IsOn ? InputSystemCursorShape.Hand : null;
        }
    }

    private void OnPreviewPositionPressed(object? sender, EditorPointerEventArgs args)
    {
        if (args.IsInGutter) return;
        bool modifierOk = !RequireCtrlToggle.IsOn || args.Modifiers.HasFlag(VirtualKeyModifiers.Control);
        if (modifierOk && TryGetUrlAt(PointerEditor.GetLine(args.Position.Line), args.Position.Col, out string url))
        {
            PointerOutput.Text = $"Intercepted click (Ctrl={args.Modifiers.HasFlag(VirtualKeyModifiers.Control)}): {url}";
            args.Handled = true;
        }
    }

    private void OnBeforePaste(object? sender, BeforePasteEventArgs args)
    {
        if (!TrimPasteToggle.IsOn) return;
        string normalized = args.Text.Replace("\r\n", "\n");
        string trimmed = string.Join('\n', normalized.Split('\n').Select(line => line.TrimEnd()));
        if (trimmed != normalized)
        {
            args.Text = trimmed;
            TransactionOutput.Text = $"BeforePaste trimmed trailing whitespace ({normalized.Length - trimmed.Length} char(s) removed).";
        }
    }

    private void RunMultiEditTransaction()
    {
        TransactionEditor.BeginEditTransaction();
        try
        {
            TransactionEditor.ReplaceRange(new TextPosition(0, 0), new TextPosition(0, 0), "// Header inserted\n");
            int last = TransactionEditor.LineCount - 1;
            int endCol = TransactionEditor.GetLine(last).Length;
            TransactionEditor.ReplaceRange(new TextPosition(last, endCol), new TextPosition(last, endCol), "\n// Footer inserted");
        }
        finally
        {
            TransactionEditor.CommitEditTransaction();
        }
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs args)
    {
        TransactionOutput.Text =
            $"DocumentChanged: lines {args.FirstLine}..{args.OldEndLine}, delta {args.LineDelta:+#;-#;0}, wholeLoad={args.IsWholeDocumentLoad}";
    }

    private static string ExtractWord(string line, int col)
    {
        if (string.IsNullOrEmpty(line)) return string.Empty;
        int idx = Math.Clamp(col, 0, line.Length - 1);
        if (!IsWordChar(line[idx]) && idx > 0 && IsWordChar(line[idx - 1])) idx--;
        if (!IsWordChar(line[idx])) return string.Empty;
        int start = idx;
        while (start > 0 && IsWordChar(line[start - 1])) start--;
        int end = idx + 1;
        while (end < line.Length && IsWordChar(line[end])) end++;
        return line[start..end];
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static bool TryGetUrlAt(string line, int col, out string url)
    {
        url = string.Empty;
        int start = line.IndexOf("https://", StringComparison.OrdinalIgnoreCase);
        while (start >= 0)
        {
            int end = start;
            while (end < line.Length && !char.IsWhiteSpace(line[end])) end++;
            if (col >= start && col <= end)
            {
                url = line[start..end];
                return true;
            }
            start = line.IndexOf("https://", end, StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }
}
