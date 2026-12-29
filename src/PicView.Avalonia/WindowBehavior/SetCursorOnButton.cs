using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.UI;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.WindowBehavior;

/// <summary>
/// Puts the cursor back on the navigation or rotate button whose click resized an AutoFit window under it, so the
/// next click lands on the same button.
/// </summary>
public static class SetCursorOnButton
{
    /// <summary>
    /// Puts the cursor back on the button last clicked, now that the window has resized.
    /// </summary>
    public static void AfterResize(MainWindow window, MainWindowViewModel vm)
    {
        var clicked = vm.ClickedButton;
        if (clicked is ClickedButton.None)
        {
            return;
        }

        vm.ClickedButton = ClickedButton.None;

        var (control, offset) = Find(window, vm, clicked);
        if (control is null || Application.Current.DataContext is not CoreViewModel core ||
            !core.PlatformService.PlacesWindows)
        {
            return;
        }

        Dispatcher.CurrentDispatcher.Post(() =>
        {
            // The resize may have moved a toolbar button to the overflow menu, or the user removed it
            if (!control.IsAttachedToVisualTree() || !control.IsEffectivelyVisible)
            {
                return;
            }

            var screenPoint = control.PointToScreen(offset ?? new Rect(control.Bounds.Size).Center);
            core.PlatformService.SetCursorPos(screenPoint.X, screenPoint.Y);
        }, DispatcherPriority.Loaded + 1);
    }

    // Where on which control the cursor goes, null for its center
    private static (Control? Control, Point? Offset) Find(MainWindow window, MainWindowViewModel vm,
        ClickedButton clicked) =>
        clicked switch
        {
            // Its width follows the room in the bar, so the center is only known after the resize
            ClickedButton.BottomBar => (window.SharedBottomBar?.Controller.LastClickedButton, null),
            ClickedButton.HoverbarNext => (UIHelper.GetHoverBar(vm)?.NextButton, new Point(50, 10)),
            ClickedButton.HoverbarPrevious => (UIHelper.GetHoverBar(vm)?.PreviousButton, new Point(50, 10)),
            ClickedButton.HoverbarRotateRight => (UIHelper.GetHoverBar(vm)?.RotateRightButton, new Point(11, 7)),
            ClickedButton.HoverbarRotateLeft => (UIHelper.GetHoverBar(vm)?.RotateLeftButton, new Point(11, 7)),
            ClickedButton.ClickArrowLeft => (UIHelper.GetClickArrowLeft(vm), new Point(15, 95)),
            ClickedButton.ClickArrowRight => (UIHelper.GetClickArrowRight(vm), new Point(65, 95)),
            _ => (null, null)
        };
}
