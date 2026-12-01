using System.Runtime.InteropServices;

namespace PicView.Core.Sizing;

/// <summary>
/// Where the image is fitted: the whole screen, the work area the window grows into with AutoFit,
/// or the window at the size it already has.
/// </summary>
public enum FitMode
{
    FixedWindow,
    AutoFit,
    Fullscreen
}

/// <summary>
/// The parts of the window that are not the image, taken away before the image is fitted.
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct ReservedSpace(double Top, double Bottom, double GalleryWidth, double GalleryHeight)
{
    /// <summary>
    /// The width of the Tool Windows docked at the left and right edges, or 0. They sit outside the window's content,
    /// beside the tabs, so a window that keeps its size has already given them their room.
    /// </summary>
    public double ToolWidth { get; init; }

    /// <summary>
    /// The height of the Tool Windows docked at the top and bottom edges, or 0.
    /// </summary>
    public double ToolHeight { get; init; }

    /// <param name="tabCount">With more than one tab, the tab strip is shown above the image with the titlebar.</param>
    /// <param name="visibility">Which bars the window shows, and the titlebar's height.</param>
    /// <param name="galleryWidth">The width of a gallery docked at the side, or 0.</param>
    /// <param name="galleryHeight">The height of a gallery docked at the top or bottom, or 0.</param>
    public static ReservedSpace For(int tabCount, InterfaceVisibility visibility, double galleryWidth,
        double galleryHeight)
    {
        double top;
        if (tabCount > 1)
        {
            top = SizeDefaults.TabHeight + visibility.TitlebarHeight + 2;
        }
        else if (visibility.IsInterfaceShown)
        {
            top = visibility.TitlebarHeight + 2;
        }
        else
        {
            top = 0;
        }

        var bottom = visibility.IsBottomBarShown ? SizeDefaults.BottombarHeight : 0;
        return new ReservedSpace(top, bottom, galleryWidth, galleryHeight);
    }
}

/// <summary>
/// Everything a <see cref="Fit"/> is calculated from.
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct FitInput
{
    public required double ImageWidth { get; init; }
    public required double ImageHeight { get; init; }

    /// <summary>
    /// The second image of a side-by-side pair, or 0 when a single image is shown.
    /// </summary>
    public double SecondImageWidth { get; init; }

    /// <inheritdoc cref="SecondImageWidth"/>
    public double SecondImageHeight { get; init; }

    public int QuarterTurns { get; init; }

    public FitMode Mode { get; init; }
    public bool ZoomToFit { get; init; }
    public bool ScrollEnabled { get; init; }

    /// <summary>
    /// The Zoom Factor the window takes its size at when zoom resizes the window (ADR-0047), or 0 when it does not,
    /// so the window takes the fitted size. Only an AutoFit window that does not scroll follows it.
    /// </summary>
    public double WindowZoomFactor { get; init; }

    public ScreenSize Screen { get; init; }

    /// <summary>
    /// The total gap AutoFit keeps free around the window, in device-independent pixels.
    /// </summary>
    public double ScreenMargin { get; init; }

    /// <summary>
    /// The size of the window's content area as it is now, used when the window keeps its size.
    /// </summary>
    public double WindowContentWidth { get; init; }

    /// <inheritdoc cref="WindowContentWidth"/>
    public double WindowContentHeight { get; init; }

    public ReservedSpace ReservedSpace { get; init; }
}
