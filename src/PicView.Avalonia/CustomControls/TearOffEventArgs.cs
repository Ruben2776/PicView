using Avalonia;
using Avalonia.Controls;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A Docked Tool Window's view that a drag on its Drag Handle tears off, with the pointer's screen position and the
/// grabbed point as a proportion of the tool's size, along each axis.
/// </summary>
public sealed class TearOffEventArgs(Control view, PixelPoint pointer, double fractionX, double fractionY) : EventArgs
{
    public Control View { get; } = view;
    public PixelPoint Pointer { get; } = pointer;
    public double FractionX { get; } = fractionX;
    public double FractionY { get; } = fractionY;
}
