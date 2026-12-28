using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Xakpc.WinUI.CodeEditor.Core;

/// <summary>
/// Plain-text document model for the editor: a list of '\n'-free lines plus caret/anchor.
/// Pure C# (no WinUI references) so edit operations stay unit-testable. Every mutation bumps
/// <see cref="Version"/>; the rendering layer additionally relies on line string references
/// changing on edit for per-slot cache invalidation (strings are immutable, so any edited
/// line is a fresh reference).
///
/// Invariants: at least one line always exists (an empty document is [""]); lines never
/// contain '\n' or '\r'; flat offsets count each break once.
/// </summary>
public sealed class EditorDocument
{
    private const int BlockShift = 6;
    private const int BlockSize = 1 << BlockShift; // 64 lines per block

    private readonly List<string> _lines = [string.Empty];
    private int _maxLineLength;
    private bool _maxLineLengthDirty = true;

    // 1-indexed Fenwick tree over 64-line block weights (sum of line.Length + 1 per block).
    private int[] _blockBit = [];
    private int _blockCount;
    private int _bitHighBit;
    private int _totalChars = 1;
    private bool _offsetIndexDirty = true;

    /// <summary>Line separator to use for export.</summary>
    public LineEnding LineEnding { get; set; }

    /// <summary>Gets the style of the first LF, defaulting to LF for a single line.</summary>
    public static LineEnding DetectLineEnding(string text)
    {
        int i = text.IndexOf('\n');
        return i > 0 && text[i - 1] == '\r' ? LineEnding.CrLf : LineEnding.Lf;
    }

    /// <summary>Immutable strings without line separators.</summary>
    public IReadOnlyList<string> Lines => _lines;
    /// <summary>Number of logical lines.</summary>
    public int LineCount => _lines.Count;

    /// <summary>Bumped on every text mutation. Not bumped by caret/anchor moves.</summary>
    public int Version { get; private set; }

    // ─── Caret & selection ───────────────────────────────────────────────────
    // Selection is the [min, max] of Caret and Anchor; Caret == Anchor means no selection.

    /// <summary>Active selection endpoint.</summary>
    public TextPosition Caret { get; set; }
    /// <summary>Fixed selection endpoint.</summary>
    public TextPosition Anchor { get; set; }

    /// <summary>True for a nonempty selection.</summary>
    public bool HasSelection => Caret != Anchor;
    /// <summary>Earlier endpoint.</summary>
    public TextPosition SelectionStart => Caret <= Anchor ? Caret : Anchor;
    /// <summary>Later endpoint.</summary>
    public TextPosition SelectionEnd => Caret <= Anchor ? Anchor : Caret;

    /// <summary>Moves the anchor to the caret.</summary>
    public void CollapseSelection() => Anchor = Caret;

    /// <summary>Selects the complete document.</summary>
    public void SelectAll()
    {
        Anchor = new TextPosition(0, 0);
        Caret = EndPosition();
    }

    /// <summary>Returns the last insertion point.</summary>
    public TextPosition EndPosition() => new(_lines.Count - 1, _lines[^1].Length);

    /// <summary>Longest raw line length (chars) — used for horizontal content sizing.</summary>
    public int MaxLineLength
    {
        get
        {
            if (_maxLineLengthDirty)
            {
                int max = 0;
                foreach (var l in _lines)
                {
                    if (l.Length > max) max = l.Length;
                }
                _maxLineLength = max;
                _maxLineLengthDirty = false;
            }
            return _maxLineLength;
        }
    }

    // ─── Whole-document access ───────────────────────────────────────────────

    /// <summary>Converts any incoming text to the document's '\n'-only line-break model.</summary>
    public static string Normalize(string text)
        => text.Contains('\r') ? text.Replace("\r\n", "\n").Replace('\r', '\n') : text;

    /// <summary>Replaces the whole document and resets caret/anchor to the origin.</summary>
    public void SetText(string text)
    {
        LineEnding = DetectLineEnding(text);
        text = Normalize(text);
        _lines.Clear();
        int maxLen = 0;
        if (string.IsNullOrEmpty(text))
        {
            _lines.Add(string.Empty);
        }
        else
        {
            int start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n')
                {
                    string seg = text[start..i];
                    _lines.Add(seg);
                    if (seg.Length > maxLen) maxLen = seg.Length;
                    start = i + 1;
                }
            }
            string last = text[start..];
            _lines.Add(last);
            if (last.Length > maxLen) maxLen = last.Length;
        }

        Caret = default;
        Anchor = default;
        Version++;
        _maxLineLength = maxLen;
        _maxLineLengthDirty = false;
        _offsetIndexDirty = true;
    }

    /// <summary>Exports the buffer with the detected or requested separators.</summary>
    public string GetText(LineEnding? lineEnding = null) =>
        _lines.Count == 1 ? _lines[0] : string.Join((lineEnding ?? LineEnding) == LineEnding.CrLf ? "\r\n" : "\n", _lines);

    /// <summary>Exports the buffer in the offset format used by undo.</summary>
    public string GetTextNormalized() => GetText(LineEnding.Lf);

    /// <summary>Counts UTF-16 units including one per line break.</summary>
    public int TextLength()
    {
        EnsureOffsetIndex();
        return _totalChars - 1;
    }

    /// <summary>Returns the ordered range with LF separators.</summary>
    public string GetTextInRange(TextPosition start, TextPosition end)
    {
        start = Clamp(start);
        end = Clamp(end);
        if (start > end) (start, end) = (end, start);
        if (start == end) return string.Empty;

        if (start.Line == end.Line)
        {
            return _lines[start.Line][start.Col..end.Col];
        }

        var sb = new StringBuilder();
        sb.Append(_lines[start.Line][start.Col..]);
        for (int i = start.Line + 1; i < end.Line; i++)
        {
            sb.Append('\n');
            sb.Append(_lines[i]);
        }
        sb.Append('\n');
        sb.Append(_lines[end.Line][..end.Col]);
        return sb.ToString();
    }

    /// <summary>Returns selected text with LF separators.</summary>
    public string GetSelectedText() => GetTextInRange(SelectionStart, SelectionEnd);

    // ─── Edits ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Inserts pre-normalized text ('\n' breaks only) at <paramref name="pos"/> and returns
    /// the position immediately after the inserted text.
    /// </summary>
    public TextPosition InsertText(TextPosition pos, string text)
    {
        pos = Clamp(pos);
        if (text.Length == 0) return pos;

        string line = _lines[pos.Line];
        int oldLen = line.Length;
        text = Normalize(text);

        int firstBreak = text.IndexOf('\n');
        int newMax;
        TextPosition end;
        if (firstBreak < 0)
        {
            string updated = line.Insert(pos.Col, text);
            _lines[pos.Line] = updated;
            newMax = updated.Length;
            end = new TextPosition(pos.Line, pos.Col + text.Length);
            UpdateSingleLineLength(pos.Line, updated.Length - oldLen);
        }
        else
        {
            var parts = text.Split('\n');
            string firstLine = line[..pos.Col] + parts[0];
            _lines[pos.Line] = firstLine;
            newMax = firstLine.Length;

            var inserted = new string[parts.Length - 1];
            for (int i = 1; i < parts.Length - 1; i++)
            {
                inserted[i - 1] = parts[i];
                if (parts[i].Length > newMax) newMax = parts[i].Length;
            }
            string lastLine = parts[^1] + line[pos.Col..];
            inserted[^1] = lastLine;
            if (lastLine.Length > newMax) newMax = lastLine.Length;

            _lines.InsertRange(pos.Line + 1, inserted);
            end = new TextPosition(pos.Line + parts.Length - 1, parts[^1].Length);
            _offsetIndexDirty = true;
        }

        Version++;
        UpdateMaxLineLength(oldLen, newMax);
        return end;
    }

    /// <summary>Deletes the ordered half-open range.</summary>
    public void DeleteRange(TextPosition start, TextPosition end)
    {
        start = Clamp(start);
        end = Clamp(end);
        if (start > end) (start, end) = (end, start);
        if (start == end) return;

        int oldMax = 0;
        if (!_maxLineLengthDirty)
        {
            for (int i = start.Line; i <= end.Line; i++)
            {
                int len = _lines[i].Length;
                if (len > oldMax) oldMax = len;
            }
        }

        int oldStartLen = _lines[start.Line].Length;
        string merged = string.Concat(_lines[start.Line].AsSpan(0, start.Col), _lines[end.Line].AsSpan(end.Col));
        _lines[start.Line] = merged;
        if (end.Line > start.Line)
        {
            _lines.RemoveRange(start.Line + 1, end.Line - start.Line);
            _offsetIndexDirty = true;
        }
        else
        {
            UpdateSingleLineLength(start.Line, merged.Length - oldStartLen);
        }

        Version++;
        UpdateMaxLineLength(oldMax, merged.Length);
    }

    /// <summary>
    /// Applies a flat-offset delta (delete <paramref name="removeLength"/> chars at
    /// <paramref name="offset"/>, then insert <paramref name="insertText"/>). Used by undo/redo
    /// so restoring an edit only mutates the affected lines instead of rebuilding the document.
    /// </summary>
    public void ApplyDelta(int offset, int removeLength, string insertText)
    {
        var start = PositionAt(offset);
        if (removeLength > 0)
        {
            var end = PositionAt(offset + removeLength);
            DeleteRange(start, end);
        }
        if (insertText.Length > 0)
        {
            InsertText(start, insertText);
        }
    }

    private void UpdateMaxLineLength(int affectedOldMax, int affectedNewMax)
    {
        if (_maxLineLengthDirty) return;

        if (affectedNewMax >= _maxLineLength)
        {
            _maxLineLength = affectedNewMax;
        }
        else if (affectedOldMax >= _maxLineLength)
        {
            _maxLineLengthDirty = true;
        }
    }

    /// <summary>
    /// Replaces the current selection (or inserts at the caret when none) with pre-normalized
    /// text, collapsing the selection to just after the insert. The single mutation path used
    /// by typing, paste, Enter, and Tab.
    /// </summary>
    public void ReplaceSelection(string text)
    {
        var start = SelectionStart;
        if (HasSelection) DeleteRange(start, SelectionEnd);
        Caret = InsertText(start, text);
        Anchor = Caret;
    }

    // ─── Position math ───────────────────────────────────────────────────────

    /// <summary>Clamps a position to the document bounds.</summary>
    public TextPosition Clamp(TextPosition pos)
    {
        int line = Math.Clamp(pos.Line, 0, _lines.Count - 1);
        int col = Math.Clamp(pos.Col, 0, _lines[line].Length);
        return new TextPosition(line, col);
    }

    /// <summary>Document character offset of a position ('\n' counts as one char).</summary>
    public int OffsetOf(TextPosition pos)
    {
        pos = Clamp(pos);
        if (pos.Line == 0) return pos.Col;

        EnsureOffsetIndex();
        int block = pos.Line >> BlockShift;
        int offset = 0;
        for (int i = block; i > 0; i -= i & -i)
        {
            offset += _blockBit[i];
        }

        int line = block << BlockShift;
        for (; line < pos.Line; line++)
        {
            offset += _lines[line].Length + 1;
        }
        return offset + pos.Col;
    }

    /// <summary>Maps an LF-based offset to a position.</summary>
    public TextPosition PositionAt(int offset)
    {
        if (offset <= 0) return default;

        EnsureOffsetIndex();
        if (offset >= _totalChars - 1) return EndPosition();

        int block = 0;
        int sum = 0;
        for (int step = _bitHighBit; step > 0; step >>= 1)
        {
            int next = block + step;
            if (next < _blockCount && sum + _blockBit[next] <= offset)
            {
                block = next;
                sum += _blockBit[next];
            }
        }

        int rem = offset - sum;
        int line = block << BlockShift;
        int limit = Math.Min(_lines.Count, line + BlockSize);
        for (; line < limit; line++)
        {
            int len = _lines[line].Length;
            if (rem <= len) return new TextPosition(line, rem);
            rem -= len + 1;
        }
        return EndPosition();
    }

    private void UpdateSingleLineLength(int line, int delta)
    {
        if (delta == 0 || _offsetIndexDirty) return;
        _totalChars += delta;
        int n = _blockCount;
        for (int i = (line >> BlockShift) + 1; i <= n; i += i & -i)
        {
            _blockBit[i] += delta;
        }
    }

    private void EnsureOffsetIndex()
    {
        if (!_offsetIndexDirty) return;

        int lineCount = _lines.Count;
        int blocks = (lineCount + BlockSize - 1) >> BlockShift;
        if (_blockBit.Length < blocks + 1)
        {
            _blockBit = new int[blocks + 1];
        }

        int total = 0;
        int line = 0;
        for (int b = 1; b <= blocks; b++)
        {
            int blockEnd = Math.Min(lineCount, line + BlockSize);
            int sum = 0;
            for (; line < blockEnd; line++)
            {
                sum += _lines[line].Length + 1;
            }
            _blockBit[b] = sum;
            total += sum;
        }

        // O(B) Fenwick tree construction from block sums.
        for (int i = 1; i <= blocks; i++)
        {
            int parent = i + (i & -i);
            if (parent <= blocks)
            {
                _blockBit[parent] += _blockBit[i];
            }
        }

        _blockCount = blocks;
        _bitHighBit = blocks > 0 ? 1 << BitOperations.Log2((uint)blocks) : 0;
        _totalChars = total;
        _offsetIndexDirty = false;
    }
}

/// <summary>Line separator used for text export and the clipboard.</summary>
public enum LineEnding : byte
{
    /// <summary>Line feed.</summary>
    Lf,
    /// <summary>Carriage return and line feed.</summary>
    CrLf
}
