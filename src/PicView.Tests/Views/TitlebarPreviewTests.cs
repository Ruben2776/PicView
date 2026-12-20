using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using PicView.Avalonia.Views.UC.Previews;
using PicView.Core.Config;

namespace PicView.Tests.Views;

/// <summary>
/// The mini window that shows a titlebar style, in the look of the platform: Windows and Linux share one look,
/// macOS has its own.
/// </summary>
[Collection("Sequential")]
public class TitlebarPreviewTests
{
    private static bool Shown(TitlebarPreview preview, string name) => preview.FindControl<Control>(name)!.IsVisible;

    [AvaloniaFact]
    public void Standard_WinLook_ShowsAllButtons()
    {
        var preview = new TitlebarPreview { IsMacLook = false, TitlebarStyle = TitlebarStyle.Standard };

        Assert.True(Shown(preview, "WinLeftButtons"));
        Assert.True(Shown(preview, "WinTabButtons"));
        Assert.True(Shown(preview, "WinWindowButtons"));
        Assert.False(Shown(preview, "MacLights"));
        Assert.False(Shown(preview, "MacRightButtons"));
        Assert.Equal(HorizontalAlignment.Left, preview.FindControl<Control>("Title")!.HorizontalAlignment);
    }

    [AvaloniaFact]
    public void Simple_WinLook_ShowsOnlyWindowButtons_AndCentersTheTitle()
    {
        var preview = new TitlebarPreview { IsMacLook = false, TitlebarStyle = TitlebarStyle.Simple };

        Assert.True(Shown(preview, "WinWindowButtons"));
        Assert.False(Shown(preview, "WinLeftButtons"));
        Assert.False(Shown(preview, "WinTabButtons"));
        Assert.False(Shown(preview, "MacLights"));
        Assert.Equal(HorizontalAlignment.Center, preview.FindControl<Control>("Title")!.HorizontalAlignment);
        var buttons = preview.FindControl<Panel>("WinWindowButtons")!.Children.OfType<Border>().ToList();
        Assert.NotEmpty(buttons);
        Assert.All(buttons, b => Assert.Equal(default, b.BorderThickness));
    }

    [AvaloniaFact]
    public void Standard_WinLook_DividesTheWindowButtons()
    {
        var preview = new TitlebarPreview { IsMacLook = false, TitlebarStyle = TitlebarStyle.Standard };

        var buttons = preview.FindControl<Panel>("WinWindowButtons")!.Children.OfType<Border>().ToList();
        Assert.All(buttons, b => Assert.NotEqual(0, b.BorderThickness.Left));
    }

    [AvaloniaFact]
    public void Standard_MacLook_ShowsLightsAndRightButtons()
    {
        var preview = new TitlebarPreview { IsMacLook = true, TitlebarStyle = TitlebarStyle.Standard };

        Assert.True(Shown(preview, "MacLights"));
        Assert.True(Shown(preview, "MacRightButtons"));
        Assert.False(Shown(preview, "WinLeftButtons"));
        Assert.False(Shown(preview, "WinTabButtons"));
        Assert.False(Shown(preview, "WinWindowButtons"));
    }

    [AvaloniaFact]
    public void Simple_MacLook_ShowsOnlyLights_AndCentersTheTitle()
    {
        var preview = new TitlebarPreview { IsMacLook = true, TitlebarStyle = TitlebarStyle.Simple };

        Assert.True(Shown(preview, "MacLights"));
        Assert.False(Shown(preview, "MacRightButtons"));
        Assert.False(Shown(preview, "WinWindowButtons"));
        Assert.Equal(HorizontalAlignment.Center, preview.FindControl<Control>("Title")!.HorizontalAlignment);
    }

    [AvaloniaFact]
    public void IsMacLook_DefaultsToThePlatform()
    {
        Assert.Equal(OperatingSystem.IsMacOS(), new TitlebarPreview().IsMacLook);
    }

    [AvaloniaFact]
    public void Preview_ResolvesThemeBrushes()
    {
        var preview = new TitlebarPreview();
        var window = new Window { Content = preview };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.NotNull(preview.FindControl<Border>("Frame")!.Background);
            Assert.NotNull(preview.FindControl<Border>("Strip")!.Background);
            Assert.NotNull(preview.FindControl<Image>("Logo")!.Source);
        }
        finally
        {
            window.Close();
        }
    }
}
