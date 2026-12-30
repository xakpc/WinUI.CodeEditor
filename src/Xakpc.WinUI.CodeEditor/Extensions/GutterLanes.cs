using Microsoft.UI.Xaml;
using Windows.UI;

namespace Xakpc.WinUI.CodeEditor.Extensions;

/// <summary>Supplies formatted line-number columns for a <see cref="LineNumberGutterLane"/>.</summary>
public interface ILineNumberProvider
{
    /// <summary>Number of line-number columns to reserve (1 for standard files, 2 for unified diffs).</summary>
    int ColumnCount { get; }

    /// <summary>Minimum character width reserved for each column.</summary>
    int MinDigits => 2;

    /// <summary>
    /// Returns the label for <paramref name="lineIndex"/> in <paramref name="columnIndex"/>,
    /// or <c>null</c>/empty to leave the cell blank.
    /// </summary>
    string? GetLineNumber(int lineIndex, int columnIndex);
}

/// <summary>Visual glyph marker rendered inside a <see cref="MarkerGutterLane"/>.</summary>
/// <param name="Glyph">Short glyph or symbol (for example ●, ✎, ◆).</param>
/// <param name="Color">Foreground color for the glyph.</param>
/// <param name="FontSize">Font size in DIPs. Defaults to 10.</param>
/// <param name="Tag">Optional host metadata passed back on click.</param>
public readonly record struct GutterMarker(
    string Glyph,
    Color Color,
    double FontSize = 10,
    object? Tag = null);

/// <summary>Event arguments raised when the user clicks a marker in a <see cref="MarkerGutterLane"/>.</summary>
public sealed class GutterMarkerClickedEventArgs : EventArgs
{
    /// <summary>Creates click arguments for a marker on <paramref name="lineIndex"/>.</summary>
    public GutterMarkerClickedEventArgs(int lineIndex, GutterMarker marker)
    {
        LineIndex = lineIndex;
        Marker = marker;
    }

    /// <summary>Zero-based logical line index that was clicked.</summary>
    public int LineIndex { get; }

    /// <summary>The marker displayed on the clicked line.</summary>
    public GutterMarker Marker { get; }
}

/// <summary>Identifies the rendering strategy for a gutter lane.</summary>
public enum GutterLaneKind : byte
{
    /// <summary>GPU-rendered line number column(s).</summary>
    LineNumbers = 0,
    /// <summary>GPU-rendered glyph markers with hit-testing.</summary>
    Markers = 1,
    /// <summary>Virtualized XAML widget overlay anchored to visible lines.</summary>
    Widgets = 2
}

/// <summary>Base type for composable fixed-left gutter lanes.</summary>
public abstract class GutterLane
{
    /// <summary>
    /// Fixed width in DIPs. For <see cref="LineNumberGutterLane"/>, values &lt;= 0 auto-size from line count and digits.
    /// </summary>
    public double Width { get; set; }

    /// <summary>Controls whether this lane participates in gutter layout and rendering.</summary>
    public bool IsVisible { get; set; } = true;

    /// <summary>
    /// When true, this lane overlays the preceding visible lane instead of reserving extra horizontal width
    /// (for example a hover "+" button that replaces a marker glyph on the hovered line).
    /// </summary>
    public bool OverlaysPreviousLane { get; set; }

    /// <summary>Rendering kind of this gutter lane.</summary>
    public abstract GutterLaneKind Kind { get; }
}

/// <summary>Gutter lane that renders one or more line-number columns via Win2D.</summary>
public sealed class LineNumberGutterLane : GutterLane
{
    /// <summary>Optional custom provider for non-sequential or dual-column diff line numbers.</summary>
    public ILineNumberProvider? Provider { get; set; }

    /// <summary>Gap between adjacent number columns in DIPs when <see cref="ILineNumberProvider.ColumnCount"/> &gt; 1.</summary>
    public double ColumnSpacing { get; set; } = 6;

    /// <summary>Left and right horizontal padding in DIPs.</summary>
    public double HorizontalPadding { get; set; } = 10;

    /// <inheritdoc/>
    public override GutterLaneKind Kind => GutterLaneKind.LineNumbers;
}

/// <summary>Gutter lane that draws lightweight GPU glyph markers and raises click notifications.</summary>
public sealed class MarkerGutterLane : GutterLane
{
    /// <summary>Creates a marker lane with the specified width in DIPs.</summary>
    public MarkerGutterLane(double width = 16)
    {
        Width = width;
    }

    /// <summary>Callback returning the marker for a logical line, or <c>null</c> for none.</summary>
    public Func<int, GutterMarker?>? MarkerProvider { get; set; }

    /// <summary>When true, hides the marker on the currently hovered line (pairs with an overlaid hover widget lane).</summary>
    public bool HideOnHoveredLine { get; set; }

    /// <summary>Raised when a user clicks a line that has a marker in this lane.</summary>
    public event EventHandler<GutterMarkerClickedEventArgs>? MarkerClicked;

    internal void RaiseMarkerClicked(int lineIndex, GutterMarker marker) =>
        MarkerClicked?.Invoke(this, new GutterMarkerClickedEventArgs(lineIndex, marker));

    /// <inheritdoc/>
    public override GutterLaneKind Kind => GutterLaneKind.Markers;
}

/// <summary>Gutter lane hosting pooled, virtualized WinUI XAML controls anchored to visible lines.</summary>
public sealed class WidgetGutterLane : GutterLane
{
    /// <summary>Creates a widget gutter lane with the specified width in DIPs.</summary>
    public WidgetGutterLane(double width = 56)
    {
        Width = width;
    }

    /// <summary>Fast predicate returning true when a logical line should show a widget.</summary>
    public Func<int, bool>? HasWidget { get; set; }

    /// <summary>
    /// Creates a pooled <see cref="UIElement"/> instance for this lane. A click on a widget keeps keyboard focus in
    /// the editor. Set <see cref="FrameworkElement.AllowFocusOnInteraction"/> to true on a widget that needs focus,
    /// such as a text box.
    /// </summary>
    public Func<UIElement>? CreateWidget { get; set; }

    /// <summary>Binds or updates a pooled <see cref="UIElement"/> for <c>lineIndex</c>.</summary>
    public Action<int, UIElement>? BindWidget { get; set; }

    /// <summary>
    /// When true, mounts at most one widget on the currently hovered logical line without allocating widgets
    /// for every visible line during scrolling.
    /// </summary>
    public bool ShowOnlyOnHover { get; set; }

    /// <summary>Maximum number of pooled XAML elements kept alive for this lane.</summary>
    public int MaxPooledWidgets { get; set; } = 64;

    /// <summary>Target height of each widget in DIPs (values &lt;= 0 use the editor row pitch).</summary>
    public double WidgetHeight { get; set; }

    /// <inheritdoc/>
    public override GutterLaneKind Kind => GutterLaneKind.Widgets;
}
