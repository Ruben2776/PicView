using Avalonia;
using Avalonia.Platform;
using Avalonia.Styling;
using PicView.Avalonia.ColorManagement;
using PicView.Core.ColorHandling;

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
    public void DetermineTheme_GlassTheme_UsesItsOwnVariantAndIgnoresTheSystem()
    {
        var application = Application.Current!;
        Settings.Theme.UseSystemTheme = true;
        Settings.Theme.GlassTheme = true;
        Settings.Theme.Dark = true;

        ThemeManager.DetermineTheme(application);

        Assert.Equal(ThemeManager.GlassVariant, application.RequestedThemeVariant);
        Assert.Equal(ThemeVariant.Light, ThemeManager.GlassVariant.InheritVariant);
        Assert.True(Settings.Theme.Dark);
        Assert.True(Settings.Theme.GlassTheme);
    }

    [AvaloniaTheory]
    [InlineData(ThemeChoice.Dark)]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Glass)]
    public void ApplyTheme_ShowsTheStoredThemeAndWritesNothing(ThemeChoice choice)
    {
        var application = Application.Current!;
        var dark = choice != ThemeChoice.Light;
        var glass = choice == ThemeChoice.Glass;
        Settings.Theme.UseSystemTheme = true;
        Settings.Theme.Dark = dark;
        Settings.Theme.GlassTheme = glass;

        ThemeManager.ApplyTheme();

        var expected = choice switch
        {
            ThemeChoice.Dark => ThemeVariant.Dark,
            ThemeChoice.Light => ThemeVariant.Light,
            _ => ThemeManager.GlassVariant
        };
        Assert.Equal(expected, application.RequestedThemeVariant);
        Assert.Equal(dark, Settings.Theme.Dark);
        Assert.Equal(glass, Settings.Theme.GlassTheme);
        Assert.True(Settings.Theme.UseSystemTheme);
    }

    // No system appearance is read as dark
    private static bool SystemIsDark(Application application) =>
        application.PlatformSettings?.GetColorValues() is not { } values
        || values.ThemeVariant is PlatformThemeVariant.Dark;
}
