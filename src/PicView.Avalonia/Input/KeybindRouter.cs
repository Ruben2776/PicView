using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using PicView.Avalonia.CustomControls;
using PicView.Core.Keybindings;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Input;

/// <summary>
/// Turns one main window's key presses, mouse buttons and wheel into Actions. It tracks the key that is held down,
/// leaves a focused dialog input the keys it edits with, gives Escape its last meaning, and dispatches every Keybind
/// through the window's Input Mode and the Keymap.
/// </summary>
public sealed class KeybindRouter
{
    private readonly Func<MainWindowViewModel?> _viewModel;
    private readonly Func<InputModeState> _inputMode;
    private readonly Func<Keymap> _keymap;
    private readonly Func<MainWindowViewModel, IContextualActionHandler> _contextualActions;
    private readonly Func<Window?> _newestSecondaryWindow;
    private readonly Func<bool> _closeDockedTools;
    private readonly Func<bool> _closeContextMenu;

    private readonly HashSet<Key> _ignoredUntilReleased = [];
    private IContextualActionHandler? _contextualActionHandler;
    private Keybind _lastKeyDown;
    private int _keyDownCount;

    public KeybindRouter(MainWindow window) : this(
        () => window.DataContext as MainWindowViewModel,
        () => InputModes.StateOf(window),
        () => Keymaps.Current,
        vm => new ContextualActionHandler(window, vm),
        () => window.MainWindowInitializer.NewestOpenWindow,
        () => window.MainWindowInitializer.ToolWindows.CloseDockedOnEscape(),
        () => OpenPopups.CloseMenusIn(window))
    {
    }

    /// <param name="newestSecondaryWindow">The secondary window this main window opened most recently that is
    /// still open, which Escape closes once no Docked Tool Window is left.</param>
    /// <param name="closeDockedTools">Closes this window's Docked Tool Windows that Escape closes, and says whether it
    /// closed any; Escape asks it before the secondary windows. None when null.</param>
    /// <param name="closeContextMenu">Closes this window's open context menu, and says whether there was one; Escape asks
    /// it before anything else, in every Input Mode. None when null.</param>
    internal KeybindRouter(
        Func<MainWindowViewModel?> viewModel,
        Func<InputModeState> inputMode,
        Func<Keymap> keymap,
        Func<MainWindowViewModel, IContextualActionHandler> contextualActions,
        Func<Window?> newestSecondaryWindow,
        Func<bool>? closeDockedTools = null,
        Func<bool>? closeContextMenu = null)
    {
        _viewModel = viewModel;
        _inputMode = inputMode;
        _keymap = keymap;
        _contextualActions = contextualActions;
        _newestSecondaryWindow = newestSecondaryWindow;
        _closeDockedTools = closeDockedTools ?? (static () => false);
        _closeContextMenu = closeContextMenu ?? (static () => false);
    }

    /// <summary>
    /// Whether the key that is down has repeated, as when the user holds an arrow key to navigate quickly.
    /// </summary>
    public bool IsKeyHeldDown { get; private set; }

    /// <summary>
    /// Whether <paramref name="keybind"/> is Tab, with or without modifiers, and runs an Action. It must not also move
    /// the focus then, which Avalonia does for Tab with any modifiers.
    /// </summary>
    /// <param name="focused">The window's focused element, which may keep the key for itself.</param>
    public bool TakesTabFromFocus(Keybind keybind, IInputElement? focused) =>
        keybind.Key is Key.Tab && !FocusedInput.OwnsKeybind(focused, keybind) &&
        _keymap().Resolve(keybind, _inputMode().Resolve()).Value is not null;

    /// <param name="focused">The window's focused element, which may keep the key for itself in a dialog.</param>
    public async ValueTask KeyDownAsync(Keybind keybind, IInputElement? focused)
    {
        if (_ignoredUntilReleased.Contains(keybind.Key) || _viewModel() is not { } vm)
        {
            return;
        }
#if DEBUG
        // F12 shows Avalonia's DevTools
        if (keybind.Key is Key.F12)
        {
            return;
        }
#endif

        var previous = _lastKeyDown;
        _lastKeyDown = keybind;
        // Windows repeats a held modifier too, so only a repeat of the same other key is held down. Holding Ctrl to
        // navigate with Ctrl and the wheel would otherwise throttle each step to the navigation speed
        if (IsModifierKey(keybind.Key))
        {
            return;
        }

        _keyDownCount = previous.Key == keybind.Key ? _keyDownCount + 1 : 1;
        IsKeyHeldDown = _keyDownCount > 1;

        // Escape is still held once the menu is gone, and would go on to close what is under it
        if (keybind == InputDispatch.CancelKeybind && _closeContextMenu())
        {
            IgnoreUntilReleased(keybind.Key);
            return;
        }

        var state = _inputMode();
        // A text box or Keybind box in a dialog keeps the keys it edits with, such as a Confirm bound to a letter
        if (state.Resolve() is InputMode.Dialog && FocusedInput.OwnsKeybind(focused, keybind))
        {
            return;
        }

        var ordinary = await InputDispatch.DispatchAsync(keybind, state, _keymap(), ContextualActions(vm)).ConfigureAwait(true);
        await Keymaps.ExecuteAsync(ordinary, vm.ActionRunner).ConfigureAwait(false);
    }

    public async ValueTask KeyUpAsync(Key key)
    {
        _ignoredUntilReleased.Remove(key);
        var released = _lastKeyDown;
        Reset();
        if (_viewModel() is not { } vm)
        {
            return;
        }

        // Releasing Alt on its own opens or closes the menu, as in other Windows and Linux apps
        if (!OperatingSystem.IsMacOS() && released.Key is Key.LeftAlt or Key.RightAlt)
        {
            vm.TopTitlebarViewModel.ToggleMenu();
        }

        if (vm.ActionRunner is not null)
        {
            await vm.ActionRunner.StopRepeatedNavigation().ConfigureAwait(false);
        }
    }

    public async ValueTask MouseButtonAsync(Keybind keybind)
    {
        if (_viewModel() is not { } vm)
        {
            return;
        }

        var state = _inputMode();
        if (state.Resolve() is InputMode.Dialog)
        {
            return;
        }

        var ordinary = await InputDispatch.DispatchAsync(keybind, state, _keymap(), ContextualActions(vm)).ConfigureAwait(true);
        await Keymaps.ExecuteAsync(ordinary, vm.ActionRunner).ConfigureAwait(false);
    }

    /// <summary>
    /// Scrolls <paramref name="viewer"/> while the image is taller than it, else runs the wheel's Action. Wheel zoom
    /// zooms towards <paramref name="pointer"/>, and is the only Action a touchpad or touch wheel runs.
    /// </summary>
    /// <returns>Whether the wheel was used, so it does not also scroll anything else.</returns>
    public async ValueTask<bool> WheelAsync(Keybind keybind, bool isTouch, Point pointer, IZoomScrollTarget viewer)
    {
        if (_viewModel() is not { } vm)
        {
            return false;
        }

        var state = _inputMode();
        if (state.Resolve() is InputMode.Dialog)
        {
            return false;
        }

        // The window's own scrolling, read from what the view model already holds, so a wheel step allocates nothing
        if (vm.WindowSettings.IsScrollingEnabled.CurrentValue && viewer.CanScrollVertically)
        {
            viewer.ScrollLine(down: keybind.MouseButton is MouseButton.WheelDown);
            return true;
        }

        var isTouchPad = isTouch || Settings.Zoom.IsUsingTouchPad;
        var ordinary = await InputDispatch.DispatchAsync(keybind, state, _keymap(), ContextualActions(vm)).ConfigureAwait(true);
        switch (ordinary.Value)
        {
            case Actions.ZoomIn or Actions.ZoomOut:
                // Dispatch stays on the UI thread
                viewer.ZoomAt(zoomIn: ordinary.Value is Actions.ZoomIn, pointer);
                break;
            default:
                if (!isTouchPad)
                {
                    await Keymaps.ExecuteAsync(ordinary, vm.ActionRunner).ConfigureAwait(false);
                }
                break;
        }

        return true;
    }

    /// <summary>
    /// Forgets the keys that are down when the window loses focus, since it will not see them released.
    /// </summary>
    public void Deactivated()
    {
        Reset();
        _ignoredUntilReleased.Clear();
    }

    /// <summary>
    /// Ignores <paramref name="key"/> until it is released, such as an Escape still held from closing another window.
    /// </summary>
    public void IgnoreUntilReleased(Key key) => _ignoredUntilReleased.Add(key);

    /// <summary>
    /// Whether <paramref name="key"/> is ignored until it is released.
    /// </summary>
    internal bool IsIgnoredUntilReleased(Key key) => _ignoredUntilReleased.Contains(key);

    /// <summary>
    /// The window's Contextual Actions, with Escape's last meaning. They are built on the first Keybind and kept,
    /// since a main window keeps its view model.
    /// </summary>
    private IContextualActionHandler ContextualActions(MainWindowViewModel vm) =>
        _contextualActionHandler ??= new EscapeFallback(this, vm, _contextualActions(vm));

    /// <summary>
    /// What Escape does when no Input Mode claims it: closes the main menu (open while the UI is hidden), else this
    /// window's Docked Tool Windows, else the newest secondary window this window opened, else, unless Escape is held down, leaves the active tab's
    /// comparison, else leaves fullscreen when the settings say so, or closes this window.
    /// </summary>
    private async ValueTask CloseOnEscapeAsync(MainWindowViewModel vm)
    {
        if (vm.TopTitlebarViewModel.IsMainMenuVisible.CurrentValue)
        {
            vm.TopTitlebarViewModel.CloseMenu();
            return;
        }

        // Escape is still held as the closed tools give up focus, and would go on to close this window too
        if (_closeDockedTools())
        {
            IgnoreUntilReleased(Key.Escape);
            return;
        }

        if (_newestSecondaryWindow() is { } secondaryWindow)
        {
            secondaryWindow.Close();
            IgnoreUntilReleased(Key.Escape);
            return;
        }

        if (IsKeyHeldDown)
        {
            return;
        }

        // Comparing is the active tab's own, and Escape returns it to the image viewer
        if (vm.WindowTabs.ActiveTab.CurrentValue is { } activeTab && activeTab.IsComparing.Value)
        {
            activeTab.SetComparing(false);
            return;
        }

        if (Settings.WindowProperties.EscLeavesFullscreen &&
            vm.WindowModeState.CurrentValue.Mode is WindowMode.Fullscreen && vm.WindowModeSwitcher is { } switcher)
        {
            switcher.LeaveTopMode();
            return;
        }

        if (vm.ActionRunner is not null)
        {
            await vm.ActionRunner.Run(Actions.Close).ConfigureAwait(false);
        }
    }

    private void Reset()
    {
        IsKeyHeldDown = false;
        _lastKeyDown = default;
        _keyDownCount = 0;
    }

    private static bool IsModifierKey(Key key) => key is
        Key.LeftShift or Key.RightShift or
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftAlt or Key.RightAlt or
        Key.LWin or Key.RWin;

    /// <summary>
    /// Gives Cancel in the Normal Input Mode its meaning, closing what Escape closes, and leaves the rest to the
    /// window's Contextual Actions.
    /// </summary>
    private sealed class EscapeFallback(KeybindRouter router, MainWindowViewModel vm, IContextualActionHandler inner)
        : IContextualActionHandler
    {
        public ValueTask<bool> TryRunAsync(InputMode mode, string contextualAction) =>
            mode is InputMode.Normal && contextualAction is ContextualActionHandler.Cancel
                ? CloseOnEscapeAsync()
                : inner.TryRunAsync(mode, contextualAction);

        private async ValueTask<bool> CloseOnEscapeAsync()
        {
            await router.CloseOnEscapeAsync(vm).ConfigureAwait(false);
            return true;
        }
    }
}
