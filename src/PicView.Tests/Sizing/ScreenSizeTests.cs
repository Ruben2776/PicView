using PicView.Core.Sizing;

namespace PicView.Tests.Sizing;

public class ScreenSizeTests
{
    private static readonly ScreenSize Screen = new()
    {
        Width = 1920, Height = 1080, WorkingAreaWidth = 1920, WorkingAreaHeight = 1080, Scaling = 1.25
    };

    [Fact]
    public void LimitedTo_ASmallerArea_ShrinksOnlyTheWorkArea()
    {
        var limited = Screen.LimitedTo(1900, 1048);

        Assert.Equal(Screen with { WorkingAreaWidth = 1900, WorkingAreaHeight = 1048 }, limited);
    }

    [Fact]
    public void LimitedTo_ALargerArea_LeavesTheWorkAreaAsItIs() =>
        Assert.Equal(Screen, Screen.LimitedTo(3840, 2160));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 500)]
    [InlineData(double.NaN, 500)]
    [InlineData(double.PositiveInfinity, double.PositiveInfinity)]
    public void LimitedTo_NoRealArea_LeavesTheWorkAreaAsItIs(double width, double height) =>
        Assert.Equal(Screen, Screen.LimitedTo(width, height));

    [Fact]
    public void OfArea_IsAScreenOfThatSizeWithTheWholeOfItFree() =>
        Assert.Equal(new ScreenSize
        {
            Width = 1366, Height = 736, WorkingAreaWidth = 1366, WorkingAreaHeight = 736, Scaling = 1
        }, ScreenSize.OfArea(1366, 736));
}
