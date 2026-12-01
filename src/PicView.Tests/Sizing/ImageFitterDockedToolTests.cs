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
    public void Fit_AutoFitWithToolAtTheTop_WindowGrowsByItsHeight()
    {
        var fit = ImageFitter.Fit(Input(1000, 500, FitMode.AutoFit, Bars with { ToolHeight = 200 }));

        Assert.Equal(1000, fit.WindowWidth, Precision);
        Assert.Equal(758, fit.WindowHeight, Precision);
        Assert.Equal(1000, fit.Width, Precision);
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
    public void Fit_FullscreenWithToolAtTheBottom_ImageFitsAboveIt()
    {
        var fit = ImageFitter.Fit(Input(2000, 4000, FitMode.Fullscreen, Bars with { ToolHeight = 280 }));

        Assert.Equal(400, fit.Width, Precision);
        Assert.Equal(800, fit.Height, Precision);
    }

    [Fact]
    public void Fit_FixedWindowWithTool_FitsInTheContentAsItIs()
    {
        // The content is laid out inside the docked tools, so its size is already without them
        var fit = ImageFitter.Fit(Input(4000, 2000, FitMode.FixedWindow, Bars with { ToolWidth = 300, ToolHeight = 100 }) with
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
            Bars with { ToolWidth = 200, ToolHeight = 100 });

        Assert.Equal(800, width, Precision);
        Assert.Equal(442, height, Precision);
    }

    [Fact]
    public void ReservedSpace_For_ReservesNoTools()
    {
        var reserved = ReservedSpace.For(1, default, 0, 0);

        Assert.Equal(0, reserved.ToolWidth);
        Assert.Equal(0, reserved.ToolHeight);
    }
}
