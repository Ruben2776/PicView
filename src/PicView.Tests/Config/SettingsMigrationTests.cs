using System.Text.Json;
using PicView.Core.Config;
using PicView.Core.Gallery;

namespace PicView.Tests.Config;

public class SettingsMigrationTests
{
    private static AppSettings Version31(bool? openInSameWindow = null)
    {
        var settings = new AppSettings
        {
            Version = 3.1,
            UIProperties = new UIProperties { OpenInSameWindow = openInSameWindow }
        };
        return settings;
    }

    [Fact]
    public void EnsureSettings_OpeningModeOutOfRange_FallsBackToDefault()
    {
        var settings = new AppSettings { Version = 3.2, UIProperties = new UIProperties { OpeningMode = (OpeningMode)7 } };

        settings = SettingsManager.EnsureSettings(settings);

        Assert.Equal(SettingsManager.GetDefaultUIProperties().OpeningMode, settings.UIProperties.OpeningMode);
    }

    [Fact]
    public void EnsureSettings_BehaviorOutOfRange_FallsBackToNone()
    {
        var settings = new AppSettings
        {
            Version = 3.2,
            StartUp = new PicView.Core.Config.StartUp { Behavior = (StartUpBehavior)9 }
        };

        settings = SettingsManager.EnsureSettings(settings);

        Assert.Equal(StartUpBehavior.None, settings.StartUp!.Behavior);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void EnsureSettings_DoubleClickBehaviorOutOfRange_FallsBackToResetZoom(int behavior)
    {
        var settings = new AppSettings { UIProperties = new UIProperties { DoubleClickBehavior = behavior } };

        settings = SettingsManager.EnsureSettings(settings);

        Assert.Equal(1, settings.UIProperties.DoubleClickBehavior);
    }

    [Fact]
    public void EnsureSettings_DoubleClickBehaviorToggleZoomTo100_IsKept()
    {
        var settings = new AppSettings { UIProperties = new UIProperties { DoubleClickBehavior = 3 } };

        settings = SettingsManager.EnsureSettings(settings);

        Assert.Equal(3, settings.UIProperties.DoubleClickBehavior);
    }

    [Fact]
    public void EnsureSettings_FromVersion31_MapsOpenInSameWindowTrue_ToSameWindow()
    {
        var settings = SettingsManager.EnsureSettings(Version31(openInSameWindow: true));

        Assert.Equal(OpeningMode.SameWindow, settings.UIProperties!.OpeningMode);
        Assert.Null(settings.UIProperties.OpenInSameWindow);
    }

    [Fact]
    public void EnsureSettings_FromVersion31_MapsOpenInSameWindowFalse_ToNewWindow()
    {
        var settings = SettingsManager.EnsureSettings(Version31(openInSameWindow: false));

        Assert.Equal(OpeningMode.NewWindow, settings.UIProperties!.OpeningMode);
        Assert.Null(settings.UIProperties.OpenInSameWindow);
    }

    [Fact]
    public void EnsureSettings_AtVersion32_KeepsBehaviorAndOpeningMode()
    {
        var settings = new AppSettings
        {
            Version = 3.2,
            UIProperties = new UIProperties { OpeningMode = OpeningMode.NewTab },
            StartUp = new PicView.Core.Config.StartUp { Behavior = StartUpBehavior.ContinueSession }
        };

        settings = SettingsManager.EnsureSettings(settings);

        Assert.Equal(StartUpBehavior.ContinueSession, settings.StartUp!.Behavior);
        Assert.Equal(OpeningMode.NewTab, settings.UIProperties!.OpeningMode);
    }

    [Fact]
    public void DefaultUIProperties_OpeningMode_IsSameWindowOnMacOsElseNewWindow()
    {
        var expected = OperatingSystem.IsMacOS() ? OpeningMode.SameWindow : OpeningMode.NewWindow;

        Assert.Equal(expected, SettingsManager.GetDefaultUIProperties().OpeningMode);
    }

    [Fact]
    public void DefaultZoom_IsUsingTouchPad_IsOnlyOnMacOs()
    {
        Assert.Equal(OperatingSystem.IsMacOS(), SettingsManager.GetDefaultZoom().IsUsingTouchPad);
    }

    [Fact]
    public void EnsureSettings_TitlebarStyleOutOfRange_FallsBackToStandard()
    {
        var settings = new AppSettings { Version = 3.2, UIProperties = new UIProperties { TitlebarStyle = (TitlebarStyle)7 } };

        settings = SettingsManager.EnsureSettings(settings);

        Assert.Equal(TitlebarStyle.Standard, settings.UIProperties.TitlebarStyle);
    }

    [Fact]
    public void EnsureSettings_AnimationMissing_LoadsAllAnimationsOn()
    {
        const string json = """{"Version":3.2,"UIProperties":{}}""";
        var loaded = SettingsManager.EnsureSettings(
            JsonSerializer.Deserialize(json, SettingsGenerationContext.Default.AppSettings)!);

        Assert.NotNull(loaded.Animation);
        Assert.False(loaded.Animation.DisableGalleryAnimation);
        Assert.False(loaded.Animation.DisableCopyAnimation);
        Assert.False(loaded.Animation.DisableFadeAnimation);
        Assert.False(loaded.Animation.DisableMenuAnimation);
    }

    [Fact]
    public void EnsureSettings_StoredAnimation_IsKept()
    {
        const string json = """{"Version":3.2,"Animation":{"DisableMenuAnimation":true}}""";
        var loaded = SettingsManager.EnsureSettings(
            JsonSerializer.Deserialize(json, SettingsGenerationContext.Default.AppSettings)!);

        Assert.True(loaded.Animation!.DisableMenuAnimation);
        Assert.False(loaded.Animation.DisableGalleryAnimation);
    }

    [Fact]
    public void GetDefaults_Animation_AllOn()
    {
        var defaults = SettingsManager.GetDefaults();

        Assert.NotNull(defaults.Animation);
        Assert.False(defaults.Animation.DisableFadeAnimation);
    }

    [Fact]
    public void EnsureSettings_FromVersion34_MapsIsGalleryDockedTrue_ToAlwaysVisible()
    {
        var settings = new AppSettings
        {
            Version = 3.4,
            Gallery = new PicView.Core.Config.Gallery { IsGalleryDocked = true }
        };

        settings = SettingsManager.EnsureSettings(settings);

        Assert.Equal(GalleryThumbDockMode.AlwaysVisible, settings.Gallery!.GalleryThumbDockMode);
        Assert.Null(settings.Gallery.IsGalleryDocked);
    }

    [Fact]
    public void EnsureSettings_FromVersion34_MapsIsGalleryDockedFalse_ToAlwaysHidden()
    {
        var settings = new AppSettings
        {
            Version = 3.4,
            Gallery = new PicView.Core.Config.Gallery { IsGalleryDocked = false }
        };

        settings = SettingsManager.EnsureSettings(settings);

        Assert.Equal(GalleryThumbDockMode.AlwaysHidden, settings.Gallery!.GalleryThumbDockMode);
        Assert.Null(settings.Gallery.IsGalleryDocked);
    }

    [Theory]
    [InlineData(GalleryThumbDockMode.AlwaysHidden)]
    [InlineData(GalleryThumbDockMode.AlwaysVisible)]
    [InlineData(GalleryThumbDockMode.AutoHide)]
    public void EnsureSettings_AtVersion35_KeepsGalleryThumbDockMode(GalleryThumbDockMode mode)
    {
        var settings = new AppSettings
        {
            Version = 3.5,
            Gallery = new PicView.Core.Config.Gallery { GalleryThumbDockMode = mode }
        };

        settings = SettingsManager.EnsureSettings(settings);

        Assert.Equal(mode, settings.Gallery!.GalleryThumbDockMode);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(7)]
    public void EnsureSettings_GalleryThumbDockModeOutOfRange_FallsBackToAlwaysHidden(int mode)
    {
        var settings = new AppSettings
        {
            Version = 3.5,
            Gallery = new PicView.Core.Config.Gallery { GalleryThumbDockMode = (GalleryThumbDockMode)mode }
        };

        settings = SettingsManager.EnsureSettings(settings);

        Assert.Equal(GalleryThumbDockMode.AlwaysHidden, settings.Gallery!.GalleryThumbDockMode);
    }

    [Fact]
    public void EnsureSettings_LegacyJsonWithIsGalleryDockedTrue_MigratesToAlwaysVisible()
    {
        const string json = """{"Version":3.4,"Gallery":{"IsGalleryDocked":true}}""";
        var loaded = SettingsManager.EnsureSettings(
            JsonSerializer.Deserialize(json, SettingsGenerationContext.Default.AppSettings)!);

        Assert.Equal(GalleryThumbDockMode.AlwaysVisible, loaded.Gallery!.GalleryThumbDockMode);
        Assert.Null(loaded.Gallery.IsGalleryDocked);
    }

    [Fact]
    public void GetDefaults_GalleryThumbDockMode_IsAlwaysHidden_AndLegacyFlagIsNull()
    {
        var defaults = SettingsManager.GetDefaults();

        Assert.NotNull(defaults.Gallery);
        Assert.Equal(GalleryThumbDockMode.AlwaysHidden, defaults.Gallery.GalleryThumbDockMode);
        Assert.Null(defaults.Gallery.IsGalleryDocked);
    }
}
