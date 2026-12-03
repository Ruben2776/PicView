namespace PicView.Core.Sizing;

/// <summary>
/// Fits an image, or a side-by-side pair, into the available area and works out the window size AutoFit needs,
/// before the window resizes.
/// </summary>
public static class ImageFitter
{
    public static Fit Fit(FitInput input)
    {
        return input is { SecondImageWidth: > 0, SecondImageHeight: > 0 } ? FitPair(input) : FitSingle(input);
    }

    private static Fit FitSingle(FitInput input)
    {
        var imageWidth = input.ImageWidth;
        var imageHeight = input.ImageHeight;
        if (imageWidth <= 0 || imageHeight <= 0)
        {
            return default;
        }

        // Fit the image as it is shown on screen, after its quarter turns
        var isTurned = input.QuarterTurns % 2 != 0;
        var shownWidth = isTurned ? imageHeight : imageWidth;
        var shownHeight = isTurned ? imageWidth : imageHeight;

        var (availableWidth, availableHeight) = GetAvailableArea(input);
        var (maxAvailableWidth, maxAvailableHeight) = (availableWidth, availableHeight);
        if (!input.ZoomToFit)
        {
            // Never scale the image beyond 100%
            maxAvailableWidth = Math.Min(maxAvailableWidth, shownWidth);
            maxAvailableHeight = Math.Min(maxAvailableHeight, shownHeight);
        }

        double scale, viewWidth, viewHeight, scrollWidth, scrollHeight;
        if (input.ScrollEnabled)
        {
            // Fit the available width and scroll the rest of the height. The vertical scrollbar is always shown
            // while scrolling is on and takes its width from the scroll area, so the image is fitted beside it:
            // an image as wide as the scroll area would scroll sideways by the scrollbar's width.
            const double scrollbarWidth = SizeDefaults.VerticalScrollbarSize;
            var maxImageWidth = Math.Max(0, Math.Min(maxAvailableWidth, availableWidth - scrollbarWidth));
            scale = maxImageWidth / shownWidth;
            viewWidth = shownWidth * scale + scrollbarWidth;
            viewHeight = Math.Min(shownHeight * scale, maxAvailableHeight);

            // An AutoFit window takes the image's size, while a window that keeps its size scrolls in all of it
            (scrollWidth, scrollHeight) = input.Mode is FitMode.AutoFit
                ? (viewWidth, viewHeight)
                : (availableWidth, availableHeight);
        }
        else
        {
            scale = Math.Min(maxAvailableWidth / shownWidth, maxAvailableHeight / shownHeight);
            viewWidth = shownWidth * scale;
            viewHeight = shownHeight * scale;
            scrollWidth = scrollHeight = double.NaN;
        }

        // The window wraps the zoomed image until it fills the Available Area; past that the image zooms inside it
        var followsZoom = input.WindowZoomFactor > 0 && input.Mode is FitMode.AutoFit && !input.ScrollEnabled &&
                          viewWidth > 0 && viewHeight > 0;
        var (viewportWidth, viewportHeight) = followsZoom
            ? (Math.Min(viewWidth * input.WindowZoomFactor, availableWidth),
                Math.Min(viewHeight * input.WindowZoomFactor, availableHeight))
            : (viewWidth, viewHeight);

        var reserved = input.ReservedSpace;
        var windowWidth = Math.Max(viewportWidth + reserved.GalleryWidth + reserved.ToolWidth,
            SizeDefaults.WindowMinSize);
        var windowHeight = Math.Max(
            viewportHeight + reserved.Top + reserved.Bottom + reserved.GalleryHeight,
            SizeDefaults.WindowMinSize);

        var fit = new Fit(windowWidth, windowHeight, imageWidth * scale, imageHeight * scale,
            scrollWidth, scrollHeight, scale);
        if (!followsZoom)
        {
            return fit;
        }

        return fit with
        {
            ViewportWidth = isTurned ? viewportHeight : viewportWidth,
            ViewportHeight = isTurned ? viewportWidth : viewportHeight,
            WindowGrowthLimit = Math.Max(availableWidth / viewWidth, availableHeight / viewHeight)
        };
    }

    private static Fit FitPair(FitInput input)
    {
        if (input.ImageWidth <= 0 || input.ImageHeight <= 0)
        {
            return default;
        }

        // Scale both images to the taller height, then fit the pair as one image made of both
        var largestHeight = Math.Max(input.ImageHeight, input.SecondImageHeight);
        var combinedWidth = input.ImageWidth * (largestHeight / input.ImageHeight)
                            + input.SecondImageWidth * (largestHeight / input.SecondImageHeight);

        return FitSingle(input with
        {
            ImageWidth = combinedWidth,
            ImageHeight = largestHeight,
            SecondImageWidth = 0,
            SecondImageHeight = 0
        });
    }

    /// <summary>
    /// The width a window that keeps its size uses to show the image when its width is not limited: the image at the
    /// scale its height gives it, with the scrollbar and a gallery docked at the side. What the window has beyond it is
    /// Unused Space. NaN when there is no image to fit, or the image would grow without end.
    /// </summary>
    /// <param name="input">The Fit as it is made, whose <see cref="FitInput.WindowContentHeight"/> is the height the
    /// image is shown in.</param>
    public static double UsedWidth(FitInput input)
    {
        var fit = Fit(input with
        {
            Mode = FitMode.FixedWindow,
            WindowContentWidth = double.PositiveInfinity,
            WindowZoomFactor = 0
        });
        if (fit.Scale is not > 0 || !double.IsFinite(fit.Scale))
        {
            return double.NaN;
        }

        var width = input.QuarterTurns % 2 != 0 ? fit.Height : fit.Width;
        if (input.ScrollEnabled)
        {
            width += SizeDefaults.VerticalScrollbarSize;
        }

        return width + input.ReservedSpace.GalleryWidth;
    }

    /// <summary>
    /// The width of the screen's work area, less the margin AutoFit keeps, beyond the window AutoFit sizes for the
    /// image when no tool is docked at its sides. A docked tool takes it, so the window grows by the tool's width
    /// before the image gives any up. The image is taken at its fitted size, not zoomed, so the tool keeps its width as
    /// the image zooms. NaN when there is no image to fit.
    /// </summary>
    public static double UnusedScreenWidth(FitInput input)
    {
        var fit = Fit(input with
        {
            Mode = FitMode.AutoFit,
            WindowZoomFactor = 0,
            ReservedSpace = input.ReservedSpace with { ToolWidth = 0 }
        });
        return fit.WindowWidth is 0 ? double.NaN 
            : Math.Max(0, input.Screen.WorkingAreaWidth - input.ScreenMargin - fit.WindowWidth);
    }

    /// <summary>
    /// The Available Area of a window that keeps its size: the window minus the Reserved Space. A tab that shows no
    /// image fills it, so an AutoFit window keeps the size the last image gave it.
    /// </summary>
    public static (double Width, double Height) WindowAvailableArea(double windowWidth, double windowHeight,
        ReservedSpace reserved) =>
        (Math.Max(0, windowWidth - reserved.GalleryWidth - reserved.ToolWidth),
            Math.Max(0, windowHeight - reserved.Top - reserved.Bottom - reserved.GalleryHeight));

    /// <summary>
    /// The size an AutoFit window opens at when it shows the start-up menu: 1000 by 470, scaled down to fit in 60% of
    /// the screen, but never below the window's minimum size.
    /// </summary>
    public static (double Width, double Height) StartUpMenuWindowSize(ScreenSize screen)
    {
        const double width = 1000;
        const double height = 470;
        const double largestScreenShare = 0.6;

        var scale = Math.Min(1, Math.Min(screen.Width * largestScreenShare / width,
            screen.Height * largestScreenShare / height));
        return (Math.Max(SizeDefaults.WindowMinSize, width * scale),
            Math.Max(SizeDefaults.WindowMinSize, height * scale));
    }

    private static (double Width, double Height) GetAvailableArea(FitInput input)
    {
        var reserved = input.ReservedSpace;
        switch (input.Mode)
        {
            case FitMode.Fullscreen:
                return (Math.Max(0, input.Screen.Width - reserved.GalleryWidth - reserved.ToolWidth),
                    Math.Max(0, input.Screen.Height - reserved.GalleryHeight));
            case FitMode.FixedWindow:
                // The content is laid out inside the Docked Tool Windows, so its size is already without them
                return (Math.Max(0, input.WindowContentWidth - reserved.GalleryWidth),
                    Math.Max(0, input.WindowContentHeight - reserved.GalleryHeight));
            default:
                var maxWindowWidth = input.Screen.WorkingAreaWidth - input.ScreenMargin;
                var maxWindowHeight = input.Screen.WorkingAreaHeight - input.ScreenMargin;

                // Never negative, even if the reserved space is larger than the screen
                return (Math.Max(0, maxWindowWidth - reserved.GalleryWidth - reserved.ToolWidth),
                    Math.Max(0, maxWindowHeight - (reserved.GalleryHeight + reserved.Bottom + reserved.Top)));
        }
    }
}
