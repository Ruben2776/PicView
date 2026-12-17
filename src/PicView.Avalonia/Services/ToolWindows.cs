using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Input;
using PicView.Avalonia.Interfaces;
using PicView.Core.Config;
using PicView.Core.DebugTools;
using PicView.Core.ToolWindows;
using R3;

namespace PicView.Avalonia.Services;

/// <summary>
/// Shows one Main Window's Tool Windows that have a Tool Window State, and moves each between Windowed, Floating
/// and Docked. A tool's view is created once per open and is what moves. Windowed and Floating are windows of the
/// Main Window's <see cref="SecondaryWindowOpener"/>, so they are placed, remembered and closed as every Tool Window
/// is; Docked sits in the Main Window's <see cref="ToolWindowDock"/>. Everything here runs on the UI thread.
/// </summary>
/// <param name="mainWindow">The Main Window the tools belong to.</param>
/// <param name="opener">Opens the windows of the Main Window's Tool Windows.</param>
public sealed class ToolWindows(MainWindow mainWindow, SecondaryWindowOpener opener)
{
    /// <summary>
    /// The pseudo class of a tool's view while it is Windowed.
    /// </summary>
    public const string WindowedPseudoClass = ":windowed";

    /// <summary>
    /// The pseudo class of a tool's view while it is Floating.
    /// </summary>
    public const string FloatingPseudoClass = ":floating";

    /// <summary>
    /// The pseudo class of a tool's view while it is Docked at the right.
    /// </summary>
    public const string DockedRightPseudoClass = ":docked-right";

    /// <summary>
    /// The pseudo class of a tool's view while it is Docked at the left.
    /// </summary>
    public const string DockedLeftPseudoClass = ":docked-left";

    // The side a tool docks to when it is asked to dock and remembers none
    private const ToolWindowEdge DefaultEdge = ToolWindowEdge.Right;

    // The band along a side of the Main Window that a dragged Floating Tool Window docks in
    private const double DockZoneDepth = 40;

    private static readonly IReadOnlySet<ToolWindowEdge> NoEdges = new HashSet<ToolWindowEdge>();

    private readonly Dictionary<SecondaryWindowKind, OpenTool> _open = [];

    // The windows closing because their tool moves to another state, which must not close the tool
    private readonly HashSet<Window> _switchingAway = [];

    // The dock whose tear off events are subscribed, and the tool a drag on its Drag Handle is tearing off
    private ToolWindowDock? _subscribedDock;
    private OpenTool? _tearingTool;

    private ToolWindowDock? Dock => mainWindow.SharedToolDock;

    /// <summary>
    /// Whether the tool of this kind is open, in any state.
    /// </summary>
    public bool IsOpen(SecondaryWindowKind kind) => _open.ContainsKey(kind);

    /// <summary>
    /// The state the open tool of this kind is in, or null when it is not open.
    /// </summary>
    public ToolWindowMode? ModeOf(SecondaryWindowKind kind) => _open.TryGetValue(kind, out var tool) ? tool.Mode : null;

    /// <summary>
    /// The side the open tool of this kind is docked at, or null when it is not Docked.
    /// </summary>
    public ToolWindowEdge? EdgeOf(SecondaryWindowKind kind) =>
        _open.TryGetValue(kind, out var tool) && tool.Mode is ToolWindowMode.Docked ? tool.Edge : null;

    /// <summary>
    /// The view of the open tool of this kind, or null when it is not open.
    /// </summary>
    public Control? ViewOf(SecondaryWindowKind kind) => _open.TryGetValue(kind, out var tool) ? tool.View : null;

    /// <summary>
    /// Whether the open tool of this kind may dock to <paramref name="edge"/>: the Main Window has a dock, and the
    /// side is free or the tool's own.
    /// </summary>
    public bool CanDockTo(SecondaryWindowKind kind, ToolWindowEdge edge) =>
        Dock is { } dock && _open.TryGetValue(kind, out var tool) &&
        ToolWindowDocking.CanDockTo(edge, dock.TakenEdges, tool.Mode is ToolWindowMode.Docked ? tool.Edge : null);

    /// <summary>
    /// Opens the tool in the state it remembers, or brings the open one to the front. A tool remembered as Docked
    /// whose side is taken opens Windowed, and stays remembered as Docked.
    /// </summary>
    public Task OpenAsync(ToolWindowSpec spec) =>
        Dispatcher.UIThread.CheckAccess() ? OpenOnUIThreadAsync(spec) : Dispatcher.UIThread.InvokeAsync(() => OpenOnUIThreadAsync(spec));

    /// <summary>
    /// Moves the open tool of this kind to another state, keeping its view, and remembers the state. Its
    /// <see cref="ToolWindowSpec.OnClosing"/> does not run.
    /// </summary>
    /// <param name="edge">The side to dock to; the remembered one when null.</param>
    /// <returns>False when the tool is not open, or the side holds another Tool Window.</returns>
    public Task<bool> ChangeStateAsync(SecondaryWindowKind kind, ToolWindowMode mode, ToolWindowEdge? edge = null) =>
        Dispatcher.UIThread.CheckAccess()
            ? ChangeStateOnUIThreadAsync(kind, mode, edge)
            : Dispatcher.UIThread.InvokeAsync(() => ChangeStateOnUIThreadAsync(kind, mode, edge));

    /// <summary>
    /// Closes the tool of this kind, in whichever state it is.
    /// </summary>
    public Task CloseAsync(SecondaryWindowKind kind) =>
        Dispatcher.UIThread.CheckAccess() ? CloseOnUIThreadAsync(kind) : Dispatcher.UIThread.InvokeAsync(() => CloseOnUIThreadAsync(kind));

    /// <summary>
    /// Closes the Docked tools, as their Main Window closes. Its opener closes the Windowed and Floating ones.
    /// </summary>
    public void CloseDocked()
    {
        foreach (var (kind, tool) in _open.ToArray())
        {
            if (tool.Mode is ToolWindowMode.Docked)
            {
                _ = CloseOnUIThreadAsync(kind);
            }
        }
    }

    /// <summary>
    /// Closes the Docked tools that Escape closes, as Escape in the Main Window does before anything else it closes.
    /// </summary>
    /// <returns>Whether any Docked tool was closed.</returns>
    public bool CloseDockedOnEscape()
    {
        var closed = false;
        foreach (var (kind, tool) in _open.ToArray())
        {
            if (tool.Mode is ToolWindowMode.Docked && tool.Spec.CloseOnEscape)
            {
                _ = CloseOnUIThreadAsync(kind);
                closed = true;
            }
        }

        return closed;
    }

    /// <summary>
    /// Asks whether a key pressed in the Main Window belongs to a Docked tool instead of the window's Keybinds: a pop-up
    /// open over the tool keeps every key, Escape closes the Docked tool that has focus, and a text box in it keeps the
    /// keys it edits with.
    /// </summary>
    /// <returns>Whether the key was the tool's, so the Main Window leaves it alone.</returns>
    public bool KeyDown(Keybind keybind, IInputElement? focused)
    {
        if (Dock?.DockedViewContaining(focused as Visual) is not { } view)
        {
            return false;
        }

        // A pop-up open over the tool, such as Image Info's date and time picker, takes every key: Escape closes the
        // pop-up, not the tool, and no Keybind of the Main Window fires behind it
        if ((focused as Visual)?.FindAncestorOfType<AnimatedPopUp>(includeSelf: true) is { IsVisible: true })
        {
            return true;
        }

        foreach (var (kind, tool) in _open)
        {
            if (!ReferenceEquals(tool.View, view))
            {
                continue;
            }

            // A recording Keybind box records Escape instead
            if (keybind.Key is Key.Escape && keybind.Modifiers is KeyModifiers.None && tool.Spec.CloseOnEscape &&
                !FocusedInput.OwnsKeybind(focused, InputDispatch.CancelKeybind))
            {
                // Escape is still held as the Main Window takes focus, and would go on to close it too
                mainWindow.KeybindRouter.IgnoreUntilReleased(Key.Escape);
                _ = CloseOnUIThreadAsync(kind);
                return true;
            }

            break;
        }

        return FocusedInput.OwnsKeybind(focused, keybind);
    }

    private async Task OpenOnUIThreadAsync(ToolWindowSpec spec)
    {
        if (_open.TryGetValue(spec.Kind, out var open))
        {
            await BringAsync(open).ConfigureAwait(true);
            return;
        }

        var view = spec.CreateView();
        if (spec.DataContext is not null)
        {
            view.DataContext = spec.DataContext;
        }

        var tool = new OpenTool(spec, view);
        _open[spec.Kind] = tool;

        var properties = spec.Properties;
        var edge = properties.DockEdge ?? DefaultEdge;
        var mode = ToolWindowDocking.OpensAs(properties.State, edge, Dock?.TakenEdges ?? NoEdges);
        if (!await PresentAsync(tool, mode, edge).ConfigureAwait(true))
        {
            // No window could be created for it, and nothing was shown
            _open.Remove(spec.Kind);
            return;
        }

        if (spec.OnOpened is not null)
        {
            await spec.OnOpened(view).ConfigureAwait(true);
        }
    }

    private async Task<bool> ChangeStateOnUIThreadAsync(SecondaryWindowKind kind, ToolWindowMode mode, ToolWindowEdge? edge)
    {
        if (!_open.TryGetValue(kind, out var tool))
        {
            return false;
        }

        var properties = tool.Spec.Properties;
        var target = edge ?? properties.DockEdge ?? DefaultEdge;
        if (mode is ToolWindowMode.Docked && !CanDockTo(kind, target))
        {
            return false;
        }

        if (tool.Mode == mode && (mode is not ToolWindowMode.Docked || tool.Edge == target))
        {
            return true;
        }

        // The view leaves where it is
        if (tool.Mode is ToolWindowMode.Docked)
        {
            // Moved from edge to edge by the dock itself, which keeps its size
            if (mode is not ToolWindowMode.Docked && Dock?.Undock(tool.View) is { } size)
            {
                properties.DockedSize = size;
            }
        }
        else if (tool.Window is { } window)
        {
            _switchingAway.Add(window);
            tool.Window = null;
            if (window is IToolWindowShell shell)
            {
                shell.ToolView = null;
            }

            // Remembers its bounds, which Windowed and Floating share, so the next window opens where this one was
            window.Close();
        }

        if (!await PresentAsync(tool, mode, target).ConfigureAwait(true))
        {
            // Nothing shows the tool any more, so it has closed
            await ForgetAsync(tool).ConfigureAwait(true);
            return false;
        }

        properties.State = tool.Mode;
        if (tool.Mode is ToolWindowMode.Docked)
        {
            properties.DockEdge = tool.Edge;
        }

        await tool.Spec.Save().ConfigureAwait(true);
        return true;
    }

    private async Task CloseOnUIThreadAsync(SecondaryWindowKind kind)
    {
        if (!_open.TryGetValue(kind, out var tool))
        {
            return;
        }

        if (tool.Mode is not ToolWindowMode.Docked)
        {
            // Its window's closing forgets the tool
            opener.Close(kind);
            return;
        }

        var hadFocus = ReferenceEquals(Dock?.DockedViewContaining(mainWindow.FocusManager?.GetFocusedElement() as Visual), tool.View);
        if (Dock?.Undock(tool.View) is { } size)
        {
            tool.Spec.Properties.DockedSize = size;
        }

        try
        {
            await ForgetAsync(tool).ConfigureAwait(true);
        }
        finally
        {
            await tool.Spec.Save().ConfigureAwait(true);
            if (hadFocus)
            {
                mainWindow.Focus();
            }
        }
    }

    // Shows the tool's view, which is in no host, in a state. Docked falls back to Windowed when the side cannot be
    // had. False when no window could be created
    private async Task<bool> PresentAsync(OpenTool tool, ToolWindowMode mode, ToolWindowEdge edge)
    {
        SubscribeToDock();
        var spec = tool.Spec;
        if (mode is ToolWindowMode.Docked && Dock is { } dock &&
            dock.Dock(tool.View, edge, spec.Properties.DockedSize, spec.CanResize, spec.DockedWidth))
        {
            tool.Mode = ToolWindowMode.Docked;
            tool.Edge = edge;
            tool.Window = null;
            Shown(tool);
            return true;
        }

        var floating = mode is ToolWindowMode.Floating;
        var window = await opener.OpenAsync(spec.Kind, HostSpec(tool, floating)).ConfigureAwait(true);
        if (window is null)
        {
            return false;
        }

        tool.Mode = floating ? ToolWindowMode.Floating : ToolWindowMode.Windowed;
        tool.Window = window;
        Shown(tool);
        return true;
    }

    // The tool is shown in its state: its view is marked with it, and the tool is told. Every tool learns which sides
    // it may dock at now
    private void Shown(OpenTool tool)
    {
        SetStatePseudoClasses(tool.View, tool.Mode, tool.Edge);
        tool.Spec.OnStateChanged?.Invoke(ToolWindowDocking.StateOf(tool.Mode, tool.Edge));
        TellDockableEdges();
    }

    private void TellDockableEdges()
    {
        foreach (var (kind, open) in _open)
        {
            open.Spec.OnDockableEdgesChanged?.Invoke(CanDockTo(kind, ToolWindowEdge.Left),
                CanDockTo(kind, ToolWindowEdge.Right));
        }
    }

    // How the opener opens the window that shows the tool when Windowed or Floating
    private SecondaryWindowSpec HostSpec(OpenTool tool, bool floating)
    {
        var spec = tool.Spec;
        return new SecondaryWindowSpec(provider =>
        {
            var window = floating ? new FloatingToolWindow(spec.CanResize) : spec.CreateWindowed(provider);
            window?.ShowActivated = spec.ShowActivated;

            switch (window)
            {
                case null:
                    return null;
                case FloatingToolWindow floatingWindow:
                    floatingWindow.ToolView = tool.View;
                    floatingWindow.DragMoved += (_, e) => OnFloatingDragMoved(tool, e);
                    floatingWindow.DragEnded += (_, e) => OnFloatingDragEnded(tool, e);
                    return window;
                case IToolWindowShell shell:
                    shell.ToolView = tool.View;
                    return window;
                default:
                    throw new InvalidOperationException(
                        $"{window.GetType().Name} must be an {nameof(IToolWindowShell)} to show a Tool Window's view.");
            }
        }, floating ? WindowOwner.MainWindow : spec.WindowedOwner)
        {
            Title = spec.Title,
            Placement = new SecondaryWindowPlacement.Remembered(
                floating ? new NeverMaximized(spec.Properties) : spec.Properties, spec.Save),
            CloseOnEscape = spec.CloseOnEscape,
            Configure = floating ? null : spec.ConfigureWindowed,
            OnClosing = window => OnHostClosingAsync(tool, window)
        };
    }

    // The dock's tear off events and least width, subscribed once for the Main Window's dock, as its first tool shows
    private void SubscribeToDock()
    {
        if (Dock is not { } dock || ReferenceEquals(dock, _subscribedDock))
        {
            return;
        }

        _subscribedDock = dock;
        // A docked tool that keeps a least width keeps the window at least as wide as the dock needs
        dock.LeastDockWidth
            .Subscribe(mainWindow.KeepDockedToolsLeastWidth,
                DebugHelper.LogError(nameof(ToolWindows), nameof(MainWindow.KeepDockedToolsLeastWidth)))
            .AddTo(mainWindow.Disposables);
        dock.TearOffStarted += (_, e) => OnTearOffStarted(e);
        dock.TearOffMoved += (_, e) => OnTearOffMoved(e);
        dock.TearOffEnded += (_, e) => OnTearOffEnded(e);
    }

    // A drag on a Drag Handle tears the tool off: it becomes Floating under the pointer, and the drag goes on as a
    // floating drag
    private void OnTearOffStarted(TearOffEventArgs e)
    {
        if (_open.Values.FirstOrDefault(openTool => ReferenceEquals(openTool.View, e.View)) is not { } tool)
        {
            return;
        }

        _tearingTool = tool;
        // Once the tool has left its edge, since the change moves its view
        Dispatcher.UIThread.Post(() => _ = FloatTornOffAsync(tool, e));
    }

    private async Task FloatTornOffAsync(OpenTool tool, TearOffEventArgs e)
    {
        if (!await ChangeStateAsync(tool.Spec.Kind, ToolWindowMode.Floating).ConfigureAwait(true) ||
            tool.Window is not FloatingToolWindow floating)
        {
            return;
        }

        floating.GrabAt(e.FractionX, e.FractionY);
        floating.Follow(e.Pointer);
    }

    private void OnTearOffMoved(FloatingDragEventArgs e)
    {
        if (_tearingTool is not { } tool)
        {
            return;
        }

        if (tool.Window is FloatingToolWindow floating)
        {
            floating.Follow(e.Pointer);
        }

        OnFloatingDragMoved(tool, e);
    }

    private void OnTearOffEnded(FloatingDragEventArgs e)
    {
        if (_tearingTool is not { } tool)
        {
            return;
        }

        _tearingTool = null;
        OnFloatingDragEnded(tool, e);
    }

    // Shows where the tool would dock while its floating window is dragged over a side of the Main Window
    private void OnFloatingDragMoved(OpenTool tool, FloatingDragEventArgs e)
    {
        if (Dock is not { } dock || tool.Mode is not ToolWindowMode.Floating)
        {
            return;
        }

        if (!e.SuppressDock && DockTargetFor(dock, e.Pointer) is { } edge)
        {
            dock.ShowPreview(edge, dock.DockedExtentFor(tool.View, edge, tool.Spec.Properties.DockedSize,
                tool.Spec.CanResize, tool.Spec.DockedWidth));
        }
        else
        {
            dock.HidePreview();
        }
    }

    // Docks the tool where it is dropped on a side, unless docking is suppressed; otherwise it stays floating
    private void OnFloatingDragEnded(OpenTool tool, FloatingDragEventArgs e)
    {
        if (Dock is not { } dock)
        {
            return;
        }

        dock.HidePreview();
        if (e.SuppressDock || DockTargetFor(dock, e.Pointer) is not { } edge)
        {
            return;
        }

        // Once the window has finished its drag, since the change closes it
        Dispatcher.UIThread.Post(() => _ = ChangeStateAsync(tool.Spec.Kind, ToolWindowMode.Docked, edge));
    }

    // The Dock Zone of the Main Window's dock that the screen point is in, if any
    private ToolWindowEdge? DockTargetFor(ToolWindowDock dock, PixelPoint pointer)
    {
        var origin = dock.TranslatePoint(default, mainWindow) ?? default;
        var local = mainWindow.PointToClient(pointer) - origin;
        return ToolWindowDocking.DockTargetAt(local.X, local.Y, dock.Bounds.Width, dock.Bounds.Height, DockZoneDepth,
            dock.TakenEdges, null);
    }

    // The tool's window closes: by the user, by Escape or with its Main Window, which closes the tool; or because the
    // tool moves to another state, which does not
    private Task OnHostClosingAsync(OpenTool tool, Window window)
    {
        return _switchingAway.Remove(window) ?
            Task.CompletedTask : ForgetAsync(tool);
    }

    private async Task ForgetAsync(OpenTool tool)
    {
        if (_open.TryGetValue(tool.Spec.Kind, out var current) && ReferenceEquals(current, tool))
        {
            _open.Remove(tool.Spec.Kind);
        }

        tool.Window = null;
        SetStatePseudoClasses(tool.View, null, default);
        // The side it held is free for the others
        TellDockableEdges();
        if (tool.Spec.OnClosing is not null)
        {
            await tool.Spec.OnClosing(tool.View).ConfigureAwait(true);
        }
    }

    // Marks the view with the state it is shown in, so styles can follow it; no state clears them all
    private static void SetStatePseudoClasses(Control view, ToolWindowMode? mode, ToolWindowEdge edge)
    {
        var docked = mode is ToolWindowMode.Docked;
        IPseudoClasses classes = view.Classes;
        classes.Set(WindowedPseudoClass, mode is ToolWindowMode.Windowed);
        classes.Set(FloatingPseudoClass, mode is ToolWindowMode.Floating);
        classes.Set(DockedRightPseudoClass, docked && edge is ToolWindowEdge.Right);
        classes.Set(DockedLeftPseudoClass, docked && edge is ToolWindowEdge.Left);
    }

    private async Task BringAsync(OpenTool tool)
    {
        if (tool.Mode is ToolWindowMode.Docked)
        {
            tool.View.Focus();
            return;
        }

        // Open already, so the opener brings its window to the front and creates nothing
        await opener.OpenAsync(tool.Spec.Kind, HostSpec(tool, tool.Mode is ToolWindowMode.Floating)).ConfigureAwait(true);
    }

    private sealed class OpenTool(ToolWindowSpec spec, Control view)
    {
        public ToolWindowSpec Spec { get; } = spec;
        public Control View { get; } = view;
        public ToolWindowMode Mode { get; set; }
        public ToolWindowEdge Edge { get; set; }

        /// The window that shows the view while Windowed or Floating
        public Window? Window { get; set; }
    }

    /// A Floating window has no way to maximize, so it never opens maximized, also when the tool was maximized
    /// while Windowed.
    private sealed class NeverMaximized(IWindowProperties properties) : IWindowProperties
    {
        public int? Top
        {
            get => properties.Top;
            set => properties.Top = value;
        }

        public int? Left
        {
            get => properties.Left;
            set => properties.Left = value;
        }

        public double? Width
        {
            get => properties.Width;
            set => properties.Width = value;
        }

        public double? Height
        {
            get => properties.Height;
            set => properties.Height = value;
        }

        public bool Maximized
        {
            get => false;
            set => properties.Maximized = value;
        }
    }
}
