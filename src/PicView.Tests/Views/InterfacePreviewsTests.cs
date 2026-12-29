using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.Views.UC.Previews;

namespace PicView.Tests.Views;

/// <summary>
/// The mini windows of the Interface settings: the buttons that fade in on mouse hover, crossed out when disabled;
/// the interface shown; and no interface. And the hover bar and the bottom toolbar, each alone, crossed out when hidden.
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
    public void HoverBar_ByDefault_ShowsTheBarWhole()
    {
        var preview = new HoverBarPreview();

        Assert.False(preview.IsCrossedOut);
        Assert.False(preview.FindControl<Control>("Cut")!.IsVisible);
        Assert.Null(preview.FindControl<Border>("Bar")!.Clip);
    }

    [AvaloniaFact]
    public void HoverBar_CrossedOut_CutsTheBarApart()
    {
        var preview = new HoverBarPreview { IsCrossedOut = true };

        Assert.True(preview.FindControl<Control>("Bar")!.IsVisible);
        Assert.True(preview.FindControl<Control>("Cut")!.IsVisible);
        Assert.NotNull(preview.FindControl<Border>("Bar")!.Clip);

        preview.IsCrossedOut = false;

        Assert.False(preview.FindControl<Control>("Cut")!.IsVisible);
        Assert.Null(preview.FindControl<Border>("Bar")!.Clip);
    }

    [AvaloniaFact]
    public void BottomBar_ByDefault_ShowsTheBarWhole()
    {
        var preview = new BottomBarPreview();

        Assert.False(preview.IsCrossedOut);
        Assert.False(preview.FindControl<Control>("Cut")!.IsVisible);
        Assert.Null(preview.FindControl<Border>("Bar")!.Clip);
    }

    [AvaloniaFact]
    public void BottomBar_CrossedOut_CutsTheBarApart()
    {
        var preview = new BottomBarPreview { IsCrossedOut = true };

        Assert.True(preview.FindControl<Control>("Bar")!.IsVisible);
        Assert.True(preview.FindControl<Control>("Cut")!.IsVisible);
        Assert.NotNull(preview.FindControl<Border>("Bar")!.Clip);

        preview.IsCrossedOut = false;

        Assert.False(preview.FindControl<Control>("Cut")!.IsVisible);
        Assert.Null(preview.FindControl<Border>("Bar")!.Clip);
    }

    [AvaloniaFact]
    public void CrossedOut_TheGapRunsAlongTheLine()
    {
        var fade = new FadeButtonsPreview { IsCrossedOut = true };
        var hoverBar = new HoverBarPreview { IsCrossedOut = true };
        var bottomBar = new BottomBarPreview { IsCrossedOut = true };
        var window = new Window { Content = new StackPanel { Children = { fade, hoverBar, bottomBar } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            AssertGapAlongLine(fade, "Frame");
            AssertGapAlongLine(hoverBar, "Bar");
            AssertGapAlongLine(bottomBar, "Bar");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// The line has room on both sides over its whole length, and what it cuts apart shows again just past the gap.
    /// </summary>
    private static void AssertGapAlongLine(Control preview, string cutApart)
    {
        var line = preview.FindControl<Border>("Cut")!;
        var target = preview.FindControl<Border>(cutApart)!;
        var bounds = new Rect(target.Bounds.Size);
        var middle = line.Bounds.Height / 2;
        var checkedPoints = 0;
        for (var x = 0.0; x <= line.Bounds.Width; x += 5)
        {
            foreach (var (away, isShown) in new[] { (0, false), (-3, false), (3, false), (-5, true), (5, true) })
            {
                var point = line.TranslatePoint(new Point(x, middle + away), target)!.Value;
                if (!bounds.Contains(point))
                {
                    continue;
                }

                Assert.True(isShown == target.Clip!.FillContains(point), $"{preview.GetType().Name}: {away} from the line at {point}");
                checkedPoints++;
            }
        }

        Assert.True(checkedPoints > 50);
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
        var hoverBar = new HoverBarPreview { IsCrossedOut = true };
        var bottomBar = new BottomBarPreview { IsCrossedOut = true };
        var window = new Window { Content = new StackPanel { Children = { fade, shown, blank, hoverBar, bottomBar } } };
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
            Assert.NotNull(hoverBar.FindControl<Border>("Bar")!.Background);
            Assert.NotNull(hoverBar.FindControl<Border>("Cut")!.Background);
            Assert.NotNull(bottomBar.FindControl<Border>("Bar")!.Background);
            Assert.NotNull(bottomBar.FindControl<Border>("Cut")!.Background);
        }
        finally
        {
            window.Close();
        }
    }
}
