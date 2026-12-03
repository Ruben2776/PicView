using PicView.Core.Sizing;

namespace PicView.Tests.Sizing;

public class ImageFitterDockedToolTests
{
    private const int Precision = 6;

    private static readonly ScreenSize Screen = new()
    {
        Width = 1920,
        Height = 1080,
        WorkingAreaWidth = 1920,
        WorkingAreaHeight = 1040,
        Scaling = 1
    };

    // Titlebar (30 + 2) on top and the bottom bar below, no docked gallery
    private static readonly ReservedSpace Bars = new(Top: 32, Bottom: 26, GalleryWidth: 0, GalleryHeight: 0);

    private static FitInput Input(double width, double height, FitMode mode, ReservedSpace reserved) => new()
    {
        ImageWidth = width,
        ImageHeight = height,
        Mode = mode,
        Screen = Screen,
        ScreenMargin = 15,
        ReservedSpace = reserved
    };

    [Fact]
    public void Fit_AutoFitWithToolAtTheSide_WindowGrowsByItsWidth()
    {
        var fit = ImageFitter.Fit(Input(1000, 500, FitMode.AutoFit, Bars with { ToolWidth = 300 }));

        Assert.Equal(1300, fit.WindowWidth, Precision);
        Assert.Equal(558, fit.WindowHeight, Precision);
        Assert.Equal(1000, fit.Width, Precision);
        Assert.Equal(500, fit.Height, Precision);
    }

    [Fact]
    public void Fit_AutoFitLargeImageWithToolAtTheSide_ImageGivesUpTheToolsWidth()
    {
        // Available area: 1920 - 15 - 300 wide, 1040 - 15 - 58 high; width is the tighter limit
        var fit = ImageFitter.Fit(Input(4000, 2000, FitMode.AutoFit, Bars with { ToolWidth = 300 }));

        Assert.Equal(1605, fit.Width, Precision);
        Assert.Equal(802.5, fit.Height, Precision);
        Assert.Equal(1905, fit.WindowWidth, Precision);
        Assert.Equal(860.5, fit.WindowHeight, Precision);
    }

    [Fact]
    public void Fit_FullscreenWithToolAtTheSide_ImageFitsBesideIt()
    {
        var fit = ImageFitter.Fit(Input(4000, 2000, FitMode.Fullscreen, Bars with { ToolWidth = 320 }));

        Assert.Equal(1600, fit.Width, Precision);
        Assert.Equal(800, fit.Height, Precision);
    }

    [Fact]
    public void Fit_FixedWindowWithTool_FitsInTheContentAsItIs()
    {
        // The content is laid out inside the docked tools, so its size is already without them
        var fit = ImageFitter.Fit(Input(4000, 2000, FitMode.FixedWindow, Bars with { ToolWidth = 300 }) with
        {
            WindowContentWidth = 800,
            WindowContentHeight = 600
        });

        Assert.Equal(800, fit.Width, Precision);
        Assert.Equal(400, fit.Height, Precision);
    }

    [Fact]
    public void WindowAvailableArea_WithTools_TakesThemAway()
    {
        var (width, height) = ImageFitter.WindowAvailableArea(1000, 600,
            Bars with { ToolWidth = 200 });

        Assert.Equal(800, width, Precision);
        Assert.Equal(542, height, Precision);
    }

    [Fact]
    public void ReservedSpace_For_ReservesNoTools()
    {
        var reserved = ReservedSpace.For(1, default, 0, 0);

        Assert.Equal(0, reserved.ToolWidth);
    }
    [Fact]
    public void UsedWidth_ImageSmallerThanTheWindow_IsItsOwnWidth()
    {
        var input = Input(800, 400, FitMode.FixedWindow, Bars with { ToolWidth = 300 }) with
        {
            WindowContentWidth = 500, WindowContentHeight = 900
        };

        Assert.Equal(800, ImageFitter.UsedWidth(input), Precision);
    }

    [Fact]
    public void UsedWidth_ImageTallerThanTheWindow_IsItsWidthAtTheScaleItsHeightGivesIt()
    {
        var input = Input(1000, 2000, FitMode.FixedWindow, Bars with { GalleryWidth = 120 }) with
        {
            WindowContentWidth = 600, WindowContentHeight = 800
        };

        // 0.4 of its size to fit 800 high, beside the gallery
        Assert.Equal(400 + 120, ImageFitter.UsedWidth(input), Precision);
    }

    [Fact]
    public void UsedWidth_TurnedImage_IsItsShownWidth()
    {
        var input = Input(1000, 400, FitMode.FixedWindow, Bars) with
        {
            QuarterTurns = 1, WindowContentWidth = 600, WindowContentHeight = 2000
        };

        Assert.Equal(400, ImageFitter.UsedWidth(input), Precision);
    }

    [Fact]
    public void UsedWidth_ScrollingImage_IsItsOwnWidthBesideTheScrollbar()
    {
        var input = Input(1000, 4000, FitMode.FixedWindow, Bars) with
        {
            ScrollEnabled = true, WindowContentWidth = 600, WindowContentHeight = 800
        };

        Assert.Equal(1000 + SizeDefaults.VerticalScrollbarSize, ImageFitter.UsedWidth(input), Precision);
    }

    [Fact]
    public void UsedWidth_NoImage_IsNotKnown()
    {
        var input = Input(0, 0, FitMode.FixedWindow, Bars) with { WindowContentHeight = 800 };

        Assert.True(double.IsNaN(ImageFitter.UsedWidth(input)));
    }
    [Fact]
    public void UnusedScreenWidth_SmallImage_IsTheWorkAreaBeyondTheWindowWithoutTheTool()
    {
        // The window is the image's 1000 wide; the work area is 1920 less the 15 margin
        var input = Input(1000, 500, FitMode.AutoFit, Bars with { ToolWidth = 600 });

        Assert.Equal(1905 - 1000, ImageFitter.UnusedScreenWidth(input), Precision);
    }

    [Fact]
    public void UnusedScreenWidth_ImageAsWideAsTheScreen_IsNone()
    {
        var input = Input(4000, 1000, FitMode.AutoFit, Bars with { ToolWidth = 600 });

        Assert.Equal(0, ImageFitter.UnusedScreenWidth(input), Precision);
    }

    [Fact]
    public void UnusedScreenWidth_NoImage_IsNotKnown()
    {
        Assert.True(double.IsNaN(ImageFitter.UnusedScreenWidth(Input(0, 0, FitMode.AutoFit, Bars))));
    }
}
