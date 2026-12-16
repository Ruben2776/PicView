using Avalonia.Input;
using PicView.Avalonia.CustomControls;
using PicView.Core.ViewModels;
using PicView.Core.Keybindings;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;
using StartUpMenu = PicView.Avalonia.Views.Components.StartUpMenu;

namespace PicView.Avalonia.Input;

/// <summary>
/// What clicking does while the image viewer is shown: a left double-click resets the zoom, toggles fullscreen or
/// toggles between 100% and the fit,
/// a left click navigates when navigating by clicking is on, and the middle and side buttons run their Keybinds.
/// On the start menu a left double-click on empty space toggles fullscreen when that is the double-click setting.
/// </summary>
public static class ImageViewerClickBehavior
{
    public static async Task PointerPressedAsync(PointerPressedEventArgs e, MainWindow window)
    {
        var state = InputModes.StateOf(window);
        if (state.Resolve() is InputMode.Dialog)
        {
            return;
        }
        var prop = e.GetCurrentPoint(window).Properties;

        if (window.DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (prop.IsLeftButtonPressed)
        {
            // Handle double click (only for the left mouse button, so that rapid
            // double-clicks of the side buttons don't fall through and trigger the
            // left-button double-click behavior such as toggling fullscreen)
            if (IsDoubleClick(e.ClickCount))
            {
                // Prevent unintended behavior when double-clicking
                var view = vm.WindowTabs.ActiveTab.CurrentValue.CurrentView.Value;
                switch (view)
                {
                    case NavigableView nav when nav.GalleryView.IsPointerOver || nav.BarHost.IsPointerOver:
                        return;
                    case NavigableView nav when nav.ClickArrowLeft.IsPointerOver || nav.ClickArrowRight.IsPointerOver:
                    case StartUpMenu startUpMenu when startUpMenu.Buttons.IsPointerOver:
                        return;
                    // A quick second alignment point, or a double-click on a split handle, is the viewer's
                    case NavigableView { Viewer: { } viewer } when viewer.TakesPress(e):
                        return;
                }

                if (window.SharedBottomBar.IsPointerOver || window.SharedTitleBar.IsPointerOver)
                {
                    return;
                }

                var canZoom = view is NavigableView;
                switch (DoubleClickActionFor(Settings.UIProperties.DoubleClickBehavior, canZoom,
                            isAt100: canZoom && vm.WindowTabs.ActiveTab.CurrentValue.Zoom.IsAtLevel(100)))
                {
                    case DoubleClickAction.ResetZoom:
                        await vm.ActionRunner.Run(Actions.ResetZoom).ConfigureAwait(false);
                        return;
                    case DoubleClickAction.ToggleFullscreen:
                        await vm.ActionRunner.Run(Actions.ToggleFullscreen).ConfigureAwait(false);
                        return;
                    case DoubleClickAction.ZoomTo100:
                        // Not through the Action, which shows the zoom preview
                        await ViewerActions.ZoomToLevel(vm, Actions.ZoomTo100, 100, showsPreview: false)
                            .ConfigureAwait(false);
                        return;
                }
            }
            else if (Settings.Navigation.IsNavigatingByClicking)
            {
                // Any viewer in the slot navigates by clicking, unless it is zoomed, where a press pans, or it takes
                // the press, as a split handle or an alignment point does. This runs from the window's tunnel, before
                // the viewer's own controls see the press, so handling it there would not stop this
                if (vm.WindowTabs.ActiveTab.CurrentValue.CurrentView.Value is NavigableView
                    {
                        Viewer: { IsZoomed: false } viewer
                    } nav &&
                    nav.ContentPanel.IsPointerOver && !viewer.TakesPress(e))
                {
                    if (nav.GalleryView.IsPointerOver)
                    {
                        return;
                    }

                    if (nav.ClickArrowLeft.IsPointerOver || nav.ClickArrowRight.IsPointerOver)
                    {
                        return;
                    }

                    var point = e.GetPosition(nav);
                    var isLeftSide = point.X < nav.Bounds.Width / 2;
                    var isRightSide = point.X >= nav.Bounds.Width / 2;
                    if (isLeftSide)
                    {
                        await vm.ActionRunner.Run(Actions.Prev).ConfigureAwait(false);
                    }
                    else if (isRightSide)
                    {
                        await vm.ActionRunner.Run(Actions.Next).ConfigureAwait(false);
                    }
                }
            }
        }


        Keybind? currentKeys;
        if (prop.IsMiddleButtonPressed)
        {
            currentKeys = new Keybind(MouseButton.Middle, e.KeyModifiers);
        }
        else if (prop.IsXButton1Pressed)
        {
            currentKeys = new Keybind(MouseButton.XButton1, e.KeyModifiers);
        }
        else if (prop.IsXButton2Pressed)
        {
            currentKeys = new Keybind(MouseButton.XButton2, e.KeyModifiers);
        }
        else
        {
            return;
        }

        await window.KeybindRouter.MouseButtonAsync(currentKeys.Value).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether a press is a double-click. Avalonia keeps counting while the clicks follow each other quickly, so a
    /// second double-click right after the first arrives as clicks 3 and 4: every second click is one.
    /// </summary>
    internal static bool IsDoubleClick(int clickCount) => clickCount >= 2 && clickCount % 2 == 0;

    /// <summary>
    /// What a left double-click does with <paramref name="doubleClickBehavior"/> (1 resets the zoom, 2 toggles
    /// fullscreen, 3 zooms to 100%, or back to the fit when <paramref name="isAt100"/>). The zoom options only apply
    /// where there is an image to zoom, so they do nothing on the start menu.
    /// </summary>
    internal static DoubleClickAction DoubleClickActionFor(int doubleClickBehavior, bool canZoom, bool isAt100) =>
        doubleClickBehavior switch
        {
            1 when canZoom => DoubleClickAction.ResetZoom,
            2 => DoubleClickAction.ToggleFullscreen,
            3 when canZoom => isAt100 ? DoubleClickAction.ResetZoom : DoubleClickAction.ZoomTo100,
            _ => DoubleClickAction.None
        };
}
