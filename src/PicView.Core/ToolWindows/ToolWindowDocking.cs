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
    /// The room a docked tool takes from the image along the axis away from its edge: its remembered size, kept
    /// between <paramref name="minimum"/> and <paramref name="maximum"/>.
    /// </summary>
    public static double ReservedExtent(double extent, double minimum, double maximum)
    {
        return Math.Clamp(extent, minimum, Math.Max(minimum, maximum));
    }
}
