using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.ImageTransformations;
using PicView.Core.Keybindings;
using PicView.Core.ViewModels;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;
using ImageViewer = PicView.Avalonia.Views.Components.ImageViewer;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;

namespace PicView.Avalonia.ImageTransformations;

/// <summary>
/// Turns and flips the image the window's active tab shows, through the tab's Orientation, and resets its zoom.
/// None of these act while the tab's gallery is expanded, since it covers the image.
/// </summary>
public static class RotationManager
{
    public static void ResetZoomAndRotations(MainWindowViewModel vm, MainWindow mainWindow)
    {
        if (!vm.Availability.Allows(Actions.ResetZoomAndRotations))
        {
            return;
        }

        // The sphere cannot be turned, so its reset only resets the view
        if (ResetsSphereView(vm))
        {
            return;
        }

        switch (vm.WindowTabs.ActiveTab.CurrentValue.CurrentView.Value)
        {
            case NavigableView { Viewer: { } viewer }:
                viewer.ResetZoomSlim();
                break;
            case CropControl cropControl:
                cropControl.ResetZoom();
                break;
        }

        Turn(vm, mainWindow, Actions.ResetZoomAndRotations, static orientation => orientation.TurnTo(0));
    }
    
    public static void ResetZoom(MainWindowViewModel vm)
    {
        if (!vm.Availability.Allows(Actions.ResetZoom))
        {
            return;
        }

        if (ResetsSphereView(vm))
        {
            return;
        }

        switch (vm.WindowTabs.ActiveTab.CurrentValue.CurrentView.Value)
        {
            case NavigableView { Viewer: { } viewer }:
                viewer.ResetZoom(Settings.Zoom.IsZoomAnimated);
                break;
            // The crop view zooms too (ADR-0027)
            case CropControl cropControl:
                cropControl.ResetZoom();
                break;
        }
    }

    /// <summary>
    /// Resets the view of the sphere the active tab shows, and says whether one is open. The flat image under it is
    /// hidden, so it is left as it is.
    /// </summary>
    private static bool ResetsSphereView(MainWindowViewModel vm)
    {
        if (vm.WindowTabs.ActiveTab.CurrentValue is not { IsPanoramaOpen.Value: true } tab ||
            tab.CurrentView.Value is not NavigableView { Viewer: ImageViewer viewer })
        {
            return false;
        }

        viewer.ResetSphereView();
        return true;
    }

    /// <param name="quarterTurns">Clockwise quarter turns from upright.</param>
    public static void Rotate(MainWindowViewModel vm, int quarterTurns, MainWindow mainWindow) =>
        Turn(vm, mainWindow, ActionOfQuarterTurns(quarterTurns), orientation => orientation.TurnTo(quarterTurns));

    private static string ActionOfQuarterTurns(int quarterTurns) => (((quarterTurns % 4) + 4) % 4) switch
    {
        1 => Actions.Rotate90,
        2 => Actions.Rotate180,
        3 => Actions.Rotate270,
        _ => Actions.Rotate0
    };

    public static void RotateRight(MainWindowViewModel vm, MainWindow mainWindow) =>
        Turn(vm, mainWindow, Actions.RotateRight, static orientation => orientation.TurnRight());

    public static void RotateLeft(MainWindowViewModel vm, MainWindow mainWindow) =>
        Turn(vm, mainWindow, Actions.RotateLeft, static orientation => orientation.TurnLeft());

    public static void Flip(MainWindowViewModel vm)
    {
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var view = tab.CurrentView.Value;
        if (!vm.Availability.Allows(Actions.Flip) || view is not (NavigableView { Viewer.HasImage: true } or CropControl))
        {
            return;
        }

        if (view is NavigableView { Viewer: { } viewer })
        {
            viewer.AnimateNextFlip();
        }

        tab.Orientation.Flip();
    }

    /// <summary>
    /// Turns the shown image and fits the window to its new shape, once.
    /// </summary>
    private static void Turn(MainWindowViewModel vm, MainWindow mainWindow, string action, Action<TabOrientation> turn)
    {
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        if (!vm.Availability.Allows(action) || tab.CurrentView.Value is not (NavigableView { Viewer.HasImage: true } or CropControl))
        {
            return;
        }

        // The window's fitter fits it to the turned image
        turn(tab.Orientation);
        if (OperatingSystem.IsMacOS() && vm.IsFullscreen.Value)
        {
            // Workaround, outside ADR-0026's rule: Placement does nothing in Fullscreen. This re-centers the macOS
            // fullscreen window after a turn (after the Fit), because it sometimes ends up off-center there, a quirk
            // nobody can reproduce, so it stays marked as one, in the spirit of ADR-0006
            Dispatcher.UIThread.Post(() => WindowFunctions.CenterWindowOnScreen(mainWindow),
                DispatcherPriority.Background);
        }
    }
}
