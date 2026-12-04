using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using PicView.Avalonia.ColorManagement;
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
}
