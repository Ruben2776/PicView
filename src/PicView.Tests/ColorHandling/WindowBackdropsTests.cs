using PicView.Core.ColorHandling;
using PicView.Core.Config;

namespace PicView.Tests.ColorHandling;

/// <summary>
/// The window backdrop is read from three flags, so settings files from before the choice keep what they had.
/// </summary>
public class WindowBackdropsTests
{
    [Fact]
    public void Defaults_ResolveToBlur()
    {
        Assert.Equal(WindowBackdrop.Blur, WindowBackdrops.FromSettings(new Theme(), isMicaSupported: true));
    }

    [Fact]
    public void UpgradedFileWithBlurOff_ResolvesToTransparent()
    {
        var theme = new Theme { UseAcrylic = false };

        Assert.Equal(WindowBackdrop.Transparent, WindowBackdrops.FromSettings(theme, isMicaSupported: true));
    }

    [Theory]
    [InlineData(WindowBackdrop.None)]
    [InlineData(WindowBackdrop.Blur)]
    [InlineData(WindowBackdrop.Transparent)]
    [InlineData(WindowBackdrop.Mica)]
    public void WriteThenRead_RoundTrips(WindowBackdrop backdrop)
    {
        var theme = new Theme();

        WindowBackdrops.Write(theme, backdrop);

        Assert.Equal(backdrop, WindowBackdrops.FromSettings(theme, isMicaSupported: true));
    }

    [Theory]
    [InlineData(WindowBackdrop.None, 1)]
    [InlineData(WindowBackdrop.Blur, 1)]
    [InlineData(WindowBackdrop.Transparent, 0)]
    [InlineData(WindowBackdrop.Mica, 1)]
    public void Write_LeavesAtMostOneFlagSet(WindowBackdrop backdrop, int expectedSet)
    {
        var theme = new Theme { UseAcrylic = true, UseMica = true, UseNoTransparency = true };

        WindowBackdrops.Write(theme, backdrop);

        bool[] flags = [theme.UseAcrylic, theme.UseMica, theme.UseNoTransparency];
        Assert.Equal(expectedSet, flags.Count(static f => f));
    }

    [Fact]
    public void ContradictoryFlags_NoneWins()
    {
        var theme = new Theme { UseAcrylic = true, UseMica = true, UseNoTransparency = true };

        Assert.Equal(WindowBackdrop.None, WindowBackdrops.FromSettings(theme, isMicaSupported: true));
    }

    [Fact]
    public void Mica_Unsupported_FallsBackToBlur()
    {
        var theme = new Theme();
        WindowBackdrops.Write(theme, WindowBackdrop.Mica);

        Assert.Equal(WindowBackdrop.Blur, WindowBackdrops.FromSettings(theme, isMicaSupported: false));
        Assert.True(theme.UseMica);
    }

    [Fact]
    public void GlassTheme_ForcesBlur_AndKeepsTheSavedChoice()
    {
        var theme = new Theme();
        WindowBackdrops.Write(theme, WindowBackdrop.None);

        theme.GlassTheme = true;
        Assert.Equal(WindowBackdrop.Blur, WindowBackdrops.FromSettings(theme, isMicaSupported: true));

        theme.GlassTheme = false;
        Assert.Equal(WindowBackdrop.None, WindowBackdrops.FromSettings(theme, isMicaSupported: true));
    }

    [Theory]
    [InlineData(WindowBackdrop.None, false)]
    [InlineData(WindowBackdrop.Blur, true)]
    [InlineData(WindowBackdrop.Transparent, false)]
    [InlineData(WindowBackdrop.Mica, true)]
    public void HasEffect_OnlyForBlurAndMica(WindowBackdrop backdrop, bool expected)
    {
        Assert.Equal(expected, WindowBackdrops.HasEffect(backdrop));
    }
}
