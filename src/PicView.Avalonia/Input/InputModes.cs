using PicView.Avalonia.CustomControls;
using PicView.Core.ImageDecoding;
using PicView.Core.ViewModels;
using ImageViewer = PicView.Avalonia.Views.Components.ImageViewer;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;

namespace PicView.Avalonia.Input;

/// <summary>
/// Works out a window's <see cref="InputMode"/> from what is open in it and in its active tab.
/// Nothing is stored, so the mode cannot go stale. Call on the UI thread.
/// </summary>
public static class InputModes
{
    public static InputModeState StateOf(MainWindow window)
    {
        if (window.DataContext is not MainWindowViewModel vm)
        {
            return new InputModeState(IsDialogOpen: IsPopUpOpen(window));
        }

        var activeTab = vm.WindowTabs.ActiveTab.CurrentValue;
        return new InputModeState(
            IsDialogOpen: IsPopUpOpen(window) || IsMenuOpen(vm),
            IsRenaming: vm.IsEditableTitlebarOpen.CurrentValue,
            IsCropping: activeTab?.CropService?.IsCropping ?? false,
            IsMotionPhotoActive: activeTab?.CurrentView.Value is NavigableView { Viewer: ImageViewer { IsMotionPhotoActive: true } },
            IsPanoramaActive: activeTab?.CurrentView.Value is NavigableView { Viewer: ImageViewer { IsPanoramaActive: true } },
            IsAnimatedImageActive: IsAnimated(activeTab?.Model?.ImageType) ||
                                   IsAnimated(activeTab?.SecondaryImageType.CurrentValue),
            IsGalleryExpanded: activeTab?.Gallery.IsGalleryExpanded.CurrentValue ?? false);
    }

    /// <summary>
    /// The image beside the shown one counts, since both play and are paused, stepped and sped up together.
    /// </summary>
    private static bool IsAnimated(ImageType? imageType) =>
        imageType is ImageType.AnimatedGif or ImageType.AnimatedWebp or ImageType.AnimatedAvif;

    /// <summary>
    /// A pop-up stays in the main panel while it animates closed, and some are hidden instead of removed.
    /// </summary>
    private static bool IsPopUpOpen(MainWindow window) =>
        ContextualActionHandler.TopPopUp(window.UIHelper.GetMainView?.MainPanel) is not null;

    private static bool IsMenuOpen(MainWindowViewModel vm) =>
        (vm.TopTitlebarViewModel.DropDownMenu?.IsDropDownMenuVisible.CurrentValue ?? false) ||
        (vm.IsUIShown.Value && vm.TopTitlebarViewModel.IsMainMenuVisible.CurrentValue);
}
