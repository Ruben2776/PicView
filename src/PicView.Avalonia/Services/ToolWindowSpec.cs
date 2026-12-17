using Avalonia.Controls;
using PicView.Avalonia.Interfaces;
using PicView.Core.Config;
using PicView.Core.ToolWindows;

namespace PicView.Avalonia.Services;

/// <summary>
/// Describes a Tool Window that has a Tool Window State: its view, the platform window that shows the view when
/// Windowed, and the config its state and bounds are remembered in.
/// </summary>
/// <param name="Kind">Which Tool Window it is. A Main Window has at most one open of each kind.</param>
/// <param name="CreateView">Creates the tool's view, which moves between the states. Runs on the UI thread, once
/// per open.</param>
/// <param name="CreateWindowed">Creates the platform window that shows the view when Windowed. It must be an
/// <see cref="IToolWindowShell"/>. Runs on the UI thread, and may return null.</param>
/// <param name="Properties">What the tool remembers: its state, its edge, its docked size and its bounds.</param>
/// <param name="Save">Saves <paramref name="Properties"/>.</param>
public sealed record ToolWindowSpec(
    SecondaryWindowKind Kind,
    Func<Control> CreateView,
    Func<IWindowProvider, Window?> CreateWindowed,
    IToolWindowProperties Properties,
    Func<Task> Save)
{
    /// The title of the tool's window when Windowed or Floating, final.
    public required string Title { get; init; }

    /// Which window owns the tool's window when Windowed. Floating is always owned by its Main Window.
    public WindowOwner WindowedOwner { get; init; } = WindowOwner.None;

    /// Whether the tool can resize: by a splitter when Docked, and by its border when Floating. One that cannot
    /// takes the size of its content.
    public bool CanResize { get; init; } = true;

    /// The width the tool takes when Docked, with no splitter: it gives up its width before the image does as the Main
    /// Window narrows. Null docks it as <see cref="CanResize"/> says. Windowed and Floating still follow
    /// <see cref="CanResize"/>.
    public DockedWidth? DockedWidth { get; init; }

    /// Whether the tool's window takes focus as it shows when Windowed or Floating. False for a tool that opens by
    /// itself, so the Main Window keeps its keys.
    public bool ShowActivated { get; init; } = true;

    /// Whether Escape closes the tool, in every state.
    public bool CloseOnEscape { get; init; } = true;

    /// What the view binds to, set on the view itself since it has no window of its own to inherit it from.
    public object? DataContext { get; init; }

    /// Runs on the UI thread after the Windowed window is created, and before it is shown.
    public Action<Window>? ConfigureWindowed { get; init; }

    /// Runs after the tool is first shown, in whichever state it opened.
    public Func<Control, Task>? OnOpened { get; init; }

    /// Runs on the UI thread each time the tool is shown in a state: as it opens, and as it moves to another, also by
    /// a drag that docks or tears it off.
    public Action<ToolWindowState>? OnStateChanged { get; init; }

    /// Runs on the UI thread with whether the tool may dock at the left and at the right, each time a tool of the Main
    /// Window is shown in a state or closes, so its menu can disable a side another Tool Window holds.
    public Action<bool, bool>? OnDockableEdgesChanged { get; init; }

    /// Runs once when the tool closes, in whichever state it is, and not when it only changes state. Callers record
    /// their own state and dispose objects here.
    public Func<Control, Task>? OnClosing { get; init; }
}
