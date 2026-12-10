using PicView.Avalonia.Views.UC.Menus;
using PicView.Core.Sizing;

namespace PicView.Tests.UI;

/// <summary>
/// The bottom bar's zoom and rotation menu shows the zoom presets for the active tab's zoom when it opens.
/// </summary>
public class RotationContextMenuTests
{
    public RotationContextMenuTests() => SetDefaults();

    [AvaloniaFact]
    public void ShowZoom_AtTheFit_LabelsAndChecksTheFitItem()
    {
        var menu = new RotationContextMenu();
        using var zoom = new TabZoom();
        zoom.SetFitScale(0.494);

        menu.ShowZoom(zoom, avoidsZoomingOut: false);

        Assert.Equal("49%", menu.ZoomFitItem.Header);
        Assert.True(menu.ZoomFitItem.IsChecked);
        Assert.False(menu.Zoom100Item.IsChecked);
    }

    [AvaloniaFact]
    public void ShowZoom_AtAPreset_ChecksOnlyThatPreset()
    {
        var menu = new RotationContextMenu();
        using var zoom = new TabZoom();
        zoom.SetFitScale(0.5);
        zoom.SetFactor(3); // 150%

        menu.ShowZoom(zoom, avoidsZoomingOut: false);

        Assert.True(menu.Zoom150Item.IsChecked);
        Assert.False(menu.ZoomFitItem.IsChecked);
        Assert.False(menu.Zoom100Item.IsChecked);
    }

    [AvaloniaFact]
    public void ShowZoom_FitAtAPresetLevel_ChecksOnlyTheFitItem()
    {
        var menu = new RotationContextMenu();
        using var zoom = new TabZoom();
        zoom.SetFitScale(1);

        menu.ShowZoom(zoom, avoidsZoomingOut: false);

        Assert.Equal("100%", menu.ZoomFitItem.Header);
        Assert.True(menu.ZoomFitItem.IsChecked);
        Assert.False(menu.Zoom100Item.IsChecked);
    }

    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ShowZoom_AvoidingZoomingOut_HidesFiftyPercent(bool avoids, bool visible)
    {
        var menu = new RotationContextMenu();
        using var zoom = new TabZoom();

        menu.ShowZoom(zoom, avoids);

        Assert.Equal(visible, menu.Zoom50Item.IsVisible);
    }
}
