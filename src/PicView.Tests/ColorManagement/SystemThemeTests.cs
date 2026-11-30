using Avalonia;
using Avalonia.Platform;
using Avalonia.Styling;
using PicView.Avalonia.ColorManagement;

namespace PicView.Tests.ColorManagement;

/// <summary>
/// While Use System Theme is on, light or dark follows the system appearance, read once at start.
/// </summary>
[Collection("Sequential")]
public class SystemThemeTests
{
    public SystemThemeTests() => SetDefaults();

    [Fact]
    public void Defaults_FollowTheSystem()
    {
        Assert.True(Settings.Theme.UseSystemTheme);
    }

    [AvaloniaFact]
    public void ApplySystemTheme_MatchesTheSystemAppearance()
    {
        var application = Application.Current!;
        var systemIsDark = SystemIsDark(application);
        Settings.Theme.Dark = !systemIsDark;

        ThemeManager.ApplySystemTheme(application);

        Assert.Equal(systemIsDark, Settings.Theme.Dark);
        Assert.Equal(systemIsDark ? ThemeVariant.Dark : ThemeVariant.Light, application.RequestedThemeVariant);
    }

    [AvaloniaFact]
    public void DetermineTheme_UseSystemTheme_FollowsTheSystemAppearance()
    {
        var application = Application.Current!;
        var systemIsDark = SystemIsDark(application);
        Settings.Theme.UseSystemTheme = true;
        Settings.Theme.Dark = !systemIsDark;

        ThemeManager.DetermineTheme(application);

        Assert.Equal(systemIsDark, Settings.Theme.Dark);
        Assert.Equal(systemIsDark ? ThemeVariant.Dark : ThemeVariant.Light, application.RequestedThemeVariant);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void DetermineTheme_UseSystemThemeOff_KeepsTheChosenTheme(bool dark)
    {
        var application = Application.Current!;
        Settings.Theme.UseSystemTheme = false;
        Settings.Theme.Dark = dark;

        ThemeManager.DetermineTheme(application);

        Assert.Equal(dark, Settings.Theme.Dark);
        Assert.Equal(dark ? ThemeVariant.Dark : ThemeVariant.Light, application.RequestedThemeVariant);
    }

    [AvaloniaFact]
    public void DetermineTheme_GlassTheme_IsLightAndIgnoresTheSystem()
    {
        var application = Application.Current!;
        Settings.Theme.UseSystemTheme = true;
        Settings.Theme.GlassTheme = true;
        Settings.Theme.Dark = true;

        ThemeManager.DetermineTheme(application);

        Assert.Equal(ThemeVariant.Light, application.RequestedThemeVariant);
        Assert.True(Settings.Theme.Dark);
        Assert.True(Settings.Theme.GlassTheme);
    }

    [AvaloniaTheory]
    [InlineData(true, ThemeManager.Theme.Light)]
    [InlineData(false, ThemeManager.Theme.Dark)]
    [InlineData(true, ThemeManager.Theme.Glass)]
    public void SetTheme_AnotherTheme_StopsFollowingTheSystem(bool dark, ThemeManager.Theme picked)
    {
        Settings.Theme.UseSystemTheme = true;
        Settings.Theme.Dark = dark;

        ThemeManager.SetTheme(picked);

        Assert.False(Settings.Theme.UseSystemTheme);
    }

    [AvaloniaTheory]
    [InlineData(true, false, ThemeManager.Theme.Dark)]
    [InlineData(false, false, ThemeManager.Theme.Light)]
    [InlineData(true, true, ThemeManager.Theme.Glass)]
    public void SetTheme_TheCurrentTheme_KeepsFollowingTheSystem(bool dark, bool glass, ThemeManager.Theme current)
    {
        // The Settings view model sets the theme it shows as it is made, which is not a choice
        Settings.Theme.UseSystemTheme = true;
        Settings.Theme.Dark = dark;
        Settings.Theme.GlassTheme = glass;

        ThemeManager.SetTheme(current);

        Assert.True(Settings.Theme.UseSystemTheme);
    }

    [AvaloniaFact]
    public void SetTheme_LeavingGlassForDark_StopsFollowingTheSystem()
    {
        Settings.Theme.UseSystemTheme = true;
        Settings.Theme.Dark = true;
        Settings.Theme.GlassTheme = true;

        ThemeManager.SetTheme(ThemeManager.Theme.Dark);

        Assert.False(Settings.Theme.UseSystemTheme);
        Assert.False(Settings.Theme.GlassTheme);
    }

    // No system appearance is read as dark
    private static bool SystemIsDark(Application application) =>
        application.PlatformSettings?.GetColorValues() is not { } values
        || values.ThemeVariant is PlatformThemeVariant.Dark;
}
