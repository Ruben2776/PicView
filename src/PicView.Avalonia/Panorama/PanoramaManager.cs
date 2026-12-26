using PicView.Avalonia.Views.Components;
using PicView.Core.Keybindings;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Panorama;

/// <summary>
/// Opens and closes the sphere of a 360 photo in the active tab's viewer, for the Action and the menu button.
/// </summary>
public static class PanoramaManager
{
    /// <summary>
    /// Opens the active tab's image as a sphere, or closes it, as the user's choice, when it is opening or open. Does
    /// nothing when the Panorama Action is unavailable, or when the tab shows a pair.
    /// </summary>
    public static async ValueTask ToggleAsync(MainWindowViewModel vm)
    {
        if (!vm.Availability.Allows(Actions.Panorama) || ViewerOf(vm) is not { } viewer)
        {
            return;
        }

        await viewer.TogglePanoramaAsync().ConfigureAwait(true);
    }

    private static ImageViewer? ViewerOf(MainWindowViewModel vm)
    {
        var activeTab = vm.WindowTabs.ActiveTab.CurrentValue;
        // A pair blends two pictures into one, which is not the sphere of either of them
        return activeTab is { IsShowingPair.CurrentValue: false } &&
               activeTab.ViewKind.Value is TabViewKind.ImageViewer &&
               activeTab.CurrentView.Value is NavigableView { Viewer: ImageViewer viewer }
            ? viewer
            : null;
    }
}