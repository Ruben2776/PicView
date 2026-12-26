using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Core.DebugTools;
using PicView.Core.IPlatform;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using R3;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;

namespace PicView.Avalonia.WindowBehavior;

/// <summary>
/// Changes one window's Window Mode. Every request, operating-system report,
/// its platform's <see cref="IWindowModeAdapter"/> only enters native states. It writes nothing to the settings record;
/// the window stores its mode there when it closes.
/// </summary>
/// <param name="nativeStateTimeout">How long an adapter that waits is given to report a native state it was asked for;
/// <see cref="DefaultNativeStateTimeout"/> when null.</param>
public sealed class WindowModeSwitcher(MainWindow window, IWindowModeAdapter adapter,
    TimeSpan? nativeStateTimeout = null) : IWindowModeSwitcher
{
    /// <summary>
    /// How long the desktop is given to report a native state it was asked for. One that refuses, as a tiling desktop
    /// may, never does.
    /// </summary>
    internal static readonly TimeSpan DefaultNativeStateTimeout = TimeSpan.FromMilliseconds(500);

    // The mode asked for that the desktop has not reported yet, with an adapter that waits. Read and written on the UI
    // thread
    private PendingMode? _pending;

    /// <inheritdoc cref="IWindowModeAdapter.SkipsInitialNativeState"/>
    public bool SkipsInitialNativeState => adapter.SkipsInitialNativeState;

    /// <inheritdoc cref="IWindowModeAdapter.WaitsForNativeState"/>
    internal bool WaitsForNativeState => adapter.WaitsForNativeState;

    /// <summary>
    /// Whether the window may have the size of another mode already while its Window Mode is still the previous one: the
    /// desktop was asked for that mode and has not reported it yet, or gave the window its Normal size by itself, which
    /// the Window Mode follows with the next frame. Nothing is fitted until then, since that would take the size away
    /// again; a Fit follows.
    /// </summary>
    internal bool IsBetweenModes =>
        _pending is not null ||
        adapter.WaitsForNativeState && window.WindowState is WindowState.Normal &&
        window.WindowModeState.Mode is WindowMode.Maximized or WindowMode.Fullscreen;

    public void ToggleFullscreen() => Change(static state => state.ToggleFullscreen());

    public void ToggleMaximized() => Change(static state => state.ToggleMaximized());

    public void LeaveTopMode() => Change(static state => state.LeaveTopMode());

    /// <summary>
    /// Shows a minimized window again, in the mode it had before it was minimized. Any other window is left as it is.
    /// </summary>
    public void LeaveMinimized() =>
        Change(static state => state.Mode is WindowMode.Minimized ? state.LeaveTopMode() : state);

    public void SetAutoFit(bool autoFit) => Change(state => state.SetAutoFit(autoFit));

    public void ResizedByHand() => Change(static state => state.ResizedByHand());

    /// <summary>
    /// Brings the Window Mode in line with a native state the operating system reports.
    /// </summary>
    public void OnNativeStateAsync(WindowState state)
    {
        // On its way to the state it was asked for, the window may pass through others
        if (_pending is not null && state is not WindowState.Minimized)
        {
            return;
        }

        Change(current => current.OnNativeState(ToWindowMode(state)));
    }

    /// <summary>
    /// Starts the window in the mode its Window Settings start it in. Call on the UI thread.
    /// </summary>
    /// <param name="isAppStart">Whether this is the first window at app start, the only one that may start fullscreen.</param>
    public void Start(bool isAppStart)
    {
        if (window.DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var starting = Starting(vm, isAppStart);
        Apply(vm, vm.WindowModeState.CurrentValue, starting);
        if (starting.Mode is WindowMode.Fullscreen)
        {
            PlaceFullscreenOnceShown(vm);
        }
    }

    // Workaround, outside ADR-0026's rule that the fitter alone sizes the window: this moves it and fits nothing. The
    // first window enters fullscreen here while it is still hidden, since QuickLoad shows it once it has sized it, and
    // Windows leaves the taskbar over a window that went fullscreen hidden until the shown window is placed again. So
    // the window is placed at the origin of its screen once it is open and the dispatcher is idle, as App Start did
    // before the fitter followed its inputs (then through a Refit and a top-centering posted at ApplicationIdle)
    private void PlaceFullscreenOnceShown(MainWindowViewModel vm)
    {
        void PlaceWhenIdle() => Dispatcher.UIThread.Post(() =>
        {
            if (vm.WindowModeState.CurrentValue.Mode is WindowMode.Fullscreen)
            {
                window.WindowFitter.MoveToScreenOrigin();
            }
        }, DispatcherPriority.ApplicationIdle);

        if (window.IsVisible)
        {
            PlaceWhenIdle();
            return;
        }

        void OnOpened(object? sender, EventArgs e)
        {
            window.Opened -= OnOpened;
            PlaceWhenIdle();
        }

        window.Opened += OnOpened;
    }

    /// <summary>
    /// The state <see cref="Start"/> gives the window of <paramref name="vm"/>, from the mode its Window Settings start
    /// it in.
    /// </summary>
    /// <inheritdoc cref="Start" path="/param"/>
    public static WindowModeState Starting(MainWindowViewModel vm, bool isAppStart) =>
        WindowModeState.Start(vm.WindowSettings.StartingMode, isAppStart);

    /// <summary>
    /// Puts the window in the native state of <paramref name="mode"/>, unless it is already in it.
    /// </summary>
    public static void SetNativeState(Window window, WindowMode mode)
    {
        var state = ToWindowState(mode);
        if (window.WindowState != state)
        {
            window.WindowState = state;
        }
    }

    /// <summary>
    /// Applies the rule to the window. Its remembered mode stays with it until it closes and stores it.
    /// </summary>
    private void Change(Func<WindowModeState, WindowModeState> rule)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            ApplyChange();
        }
        else
        {
            Dispatcher.UIThread.Invoke(() => Change(rule));
        }
        
        return;
        
        void ApplyChange()
        {
            if (window.DataContext is not MainWindowViewModel vm)
            {
                return;
            }

            var previous = vm.WindowModeState.CurrentValue;
            if (_pending is { } pending)
            {
                // What the user asked for last counts, also before the desktop has answered
                pending.Next = rule(pending.Next);
                if (pending.Next.Mode is WindowMode.Minimized)
                {
                    StopWaiting();
                    window.IsChangingWindowState = false;
                    Apply(vm, previous, pending.Next);
                }

                return;
            }

            var next = rule(previous);
            if (previous.Mode is WindowMode.Normal && next.Mode is not WindowMode.Normal)
            {
                // While the window is still Normal, so its Window Settings keep its last Normal size and position. Not at
                // Start, where a window that starts maximized or fullscreen was never given its Normal size
                WindowFunctions.RememberBounds(window);
            }

            if (adapter.WaitsForNativeState && next.Mode != previous.Mode && window.IsVisible &&
                next.Mode is not WindowMode.Minimized && previous.Mode is not WindowMode.Minimized &&
                window.WindowState != ToWindowState(next.Mode))
            {
                AskAndWait(vm, next);
                return;
            }

            Apply(vm, previous, next);
        }
    }

    // Asks the desktop for the native state of the next mode, and leaves the window's size alone, with no limit, until
    // the window reports it: a size given sooner is what the window would have in its new state
    private void AskAndWait(MainWindowViewModel vm, WindowModeState next)
    {
        window.IsChangingWindowState = true;
        var size = window.ClientSize;
        window.WindowFitter.KeepSize();
        if (next.Mode is not WindowMode.Normal)
        {
            // An AutoFit window has no size of its own once it no longer follows its content
            window.Width = size.Width;
            window.Height = size.Height;
        }

        var pending = new PendingMode(next);
        _pending = pending;
        pending.Waiting = Disposable.Combine(
            DispatcherTimer.RunOnce(() => StopWaitingAndApply(vm, pending),
                nativeStateTimeout ?? DefaultNativeStateTimeout),
            window.GetPropertyChangedObservable(Window.WindowStateProperty).ToObservable()
                .Subscribe((Self: this, Vm: vm, Pending: pending), static (_, s) => s.Self.OnReported(s.Vm, s.Pending),
                    DebugHelper.LogError<(WindowModeSwitcher Self, MainWindowViewModel Vm, PendingMode Pending)>(
                        nameof(WindowModeSwitcher), nameof(OnReported))));
        adapter.EnterNativeState(window, next);
    }

    private void OnReported(MainWindowViewModel vm, PendingMode pending)
    {
        if (window.WindowState != ToWindowState(pending.Asked))
        {
            return;
        }

        // The size the desktop gives with the state is taken first
        Dispatcher.UIThread.Post(() => StopWaitingAndApply(vm, pending), DispatcherPriority.Background);
    }

    private void StopWaitingAndApply(MainWindowViewModel vm, PendingMode pending)
    {
        if (!ReferenceEquals(_pending, pending))
        {
            return;
        }

        StopWaiting();
        var next = pending.Next;
        var native = ToWindowMode(window.WindowState);
        if (native == pending.Asked && next.Mode != native)
        {
            // Another mode was asked for meanwhile
            AskAndWait(vm, next);
            return;
        }

        var previous = vm.WindowModeState.CurrentValue;
        if (native != next.Mode)
        {
            // The desktop refused, so the window follows the state it really has
            next = previous.SetAutoFit(next.AutoFit).OnNativeState(native);
        }

        if (next.Mode != previous.Mode)
        {
            Apply(vm, previous, next, isNativeStateEntered: true);
            return;
        }

        vm.WindowModeState.Value = next;
        window.IsChangingWindowState = false;
        if (next.Mode is WindowMode.Normal)
        {
            window.WindowFitter.FollowContent();
        }

        // Its limits were lifted while it waited
        window.WindowFitter.FitSoon();
    }

    private void StopWaiting()
    {
        _pending?.Waiting?.Dispose();
        _pending = null;
    }

    /// <param name="isNativeStateEntered">Whether the window is in the native state already, and lost the limits of its
    /// Fit before it entered it.</param>
    private void Apply(MainWindowViewModel vm, WindowModeState previous, WindowModeState next,
        bool isNativeStateEntered = false)
    {
        vm.WindowModeState.Value = next;

        if (next.Mode == previous.Mode)
        {
            // AutoFit only decides how a Normal window takes its size
            if (next.Mode is WindowMode.Normal && next.AutoFit != previous.AutoFit)
            {
                ApplyAutoFit(vm, next.AutoFit);
            }
            return;
        }

        // Nothing is resized while the window is minimized
        if (next.Mode is WindowMode.Minimized)
        {
            return;
        }

        window.IsChangingWindowState = true;
        if (previous.Mode is WindowMode.Minimized)
        {
            // The window is shown again as it was, so only its native state and size need to catch up
            adapter.EnterNativeState(window, next);
        }
        else
        {
            // The operating system got there first, as Win+Up maximizes the window, while an AutoFit window was still
            // limited to its Fit
            var isNativeStateLimited = previous is { Mode: WindowMode.Normal, AutoFit: true } &&
                                       next.Mode is not WindowMode.Normal &&
                                       window.WindowState == ToWindowState(next.Mode);
            if (next.Mode is WindowMode.Normal)
            {
                window.WindowFitter.FollowContent();
            }
            else
            {
                window.WindowFitter.KeepSize();
            }

            if (!isNativeStateEntered)
            {
                adapter.EnterNativeState(window, next);
            }

            if (isNativeStateLimited && !isNativeStateEntered)
            {
                adapter.ReenterNativeState(window, next);
            }

            if (next.Mode is not WindowMode.Maximized &&
                vm.WindowTabs.ActiveTab.CurrentValue.CurrentView.Value is NavigableView { Viewer: { } viewer })
            {
                viewer.ResetZoomSlim();
            }
        }

        // The window's fitter fits it to the new Window Mode
        Dispatcher.UIThread.Post(() =>
        {
            window.IsChangingWindowState = false;
            if (vm.WindowModeState.CurrentValue.Mode is WindowMode.Normal)
            {
                window.WindowFitter.FollowContent();
            }
        }, DispatcherPriority.SystemIdle);
    }

    private void ApplyAutoFit(MainWindowViewModel vm, bool autoFit)
    {
        if (autoFit)
        {
            window.WindowFitter.FollowContent();
        }
        else
        {
            window.WindowFitter.KeepSize();
        }
    }

    /// <summary>
    /// A mode the desktop was asked for and has not reported yet.
    /// </summary>
    private sealed class PendingMode(WindowModeState next)
    {
        /// <summary>
        /// The mode the desktop was asked for.
        /// </summary>
        public WindowMode Asked { get; } = next.Mode;

        /// <summary>
        /// The state the window goes to, which later requests change.
        /// </summary>
        public WindowModeState Next { get; set; } = next;

        /// <summary>
        /// Stops waiting for the desktop.
        /// </summary>
        public IDisposable? Waiting { get; set; }
    }

    private static WindowState ToWindowState(WindowMode mode) => mode switch
    {
        WindowMode.Minimized => WindowState.Minimized,
        WindowMode.Maximized => WindowState.Maximized,
        WindowMode.Fullscreen => WindowState.FullScreen,
        _ => WindowState.Normal
    };

    private static WindowMode ToWindowMode(WindowState state) => state switch
    {
        WindowState.Minimized => WindowMode.Minimized,
        WindowState.Maximized => WindowMode.Maximized,
        WindowState.FullScreen => WindowMode.Fullscreen,
        _ => WindowMode.Normal
    };
}
