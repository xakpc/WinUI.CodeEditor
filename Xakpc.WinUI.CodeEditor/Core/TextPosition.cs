using System;

namespace Xakpc.WinUI.CodeEditor.Core;

/// <summary>A caret position in the editor document: zero-based line index and column (UTF-16 chars).</summary>
public readonly record struct TextPosition(int Line, int Col) : IComparable<TextPosition>
{
    /// <inheritdoc/>
    public int CompareTo(TextPosition other)
        => Line != other.Line ? Line.CompareTo(other.Line) : Col.CompareTo(other.Col);

    /// <summary>Compares positions in document order.</summary>
    public static bool operator <(TextPosition a, TextPosition b) => a.CompareTo(b) < 0;
    /// <summary>Compares positions in document order.</summary>
    public static bool operator >(TextPosition a, TextPosition b) => a.CompareTo(b) > 0;
    /// <summary>Compares positions in document order.</summary>
    public static bool operator <=(TextPosition a, TextPosition b) => a.CompareTo(b) <= 0;
    /// <summary>Compares positions in document order.</summary>
    public static bool operator >=(TextPosition a, TextPosition b) => a.CompareTo(b) >= 0;
}
