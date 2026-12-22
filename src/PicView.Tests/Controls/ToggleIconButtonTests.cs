using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Buttons;

namespace PicView.Tests.Controls;

[Collection("Sequential")]
public class ToggleIconButtonTests
{
    public ToggleIconButtonTests()
    {
        SetDefaults();
    }

    private static DrawingImage CreateTestIcon() =>
        new() { Drawing = new GeometryDrawing { Geometry = StreamGeometry.Parse("M 0 0 L 10 10") } };

    [AvaloniaFact]
    public void Icon_FollowsIsOn()
    {
        var off = CreateTestIcon();
        var on = CreateTestIcon();
        var button = new ToggleIconButton { OffIcon = off, OnIcon = on };

        Assert.Same(off, button.Icon);
        Assert.DoesNotContain(":on", button.Classes, StringComparer.Ordinal);

        button.IsOn = true;
        Assert.Same(on, button.Icon);
        Assert.Contains(":on", button.Classes, StringComparer.Ordinal);

        button.IsOn = false;
        Assert.Same(off, button.Icon);
        Assert.DoesNotContain(":on", button.Classes, StringComparer.Ordinal);
    }

    [AvaloniaFact]
    public void Background_IsAccentColorWhileOn()
    {
        var button = new ToggleIconButton { OffIcon = CreateTestIcon(), OnIcon = CreateTestIcon() };
        var window = new Window { Content = button };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var presenter = button.GetVisualDescendants().OfType<ContentPresenter>()
            .First(p => string.Equals(p.Name, "PART_ContentPresenter", StringComparison.Ordinal));

        button.IsOn = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(button.TryFindResource("AccentColor", out var accent));
        var background = Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Background);
        Assert.Equal(Assert.IsType<Color>(accent), background.Color);
        window.Close();
    }

    [AvaloniaFact]
    public void TopMostToolbarButton_ShowsThePinWhileOff()
    {
        var button = new TopMostToolbarButton();

        Assert.NotNull(button.Icon);
        Assert.Same(button.OffIcon, button.Icon);
        Assert.NotNull(button.LocalIconCopy);
    }

    [AvaloniaFact]
    public void AutoFitToolbarButton_ShowsItsIconOnAndOff()
    {
        var button = new AutoFitToolbarButton();

        Assert.NotNull(button.Icon);
        button.IsOn = true;
        Assert.NotNull(button.Icon);
        Assert.Same(button.OnIcon, button.Icon);
    }

    [AvaloniaFact]
    public void LoopingToolbarButton_ShowsItsIconOnAndOff()
    {
        var button = new LoopingToolbarButton();

        Assert.NotNull(button.Icon);
        button.IsOn = true;
        Assert.NotNull(button.Icon);
        Assert.Same(button.OnIcon, button.Icon);
    }

    [AvaloniaFact]
    public void ScrollToolbarButton_ShowsItsIconOnAndOff()
    {
        var button = new ScrollToolbarButton();

        Assert.NotNull(button.Icon);
        button.IsOn = true;
        Assert.NotNull(button.Icon);
        Assert.Same(button.OnIcon, button.Icon);
    }

    [AvaloniaFact]
    public void SideBySideToolbarButton_ShowsItsIconOnAndOff()
    {
        var button = new SideBySideToolbarButton();

        Assert.NotNull(button.Icon);
        button.IsOn = true;
        Assert.NotNull(button.Icon);
        Assert.Same(button.OnIcon, button.Icon);
    }
}
