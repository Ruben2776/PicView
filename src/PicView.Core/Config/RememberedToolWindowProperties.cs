using PicView.Core.ToolWindows;

namespace PicView.Core.Config;

/// <summary>
/// What a Tool Window with a Tool Window State remembers beside its bounds.
/// </summary>
public interface IToolWindowProperties : IWindowProperties
{
    /// <summary>
    /// The Tool Window State the tool opens in.
    /// </summary>
    public ToolWindowMode State { get; set; }

    /// <summary>
    /// The edge the tool docks to while <see cref="State"/> is Docked.
    /// </summary>
    public ToolWindowEdge? DockEdge { get; set; }

    /// <summary>
    /// The room the tool takes when Docked, along the axis away from its edge, or null before it was ever sized.
    /// </summary>
    public double? DockedSize { get; set; }
}

/// <summary>
/// What every remembered Tool Window with a Tool Window State saves. A config written before the state existed has
/// none of its fields, and reads as Windowed.
/// </summary>
public class RememberedToolWindowProperties : RememberedWindowProperties, IToolWindowProperties
{
    public ToolWindowMode State { get; set; }
    public ToolWindowEdge? DockEdge { get; set; }
    public double? DockedSize { get; set; }
}
