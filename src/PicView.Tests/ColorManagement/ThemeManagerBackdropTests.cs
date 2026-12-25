using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls.Acrylic;
using PicView.Avalonia.Views.Components;
using PicView.Core.ColorHandling;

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
    [InlineData(false, false, "#E7E9EC")]
    [InlineData(true, false, "#000000")]
    [InlineData(false, true, "#DAEAF8")]
    [InlineData(true, true, "#DAEAF8")]
    public void Blur_UsesTheTintOfTheChosenTheme(bool dark, bool glass, string expectedTint)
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

            Assert.Equal(!dark && !glass, window.Classes.Contains(ThemeManager.BackdropLightClass));
            Assert.Equal(glass, window.Classes.Contains(ThemeManager.GlassClass));
            Assert.Equal(Color.Parse(expectedTint), tint);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void GlassPalette_UsesTranslucentSurfacesOverAnOpaqueFallback()
    {
        var application = Application.Current!;
        var variant = ThemeManager.GlassVariant;
        Assert.True(application.TryGetResource("WindowFallbackColor", variant, out var fallback));
        Assert.Equal(byte.MaxValue, Assert.IsType<Color>(fallback).A);

        string[] surfaces =
        [
            "WindowMainBackgroundColor", "WindowTitleBackgroundColor", "TitleBarBackgroundColor",
            "BottomBarBackgroundColor", "StartUpMenuBackground"
        ];
        foreach (var key in surfaces)
        {
            Assert.True(application.TryGetResource(key, variant, out var value), key);
            var brush = Assert.IsAssignableFrom<IGradientBrush>(value);
            Assert.Contains(brush.GradientStops, stop => stop.Color.A is > 0 and < 255);
        }
    }

    [AvaloniaFact]
    public void HoverBar_SwitchingGlassOnAndOff_BlursOnlyInGlass()
    {
        var application = Application.Current!;
        var previousTheme = application.RequestedThemeVariant;
        var bar = new HoverBar { IsVisible = true, Opacity = 1 };
        var stripe = new Border { Background = Brushes.Coral, Width = 380 };
        var window = new Window
        {
            Width = 850,
            Height = 200,
            Content = new Panel
            {
                Children =
                {
                    new Border { Background = Brushes.DarkSlateBlue },
                    stripe,
                    bar
                }
            }
        };
        try
        {
            Switch(ThemeChoice.Light);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(bar.GetVisualDescendants().OfType<AcrylicBackdrop>());

            Switch(ThemeChoice.Glass);
            var frost = Assert.Single(bar.GetVisualDescendants().OfType<AcrylicBackdrop>());
            Assert.False(frost.IsHitTestVisible);
            Assert.True(frost.Bounds.Width > 0);
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            // The stripe ends under the plain part of the track. A blurred edge has intermediate
            // colors there, while a transparent fill would preserve the sharp step.
            using (var buffer = frame.Lock())
            {
                var edge = (int)stripe.Bounds.Right;
                var row = buffer.Size.Height / 2 * buffer.RowBytes;
                var red = buffer.Format == PixelFormat.Rgba8888 ? 0 : 2;
                int RedAt(int x) => Marshal.ReadByte(buffer.Address, row + x * 4 + red);

                Assert.InRange(RedAt(edge), RedAt(edge + 20) + 3, RedAt(edge - 20) - 3);
            }

            Switch(ThemeChoice.Dark);
            Assert.Empty(bar.GetVisualDescendants().OfType<AcrylicBackdrop>());
            Assert.False(window.Classes.Contains(ThemeManager.GlassClass));
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = previousTheme;
        }

        void Switch(ThemeChoice choice)
        {
            ThemeChoices.Write(Settings.Theme, choice);
            ThemeManager.ApplyTheme();
            ThemeManager.ApplyBackdrop(window);
            Dispatcher.UIThread.RunJobs();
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
