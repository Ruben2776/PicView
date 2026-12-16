using PicView.Avalonia.Input;

namespace PicView.Tests.Input;

public class ImageViewerClickBehaviorTests
{
    [Theory]
    [InlineData(0, true, false, DoubleClickAction.None)]
    [InlineData(1, true, false, DoubleClickAction.ResetZoom)]
    [InlineData(2, true, false, DoubleClickAction.ToggleFullscreen)]
    [InlineData(3, true, false, DoubleClickAction.ZoomTo100)]
    [InlineData(3, true, true, DoubleClickAction.ResetZoom)]
    [InlineData(0, false, false, DoubleClickAction.None)]
    [InlineData(1, false, false, DoubleClickAction.None)]
    [InlineData(2, false, false, DoubleClickAction.ToggleFullscreen)]
    [InlineData(3, false, false, DoubleClickAction.None)]
    internal void DoubleClickActionFor_SettingAndView_FollowsTheSetting(int doubleClickBehavior, bool canZoom,
        bool isAt100, DoubleClickAction expected)
    {
        Assert.Equal(expected, ImageViewerClickBehavior.DoubleClickActionFor(doubleClickBehavior, canZoom, isAt100));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(6, true)]
    public void IsDoubleClick_EverySecondClick_IsOne(int clickCount, bool expected)
    {
        Assert.Equal(expected, ImageViewerClickBehavior.IsDoubleClick(clickCount));
    }
}
