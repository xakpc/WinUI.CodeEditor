using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Windows.UI;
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

    private const string ContextMenuSample =
        "public sealed class OrderProcessor\n" +
        "{\n" +
        "    public decimal ComputeTotal(decimal subtotal, decimal taxRate)\n" +
        "    {\n" +
        "        decimal tax = subtotal * taxRate;\n" +
        "        return subtotal + tax;\n" +
        "    }\n" +
        "}";

    private readonly HashSet<int> _contextBreakpoints = [4];

    public InteractionsPage()
    {
        InitializeComponent();
        HoverEditor.LoadText(HoverSample);
        PointerEditor.LoadText(PointerSample);
        TransactionEditor.LoadText(TransactionSample);
        ContextMenuEditor.LoadText(ContextMenuSample);

        var breakpointLane = new MarkerGutterLane(20)
        {
            MarkerProvider = line => _contextBreakpoints.Contains(line)
                ? new GutterMarker("●", Color.FromArgb(255, 229, 20, 0), FontSize: 12)
                : null
        };
        ContextMenuEditor.SetGutterLanes(new GutterLane[]
        {
            breakpointLane,
            new LineNumberGutterLane()
        });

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

        ContextMenuEnabledToggle.Toggled += (_, _) => ApplyContextMenuOptions();
        ContextReadOnlyToggle.Toggled += (_, _) => ApplyContextMenuOptions();
        ContextMenuEditor.ContextMenuOpening += OnContextMenuOpening;

        ApplyHoverOptions();
        ApplyPointerOptions();
        ApplyContextMenuOptions();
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
        var (start, end) = FindWord(args.LineText, args.Position.Col);
        if (start == end) return;
        string word = args.LineText[start..end];
        args.Range = (new(args.Position.Line, start), new(args.Position.Line, end));

        HoverOutput.Text = $"HoverRequested: \"{word}\" at line {args.Position.Line + 1}, col {args.Position.Col + 1}";
        args.Content = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = word, FontWeight = FontWeights.SemiBold },
                new TextBlock
                {
                    Text = $"Line {args.Position.Line + 1}, Col {start + 1}",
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

    private void ApplyContextMenuOptions()
    {
        ContextMenuEditor.IsContextMenuEnabled = ContextMenuEnabledToggle.IsOn;
        ContextMenuEditor.IsReadOnly = ContextReadOnlyToggle.IsOn;
        SubContextMenuEnabled.Value = ContextMenuEnabledToggle.IsOn;
        SubContextReadOnly.Value = ContextReadOnlyToggle.IsOn;
    }

    private void OnContextMenuOpening(object? sender, EditorContextMenuEventArgs args)
    {
        string source = args.IsKeyboardInvoked ? "keyboard" : args.IsInGutter ? "gutter" : "text";
        ContextMenuOutput.Text =
            $"ContextMenuOpening ({source}): line {args.Position.Line + 1}, col {args.Position.Col + 1}, selection={args.HasSelection}";

        if (!CustomActionsToggle.IsOn) return;

        int line = args.Position.Line;
        if (args.IsInGutter)
        {
            bool hasBp = _contextBreakpoints.Contains(line);
            var toggleBp = new MenuFlyoutItem
            {
                Text = hasBp ? $"Remove Breakpoint (Line {line + 1})" : $"Add Breakpoint (Line {line + 1})",
                Icon = new SymbolIcon(hasBp ? Symbol.Cancel : Symbol.Add)
            };
            toggleBp.Click += (_, _) =>
            {
                if (!_contextBreakpoints.Add(line)) _contextBreakpoints.Remove(line);
                ContextMenuEditor.RefreshGutter();
                ContextMenuOutput.Text = _contextBreakpoints.Contains(line)
                    ? $"Breakpoint set on line {line + 1}."
                    : $"Breakpoint removed from line {line + 1}.";
            };
            args.AddItem(EditorContextMenuGroups.Primary, toggleBp);

            var clearAll = new MenuFlyoutItem
            {
                Text = "Clear All Breakpoints",
                IsEnabled = _contextBreakpoints.Count > 0
            };
            clearAll.Click += (_, _) =>
            {
                _contextBreakpoints.Clear();
                ContextMenuEditor.RefreshGutter();
                ContextMenuOutput.Text = "Cleared all breakpoints.";
            };
            args.AddItem(EditorContextMenuGroups.Other, clearAll);
            return;
        }

        string word = ExtractWord(args.LineText, args.Position.Col);
        if (word.Length > 0)
        {
            var inspect = new MenuFlyoutItem
            {
                Text = $"Inspect '{word}'",
                Icon = new SymbolIcon(Symbol.Find)
            };
            inspect.Click += (_, _) =>
                ContextMenuOutput.Text = $"Inspected symbol '{word}' at line {line + 1}, col {args.Position.Col + 1}.";
            args.AddItem(EditorContextMenuGroups.Navigation, inspect);
        }

        if (!ContextMenuEditor.IsReadOnly)
        {
            var duplicate = new MenuFlyoutItem
            {
                Text = "Duplicate Line",
                Icon = new SymbolIcon(Symbol.Copy)
            };
            duplicate.Click += (_, _) =>
            {
                string current = ContextMenuEditor.GetLine(line);
                var lineEnd = new TextPosition(line, current.Length);
                ContextMenuEditor.ReplaceRange(lineEnd, lineEnd, "\n" + current);
                ContextMenuOutput.Text = $"Duplicated line {line + 1}.";
            };
            args.AddItem(EditorContextMenuGroups.Format, duplicate);
        }
    }

    private static string ExtractWord(string line, int col)
    {
        var (start, end) = FindWord(line, col);
        return line[start..end];
    }

    private static (int Start, int End) FindWord(string line, int col)
    {
        if (line.Length == 0) return (0, 0);
        int idx = Math.Clamp(col, 0, line.Length - 1);
        if (!IsWordChar(line[idx]) && idx > 0 && IsWordChar(line[idx - 1])) idx--;
        if (!IsWordChar(line[idx])) return (0, 0);
        int start = idx;
        while (start > 0 && IsWordChar(line[start - 1])) start--;
        int end = idx + 1;
        while (end < line.Length && IsWordChar(line[end])) end++;
        return (start, end);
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
