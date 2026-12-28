using Windows.UI;
using Xakpc.WinUI.CodeEditor.Core;

namespace Xakpc.WinUI.CodeEditor.Extensions;

/// <summary>Visual style for an inline text range decoration.</summary>
public enum DecorationKind : byte
{
    /// <summary>Filled background rectangle drawn behind text.</summary>
    Highlight = 0,
    /// <summary>Solid underline drawn below text.</summary>
    Underline = 1,
    /// <summary>Wavy diagnostic squiggle drawn below text.</summary>
    Squiggle = 2,
    /// <summary>Overrides foreground color for the decorated range.</summary>
    Foreground = 3
}

/// <summary>Per-line visual decoration supporting background tints, gutter-only tints, and a left accent stripe.</summary>
/// <param name="Background">Optional full-row background tint across the text viewport (and gutter unless <paramref name="GutterBackground"/> is set).</param>
/// <param name="GutterBackground">Optional gutter-only background tint (useful for added/deleted files without tinting the whole code area).</param>
/// <param name="AccentBar">Optional vertical accent stripe drawn along the left edge of the line.</param>
/// <param name="AccentBarWidth">Width of the left accent stripe in DIPs. Defaults to 2.</param>
public readonly record struct LineDecoration(
    Color? Background = null,
    Color? GutterBackground = null,
    Color? AccentBar = null,
    double AccentBarWidth = 2);

/// <summary>Read-only range decoration applied at render time without mutating document text or undo history.</summary>
/// <param name="Start">Inclusive UTF-16 start position.</param>
/// <param name="End">Exclusive UTF-16 end position.</param>
/// <param name="Kind">Visual rendering kind.</param>
/// <param name="Color">Decoration color.</param>
public readonly record struct RangeDecoration(
    TextPosition Start,
    TextPosition End,
    DecorationKind Kind,
    Color Color);
