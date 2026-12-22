using Avalonia.Controls;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Gallery;
using PicView.Core.Navigation;
using PicView.Core.ViewModels;
using ImageViewer = PicView.Avalonia.Views.Components.ImageViewer;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;

namespace PicView.Avalonia.Input;

/// <summary>
/// Gives the Contextual Actions their meaning in each <see cref="InputMode"/> of a window.
/// </summary>
public sealed class ContextualActionHandler(MainWindow window, MainWindowViewModel vm) : IContextualActionHandler
{
    public const string Confirm = "Confirm";

    /// <summary>
    /// Not a bindable Contextual Action: dispatch gives it to the fixed <see cref="InputDispatch.CancelKeybind"/>.
    /// </summary>
    public const string Cancel = "Cancel";
    public const string PlayPause = "PlayPause";

    // Frame Step and Playback Speed of an animated image
    public const string NextFrame = "NextFrame";
    public const string PrevFrame = "PrevFrame";
    public const string SpeedUp = "SpeedUp";
    public const string SlowDown = "SlowDown";
    public const string ResetSpeed = "ResetSpeed";

    /// <summary>
    /// Not a bindable Contextual Action: dispatch gives it to the fixed <see cref="InputDispatch.CopyKeybind"/>.
    /// </summary>
    public const string Copy = "Copy";

    /// <summary>
    /// Not a bindable Contextual Action: dispatch gives it to the fixed <see cref="InputDispatch.SaveKeybind"/>.
    /// </summary>
    public const string Save = "Save";

    // Move through the expanded gallery; Up and Down also scroll an image taller than the viewer
    public const string Up = "Up";
    public const string Down = "Down";
    public const string Left = "Left";
    public const string Right = "Right";

    /// <summary>
    /// Whether Up and Down scroll <paramref name="target"/>: the window's scrolling,
    /// <paramref name="isScrollingEnabled"/>, is on and the image is taller than the viewer. Otherwise they fall
    /// through to rotating the image.
    /// </summary>
    internal static bool ScrollsImage(bool isScrollingEnabled, IZoomScrollTarget? target) =>
        isScrollingEnabled && target is { IsImageTallerThanViewer: true };

    public async ValueTask<bool> TryRunAsync(InputMode mode, string contextualAction)
    {
        var activeTab = vm.WindowTabs.ActiveTab.CurrentValue;
        switch (mode, contextualAction)
        {
            case (InputMode.Dialog, Confirm):
                return TopPopUp(window.UIHelper.GetMainView?.MainPanel) is { } popUp &&
                       await popUp.ConfirmAsync().ConfigureAwait(false);
            case (InputMode.Dialog, Cancel):
                await CloseTopDialogAsync().ConfigureAwait(false);
                return true;

            // Save asks where to save, as Confirm does, instead of overwriting the image with its crop
            case (InputMode.Crop, Confirm):
            case (InputMode.Crop, Save):
                await activeTab.CropService.SaveCropAsAsync().ConfigureAwait(false);
                return true;
            case (InputMode.Crop, Cancel):
                activeTab.CropService.CloseCropControl();
                return true;
            case (InputMode.Crop, Copy):
                await activeTab.CropService.CopyCroppedImageAsync().ConfigureAwait(false);
                return true;

            case (InputMode.MotionPhoto, PlayPause)
                when activeTab.CurrentView.Value is NavigableView { Viewer: ImageViewer imageViewer }:
                imageViewer.ToggleMotionPhotoPlayPause();
                return true;
            case (InputMode.MotionPhoto, Cancel)
                when activeTab.CurrentView.Value is NavigableView { Viewer: ImageViewer imageViewer }:
                // A stopped motion photo leaves Cancel to the next mode
                return imageViewer.StopMotionPhotoIfPlaying();

            // The sphere claims the turning, the drift and Escape while it is up, and only Escape while it opens
            case (InputMode.Panorama, PlayPause or Left or Right or Up or Down or Cancel)
                when activeTab.CurrentView.Value is NavigableView { Viewer: ImageViewer imageViewer }:
                return RunPanorama(imageViewer, contextualAction);

            // An animated image claims these and nothing else, so its other Keybinds fall through as usual
            case (InputMode.AnimatedImage, PlayPause or NextFrame or PrevFrame or SpeedUp or SlowDown or ResetSpeed):
                return AnimatedImageActions.TryRun(window, vm, contextualAction);

            case (InputMode.Gallery, Up):
                activeTab.Gallery.Navigate(NavigateTo.Up);
                return true;
            case (InputMode.Gallery, Down):
                activeTab.Gallery.Navigate(NavigateTo.Down);
                return true;
            case (InputMode.Gallery, Left):
                activeTab.Gallery.Navigate(NavigateTo.Previous);
                return true;
            case (InputMode.Gallery, Right):
                activeTab.Gallery.Navigate(NavigateTo.Next);
                return true;
            case (InputMode.Gallery, Confirm):
                await GalleryHelper.GalleryClick(vm).ConfigureAwait(false);
                return true;
            case (InputMode.Gallery, Cancel):
                activeTab.Gallery.Switcher.ToggleExpanded();
                return true;

            // This window's scrolling, a field read of its view model, so a key press allocates nothing
            case (InputMode.Normal, Up)
                when ScrollsImage(vm.WindowSettings.IsScrollingEnabled.CurrentValue,
                    activeTab.CurrentView.Value as IZoomScrollTarget):
                await ViewerActions.ScrollLine(vm, down: false).ConfigureAwait(false);
                return true;
            case (InputMode.Normal, Down)
                when ScrollsImage(vm.WindowSettings.IsScrollingEnabled.CurrentValue,
                    activeTab.CurrentView.Value as IZoomScrollTarget):
                await ViewerActions.ScrollLine(vm, down: true).ConfigureAwait(false);
                return true;
            // Cancel in the Normal mode closes what Escape closes, which the KeybindRouter decides

            default:
                return false;
        }
    }

    /// <summary>How far one press of the arrow keys turns the view inside the sphere, in degrees.</summary>
    private const double PanoramaStepDegrees = 10;

    /// <summary>
    /// Gives the sphere the Contextual Actions it claims: the arrows turn the view, Space starts or stops its drift
    /// and Escape closes it. While it is opening only the flat image is up, so it claims Escape alone, which stops the
    /// open, and the arrows and Space mean what they mean there.
    /// </summary>
    private static bool RunPanorama(ImageViewer viewer, string contextualAction)
    {
        if (contextualAction is Cancel)
        {
            viewer.ClosePanoramaByUser();
            return true;
        }

        if (!viewer.IsPanoramaShown)
        {
            return false;
        }

        switch (contextualAction)
        {
            case PlayPause:
                viewer.TogglePanoramaAutoRotate();
                return true;
            case Left:
                viewer.RotatePanorama(-PanoramaStepDegrees, 0);
                return true;
            case Right:
                viewer.RotatePanorama(PanoramaStepDegrees, 0);
                return true;
            case Up:
                viewer.RotatePanorama(0, PanoramaStepDegrees);
                return true;
            case Down:
                viewer.RotatePanorama(0, -PanoramaStepDegrees);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Closes the drop-down menu, else the open pop-up, else the main menu.
    /// </summary>
    private async ValueTask CloseTopDialogAsync()
    {
        if (vm.TopTitlebarViewModel.DropDownMenu?.IsDropDownMenuVisible.CurrentValue ?? false)
        {
            vm.TopTitlebarViewModel.CloseDropDownMenu();
            return;
        }

        var animatedPopUp = TopPopUp(window.UIHelper.GetMainView?.MainPanel);
        if (animatedPopUp is not null)
        {
            await animatedPopUp.AnimatedClosing().ConfigureAwait(false);
            return;
        }

        vm.TopTitlebarViewModel.CloseMenu();
    }

    /// <summary>
    /// Returns the visible pop-up drawn on top in <paramref name="mainPanel"/>, if any.
    /// </summary>
    internal static AnimatedPopUp? TopPopUp(Panel? mainPanel)
    {
        if (mainPanel is null)
        {
            return null;
        }

        // Indexed, since every Keybind asks
        var children = mainPanel.Children;
        for (var i = children.Count - 1; i >= 0; i--)
        {
            if (children[i] is AnimatedPopUp { IsVisible: true } popUp)
            {
                return popUp;
            }
        }

        return null;
    }
}
