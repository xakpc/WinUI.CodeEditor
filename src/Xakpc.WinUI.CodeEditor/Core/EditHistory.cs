using System;
using System.Globalization;

namespace Xakpc.WinUI.CodeEditor.Core;

/// <summary>
/// A single edit delta to apply to the editor document (returned by <see cref="EditHistory.Undo"/>
/// and <see cref="EditHistory.Redo"/>): remove <see cref="RemoveLength"/> UTF-16 chars at
/// <see cref="Offset"/>, insert <see cref="InsertText"/>, and restore selection to
/// [<see cref="Anchor"/>, <see cref="Caret"/>].
/// </summary>
internal readonly record struct EditDelta(
    int Offset,
    int RemoveLength,
    string InsertText,
    int Anchor,
    int Caret);

/// <summary>
/// UI-agnostic delta undo/redo journal for a text editor. Stores edit deltas in a struct ring
/// backed by a reusable char arena rather than full-document snapshots, avoiding full-document
/// string flattening on every keystroke and bounding retained memory on large files.
///
/// Coalescing follows standard code-editor behaviour: a typing or deletion run breaks into a new
/// undo unit on a word boundary (whitespace/newline), an insert↔delete flip, a caret jump, a
/// selection/multi-char change (paste/replace), or an idle pause (<paramref name="coalesceMs"/>).
/// </summary>
internal sealed class EditHistory(int maxDepth = 200, long coalesceMs = 600, int maxUndoChars = 2_000_000)
{
    private enum EditKind : byte { None, Insert, Delete }

    private struct Edit
    {
        public int Offset;
        public int RemovedStart;
        public int RemovedLength;
        public int InsertedStart;
        public int InsertedLength;
        public int AnchorBefore;
        public int CaretBefore;
        public int AnchorAfter;
        public int CaretAfter;
        public EditKind Kind;
    }

    private const int InitialEditCapacity = 32;
    private const int InitialCharCapacity = 256;

    private readonly int _maxDepth = Math.Max(1, maxDepth);
    private readonly long _coalesceMs = Math.Max(0, coalesceMs);
    private readonly int _maxUndoChars = Math.Max(1024, maxUndoChars);

    private Edit[] _edits = [];
    private int _editCount;
    private int _undone;
    private char[] _undoChars = [];
    private int _undoTop;
    private long _lastEditTime;
    private bool _coalesce;

    /// <summary>True when the journal has an applied edit.</summary>
    public bool CanUndo => _editCount - _undone > 0;
    /// <summary>True when an undone edit is available.</summary>
    public bool CanRedo => _undone > 0;
    /// <summary>Number of applied edits available for undo.</summary>
    public int UndoCount => _editCount - _undone;
    /// <summary>Number of edits available for redo.</summary>
    public int RedoCount => _undone;
    internal int RetainedCharCount => _undoTop;

    /// <summary>Drops all history — call when loading a different document.</summary>
    public void Clear()
    {
        _editCount = 0;
        _undone = 0;
        _undoTop = 0;
        _lastEditTime = 0;
        _coalesce = false;
    }

    /// <summary>
    /// Records a genuine user edit delta. Never call for programmatic loads or undo/redo restores.
    /// </summary>
    public void RecordEdit(
        int offset,
        ReadOnlySpan<char> removed,
        ReadOnlySpan<char> inserted,
        int anchorBefore,
        int caretBefore,
        int anchorAfter,
        int caretAfter,
        bool allowCoalesce = true,
        long? timestampMs = null)
    {
        if (removed.IsEmpty && inserted.IsEmpty) return;

        long now = timestampMs ?? Environment.TickCount64;

        // Any new edit discards the redo branch (its chars are reclaimed on next Compact).
        if (_undone > 0)
        {
            _editCount -= _undone;
            _undone = 0;
        }

        bool hadSelection = anchorBefore != caretBefore;
        bool isSingleInsert = !hadSelection && removed.IsEmpty && IsSingleGrapheme(inserted);
        bool isSingleDelete = !hadSelection && inserted.IsEmpty && IsSingleGrapheme(removed);
        bool isWhitespaceInsert = isSingleInsert && char.IsWhiteSpace(inserted[0]);

        if (_coalesce && allowCoalesce && _editCount > 0 && (now - _lastEditTime) < _coalesceMs)
        {
            ref Edit last = ref _edits[_editCount - 1];

            // Contiguous single-grapheme typing within a word extends the active insert entry.
            if (isSingleInsert
                && !isWhitespaceInsert
                && last.Kind == EditKind.Insert
                && last.RemovedLength == 0
                && last.InsertedStart + last.InsertedLength == _undoTop
                && offset == last.Offset + last.InsertedLength)
            {
                AppendUndo(inserted);
                last.InsertedLength += inserted.Length;
                last.AnchorAfter = anchorAfter;
                last.CaretAfter = caretAfter;
                _lastEditTime = now;
                EnforceMemoryBudget();
                return;
            }

            // Contiguous Backspace (prepend) or Forward-Delete (append) extends the active delete entry.
            if (isSingleDelete
                && last.Kind == EditKind.Delete
                && last.InsertedLength == 0
                && last.RemovedStart + last.RemovedLength == _undoTop)
            {
                if (offset + removed.Length == last.Offset)
                {
                    EnsureUndo(removed.Length);
                    Array.Copy(_undoChars, last.RemovedStart, _undoChars, last.RemovedStart + removed.Length, last.RemovedLength);
                    removed.CopyTo(_undoChars.AsSpan(last.RemovedStart));
                    _undoTop += removed.Length;
                    last.RemovedLength += removed.Length;
                    last.Offset = offset;
                    last.AnchorAfter = anchorAfter;
                    last.CaretAfter = caretAfter;
                    _lastEditTime = now;
                    EnforceMemoryBudget();
                    return;
                }

                if (offset == last.Offset)
                {
                    AppendUndo(removed);
                    last.RemovedLength += removed.Length;
                    last.AnchorAfter = anchorAfter;
                    last.CaretAfter = caretAfter;
                    _lastEditTime = now;
                    EnforceMemoryBudget();
                    return;
                }
            }
        }

        if (_editCount == _edits.Length)
        {
            if (_editCount >= _maxDepth)
            {
                DropOldest(1);
            }
            else
            {
                int nextCap = _edits.Length == 0 ? Math.Min(InitialEditCapacity, _maxDepth) : Math.Min(_maxDepth, _edits.Length * 2);
                Array.Resize(ref _edits, nextCap);
            }
        }

        // Reserve arena space before adding the new entry so Compact() only walks committed edits.
        EnsureUndo(removed.Length + inserted.Length);

        int removedStart = _undoTop;
        AppendUndo(removed);
        int insertedStart = _undoTop;
        AppendUndo(inserted);

        ref Edit entry = ref _edits[_editCount++];
        entry.Offset = offset;
        entry.RemovedStart = removedStart;
        entry.RemovedLength = removed.Length;
        entry.InsertedStart = insertedStart;
        entry.InsertedLength = inserted.Length;
        entry.AnchorBefore = anchorBefore;
        entry.CaretBefore = caretBefore;
        entry.AnchorAfter = anchorAfter;
        entry.CaretAfter = caretAfter;
        entry.Kind = isSingleInsert ? EditKind.Insert
            : isSingleDelete ? EditKind.Delete
            : EditKind.None;

        _lastEditTime = now;
        _coalesce = allowCoalesce && entry.Kind != EditKind.None;
        EnforceMemoryBudget();
    }

    /// <summary>Records one isolated undo unit that cannot merge with adjacent typing.</summary>
    public void RecordStandaloneEdit(
        int offset,
        ReadOnlySpan<char> removed,
        ReadOnlySpan<char> inserted,
        int anchorBefore,
        int caretBefore,
        int anchorAfter,
        int caretAfter)
    {
        ResetCoalescing();
        RecordEdit(offset, removed, inserted, anchorBefore, caretBefore, anchorAfter, caretAfter, allowCoalesce: false);
        ResetCoalescing();
    }

    /// <summary>
    /// Steps back one edit and returns the inverse delta to apply, or <c>null</c> if nothing to undo.
    /// </summary>
    public EditDelta? Undo()
    {
        if (!CanUndo) return null;

        ref readonly Edit edit = ref _edits[_editCount - _undone - 1];
        _undone++;
        ResetCoalescing();

        string restore = edit.RemovedLength == 0
            ? string.Empty
            : new string(_undoChars, edit.RemovedStart, edit.RemovedLength);
        return new EditDelta(edit.Offset, edit.InsertedLength, restore, edit.AnchorBefore, edit.CaretBefore);
    }

    /// <summary>
    /// Re-applies the last undone edit and returns the delta to apply, or <c>null</c> if nothing to redo.
    /// </summary>
    public EditDelta? Redo()
    {
        if (!CanRedo) return null;

        ref readonly Edit edit = ref _edits[_editCount - _undone];
        _undone--;
        ResetCoalescing();

        string reapply = edit.InsertedLength == 0
            ? string.Empty
            : new string(_undoChars, edit.InsertedStart, edit.InsertedLength);
        return new EditDelta(edit.Offset, edit.RemovedLength, reapply, edit.AnchorAfter, edit.CaretAfter);
    }

    /// <summary>Ends a typing run when the user moves the caret.</summary>
    public void ResetCoalescing()
    {
        _coalesce = false;
        _lastEditTime = 0;
    }

    private static bool IsSingleGrapheme(ReadOnlySpan<char> span) =>
        (span.Length == 1 && span[0] < 128) ||
        (!span.IsEmpty && StringInfo.GetNextTextElementLength(span) == span.Length);

    private void AppendUndo(ReadOnlySpan<char> chars)
    {
        if (chars.IsEmpty) return;
        EnsureUndo(chars.Length);
        chars.CopyTo(_undoChars.AsSpan(_undoTop));
        _undoTop += chars.Length;
    }

    private void EnsureUndo(int extra)
    {
        if (_undoTop + extra <= _undoChars.Length) return;

        Compact();
        if (_undoTop + extra <= _undoChars.Length) return;

        int doubled = _undoChars.Length == 0 ? InitialCharCapacity : _undoChars.Length * 2;
        int target = Math.Max(doubled, _undoTop + extra);
        Array.Resize(ref _undoChars, target);
    }

    private void Compact()
    {
        int top = 0;
        for (int i = 0; i < _editCount; i++)
        {
            ref Edit edit = ref _edits[i];
            if (edit.RemovedLength > 0 && edit.RemovedStart != top)
            {
                Array.Copy(_undoChars, edit.RemovedStart, _undoChars, top, edit.RemovedLength);
            }
            edit.RemovedStart = top;
            top += edit.RemovedLength;

            if (edit.InsertedLength > 0 && edit.InsertedStart != top)
            {
                Array.Copy(_undoChars, edit.InsertedStart, _undoChars, top, edit.InsertedLength);
            }
            edit.InsertedStart = top;
            top += edit.InsertedLength;
        }
        _undoTop = top;
    }

    private void DropOldest(int count, bool compact = false)
    {
        if (count <= 0) return;
        if (count >= _editCount)
        {
            _editCount = 0;
            _undoTop = 0;
            return;
        }

        Array.Copy(_edits, count, _edits, 0, _editCount - count);
        _editCount -= count;
        if (compact) Compact();
    }

    private void EnforceMemoryBudget()
    {
        if (_undoTop <= _maxUndoChars || _editCount <= 1) return;

        Compact();
        if (_undoTop <= _maxUndoChars || _editCount <= 1) return;

        int freed = 0;
        int drop = 0;
        int maxDrop = _editCount - 1; // always retain at least the most recent edit
        while (drop < maxDrop && (_undoTop - freed) > _maxUndoChars)
        {
            freed += _edits[drop].RemovedLength + _edits[drop].InsertedLength;
            drop++;
        }

        if (drop > 0)
        {
            DropOldest(drop, compact: true);
        }
    }
}
