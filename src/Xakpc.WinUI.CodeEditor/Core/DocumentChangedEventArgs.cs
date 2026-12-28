namespace Xakpc.WinUI.CodeEditor.Core;

/// <summary>Describes a document mutation in logical line coordinates.</summary>
public sealed class DocumentChangedEventArgs : EventArgs
{
    /// <summary>Creates a change summary for a single edit or full document load.</summary>
    public DocumentChangedEventArgs(int firstLine, int oldEndLine, int lineDelta, bool isWholeDocumentLoad = false)
    {
        FirstLine = firstLine;
        OldEndLine = oldEndLine;
        LineDelta = lineDelta;
        IsWholeDocumentLoad = isWholeDocumentLoad;
    }

    /// <summary>First affected zero-based logical line index.</summary>
    public int FirstLine { get; }

    /// <summary>Last affected zero-based logical line index before the edit.</summary>
    public int OldEndLine { get; }

    /// <summary>Net change in total line count (positive for inserted lines, negative for deleted lines).</summary>
    public int LineDelta { get; }

    /// <summary>Last affected zero-based logical line index after the edit.</summary>
    public int NewEndLine => OldEndLine + LineDelta;

    /// <summary>True when the entire document was replaced via load.</summary>
    public bool IsWholeDocumentLoad { get; }
}
