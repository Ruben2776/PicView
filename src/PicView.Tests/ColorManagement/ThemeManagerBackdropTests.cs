using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.Views.Components;
using PicView.Core.ColorHandling;
using PicView.Core.IPlatform;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;

namespace PicView.Tests.ColorManagement;

/// <summary>
/// Without a backdrop material (None or Transparent), a tool window's background view is painted with the tool window
/// background; with one (Blur or Mica), the view gets back what it was given itself. Each window carries the style
/// class of its backdrop, and only that one.
/// </summary>
[Collection("Sequential")]
public class ThemeManagerBackdropTests
{
    public ThemeManagerBackdropTests() => SetDefaults();

    private static readonly string[] BackdropClasses =
        [ThemeManager.BackdropNoneClass, ThemeManager.BackdropTransparentClass, ThemeManager.BackdropMicaClass];

    [AvaloniaFact]
    public void Transparent_PaintsTheViewWithTheToolWindowBackground()
    {
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Transparent);
        var view = new Border { Background = Brushes.Red };
        var window = new Window { Content = view };

        ThemeManager.ApplyBackdrop(window, view);

        var expected = (SolidColorBrush)BackgroundManager.GetToolWindowBg();
        Assert.Equal(expected.Color, Assert.IsType<SolidColorBrush>(view.Background).Color);
        Assert.Contains(ThemeManager.BackdropTransparentClass, window.Classes);
    }

    [AvaloniaFact]
    public void BlurAgain_GivesTheViewBackItsOwnBackground()
    {
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Transparent);
        var view = new Border { Background = Brushes.Red };
        var window = new Window { Content = view };
        ThemeManager.ApplyBackdrop(window, view);

        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Blur);
        ThemeManager.ApplyBackdrop(window);

        Assert.Same(Brushes.Red, view.Background);
        Assert.DoesNotContain(window.Classes, BackdropClasses.Contains);
    }

    [AvaloniaFact]
    public void Transparent_KeepsWhatTheViewSetsLaterUnderneath()
    {
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Transparent);
        var view = new Border { Background = Brushes.Red };
        var window = new Window { Content = view };
        ThemeManager.ApplyBackdrop(window, view);

        // As a window's code-behind does for the light or glass theme
        view.Background = Brushes.Blue;
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Blur);
        ThemeManager.ApplyBackdrop(window);

        Assert.Same(Brushes.Blue, view.Background);
    }

    [AvaloniaFact]
    public void GlassTheme_KeepsTheBlurWhateverTheSetting()
    {
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Transparent);
        Settings.Theme.GlassTheme = true;
        var view = new Border { Background = Brushes.Red };
        var window = new Window { Content = view };

        ThemeManager.ApplyBackdrop(window, view);

        Assert.Same(Brushes.Red, view.Background);
        Assert.DoesNotContain(window.Classes, BackdropClasses.Contains);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Blur_SeeThroughInstead_PaintsTheViewOnlyWhereTheDesktopMayNotBlur(bool givesBackdrops)
    {
        var previous = Application.Current!.DataContext;
        Application.Current.DataContext = new CoreViewModel(new Desktop { GivesBackdrops = givesBackdrops },
            _ => new ImageModel());
        try
        {
            WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Blur);
            var view = new Border { Background = Brushes.Red };
            var window = new Window { Content = view };
            // As a headless window reports it, and as X11 and Wayland do on a desktop that does not blur
            Assert.Equal(WindowTransparencyLevel.Transparent, window.ActualTransparencyLevel);

            ThemeManager.ApplyBackdrop(window, view);

            var expected = givesBackdrops
                ? Colors.Red
                : ((SolidColorBrush)BackgroundManager.GetToolWindowBg()).Color;
            Assert.Equal(expected, Assert.IsAssignableFrom<ISolidColorBrush>(view.Background).Color);
        }
        finally
        {
            Application.Current.DataContext = previous;
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Blur_SeeThroughInstead_PaintsTheWindowOnlyWhereTheDesktopMayNotBlur(bool givesBackdrops)
    {
        WithDesktop(givesBackdrops, WindowBackdrop.Blur, window =>
        {
            Assert.Equal(!givesBackdrops, IsPainted(window));
            Assert.Equal(givesBackdrops, Part<ExperimentalAcrylicBorder>(window, "PART_AcrylicBorder").IsVisible);
        });
    }

    [AvaloniaFact]
    public void Blur_SolidInstead_LeavesTheWindowToAvaloniasOwnFallback()
    {
        // A headless window that asks for a blur is solid once shown
        WithDesktop(false, WindowBackdrop.Blur, static window => Assert.False(IsPainted(window)), isSeeThrough: false);
    }

    // X11 and Wayland leave a window see-through that asks for no transparency
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void None_SeeThroughInstead_PaintsTheWindowOnlyWhereTheDesktopMayNotBlur(bool givesBackdrops)
    {
        WithDesktop(givesBackdrops, WindowBackdrop.None,
            window => Assert.Equal(!givesBackdrops, IsPainted(window)));
    }

    [AvaloniaFact]
    public void Transparent_WhereTheDesktopMayNotBlur_StaysSeeThroughAsChosen()
    {
        WithDesktop(false, WindowBackdrop.Transparent, static window => Assert.False(IsPainted(window)));
    }

    [AvaloniaFact]
    public void ChoosingTransparent_WhereTheDesktopMayNotBlur_TakesThePaintOff()
    {
        WithDesktop(false, WindowBackdrop.Blur, static window =>
        {
            WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Transparent);
            ThemeManager.ApplyBackdrop(window);

            Assert.False(IsPainted(window));
        });
    }

    /// <summary>
    /// Runs <paramref name="check"/> on a shown window without a background view, as a Main Window is.
    /// </summary>
    private static void WithDesktop(bool givesBackdrops, WindowBackdrop backdrop, Action<Window> check,
        bool isSeeThrough = true)
    {
        var previous = Application.Current!.DataContext;
        Application.Current.DataContext = new CoreViewModel(new Desktop { GivesBackdrops = givesBackdrops },
            _ => new ImageModel());
        WindowBackdrops.Write(Settings.Theme, backdrop);
        var window = new Window();
        if (isSeeThrough)
        {
            // Whatever the backdrop asks for, as a desktop makes it that does not blur
            window.TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        }

        ThemeManager.ApplyBackdrop(window);
        window.Show();
        try
        {
            Assert.Equal(isSeeThrough ? WindowTransparencyLevel.Transparent : WindowTransparencyLevel.None,
                window.ActualTransparencyLevel);
            check(window);
        }
        finally
        {
            window.Close();
            Application.Current.DataContext = previous;
        }
    }

    private static bool IsPainted(Window window)
    {
        var paint = Part<Border>(window, "PART_MissingBackdrop");
        Assert.True(window.TryFindResource("WindowFallbackColor", window.ActualThemeVariant, out var color));
        Assert.Equal(color, Assert.IsAssignableFrom<ISolidColorBrush>(paint.Background).Color);
        return paint.IsVisible;
    }

    private static T Part<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), part => part.Name == name);

    private sealed class Desktop : TestTabServices.OrdinalPlatform, IPlatformSpecificService
    {
        public bool GivesBackdrops { get; init; }
    }

    [AvaloniaFact]
    public void None_PaintsTheViewWithTheToolWindowBackground()
    {
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.None);
        var view = new Border { Background = Brushes.Red };
        var window = new Window { Content = view };

        ThemeManager.ApplyBackdrop(window, view);

        var expected = (SolidColorBrush)BackgroundManager.GetToolWindowBg();
        Assert.Equal(expected.Color, Assert.IsType<SolidColorBrush>(view.Background).Color);
        Assert.Contains(ThemeManager.BackdropNoneClass, window.Classes);
    }

    [AvaloniaFact]
    public void Mica_KeepsTheViewsOwnBackground()
    {
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Mica);
        var view = new Border { Background = Brushes.Red };
        var window = new Window { Content = view };

        ThemeManager.ApplyBackdrop(window, view);

        Assert.Same(Brushes.Red, view.Background);
        if (WindowBackdrops.IsMicaSupported)
        {
            Assert.Contains(ThemeManager.BackdropMicaClass, window.Classes);
        }
        else
        {
            Assert.DoesNotContain(window.Classes, BackdropClasses.Contains);
        }
    }

    [AvaloniaFact]
    public void SwitchingBackdrop_LeavesOnlyOneClass()
    {
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Mica);
        var window = new Window();
        ThemeManager.ApplyBackdrop(window);

        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Transparent);
        ThemeManager.ApplyBackdrop(window);

        Assert.Contains(ThemeManager.BackdropTransparentClass, window.Classes);
        Assert.DoesNotContain(ThemeManager.BackdropMicaClass, window.Classes);
        Assert.DoesNotContain(ThemeManager.BackdropNoneClass, window.Classes);
    }

    [AvaloniaFact]
    public void WindowTemplate_HasTheFallbackThatPaintsAnOpaqueWindow()
    {
        // Avalonia paints TransparencyBackgroundFallback into this part when the window gets no transparency, as
        // with the None backdrop; without it, an opaque window shows black where nothing is drawn
        var window = new Window();
        window.Show();
        try
        {
            Assert.Contains(window.GetVisualDescendants(),
                static v => v is Border { Name: "PART_TransparencyFallback" });
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void TransparentImageBackground_ClearUnderMica_TintedUnderNone()
    {
        Assert.SkipUnless(WindowBackdrops.IsMicaSupported, "Mica needs Windows 11");

        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Mica);
        var underMica = Assert.IsType<SolidColorBrush>(BackgroundManager.DetermineAndGetTransparentBg());
        Assert.Equal(Colors.Transparent, underMica.Color);

        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.None);
        var underNone = Assert.IsType<SolidColorBrush>(BackgroundManager.DetermineAndGetTransparentBg());
        Assert.NotEqual(Colors.Transparent, underNone.Color);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void StartUpMenu_FollowsTheBackdropWhileShown(bool dark)
    {
        var application = Application.Current!;
        var previousTheme = application.RequestedThemeVariant;
        var theme = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        application.RequestedThemeVariant = theme;
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Blur);
        var menu = new StartUpMenu();
        var window = new Window { Content = menu };
        ThemeManager.ApplyBackdrop(window);
        window.Show();
        try
        {
            AssertBackground("StartUpMenuBackground");

            WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Transparent);
            ThemeManager.ApplyBackdrop(window);
            AssertBackground("StartUpMenuBackgroundNoTransparency");

            WindowBackdrops.Write(Settings.Theme, WindowBackdrop.None);
            ThemeManager.ApplyBackdrop(window);
            AssertBackground("StartUpMenuBackground");
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = previousTheme;
        }

        return;

        void AssertBackground(string key)
        {
            Assert.True(application.TryGetResource(key, theme, out var expected));
            if (expected is Color color)
            {
                Assert.Equal(color, Assert.IsAssignableFrom<ISolidColorBrush>(menu.Background).Color);
            }
            else
            {
                Assert.Same(expected, menu.Background);
            }
        }
    }

    [AvaloniaTheory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void Blur_IsTintedLightOnlyInTheLightTheme(bool dark, bool glass, bool isLight)
    {
        Settings.Theme.Dark = dark;
        Settings.Theme.GlassTheme = glass;
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Blur);
        var window = new Window();
        ThemeManager.ApplyBackdrop(window);
        window.Show();
        try
        {
            var tint = window.GetVisualDescendants().OfType<ExperimentalAcrylicBorder>()
                .First(static b => b.Name is "PART_AcrylicBorder").Material.TintColor;

            Assert.Equal(isLight, window.Classes.Contains(ThemeManager.BackdropLightClass));
            Assert.Equal(!isLight, tint == Colors.Black);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void LeavingTheLightTheme_TakesTheLightTintOff()
    {
        Settings.Theme.Dark = false;
        var window = new Window();
        ThemeManager.ApplyBackdrop(window);

        Settings.Theme.Dark = true;
        ThemeManager.ApplyBackdrop(window);

        Assert.DoesNotContain(ThemeManager.BackdropLightClass, window.Classes);
    }
}
