using PicView.Avalonia.Views.UC;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Panorama;

/// <summary>
/// Opens and closes the sphere of a 360 photo in the active tab's viewer, for the Action and the menu button.
/// </summary>
public static class PanoramaManager
{
    /// <summary>Whether the active tab shows its image as a sphere.</summary>
    public static bool IsPanoramaActive(MainWindowViewModel vm) => ViewerOf(vm)?.IsPanoramaActive ?? false;

    /// <summary>
    /// Opens the active tab's image as a sphere, or closes it when it already is one. Does nothing when the image
    /// is not a panorama, or when the tab shows a pair.
    /// </summary>
    public static async ValueTask ToggleAsync(MainWindowViewModel vm)
    {
        if (ViewerOf(vm) is not { } viewer)
        {
            return;
        }

        if (viewer.IsPanoramaActive)
        {
            viewer.HidePanorama();
            return;
        }

        await viewer.ShowPanoramaAsync().ConfigureAwait(true);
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