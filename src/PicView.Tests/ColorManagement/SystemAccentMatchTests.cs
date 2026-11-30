using Avalonia.Media;
using PicView.Avalonia.ColorManagement;
using PicView.Core.ColorHandling;

namespace PicView.Tests.ColorManagement;

/// <summary>
/// The system accent color is matched to the color theme that looks closest to it.
/// </summary>
public class SystemAccentMatchTests
{
    [Theory]
    [InlineData(ColorOptions.Blue)]
    [InlineData(ColorOptions.Pink)]
    [InlineData(ColorOptions.Orange)]
    [InlineData(ColorOptions.Ruby)]
    [InlineData(ColorOptions.Red)]
    [InlineData(ColorOptions.Teal)]
    [InlineData(ColorOptions.Raspberry)]
    [InlineData(ColorOptions.Golden)]
    [InlineData(ColorOptions.Purple)]
    [InlineData(ColorOptions.Cyan)]
    [InlineData(ColorOptions.Magenta)]
    [InlineData(ColorOptions.Emerald)]
    public void ThemeOwnColor_MatchesItself(ColorOptions option)
    {
        var color = ColorManager.GetColor((int)option);

        Assert.Equal((int)option, ColorManager.GetClosestColorTheme(color));
    }

    [Theory]
    // Windows default blue
    [InlineData(0, 120, 212, ColorOptions.Blue)]
    // macOS blue
    [InlineData(0, 122, 255, ColorOptions.Blue)]
    // Windows dark green
    [InlineData(16, 124, 16, ColorOptions.Emerald)]
    // macOS green
    [InlineData(98, 186, 70, ColorOptions.Emerald)]
    // Windows dark purple
    [InlineData(107, 0, 156, ColorOptions.Purple)]
    public void SystemAccent_MatchesTheClosestTheme(byte r, byte g, byte b, ColorOptions expected)
    {
        Assert.Equal((int)expected, ColorManager.GetClosestColorTheme(Color.FromRgb(r, g, b)));
    }

    [Theory]
    // macOS graphite
    [InlineData(140, 140, 140)]
    [InlineData(0, 0, 0)]
    [InlineData(255, 255, 255)]
    public void GreyAccent_FallsBackToBlue(byte r, byte g, byte b)
    {
        Assert.Equal((int)ColorOptions.Blue, ColorManager.GetClosestColorTheme(Color.FromRgb(r, g, b)));
    }
}
