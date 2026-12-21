using Avalonia.Controls;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Threading;
using PicView.Avalonia.Views.UC.Previews;

namespace PicView.Tests.Views;

/// <summary>
/// The mini windows of the Interface settings: the buttons that fade in on mouse hover, crossed out when disabled;
/// the interface shown; and no interface.
/// </summary>
[Collection("Sequential")]
public class InterfacePreviewsTests
{
    public InterfacePreviewsTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void FadeButtons_ByDefault_ShowsTheButtonsWhole()
    {
        var preview = new FadeButtonsPreview();

        Assert.False(preview.IsCrossedOut);
        Assert.True(preview.FindControl<Control>("FadeButtons")!.IsVisible);
        Assert.False(preview.FindControl<Control>("Cut")!.IsVisible);
        Assert.Null(preview.FindControl<Border>("Frame")!.Clip);
    }

    [AvaloniaFact]
    public void FadeButtons_CrossedOut_CutsTheWindowApart()
    {
        var preview = new FadeButtonsPreview { IsCrossedOut = true };

        Assert.True(preview.FindControl<Control>("FadeButtons")!.IsVisible);
        Assert.True(preview.FindControl<Control>("Cut")!.IsVisible);
        Assert.NotNull(preview.FindControl<Border>("Frame")!.Clip);

        preview.IsCrossedOut = false;

        Assert.False(preview.FindControl<Control>("Cut")!.IsVisible);
        Assert.Null(preview.FindControl<Border>("Frame")!.Clip);
    }

    [AvaloniaFact]
    public void FadeButtons_WinLook_ShowsTheWindowButtons()
    {
        var preview = new FadeButtonsPreview { IsMacLook = false };

        Assert.True(preview.FindControl<Control>("WindowButtons")!.IsVisible);
        Assert.False(preview.FindControl<Control>("MacLights")!.IsVisible);
    }

    [AvaloniaFact]
    public void FadeButtons_MacLook_ShowsTheLights()
    {
        var preview = new FadeButtonsPreview { IsMacLook = true };

        Assert.True(preview.FindControl<Control>("MacLights")!.IsVisible);
        Assert.False(preview.FindControl<Control>("WindowButtons")!.IsVisible);
    }

    [AvaloniaFact]
    public void Interface_WinLook_ShowsTheWindowButtons()
    {
        var preview = new InterfacePreview { IsMacLook = false };

        Assert.True(preview.FindControl<Control>("WinWindowButtons")!.IsVisible);
        Assert.False(preview.FindControl<Control>("MacLights")!.IsVisible);
    }

    [AvaloniaFact]
    public void Interface_MacLook_ShowsTheLights()
    {
        var preview = new InterfacePreview { IsMacLook = true };

        Assert.True(preview.FindControl<Control>("MacLights")!.IsVisible);
        Assert.False(preview.FindControl<Control>("WinWindowButtons")!.IsVisible);
    }

    [AvaloniaFact]
    public void Previews_ResolveThemeBrushes()
    {
        var fade = new FadeButtonsPreview { IsCrossedOut = true };
        var shown = new InterfacePreview();
        var blank = new BlankPreview();
        var window = new Window { Content = new StackPanel { Children = { fade, shown, blank } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.NotNull(fade.FindControl<Border>("HoverBar")!.Background);
            Assert.NotNull(fade.FindControl<Border>("Cut")!.Background);
            Assert.NotNull(shown.FindControl<Border>("Titlebar")!.Background);
            Assert.NotNull(shown.FindControl<Border>("BottomBar")!.Background);
            Assert.NotNull(blank.FindControl<Border>("Frame")!.Background);
            Assert.NotNull(blank.FindControl<Image>("Logo")!.Source);
        }
        finally
        {
            window.Close();
        }
    }
}
