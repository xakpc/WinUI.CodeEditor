using System.Diagnostics;
using System.Text;
using Windows.ApplicationModel.DataTransfer;
using Xakpc.WinUI.CodeEditor.Core;
using Xakpc.WinUI.CodeEditor.Extensions;

namespace Xakpc.WinUI.CodeEditor.Controls;

public sealed partial class CodeEditorControl
{
    /// <summary>Reverses the most recent user edit and restores the previous selection.</summary>
    public void Undo()
    {
        if (CanUndo) Restore(_history.Undo()!.Value);
    }

    /// <summary>Reapplies a previously undone edit.</summary>
    public void Redo()
    {
        if (CanRedo) Restore(_history.Redo()!.Value);
    }

    private void Restore(EditDelta delta)
    {
        long timestamp = Stopwatch.GetTimestamp();
        int count = LineCount;
        var start = _doc.PositionAt(delta.Offset);
        var end = delta.RemoveLength == 0 ? start : _doc.PositionAt(delta.Offset + delta.RemoveLength);
        UpdateWidths(start.Line, end.Line, false, remove: true);
        if (delta.RemoveLength > 0) _doc.DeleteRange(start, end);
        if (delta.InsertText.Length > 0) _doc.InsertText(start, delta.InsertText);
        var caret = _doc.PositionAt(delta.Caret);
        _doc.Caret = caret;
        _doc.Anchor = delta.Anchor == delta.Caret ? caret : _doc.PositionAt(delta.Anchor);
        CommitEdit(start.Line, end.Line, LineCount - count, timestamp);
    }

    /// <summary>Selects the entire document.</summary>
    public void SelectAll() => Select(default, _doc.EndPosition());

    private TextPosition AfterLine(int line) => line + 1 < LineCount ? new(line + 1, 0) : _doc.EndPosition();

    /// <summary>Copies the active selection (or the current line when nothing is selected) to the clipboard.</summary>
    public void Copy() => Copy(cut: false);

    /// <summary>Cuts the active selection (or the current line when nothing is selected) to the clipboard.</summary>
    public void Cut() => Copy(cut: true);

    /// <summary>Pastes plain text from the clipboard at the current selection, raising <see cref="BeforePaste"/> first.</summary>
    public void Paste() => PasteAsync();

    internal static bool HasClipboardText()
    {
        try
        {
            var data = Clipboard.GetContent();
            return data.Contains(StandardDataFormats.Text);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            return false;
        }
    }

    private void Copy(bool cut)
    {
        if (IsInputLocked || (cut && IsReadOnly)) return;
        var start = SelectionStart;
        var end = SelectionEnd;
        string text;
        if (HasSelection) text = _doc.GetSelectedText();
        else
        {
            int line = start.Line;
            text = _doc.Lines[line] + "\n";
            start = new(line, 0);
            end = AfterLine(line);
            if (line == LineCount - 1 && line > 0) start = new(line - 1, _doc.Lines[line - 1].Length);
        }
        try
        {
            var data = new DataPackage();
            data.SetText(LineEnding == LineEnding.CrLf ? text.Replace("\n", "\r\n") : text);
            Clipboard.SetContent(data);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            return;
        }
        if (cut) ApplyUserRangeEdit(start, end, "", true);
    }

    private async void PasteAsync()
    {
        if (IsReadOnly || IsInputLocked) return;
        int version = _doc.Version;
        var anchor = _doc.Anchor;
        var caret = _doc.Caret;
        try
        {
            var data = Clipboard.GetContent();
            if (!data.Contains(StandardDataFormats.Text)) return;
            string text = await data.GetTextAsync().AsTask();
            if (!IsLoaded || IsReadOnly || IsInputLocked || version != _doc.Version || anchor != _doc.Anchor || caret != _doc.Caret)
                return;

            if (BeforePaste is not null)
            {
                var pasteArgs = new BeforePasteEventArgs(text);
                BeforePaste.Invoke(this, pasteArgs);
                if (pasteArgs.Cancel) return;
                text = pasteArgs.Text ?? string.Empty;
            }

            if (text.Length > 0) Insert(text);
        }
        catch (Exception ex) { Debug.WriteLine(ex); }
    }

    private void NewLine()
    {
        if (IsReadOnly || IsInputLocked) return;
        var pos = SelectionStart;
        string line = _doc.Lines[pos.Line];
        int indent = 0;
        while (indent < pos.Col && line[indent] is ' ' or '\t') indent++;
        Insert("\n" + line[..indent]);
    }

    internal void Indent(bool remove)
    {
        if (IsReadOnly || IsInputLocked) return;
        int size = TabSize;
        if (!remove && SelectionStart.Line == SelectionEnd.Line)
        {
            Insert(InsertSpaces ? new string(' ', size - Visual(SelectionStart) % size) : "\t");
            return;
        }

        int first = SelectionStart.Line;
        int last = SelectionEnd.Line;
        if (last > first && SelectionEnd.Col == 0) last--;
        string indent = InsertSpaces ? new string(' ', size) : "\t";
        var anchor = _doc.Anchor;
        var caret = _doc.Caret;
        var builder = new StringBuilder();
        bool changed = false;
        for (int i = first; i <= last; i++)
        {
            string line = _doc.Lines[i];
            if (i != first) builder.Append('\n');
            int shift;
            if (remove)
            {
                int count = 0;
                if (line.StartsWith('\t')) count = 1;
                else while (count < size && count < line.Length && line[count] == ' ') count++;
                shift = -count;
                builder.Append(line.AsSpan(count));
            }
            else
            {
                shift = indent.Length;
                builder.Append(indent).Append(line);
            }
            changed |= shift != 0;
            if (i == anchor.Line) anchor = new(i, Math.Max(0, anchor.Col + shift));
            if (i == caret.Line) caret = new(i, Math.Max(0, caret.Col + shift));
        }
        if (changed)
            ApplyUserRangeEdit(new(first, 0), new(last, _doc.Lines[last].Length), builder.ToString(), true, anchor, caret);
    }

    internal void Delete(bool back, bool word)
    {
        if (IsReadOnly || IsInputLocked) return;
        if (HasSelection) Insert("");
        else
        {
            var pos = _doc.Caret;
            var other = Step(back, word, backspace: true);
            ApplyUserRangeEdit(back ? other : pos, back ? pos : other, "", word || pos.Line != other.Line);
        }
    }
}
