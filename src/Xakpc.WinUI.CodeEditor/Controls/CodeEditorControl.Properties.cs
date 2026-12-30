using Microsoft.UI.Xaml;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;
using Xakpc.WinUI.CodeEditor.Syntax;

namespace Xakpc.WinUI.CodeEditor.Controls;

public sealed partial class CodeEditorControl
{
    /// <summary>Identifies the <see cref="Text"/> dependency property.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(CodeEditorControl),
        new PropertyMetadata(string.Empty, OnTextChanged));

    /// <summary>The document text. User edits update this property after 150 ms.</summary>
    public string Text
    {
        get => GetValue(TextProperty) is string value ? value : string.Empty;
        set => SetExternalText(value ?? string.Empty);
    }

    private const SyntaxLanguage DefaultLanguage = SyntaxLanguage.Markdown;

    /// <summary>Identifies the <see cref="Language"/> dependency property.</summary>
    public new static readonly DependencyProperty LanguageProperty = DependencyProperty.Register(
        nameof(Language), typeof(SyntaxLanguage), typeof(CodeEditorControl),
        new PropertyMetadata(DefaultLanguage, OnGrammarChanged));

    /// <summary>Built-in grammar to use when Highlighter is null. Defaults to Markdown.</summary>
    public new SyntaxLanguage Language
    {
        get => GetValue(LanguageProperty) is SyntaxLanguage value ? value : DefaultLanguage;
        set => SetValue(LanguageProperty, value);
    }

    /// <summary>Identifies the <see cref="Highlighter"/> dependency property.</summary>
    public static readonly DependencyProperty HighlighterProperty = DependencyProperty.Register(
        nameof(Highlighter), typeof(object), typeof(CodeEditorControl),
        new PropertyMetadata(null, OnGrammarChanged));

    /// <summary>Optional custom grammar.</summary>
    public ISyntaxHighlighter? Highlighter
    {
        get => GetValue(HighlighterProperty) as ISyntaxHighlighter;
        set => SetValue(HighlighterProperty, value);
    }

    /// <summary>Identifies the <see cref="TabSize"/> dependency property.</summary>
    public static readonly DependencyProperty TabSizeProperty = DependencyProperty.Register(
        nameof(TabSize), typeof(int), typeof(CodeEditorControl),
        new PropertyMetadata(4, OnTabChanged));

    /// <summary>Display width of a tab stop, from 1 to 16.</summary>
    public int TabSize
    {
        get => GetValue(TabSizeProperty) is int value ? value : 4;
        set => SetValue(TabSizeProperty, value);
    }

    /// <summary>Identifies the <see cref="InsertSpaces"/> dependency property.</summary>
    public static readonly DependencyProperty InsertSpacesProperty = DependencyProperty.Register(
        nameof(InsertSpaces), typeof(bool), typeof(CodeEditorControl),
        new PropertyMetadata(true));

    /// <summary>Insert spaces when indenting.</summary>
    public bool InsertSpaces
    {
        get => GetValue(InsertSpacesProperty) is bool value ? value : true;
        set => SetValue(InsertSpacesProperty, value);
    }

    /// <summary>Identifies the <see cref="ShowLineNumbers"/> dependency property.</summary>
    public static readonly DependencyProperty ShowLineNumbersProperty = DependencyProperty.Register(
        nameof(ShowLineNumbers), typeof(bool), typeof(CodeEditorControl),
        new PropertyMetadata(true, OnAppearanceChanged));

    /// <summary>Show the fixed line number gutter.</summary>
    public bool ShowLineNumbers
    {
        get => GetValue(ShowLineNumbersProperty) is bool value ? value : true;
        set => SetValue(ShowLineNumbersProperty, value);
    }

    /// <summary>Identifies the <see cref="HighlightCurrentLine"/> dependency property.</summary>
    public static readonly DependencyProperty HighlightCurrentLineProperty = DependencyProperty.Register(
        nameof(HighlightCurrentLine), typeof(bool), typeof(CodeEditorControl),
        new PropertyMetadata(true, OnAppearanceChanged));

    /// <summary>Shade the caret line.</summary>
    public bool HighlightCurrentLine
    {
        get => GetValue(HighlightCurrentLineProperty) is bool value ? value : true;
        set => SetValue(HighlightCurrentLineProperty, value);
    }

    /// <summary>Identifies the <see cref="IsReadOnly"/> dependency property.</summary>
    public static readonly DependencyProperty IsReadOnlyProperty = DependencyProperty.Register(
        nameof(IsReadOnly), typeof(bool), typeof(CodeEditorControl),
        new PropertyMetadata(false));

    /// <summary>Block editing commands while allowing navigation and copy.</summary>
    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty) is bool value ? value : false;
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <summary>Identifies the <see cref="WordWrap"/> dependency property.</summary>
    public static readonly DependencyProperty WordWrapProperty = DependencyProperty.Register(
        nameof(WordWrap), typeof(bool), typeof(CodeEditorControl),
        new PropertyMetadata(false, OnWordWrapChanged));

    /// <summary>Wraps long lines within the viewport width when true. Defaults to false (O(1) fast path).</summary>
    public bool WordWrap
    {
        get => GetValue(WordWrapProperty) is bool value && value;
        set => SetValue(WordWrapProperty, value);
    }

    /// <summary>Identifies the <see cref="SelectionMode"/> dependency property.</summary>
    public static readonly DependencyProperty SelectionModeProperty = DependencyProperty.Register(
        nameof(SelectionMode), typeof(EditorSelectionMode), typeof(CodeEditorControl),
        new PropertyMetadata(EditorSelectionMode.Caret, OnSelectionModeChanged));

    /// <summary>Controls whether the editor displays a blinking caret or a full-line review cursor.</summary>
    public EditorSelectionMode SelectionMode
    {
        get => GetValue(SelectionModeProperty) is EditorSelectionMode value ? value : EditorSelectionMode.Caret;
        set => SetValue(SelectionModeProperty, value);
    }

    /// <summary>Identifies the <see cref="HoverDelayMs"/> dependency property.</summary>
    public static readonly DependencyProperty HoverDelayMsProperty = DependencyProperty.Register(
        nameof(HoverDelayMs), typeof(int), typeof(CodeEditorControl),
        new PropertyMetadata(220, OnHoverDelayChanged));

    /// <summary>Delay in milliseconds before raising <see cref="HoverRequested"/>. Defaults to 220 ms.</summary>
    public int HoverDelayMs
    {
        get => GetValue(HoverDelayMsProperty) is int value ? value : 220;
        set => SetValue(HoverDelayMsProperty, value);
    }

    /// <summary>Identifies the <see cref="IsInputLocked"/> dependency property.</summary>
    public static readonly DependencyProperty IsInputLockedProperty = DependencyProperty.Register(
        nameof(IsInputLocked), typeof(bool), typeof(CodeEditorControl),
        new PropertyMetadata(false, OnInputLockedChanged));

    /// <summary>
    /// Temporarily blocks keyboard and pointer editing input (for example during animated programmatic edits).
    /// </summary>
    public bool IsInputLocked
    {
        get => GetValue(IsInputLockedProperty) is bool value && value;
        set => SetValue(IsInputLockedProperty, value);
    }

    /// <summary>Identifies the <see cref="IsContextMenuEnabled"/> dependency property.</summary>
    public static readonly DependencyProperty IsContextMenuEnabledProperty = DependencyProperty.Register(
        nameof(IsContextMenuEnabled), typeof(bool), typeof(CodeEditorControl),
        new PropertyMetadata(true, OnContextMenuEnabledChanged));

    /// <summary>Enables the built-in extensible right-click and Shift+F10 context menu. Defaults to true.</summary>
    public bool IsContextMenuEnabled
    {
        get => GetValue(IsContextMenuEnabledProperty) is bool value ? value : true;
        set => SetValue(IsContextMenuEnabledProperty, value);
    }

    /// <summary>Identifies the <see cref="CaretPosition"/> dependency property.</summary>
    public static readonly DependencyProperty CaretPositionProperty = DependencyProperty.Register(
        nameof(CaretPosition), typeof(object), typeof(CodeEditorControl),
        new PropertyMetadata(default(TextPosition), OnCaretChanged));

    /// <summary>Zero-based caret coordinate in UTF-16.</summary>
    public TextPosition CaretPosition
    {
        get => GetValue(CaretPositionProperty) is TextPosition value ? value : default(TextPosition);
        set => SetValue(CaretPositionProperty, value);
    }

    /// <summary>Separator for text export, clipboard commands and subsequent synchronization.</summary>
    public LineEnding LineEnding
    {
        get => _doc.LineEnding;
        set
        {
            if (_doc.LineEnding == value) return;
            _doc.LineEnding = value;
            _pendingExport = null;
            _syncedDocVersion = -1;
            ScheduleSync();
            TextChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Read-only access to the immutable logical lines of the document without joining text.</summary>
    public IReadOnlyList<string> Lines => _doc.Lines;

    /// <summary>Returns the logical line at zero-based <paramref name="lineIndex"/> without joining the document.</summary>
    public string GetLine(int lineIndex) => _doc.Lines[lineIndex];

    /// <summary>Number of logical lines, including a trailing empty line.</summary>
    public int LineCount => _doc.LineCount;

    /// <summary>Zero-based active line index (tracks the caret line or the line cursor in <see cref="EditorSelectionMode.LineCursor"/>).</summary>
    public int ActiveLine => _doc.Caret.Line;

    /// <summary>First selected insertion point.</summary>
    public TextPosition SelectionStart => _doc.SelectionStart;

    /// <summary>Exclusive end of the selection.</summary>
    public TextPosition SelectionEnd => _doc.SelectionEnd;

    /// <summary>True when the selection is nonempty.</summary>
    public bool HasSelection => _doc.HasSelection;

    /// <summary>True when undo is available.</summary>
    public bool CanUndo => _transaction is null && !IsReadOnly && !IsInputLocked && _history.CanUndo;

    /// <summary>True when redo is available.</summary>
    public bool CanRedo => _transaction is null && !IsReadOnly && !IsInputLocked && _history.CanRedo;

    /// <summary>True when cutting the selection or current line is allowed.</summary>
    public bool CanCut => !IsReadOnly && CanCopy;

    /// <summary>True when copying the selection or current line is allowed.</summary>
    public bool CanCopy => !IsInputLocked && (HasSelection || CopyLineWithoutSelection);

    /// <summary>True when pasting clipboard text is allowed and the clipboard contains text.</summary>
    public bool CanPaste => !IsReadOnly && !IsInputLocked && HasClipboardText();

    /// <summary>Raised after a load, edit, history operation or change in line endings.</summary>
    public event EventHandler? TextChanged;

    /// <summary>Raised after a load, edit, or undo/redo with affected line-range bounds.</summary>
    public event EventHandler<DocumentChangedEventArgs>? DocumentChanged;

    /// <summary>Raised after a caret or selection update.</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Raised when the active line or active View Zone changes in <see cref="EditorSelectionMode.LineCursor"/>.</summary>
    public event EventHandler<LineCursorChangedEventArgs>? LineCursorChanged;

    /// <summary>Raised after the pointer pauses over a document position.</summary>
    public event EventHandler<EditorHoverEventArgs>? HoverRequested;

    /// <summary>Raised when an active hover card or hover state is dismissed.</summary>
    public event EventHandler? HoverDismissed;

    /// <summary>Raised on pointer move over resolved document coordinates, allowing cursor shape overrides.</summary>
    public event EventHandler<EditorPointerEventArgs>? PointerPositionMoved;

    /// <summary>Raised before a left click moves the caret or selection, allowing hosts to intercept Ctrl+Click links.</summary>
    public event EventHandler<EditorPointerEventArgs>? PreviewPositionPressed;

    /// <summary>Raised before clipboard text is inserted, allowing hosts to transform or cancel the paste.</summary>
    public event EventHandler<BeforePasteEventArgs>? BeforePaste;

    /// <summary>
    /// Raised before the editor opens its right-click or keyboard context menu, allowing hosts to add,
    /// inspect, modify, or remove menu items across ordered groups.
    /// </summary>
    public event EventHandler<EditorContextMenuEventArgs>? ContextMenuOpening;

    private void SetExternalText(string value)
    {
        if (Text != value) SetValue(TextProperty, value);
        else if (_syncedDocVersion != _doc.Version && value != GetText()) LoadText(value);
    }

    private static void OnTextChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var editor = (CodeEditorControl)sender;
        string text = args.NewValue as string ?? string.Empty;
        if (!editor._isSyncingTextDp && text != editor.GetText()) editor.LoadText(text);
    }

    private static void OnCaretChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var editor = (CodeEditorControl)sender;
        if (args.NewValue is TextPosition pos)
        {
            editor._caretDp = pos;
            if (pos != editor._doc.Caret) editor.Move(pos, false);
        }
    }

    private static void OnGrammarChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var editor = (CodeEditorControl)sender;
        editor._lexer = editor.Highlighter ?? BuiltInSyntaxHighlighter.For(editor.Language);
        editor._syntax.Reset(editor.LineCount);
        editor.ClearLayouts();
        editor._surface?.Invalidate();
    }

    private static void OnTabChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var editor = (CodeEditorControl)sender;
        int size = Math.Clamp(editor.TabSize, 1, 16);
        if (size != editor.TabSize) editor.TabSize = size;
        else
        {
            editor.UpdateWidths(0, editor.LineCount - 1, true);
            editor.ResetFormat();
        }
    }

    private static void OnAppearanceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var editor = (CodeEditorControl)sender;
        editor._boundsValid = false;
        editor.UpdateBounds();
        editor.EnsureCaretVisible();
    }

    private static void OnWordWrapChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var editor = (CodeEditorControl)sender;
        editor._projection.SetWordWrap(editor.WordWrap);
        editor._wrapCols = 0;
        editor.ClearLayouts();
        editor._boundsValid = false;
        editor.UpdateBounds();
        editor.EnsureCaretVisible();
    }

    private static void OnSelectionModeChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var editor = (CodeEditorControl)sender;
        editor._activeZone = editor._lastActiveZone = null;
        editor.ResetBlink();
        editor.Repaint();
    }

    private static void OnHoverDelayChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var editor = (CodeEditorControl)sender;
        int ms = Math.Clamp(editor.HoverDelayMs, 0, 5000);
        editor._hoverTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(16, ms));
    }

    private static void OnInputLockedChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var editor = (CodeEditorControl)sender;
        if (editor.IsInputLocked)
        {
            editor.StopDrag();
            editor.DismissHover();
            editor.CloseContextMenu();
        }
        editor.SyncGutterWidgets();
        editor.ResetBlink();
    }

    private static void OnContextMenuEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var editor = (CodeEditorControl)sender;
        if (!editor.IsContextMenuEnabled)
            editor.CloseContextMenu();
    }
}
