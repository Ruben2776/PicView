using PicView.Core.MotionPhoto;

namespace PicView.Tests.MotionPhoto;

public class MotionPhotoButtonTests
{
    public static TheoryData<bool, bool, bool, bool> AllCombinations
    {
        get
        {
            var all = new TheoryData<bool, bool, bool, bool>();
            bool[] values = [false, true];
            foreach (var show in values)
            foreach (var showInFullscreen in values)
            foreach (var isFullscreen in values)
            foreach (var isUIShown in values)
            {
                all.Add(show, showInFullscreen, isFullscreen, isUIShown);
            }

            return all;
        }
    }

    [Theory, MemberData(nameof(AllCombinations))]
    public void IsShown_OnlyWhenOnAndUIShownAndAllowedInThisWindowMode(bool show, bool showInFullscreen,
        bool isFullscreen, bool isUIShown)
    {
        var expected = show && isUIShown && (!isFullscreen || showInFullscreen);

        Assert.Equal(expected, MotionPhotoButton.IsShown(show, showInFullscreen, isFullscreen, isUIShown));
    }

    [Fact]
    public void IsShown_ButtonOffInFullscreenOnly_ShownInAWindowHiddenInFullscreen()
    {
        Assert.True(MotionPhotoButton.IsShown(true, false, false, true));
        Assert.False(MotionPhotoButton.IsShown(true, false, true, true));
    }

    [Fact]
    public void IsShown_UIHidden_HiddenEvenWhenEverySettingIsOn()
    {
        Assert.False(MotionPhotoButton.IsShown(true, true, false, false));
    }
}
