using System.Runtime.InteropServices;

namespace PicView.Core.Sizing;

/// <summary>
/// A window's position in physical pixels, as the operating system places windows.
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct PixelPosition(int X, int Y);

/// <summary>
/// Where a window goes on its screen. Sizes are in device-independent pixels; positions come out in physical pixels,
/// converted once with the screen's scaling.
/// </summary>
public static class WindowPlacement
{
    /// <summary>
    /// The position that centers a window of this size in the screen's work area.
    /// </summary>
    /// <param name="top">Keeps the window at the top of the work area instead of centering it vertically.</param>
    public static PixelPosition Centered(ScreenSize screen, double width, double height, bool top = false)
    {
        var x = screen.WorkingAreaX + (screen.WorkingAreaWidth - width) / 2;
        var y = screen.WorkingAreaY + (top ? 0 : (screen.WorkingAreaHeight - height) / 2);
        return ToPixels(screen, x, y);
    }

    /// <summary>
    /// The position that keeps a window of this size on its horizontal center and centers it vertically in the
    /// screen's work area, as an AutoFit window is placed when AutoFit takes it over. It is kept inside the work area
    /// horizontally; one wider than the work area aligns with its left edge.
    /// </summary>
    /// <param name="centerX">The window's horizontal center, in device-independent pixels.</param>
    public static PixelPosition CenteredVertically(ScreenSize screen, double centerX, double width, double height)
    {
        var x = Inside(screen.WorkingAreaX, screen.WorkingAreaWidth, centerX - width / 2, width);
        var y = screen.WorkingAreaY + (screen.WorkingAreaHeight - height) / 2;
        return ToPixels(screen, x, y);
    }

    /// <summary>
    /// The position of a window of this size around a center, kept inside the screen's work area. One larger than the
    /// work area aligns with its left or top edge.
    /// </summary>
    /// <param name="centerXPixels">The horizontal center, in physical pixels.</param>
    /// <param name="centerYPixels">The vertical center, in physical pixels.</param>
    public static PixelPosition Around(ScreenSize screen, double centerXPixels, double centerYPixels, double width,
        double height)
    {
        var scaling = ScalingOf(screen);
        return ToPixels(screen,
            Inside(screen.WorkingAreaX, screen.WorkingAreaWidth, centerXPixels / scaling - width / 2, width),
            Inside(screen.WorkingAreaY, screen.WorkingAreaHeight, centerYPixels / scaling - height / 2, height));
    }

    /// <summary>
    /// The origin of the screen, where a fullscreen window sits.
    /// </summary>
    public static PixelPosition ScreenOrigin(ScreenSize screen) => ToPixels(screen, screen.X, screen.Y);

    /// <summary>
    /// Where an AutoFit window goes when its size changes: centered in the work area with Stay centered, else where
    /// its center stays put.
    /// </summary>
    /// <param name="position">Where the window was before it changed size.</param>
    public static PixelPosition AfterResize(ScreenSize screen, PixelPosition position, double oldWidth,
        double oldHeight, double newWidth, double newHeight, bool keepCentered)
    {
        if (keepCentered)
        {
            return Centered(screen, newWidth, newHeight);
        }

        var scaling = ScalingOf(screen);
        return new PixelPosition(
            (int)(position.X + (int)(oldWidth - newWidth) / 2 * scaling),
            (int)(position.Y + (int)(oldHeight - newHeight) / 2 * scaling));
    }

    // Where something of this length goes to stay inside the area; at its start when it is longer
    private static double Inside(double areaStart, double areaLength, double start, double length) =>
        length >= areaLength ? areaStart : Math.Clamp(start, areaStart, areaStart + areaLength - length);

    private static PixelPosition ToPixels(ScreenSize screen, double x, double y)
    {
        var scaling = ScalingOf(screen);
        return new PixelPosition((int)(x * scaling), (int)(y * scaling));
    }

    private static double ScalingOf(ScreenSize screen) => screen.Scaling > 0 ? screen.Scaling : 1;
}
