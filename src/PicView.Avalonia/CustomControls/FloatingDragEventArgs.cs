using Avalonia;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// Where the pointer is while a Floating Tool Window is dragged by its background, in screen pixels, and whether
/// docking is suppressed by the held modifier.
/// </summary>
public sealed class FloatingDragEventArgs(PixelPoint pointer, bool suppressDock) : EventArgs
{
    public PixelPoint Pointer { get; } = pointer;
    public bool SuppressDock { get; } = suppressDock;
}
