using Microsoft.UI.Xaml;
using Xakpc.WinUI.CodeEditor.Core;

namespace Xakpc.WinUI.CodeEditor.Extensions;

/// <summary>
/// An interstitial XAML block anchored above or below a logical line (for file headers,
/// hunk separators, inline review threads, drafts, findings, or live comment composers).
/// </summary>
public sealed class ViewZone
{
    private static int _nextId;

    /// <summary>Creates a View Zone anchored to <paramref name="lineIndex"/>.</summary>
    /// <param name="anchor">Placement above or below <paramref name="lineIndex"/>.</param>
    /// <param name="lineIndex">Zero-based logical line index.</param>
    /// <param name="estimatedHeight">Initial height estimate in DIPs before first layout measurement.</param>
    /// <param name="createElement">Factory invoked lazily when the zone enters the viewport.</param>
    public ViewZone(
        ViewZoneAnchor anchor,
        int lineIndex,
        double estimatedHeight,
        Func<ViewZone, UIElement> createElement)
    {
        Id = Interlocked.Increment(ref _nextId);
        Anchor = anchor;
        LineIndex = Math.Max(0, lineIndex);
        Height = Math.Max(1, estimatedHeight);
        CreateElement = createElement ?? throw new ArgumentNullException(nameof(createElement));
    }

    /// <summary>Unique positive identifier for this View Zone.</summary>
    public int Id { get; }

    /// <summary>Whether the zone renders before or after its anchor line.</summary>
    public ViewZoneAnchor Anchor { get; }

    /// <summary>Zero-based logical line index this zone is anchored to.</summary>
    public int LineIndex { get; internal set; }

    /// <summary>Current height in DIPs tracked by the editor's height projection.</summary>
    public double Height { get; internal set; }

    /// <summary>
    /// When true, left-aligns the zone to the start of the code column (after the gutter).
    /// When false, spans the full viewport width including over the gutter.
    /// </summary>
    public bool AlignToCode { get; set; } = true;

    /// <summary>
    /// When true, keeps the realized <see cref="UIElement"/> instance cached while scrolled offscreen
    /// so user state (such as text typed in an inline composer) survives virtualization.
    /// </summary>
    public bool KeepAlive { get; set; }

    /// <summary>
    /// Position among zones with the same anchor and line. Lower values are nearer the top.
    /// Zones with equal values keep the order in which they were added.
    /// </summary>
    public int Order { get; init; }

    /// <summary>
    /// When true, the arrow keys and clicks can move the line cursor onto this zone in
    /// <see cref="EditorSelectionMode.LineCursor"/> mode.
    /// </summary>
    public bool IsCursorStop { get; init; }

    /// <summary>Optional host metadata associated with this View Zone.</summary>
    public object? Tag { get; set; }

    /// <summary>Factory creating the visual content when realized.</summary>
    public Func<ViewZone, UIElement> CreateElement { get; }

    internal UIElement? CachedElement { get; set; }
    internal bool HeightMeasured { get; set; }
}
