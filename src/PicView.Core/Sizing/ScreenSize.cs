using System.Runtime.InteropServices;

namespace PicView.Core.Sizing;

/// <summary>
/// The screen a window is on, in device-independent pixels: its whole area, the work area the taskbar, dock and menu
/// bar leave free, and its scaling, which turns these into the pixels windows are positioned in.
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct ScreenSize
{
    /// <summary>
    /// Gets the width of the screen's working area in device-independent pixels.
    /// </summary>
    public double WorkingAreaWidth { get; init; }
    
    /// <summary>
    /// Gets the height of the screen's working area in device-independent pixels.
    /// </summary>
    public double WorkingAreaHeight { get; init; }

    /// <summary>
    /// Gets the width of the screen in device-independent pixels.
    /// </summary>
    public double Width { get; init; }

    /// <summary>
    /// Gets the height of the screen in device-independent pixels.
    /// </summary>
    public double Height { get; init; }

    /// <summary>
    /// Gets the horizontal position of the screen's bounds in device-independent pixels.
    /// </summary>
    public double X { get; init; }

    /// <summary>
    /// Gets the vertical position of the screen's bounds in device-independent pixels.
    /// </summary>
    public double Y { get; init; }
    
    /// <summary>
    /// Gets the horizontal position of the screen's work area in device-independent pixels.
    /// </summary>
    public double WorkingAreaX { get; init; }

    /// <summary>
    /// Gets the vertical position of the screen's work area in device-independent pixels.
    /// </summary>
    public double WorkingAreaY { get; init; }

    /// <summary>
    /// Gets the DPI scaling factor of the screen.
    /// </summary>
    public double Scaling { get; init; }

    /// <summary>
    /// This screen with a work area no larger than the given one, in device-independent pixels, for a desktop that
    /// tells how large a window can be but not which part of the screen is free. A size that is not a real one is
    /// ignored.
    /// </summary>
    public ScreenSize LimitedTo(double width, double height) =>
        IsRealSize(width, height)
            ? this with
            {
                WorkingAreaWidth = Math.Min(WorkingAreaWidth, width),
                WorkingAreaHeight = Math.Min(WorkingAreaHeight, height)
            }
            : this;

    /// <summary>
    /// A screen of which only the size of the area a window can take is known.
    /// </summary>
    public static ScreenSize OfArea(double width, double height) => new()
    {
        Width = width, Height = height, WorkingAreaWidth = width, WorkingAreaHeight = height, Scaling = 1
    };

    /// <summary>
    /// Whether this is a size a window can have.
    /// </summary>
    public static bool IsRealSize(double width, double height) =>
        width > 0 && height > 0 && double.IsFinite(width) && double.IsFinite(height);
}