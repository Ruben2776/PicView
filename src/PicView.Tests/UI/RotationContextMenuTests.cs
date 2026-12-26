using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using PicView.Avalonia.Views.Menu;
using PicView.Avalonia.Views.UC.Buttons;
using PicView.Core.Config;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;

namespace PicView.Tests.UI;

/// <summary>
/// The bottom bar's zoom and rotation menu shows the zoom presets for the active tab's zoom when it opens.
/// </summary>
public class RotationContextMenuTests
{
    public RotationContextMenuTests() => SetDefaults();

    [AvaloniaFact]
    public void FirstRightClick_OnAToolbarButton_ShowsTheActiveTabsZoom()
    {
        var vm = new MainWindowViewModel(null!, null!, null!, null!);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        tab.Display(TabViewsHarness.BitmapModel("a.jpg"));
        tab.Zoom.SetFitScale(0.494);
        var zoomIn = ToolbarButtonFactory.Create(ToolbarButtonIds.ZoomIn)!;
        // Headless has no popup windows, so the menu opens in a popup overlay layer, as in BottomBarTests
        var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = zoomIn };
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
        var window = new Window { Content = layers, DataContext = vm };
        window.Show();
        try
        {
            Assert.True(zoomIn.IsEffectivelyEnabled);
            // The first right-click sets the shared menu and opens it by hand
            zoomIn.RaiseEvent(new ContextRequestedEventArgs());

            var menu = Assert.IsType<RotationContextMenu>(zoomIn.ContextMenu);
            Assert.True(menu.IsOpen);
            Assert.Equal("49%", menu.ZoomFitItem.Header);
            menu.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Panorama_AllowsResettingZoomWhileRotationIsDisabled()
    {
        TabViewsHarness.WithWindow((_, vm, tab) =>
        {
            tab.Display(TabViewsHarness.BitmapModel("a.jpg"));
            var menu = new RotationContextMenu { DataContext = vm };
            Assert.True(menu.Rotation90Item.IsEnabled);

            tab.SetPanoramaOpen(true);

            Assert.False(menu.Rotation90Item.IsEnabled);
            Assert.True(menu.ZoomFitItem.IsEnabled);
        });
    }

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
