using Avalonia.Controls;
using Avalonia.Interactivity;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Views.UC.Menus;

/// <summary>
/// The bottom bar's menu for zoom and rotation toolbar buttons; see <see cref="ToolbarContextMenu"/>.
/// </summary>
public partial class RotationContextMenu : ContextMenu
{
    public RotationContextMenu()
    {
        InitializeComponent();
        // Opened, not Opening: a toolbar button opens the menu by hand on its first right-click, which skips Opening
        Opened += OnOpened;
    }

    private void OnOpened(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            ShowZoom(vm.WindowTabs.ActiveTab.CurrentValue.Zoom, Settings.Zoom.AvoidZoomingOut);
        }
    }

    /// <summary>
    /// Shows the zoom presets for <paramref name="zoom"/>: the fit item names the Zoom Level it returns to, the
    /// item at the current Zoom Level is checked, and 50% is hidden while zooming out is avoided.
    /// </summary>
    internal void ShowZoom(TabZoom zoom, bool avoidsZoomingOut)
    {
        ZoomFitItem.Header = $"{zoom.FitLevel}%";
        ZoomFitItem.IsChecked = zoom.IsAtFit;
        Zoom50Item.IsChecked = zoom.IsAtLevel(50);
        Zoom100Item.IsChecked = zoom.IsAtLevel(100);
        Zoom150Item.IsChecked = zoom.IsAtLevel(150);
        Zoom200Item.IsChecked = zoom.IsAtLevel(200);
        Zoom50Item.IsVisible = !avoidsZoomingOut;
    }

    protected override Type StyleKeyOverride => typeof(ContextMenu);
}
