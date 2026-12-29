namespace Xakpc.WinUI.CodeEditor.Core;

/// <summary>Collects a sequence of replacements as one LF-based history delta.</summary>
internal sealed class EditTransaction
{
    private readonly int _originalLineCount;
    private readonly int _anchor, _caret;
    private readonly LinkedList<string> _original = [];
    private TextPosition _start, _end;
    private bool _hasEdits;

    public EditTransaction(EditorDocument document)
    {
        _originalLineCount = document.LineCount;
        _anchor = document.OffsetOf(document.Anchor);
        _caret = document.HasSelection ? document.OffsetOf(document.Caret) : _anchor;
    }

    public TextPosition Replace(EditorDocument document, TextPosition start, TextPosition end, string text)
    {
        // The text outside [_start, _end) is still original. Capture only extensions
        // of that interval, including unchanged gaps between disjoint replacements.
        if (!_hasEdits)
        {
            _start = _end = start;
            _hasEdits = true;
        }
        if (start < _start)
        {
            _original.AddFirst(document.GetTextInRange(start, _start));
            _start = start;
        }
        if (end > _end)
        {
            _original.AddLast(document.GetTextInRange(_end, end));
            _end = end;
        }

        document.DeleteRange(start, end);
        var after = document.InsertText(start, text);
        // Translate the untouched suffix into the coordinates after this edit.
        _end = _end.Line == end.Line
            ? new TextPosition(after.Line, after.Col + (_end.Col - end.Col))
            : new TextPosition(_end.Line + after.Line - end.Line, _end.Col);
        return after;
    }

    public DocumentChangedEventArgs Commit(EditorDocument document, EditHistory history)
    {
        int delta = document.LineCount - _originalLineCount;
        if (!_hasEdits) return new(0, _originalLineCount - 1, 0);

        string removed = _original.Count switch
        {
            0 => string.Empty,
            1 => _original.First!.Value,
            _ => string.Concat(_original)
        };
        string inserted = document.GetTextInRange(_start, _end);
        if (removed != inserted)
        {
            int anchor = document.OffsetOf(document.Anchor);
            int caret = document.HasSelection ? document.OffsetOf(document.Caret) : anchor;
            history.RecordStandaloneEdit(document.OffsetOf(_start), removed, inserted, _anchor, _caret, anchor, caret);
        }
        return new(_start.Line, _end.Line - delta, delta);
    }
}
