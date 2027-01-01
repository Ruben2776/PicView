using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using PicView.Avalonia.Input;
using PicView.Core.IPlatform;
using PicView.Core.Keybindings;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using MouseButton = PicView.Avalonia.Input.MouseButton;

namespace PicView.Tests.Input;

[Collection("Sequential")]
public class KeybindRouterTests
{
    private static readonly InputModeState Normal = new();
    private static readonly InputModeState Dialog = new(IsDialogOpen: true);

    private readonly MainWindowViewModel _vm;
    private readonly List<string> _calls;
    private readonly List<string> _windowModeCalls;
    private InputModeState _state = Normal;
    private Keymap _keymap = Keymap.Empty.Assign(new Keybind(Key.Right), "Next");
    private Window? _secondaryWindow;

    public KeybindRouterTests()
    {
        SetDefaults();
        _vm = new MainWindowViewModel(null!, null!, null!, null!);
        var actionRunner = new RecordingActionRunner();
        _calls = actionRunner.Calls;
        _vm.ActionRunner = actionRunner;
        var switcher = DispatchProxy.Create<IWindowModeSwitcher, RecordingProxy>();
        _windowModeCalls = ((RecordingProxy)(object)switcher).Calls;
        _vm.WindowModeSwitcher = switcher;
    }

    [Fact]
    public async Task KeyDown_BoundKey_RunsItsAction()
    {
        await Router().KeyDownAsync(new Keybind(Key.Right), null);

        Assert.Equal(["Next"], _calls);
    }

    [Fact]
    public async Task KeyDown_RepeatedKey_IsHeldDownUntilReleased()
    {
        var router = Router();

        await router.KeyDownAsync(new Keybind(Key.Right), null);
        Assert.False(router.IsKeyHeldDown);
        await router.KeyDownAsync(new Keybind(Key.Right), null);
        Assert.True(router.IsKeyHeldDown);

        await router.KeyUpAsync(Key.Right);
        Assert.False(router.IsKeyHeldDown);
    }

    [Fact]
    public async Task KeyDown_RepeatedModifier_IsNotHeldDown()
    {
        var router = Router();

        // Windows repeats a held Ctrl, as while it is held to navigate with Ctrl and the wheel
        await router.KeyDownAsync(new Keybind(Key.LeftCtrl, KeyModifiers.Control), null);
        await router.KeyDownAsync(new Keybind(Key.LeftCtrl, KeyModifiers.Control), null);
        await router.KeyDownAsync(new Keybind(Key.LeftCtrl, KeyModifiers.Control), null);

        Assert.False(router.IsKeyHeldDown);
    }

    [Fact]
    public async Task KeyDown_KeyAfterAHeldModifier_IsNotHeldDownUntilItRepeats()
    {
        _keymap = Keymap.Empty.Assign(new Keybind(Key.Right, KeyModifiers.Control), "Next");
        var router = Router();
        await router.KeyDownAsync(new Keybind(Key.LeftCtrl, KeyModifiers.Control), null);
        await router.KeyDownAsync(new Keybind(Key.LeftCtrl, KeyModifiers.Control), null);

        await router.KeyDownAsync(new Keybind(Key.Right, KeyModifiers.Control), null);
        Assert.False(router.IsKeyHeldDown);
        await router.KeyDownAsync(new Keybind(Key.Right, KeyModifiers.Control), null);
        Assert.True(router.IsKeyHeldDown);
    }

    [Fact]
    public async Task KeyDown_DifferentKey_IsNotHeldDown()
    {
        var router = Router();
        await router.KeyDownAsync(new Keybind(Key.Left), null);

        await router.KeyDownAsync(new Keybind(Key.Right), null);

        Assert.False(router.IsKeyHeldDown);
    }

    [Fact]
    public void TakesTabFromFocus_OnlyWhenTheTabKeybindRunsAnAction()
    {
        var ctrlTab = new Keybind(Key.Tab, KeyModifiers.Control);
        _keymap = _keymap.Assign(ctrlTab, "NextTab");
        var router = Router();

        Assert.True(router.TakesTabFromFocus(ctrlTab, null));
        Assert.False(router.TakesTabFromFocus(new Keybind(Key.Tab), null));
        Assert.False(router.TakesTabFromFocus(new Keybind(Key.Right), null));

        // A dialog blocks the Action, so its controls keep Tab
        _state = new InputModeState(IsDialogOpen: true);
        Assert.False(router.TakesTabFromFocus(ctrlTab, null));
    }

    [Fact]
    public async Task KeyUp_StopsHeldNavigation()
    {
        var router = Router();
        await router.KeyDownAsync(new Keybind(Key.Right), null);

        await router.KeyUpAsync(Key.Right);

        Assert.Equal(["Next", nameof(RecordingActionRunner.StopRepeatedNavigation)], _calls);
    }

    [Fact]
    public async Task KeyUp_WithoutViewModel_DoesNothing()
    {
        var router = new KeybindRouter(() => null, () => _state, () => _keymap, _ => NoContextualActions.Instance,
            () => _secondaryWindow);

        await router.KeyUpAsync(Key.Right);

        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Escape_EmptyOrdinaryKeymap_StillClosesTheWindow()
    {
        _keymap = Keymap.Empty;

        await Router().KeyDownAsync(InputDispatch.CancelKeybind, null);

        Assert.Equal([Actions.Close], _calls);
    }

    [Fact]
    public async Task Escape_HeldDown_DoesNotCloseTheWindow()
    {
        var router = Router();
        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);
        _calls.Clear();

        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);

        Assert.DoesNotContain(Actions.Close, _calls);
    }

    [Fact]
    public async Task Escape_FullscreenAndEscLeavesFullscreen_LeavesFullscreenInsteadOfClosing()
    {
        Settings.WindowProperties.EscLeavesFullscreen = true;
        _vm.WindowModeState.Value = WindowModeState.Opening(autoFit: false).ToggleFullscreen();

        await Router().KeyDownAsync(InputDispatch.CancelKeybind, null);

        Assert.Equal([nameof(IWindowModeSwitcher.LeaveTopMode)], _windowModeCalls);
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Escape_FullscreenWithoutEscLeavesFullscreen_ClosesTheWindow()
    {
        Settings.WindowProperties.EscLeavesFullscreen = false;
        _vm.WindowModeState.Value = WindowModeState.Opening(autoFit: false).ToggleFullscreen();

        await Router().KeyDownAsync(InputDispatch.CancelKeybind, null);

        Assert.Equal([Actions.Close], _calls);
        Assert.Empty(_windowModeCalls);
    }

    [Fact]
    public async Task Escape_MaximizedWithEscLeavesFullscreen_ClosesTheWindow()
    {
        Settings.WindowProperties.EscLeavesFullscreen = true;
        _vm.WindowModeState.Value = WindowModeState.Opening(autoFit: false).ToggleMaximized();

        await Router().KeyDownAsync(InputDispatch.CancelKeybind, null);

        Assert.Equal([Actions.Close], _calls);
        Assert.Empty(_windowModeCalls);
    }

    [Fact]
    public async Task Escape_FullscreenHeldDown_NeitherLeavesFullscreenNorCloses()
    {
        Settings.WindowProperties.EscLeavesFullscreen = true;
        _vm.WindowModeState.Value = WindowModeState.Opening(autoFit: false).ToggleFullscreen();
        var router = Router();
        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);
        _windowModeCalls.Clear();

        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);

        Assert.Empty(_windowModeCalls);
        Assert.DoesNotContain(Actions.Close, _calls);
    }

    [AvaloniaFact]
    public async Task Escape_SecondaryWindowOpen_ClosesItAndIgnoresTheHeldPress()
    {
        var closed = false;
        _secondaryWindow = new Window();
        _secondaryWindow.Closed += (_, _) => closed = true;
        _secondaryWindow.Show();
        var router = Router();

        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);
        _secondaryWindow = null;
        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);

        Assert.True(closed);
        Assert.DoesNotContain(Actions.Close, _calls);

        await router.KeyUpAsync(Key.Escape);
        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);

        Assert.Contains(Actions.Close, _calls);
    }

    [AvaloniaFact]
    public async Task Escape_ToolDockedAndSecondaryWindowOpen_ClosesTheDockedToolFirst()
    {
        var docked = 1;
        var closed = false;
        _secondaryWindow = new Window();
        _secondaryWindow.Closed += (_, _) => closed = true;
        _secondaryWindow.Show();
        var router = new KeybindRouter(() => _vm, () => _state, () => _keymap, _ => NoContextualActions.Instance,
            () => _secondaryWindow, () => docked-- > 0);

        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);

        Assert.Equal(0, docked);
        Assert.False(closed);
        Assert.True(router.IsIgnoredUntilReleased(Key.Escape));

        await router.KeyUpAsync(Key.Escape);
        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);

        Assert.True(closed);
        Assert.DoesNotContain(Actions.Close, _calls);
    }

    [AvaloniaFact]
    public async Task Escape_WithAnOpenContextMenu_ClosesOnlyTheMenu()
    {
        OpenPopups.Follow();
        var docked = 1;
        var (window, target) = ShownWindow();
        var menu = new ContextMenu { Items = { new MenuItem { Header = "Copy" } } };
        menu.Open(target);
        Assert.True(menu.IsOpen);
        var router = new KeybindRouter(() => _vm, () => _state, () => _keymap, _ => NoContextualActions.Instance,
            () => null, () => docked-- > 0, () => OpenPopups.CloseMenusIn(window));

        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);
        // Held down, which must not go on to close the tool or the window
        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);

        Assert.False(menu.IsOpen);
        Assert.Equal(1, docked);
        Assert.DoesNotContain(Actions.Close, _calls);

        await router.KeyUpAsync(Key.Escape);
        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);
        Assert.Equal(0, docked);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Escape_WithAContextMenuOpenInADialog_ClosesTheMenuFirst()
    {
        _state = Dialog;
        var asked = 0;
        var handler = new RecordingContextualActions();
        var router = new KeybindRouter(() => _vm, () => _state, () => _keymap, _ => handler, () => null, null,
            () => asked++ is 0);

        await router.KeyDownAsync(InputDispatch.CancelKeybind, new TextBox());

        Assert.Equal(1, asked);
        Assert.Empty(handler.Asked);
    }

    // Headless has no popup windows, so a menu opens in a popup overlay layer, as in RotationContextMenuTests
    private static (Window Window, Control Target) ShownWindow()
    {
        var target = new Border();
        var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = target };
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
        var window = new Window { Content = layers };
        window.Show();
        return (window, target);
    }

    [Fact]
    public async Task IgnoreUntilReleased_IgnoresTheKeyUntilItIsReleased()
    {
        var router = Router();
        router.IgnoreUntilReleased(Key.Right);

        await router.KeyDownAsync(new Keybind(Key.Right), null);
        Assert.Empty(_calls);

        await router.KeyUpAsync(Key.Right);
        await router.KeyDownAsync(new Keybind(Key.Right), null);

        Assert.Contains("Next", _calls);
    }

    [Fact]
    public async Task Deactivated_ForgetsHeldAndIgnoredKeys()
    {
        var router = Router();
        await router.KeyDownAsync(new Keybind(Key.Right), null);
        await router.KeyDownAsync(new Keybind(Key.Right), null);
        router.IgnoreUntilReleased(Key.Escape);

        router.Deactivated();

        Assert.False(router.IsKeyHeldDown);
        await router.KeyDownAsync(InputDispatch.CancelKeybind, null);
        Assert.Contains(Actions.Close, _calls);
    }

    [AvaloniaFact]
    public async Task KeyDown_DialogWithTextBoxFocused_LeavesTheTextBoxItsKeys()
    {
        _state = Dialog;
        _keymap = Keymap.Empty.Assign(new Keybind(Key.A), "Next");
        var handler = new RecordingContextualActions();
        var router = new KeybindRouter(() => _vm, () => _state, () => _keymap, _ => handler, () => null);

        await router.KeyDownAsync(new Keybind(Key.A), new TextBox());

        Assert.Empty(handler.Asked);
        Assert.Empty(_calls);
    }

    [AvaloniaFact]
    public async Task KeyDown_DialogWithTextBoxFocused_LeavesTheTextBoxAPlainWindowKeybind()
    {
        _state = Dialog;
        _keymap = Keymap.Empty.Assign(new Keybind(Key.S), "SettingsWindow");

        await Router().KeyDownAsync(new Keybind(Key.S), new TextBox());

        Assert.Empty(_calls);
    }

    [AvaloniaFact]
    public async Task KeyDown_DialogWithTextBoxFocused_RunsAChordedWindowKeybind()
    {
        _state = Dialog;
        _keymap = Keymap.Empty.Assign(new Keybind(Key.S, KeyModifiers.Control), "SettingsWindow");

        await Router().KeyDownAsync(new Keybind(Key.S, KeyModifiers.Control), new TextBox());

        Assert.Equal(["SettingsWindow"], _calls);
    }

    [Fact]
    public async Task KeyDown_Cropping_RunsAWindowKeybind()
    {
        _state = new InputModeState(IsCropping: true);
        _keymap = Keymap.Empty.Assign(new Keybind(Key.F1), "SettingsWindow");

        await Router().KeyDownAsync(new Keybind(Key.F1), null);

        Assert.Equal(["SettingsWindow"], _calls);
    }

    [Fact]
    public async Task MouseButton_InDialog_DoesNotRunAWindowAction()
    {
        _state = Dialog;
        _keymap = Keymap.Empty.Assign(new Keybind(MouseButton.XButton1), "SettingsWindow");

        await Router().MouseButtonAsync(new Keybind(MouseButton.XButton1));

        Assert.Empty(_calls);
    }

    [Fact]
    public async Task MouseButton_InDialog_DoesNothing()
    {
        _state = Dialog;
        _keymap = Keymap.Empty.Assign(new Keybind(MouseButton.XButton1), "Next");

        await Router().MouseButtonAsync(new Keybind(MouseButton.XButton1));

        Assert.Empty(_calls);
    }

    [Fact]
    public async Task MouseButton_Bound_RunsItsAction()
    {
        _keymap = Keymap.Empty.Assign(new Keybind(MouseButton.XButton1), "Next");

        await Router().MouseButtonAsync(new Keybind(MouseButton.XButton1));

        Assert.Equal(["Next"], _calls);
    }

    [Fact]
    public async Task Wheel_ImageTallerThanTheViewer_ScrollsInsteadOfRunningAnAction()
    {
        _vm.WindowSettings.IsScrollingEnabled.Value = true;
        _keymap = Keymap.Empty.Assign(new Keybind(MouseButton.WheelDown), "Next");
        var viewer = new FakeViewer { CanScrollVertically = true };

        var used = await Router().WheelAsync(new Keybind(MouseButton.WheelDown), false, default, viewer);

        Assert.True(used);
        Assert.Equal(["ScrollLine(down)"], viewer.Calls);
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Wheel_ScrollingOnInThisWindowOnly_ScrollsHere_AndZoomsThere()
    {
        // Each window reads its own scrolling, never the record's
        Settings.Zoom.ScrollEnabled = false;
        _keymap = Keymap.Empty.Assign(new Keybind(MouseButton.WheelDown), "ZoomOut");
        var other = new MainWindowViewModel(null!, null!, null!, null!);
        var otherRouter = new KeybindRouter(() => other, () => _state, () => _keymap,
            _ => NoContextualActions.Instance, () => null);
        _vm.WindowSettings.IsScrollingEnabled.Value = true;
        var here = new FakeViewer { CanScrollVertically = true };
        var there = new FakeViewer { CanScrollVertically = true };

        await Router().WheelAsync(new Keybind(MouseButton.WheelDown), false, new Point(1, 2), here);
        await otherRouter.WheelAsync(new Keybind(MouseButton.WheelDown), false, new Point(1, 2), there);

        Assert.Equal(["ScrollLine(down)"], here.Calls);
        Assert.Equal(["ZoomAt(out, 1, 2)"], there.Calls);
        Assert.False(other.WindowSettings.IsScrollingEnabled.Value);
        Assert.False(Settings.Zoom.ScrollEnabled);
    }

    [Fact]
    public async Task Wheel_Zoom_ZoomsTowardsThePointerEvenOnATouchpad()
    {
        _keymap = Keymap.Empty.Assign(new Keybind(MouseButton.WheelUp), "ZoomIn");
        var viewer = new FakeViewer();

        await Router().WheelAsync(new Keybind(MouseButton.WheelUp), isTouch: true, new Point(10, 20), viewer);

        Assert.Equal(["ZoomAt(in, 10, 20)"], viewer.Calls);
    }

    [Fact]
    public async Task Wheel_OtherActionOnATouchpad_IsSkipped()
    {
        _keymap = Keymap.Empty.Assign(new Keybind(MouseButton.WheelDown), "Next");

        await Router().WheelAsync(new Keybind(MouseButton.WheelDown), isTouch: true, default, new FakeViewer());

        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Wheel_InDialog_IsNotUsed()
    {
        _state = Dialog;

        var used = await Router().WheelAsync(new Keybind(MouseButton.WheelDown), false, default, new FakeViewer());

        Assert.False(used);
    }

    private KeybindRouter Router() =>
        new(() => _vm, () => _state, () => _keymap, _ => NoContextualActions.Instance, () => _secondaryWindow);

    private sealed class NoContextualActions : IContextualActionHandler
    {
        public static NoContextualActions Instance { get; } = new();

        public ValueTask<bool> TryRunAsync(InputMode mode, string contextualAction) => ValueTask.FromResult(false);
    }

    private sealed class ClaimingContextualActions : IContextualActionHandler
    {
        public static ClaimingContextualActions Instance { get; } = new();

        public ValueTask<bool> TryRunAsync(InputMode mode, string contextualAction) => ValueTask.FromResult(true);
    }

    private sealed class RecordingContextualActions : IContextualActionHandler
    {
        public List<string> Asked { get; } = [];

        public ValueTask<bool> TryRunAsync(InputMode mode, string contextualAction)
        {
            Asked.Add(contextualAction);
            return ValueTask.FromResult(false);
        }
    }

    private sealed class FakeViewer : IZoomScrollTarget
    {
        public List<string> Calls { get; } = [];

        public bool CanScrollVertically { get; init; }

        public bool IsImageTallerThanViewer => CanScrollVertically;

        public void ScrollLine(bool down) => Calls.Add(down ? "ScrollLine(down)" : "ScrollLine(up)");

        public void ScrollToHome()
        {
        }

        public void ScrollToEnd()
        {
        }

        public void ZoomIn()
        {
        }

        public void ZoomOut()
        {
        }

        public void ZoomToFactor(double factor, bool showsPreview = true)
        {
        }

        public void ZoomAt(bool zoomIn, Point pointer) =>
            Calls.Add($"ZoomAt({(zoomIn ? "in" : "out")}, {pointer.X}, {pointer.Y})");
    }

    /// <summary>
    /// Records every Window Mode switcher call by name.
    /// </summary>
    public class RecordingProxy : DispatchProxy
    {
        public List<string> Calls { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls.Add(targetMethod!.Name);
            if (targetMethod.ReturnType == typeof(ValueTask))
            {
                return ValueTask.CompletedTask;
            }

            return targetMethod.ReturnType.IsValueType && targetMethod.ReturnType != typeof(void)
                ? Activator.CreateInstance(targetMethod.ReturnType)
                : null;
        }
    }
}
