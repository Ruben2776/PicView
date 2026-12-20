using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.Views.UC.Previews;

namespace PicView.Tests.Views;

/// <summary>
/// The mini window that shows the buttons that fade in on mouse hover, or the logo alone without them.
/// </summary>
[Collection("Sequential")]
public class FadeButtonsPreviewTests
{
    [AvaloniaFact]
    public void ShowsButtons_ShowsTheFadeButtons()
    {
        var preview = new FadeButtonsPreview { ShowsButtons = true };

        Assert.True(preview.FindControl<Control>("FadeButtons")!.IsVisible);
    }

    [AvaloniaFact]
    public void WithoutButtons_ShowsTheLogoAlone()
    {
        var preview = new FadeButtonsPreview { ShowsButtons = false };

        Assert.False(preview.FindControl<Control>("FadeButtons")!.IsVisible);
        Assert.True(preview.FindControl<Control>("Logo")!.IsVisible);
    }

    [AvaloniaFact]
    public void ShowsButtons_DefaultsToTrue()
    {
        Assert.True(new FadeButtonsPreview().ShowsButtons);
    }

    [AvaloniaFact]
    public void Preview_ResolvesThemeBrushes()
    {
        var preview = new FadeButtonsPreview();
        var window = new Window { Content = preview };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.NotNull(preview.FindControl<Border>("Frame")!.Background);
            Assert.NotNull(preview.FindControl<Border>("HoverBar")!.Background);
            Assert.NotNull(preview.FindControl<Border>("ArrowLeft")!.Background);
            Assert.NotNull(preview.FindControl<Image>("Logo")!.Source);
        }
        finally
        {
            window.Close();
        }
    }
}
