using System.Runtime.InteropServices;

namespace PicView.Core.ToolWindows;

/// <summary>
/// The side of a Main Window a Docked Tool Window sits at.
/// </summary>
public enum ToolWindowEdge
{
    Left,
    Right
}

/// <summary>
/// The Tool Window State: a decorated window, an undecorated owned window, or a panel at a side of its Main Window.
/// </summary>
public enum ToolWindowMode
{
    Windowed,
    Floating,
    Docked
}

/// <summary>
/// The Tool Window State together with the side a Docked tool is at, as one value a menu can offer.
/// </summary>
public enum ToolWindowState
{
    Windowed,
    Floating,
    DockedLeft,
    DockedRight
}

/// <summary>
/// The width of a Docked tool that has no splitter and gives up its width before the image does: it takes
/// <see cref="Preferred"/> while the Main Window has room, and narrows with the window down to <see cref="Minimum"/>.
/// Beside an AutoFit window it takes the screen's Unused Space instead, up to <see cref="AutoFitMaximum"/>. All are
/// the view's own width, without the dock's lines.
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct DockedWidth(double Preferred, double Minimum,
    double AutoFitMaximum = double.PositiveInfinity);

/// <summary>
/// Decides which Tool Window State a tool opens in, which edges are free and what the space a docked tool takes is.
/// Pure, so it is tested without a window.
/// </summary>
public static class ToolWindowDocking
{
    /// <summary>
    /// The <see cref="ToolWindowState"/> of a tool in <paramref name="mode"/>; <paramref name="edge"/> counts only
    /// when it is Docked.
    /// </summary>
    public static ToolWindowState StateOf(ToolWindowMode mode, ToolWindowEdge edge) => mode switch
    {
        ToolWindowMode.Floating => ToolWindowState.Floating,
        ToolWindowMode.Docked => edge is ToolWindowEdge.Left ? ToolWindowState.DockedLeft : ToolWindowState.DockedRight,
        _ => ToolWindowState.Windowed
    };

    /// <summary>
    /// The mode of <paramref name="state"/>, and its side when it is Docked.
    /// </summary>
    public static (ToolWindowMode Mode, ToolWindowEdge? Edge) ModeOf(ToolWindowState state) => state switch
    {
        ToolWindowState.Floating => (ToolWindowMode.Floating, null),
        ToolWindowState.DockedLeft => (ToolWindowMode.Docked, ToolWindowEdge.Left),
        ToolWindowState.DockedRight => (ToolWindowMode.Docked, ToolWindowEdge.Right),
        _ => (ToolWindowMode.Windowed, null)
    };

    /// <summary>
    /// The state a tool opens in. A tool remembered as Docked whose side is taken opens Windowed, and its remembered
    /// state is left as it is.
    /// </summary>
    /// <param name="edge">The side it would dock to.</param>
    public static ToolWindowMode OpensAs(ToolWindowMode remembered, ToolWindowEdge edge,
        IReadOnlySet<ToolWindowEdge> takenEdges)
    {
        return remembered is ToolWindowMode.Docked && takenEdges.Contains(edge) ? ToolWindowMode.Windowed : remembered;
    }

    /// <summary>
    /// Whether a tool may dock to <paramref name="edge"/>. A side holds one Tool Window, so a taken side is refused,
    /// except for the side the tool already sits at.
    /// </summary>
    public static bool CanDockTo(ToolWindowEdge edge, IReadOnlySet<ToolWindowEdge> takenEdges, ToolWindowEdge? currentEdge)
    {
        return currentEdge == edge || !takenEdges.Contains(edge);
    }

    /// <summary>
    /// The side of a Main Window whose Dock Zone holds the point (<paramref name="x"/>, <paramref name="y"/>), or null
    /// when the point is outside the window or in no zone. A zone is a band of <paramref name="zoneDepth"/> along a
    /// side, the whole height of the window. Taken sides are refused, and where both zones hold the point the nearer
    /// free side wins.
    /// </summary>
    public static ToolWindowEdge? DockTargetAt(
        double x,
        double y,
        double width,
        double height,
        double zoneDepth,
        IReadOnlySet<ToolWindowEdge> takenEdges,
        ToolWindowEdge? currentEdge)
    {
        if (x < 0 || y < 0 || x > width || y > height)
        {
            return null;
        }

        // The nearer free side, where a window narrower than two zones puts the point in both
        var left = x < zoneDepth && CanDockTo(ToolWindowEdge.Left, takenEdges, currentEdge);
        var right = width - x < zoneDepth && CanDockTo(ToolWindowEdge.Right, takenEdges, currentEdge);
        return (left, right) switch
        {
            (true, true) => x <= width - x ? ToolWindowEdge.Left : ToolWindowEdge.Right,
            (true, false) => ToolWindowEdge.Left,
            (false, true) => ToolWindowEdge.Right,
            _ => null
        };
    }

    /// <summary>
    /// The width a docked tool takes from the image: its remembered size, kept between <paramref name="minimum"/> and
    /// <paramref name="maximum"/>.
    /// </summary>
    public static double ReservedExtent(double extent, double minimum, double maximum)
    {
        return Math.Clamp(extent, minimum, Math.Max(minimum, maximum));
    }

    /// <summary>
    /// The most of the Main Window's width a tool that cannot resize takes at a side, so it narrows with the window
    /// and its view can switch to a layout that fits.
    /// </summary>
    public const double ContentSizedSideShare = 0.35;

    /// <summary>
    /// The width a docked tool that cannot resize takes, out of the Main Window's <paramref name="width"/>, with
    /// <paramref name="opposite"/> taken at the other side. It takes no more than <see cref="ContentSizedSideShare"/>
    /// of the width, so it narrows with the window, but never less than <paramref name="least"/>.
    /// </summary>
    /// <param name="asked">The width the tool asks for with no limit.</param>
    /// <param name="least">The least width the tool fits in, as its most compact layout needs.</param>
    /// <param name="width">The Main Window's width; not finite in a window that follows its content, which leaves the
    /// tool what it asks for.</param>
    /// <param name="opposite">The width the tool at the other side takes.</param>
    /// <param name="minimumContent">The width the image keeps, whatever the tool needs.</param>
    public static double ContentSizedExtent(double asked, double least, double width, double opposite,
        double minimumContent)
    {
        if (!double.IsFinite(width))
        {
            return asked;
        }

        var extent = Math.Min(asked, Math.Max(width * ContentSizedSideShare, least));
        return Math.Min(extent, Math.Max(0, width - opposite - minimumContent));
    }

    /// <summary>
    /// The width a docked tool with a <see cref="DockedWidth"/> takes as the Main Window's width changes from
    /// <paramref name="previousWidth"/> to <paramref name="width"/>. The tool takes the change first: it narrows down to
    /// <paramref name="minimum"/> before the image gives up any width, and grows back to <paramref name="preferred"/>
    /// before the image gains any. The image keeps <paramref name="minimumContent"/> whatever the tool needs.
    /// </summary>
    /// <param name="current">The width the tool takes now; not positive when it has none yet, which starts it at
    /// <paramref name="preferred"/>.</param>
    /// <param name="previousWidth">The Main Window's width when <paramref name="current"/> was worked out; not finite
    /// when it was not known.</param>
    /// <param name="width">The Main Window's width; not finite in a window that follows its content, which leaves the
    /// tool <paramref name="preferred"/>.</param>
    /// <param name="opposite">The width the tool at the other side takes.</param>
    public static double ShrinkFirstExtent(double current, double previousWidth, double width, double preferred,
        double minimum, double opposite, double minimumContent)
    {
        var most = Math.Max(minimum, preferred);
        if (!double.IsFinite(width))
        {
            return most;
        }

        var extent = current > 0 && double.IsFinite(previousWidth) ? current + (width - previousWidth) : most;
        extent = Math.Clamp(extent, minimum, most);
        return Math.Min(extent, Math.Max(0, width - opposite - minimumContent));
    }

    /// <summary>
    /// The width a docked tool with a <see cref="DockedWidth"/> takes from the Unused Space: what the Main Window has
    /// beyond the width the content uses to show its image. The tool takes all of it, but never less than
    /// <paramref name="minimum"/>, and the image keeps <paramref name="minimumContent"/> whatever the tool needs.
    /// </summary>
    /// <param name="width">The Main Window's width.</param>
    /// <param name="used">The width the content uses to show its image when its width is not limited.</param>
    /// <param name="opposite">The width the tool at the other side takes.</param>
    public static double UnusedSpaceExtent(double width, double used, double minimum, double opposite,
        double minimumContent)
    {
        var extent = Math.Max(minimum, width - opposite - used);
        return Math.Min(extent, Math.Max(0, width - opposite - minimumContent));
    }

    /// <summary>
    /// The width a docked tool with a <see cref="DockedWidth"/> takes beside an AutoFit window: the screen's Unused
    /// Space, what the work area has beyond the window AutoFit would size without the tool, between
    /// <paramref name="minimum"/> and <paramref name="maximum"/>. The window grows by it, so a tool with room on the
    /// screen stays wide whatever image is shown.
    /// </summary>
    public static double UnusedScreenExtent(double unusedScreen, double minimum, double maximum) =>
        Math.Clamp(unusedScreen, minimum, Math.Max(minimum, maximum));

    /// <summary>
    /// Whether a drag from its press has moved far enough, in pixels, to tear a Docked Tool Window off its edge.
    /// A move of exactly <paramref name="threshold"/> counts.
    /// </summary>
    public static bool TearsOff(double dx, double dy, double threshold)
    {
        return Math.Sqrt(dx * dx + dy * dy) >= threshold;
    }

    /// <summary>
    /// The offset along an axis of length <paramref name="length"/> at the proportion <paramref name="fraction"/>,
    /// kept between the start and the end of that axis. Used to keep the grabbed point under the pointer when a window
    /// of another size takes its place.
    /// </summary>
    public static double GrabOffset(double fraction, double length)
    {
        return Math.Clamp(fraction, 0, 1) * Math.Max(0, length);
    }
}
