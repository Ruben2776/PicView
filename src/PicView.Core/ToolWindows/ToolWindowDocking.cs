namespace PicView.Core.ToolWindows;

/// <summary>
/// The edge of a Main Window a Docked Tool Window sits at.
/// </summary>
public enum ToolWindowEdge
{
    Left,
    Top,
    Right,
    Bottom
}

/// <summary>
/// The Tool Window State: a decorated window, an undecorated owned window, or a panel at an edge of its Main Window.
/// </summary>
public enum ToolWindowMode
{
    Windowed,
    Floating,
    Docked
}

/// <summary>
/// Decides which Tool Window State a tool opens in, which edges are free and what the space a docked tool takes is.
/// Pure, so it is tested without a window.
/// </summary>
public static class ToolWindowDocking
{
    /// <summary>
    /// The state a tool opens in. A tool remembered as Docked whose edge is taken opens Windowed, and its remembered
    /// state is left as it is.
    /// </summary>
    public static ToolWindowMode OpensAs(
        ToolWindowMode remembered,
        ToolWindowEdge? rememberedEdge,
        IReadOnlySet<ToolWindowEdge> takenEdges)
    {
        if (remembered is ToolWindowMode.Docked && rememberedEdge is { } edge && takenEdges.Contains(edge))
        {
            return ToolWindowMode.Windowed;
        }

        return remembered;
    }

    /// <summary>
    /// Whether a tool may dock to <paramref name="edge"/>. An edge holds one Tool Window, so a taken edge is refused,
    /// except for the edge the tool already sits at.
    /// </summary>
    public static bool CanDockTo(ToolWindowEdge edge, IReadOnlySet<ToolWindowEdge> takenEdges, ToolWindowEdge? currentEdge)
    {
        return currentEdge == edge || !takenEdges.Contains(edge);
    }

    /// <summary>
    /// The edge of a Main Window whose Dock Zone holds the point (<paramref name="x"/>, <paramref name="y"/>), or null
    /// when the point is outside the window or in no zone. A zone is a band of <paramref name="zoneDepth"/> along an
    /// edge. Taken edges are refused. When zones overlap, as in a corner, the nearest free edge wins.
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

        ToolWindowEdge? target = null;
        var targetDistance = double.MaxValue;
        foreach (var (edge, distance) in new[]
                 {
                     (ToolWindowEdge.Left, x),
                     (ToolWindowEdge.Top, y),
                     (ToolWindowEdge.Right, width - x),
                     (ToolWindowEdge.Bottom, height - y)
                 })
        {
            if (distance >= zoneDepth || distance >= targetDistance || !CanDockTo(edge, takenEdges, currentEdge))
            {
                continue;
            }

            target = edge;
            targetDistance = distance;
        }

        return target;
    }

    /// <summary>
    /// The room a docked tool takes from the image along the axis away from its edge: its remembered size, kept
    /// between <paramref name="minimum"/> and <paramref name="maximum"/>.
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
    /// The room a docked tool that cannot resize takes along the axis away from its edge, out of
    /// <paramref name="length"/> along that axis, with <paramref name="opposite"/> taken at the other edge.
    /// </summary>
    /// <param name="asked">The room the tool asks for with no limit.</param>
    /// <param name="least">The least room the tool fits in, as its most compact layout needs.</param>
    /// <param name="length">The Main Window's length along the axis; not finite in a window that follows its content,
    /// which leaves the tool what it asks for.</param>
    /// <param name="opposite">The room the tool at the opposite edge takes.</param>
    /// <param name="minimumContent">The room the image keeps, whatever the tool needs.</param>
    /// <param name="atSide">At the left or right, the tool takes no more than <see cref="ContentSizedSideShare"/> of the
    /// width, so it narrows with the window, but never less than <paramref name="least"/>.</param>
    public static double ContentSizedExtent(double asked, double least, double length, double opposite,
        double minimumContent, bool atSide)
    {
        if (!double.IsFinite(length))
        {
            return asked;
        }

        var extent = atSide ? Math.Min(asked, Math.Max(length * ContentSizedSideShare, least)) : asked;
        return Math.Min(extent, Math.Max(0, length - opposite - minimumContent));
    }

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
