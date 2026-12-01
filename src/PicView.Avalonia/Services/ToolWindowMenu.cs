using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Core.Localization;
using PicView.Core.ToolWindows;

namespace PicView.Avalonia.Services;

/// <summary>
/// The right-click menu of a Tool Window that has a Tool Window State, the same in every state: Windowed, Floating,
/// the four edges it can dock to, and Close. The state it is in is checked, and an edge that holds another Tool
/// Window is disabled.
/// </summary>
internal sealed class ToolWindowMenu
{
    private readonly ToolWindows _tools;
    private readonly SecondaryWindowKind _kind;

    private ToolWindowMenu(ToolWindows tools, SecondaryWindowKind kind)
    {
        _tools = tools;
        _kind = kind;
        Windowed = StateItem(ToolWindowMode.Windowed, null);
        Floating = StateItem(ToolWindowMode.Floating, null);
        Edges = new Dictionary<ToolWindowEdge, MenuItem>
        {
            [ToolWindowEdge.Left] = StateItem(ToolWindowMode.Docked, ToolWindowEdge.Left),
            [ToolWindowEdge.Top] = StateItem(ToolWindowMode.Docked, ToolWindowEdge.Top),
            [ToolWindowEdge.Right] = StateItem(ToolWindowMode.Docked, ToolWindowEdge.Right),
            [ToolWindowEdge.Bottom] = StateItem(ToolWindowMode.Docked, ToolWindowEdge.Bottom)
        };
        Docked = new MenuItem();
        foreach (var item in Edges.Values)
        {
            Docked.Items.Add(item);
        }

        Close = new MenuItem();
        // Once the menu has closed, since closing the tool takes the menu's own view away
        Close.Click += (_, _) => Dispatcher.UIThread.Post(() => _ = _tools.CloseAsync(_kind));
    }

    public MenuItem Windowed { get; }
    public MenuItem Floating { get; }

    /// Holds the four edges
    public MenuItem Docked { get; }

    public IReadOnlyDictionary<ToolWindowEdge, MenuItem> Edges { get; }
    public MenuItem Close { get; }

    /// <summary>
    /// Gives <paramref name="view"/> the menu, after the items of a context menu it already has.
    /// </summary>
    public static ToolWindowMenu Attach(Control view, ToolWindows tools, SecondaryWindowKind kind)
    {
        var menu = new ToolWindowMenu(tools, kind);
        var contextMenu = view.ContextMenu ??= new ContextMenu();
        if (contextMenu.Items.Count > 0)
        {
            contextMenu.Items.Add(new Separator());
        }

        contextMenu.Items.Add(menu.Windowed);
        contextMenu.Items.Add(menu.Floating);
        contextMenu.Items.Add(menu.Docked);
        contextMenu.Items.Add(new Separator());
        contextMenu.Items.Add(menu.Close);
        contextMenu.Opening += (_, _) => menu.Refresh();
        menu.Refresh();
        return menu;
    }

    /// <summary>
    /// Shows the tool's state as it is now, in the language as it is now. Runs as the menu opens.
    /// </summary>
    public void Refresh()
    {
        var translation = TranslationManager.Translation;
        Windowed.Header = translation.Window ?? "Window";
        Floating.Header = translation.Floating ?? "Floating";
        Docked.Header = translation.Docked ?? "Docked";
        Edges[ToolWindowEdge.Left].Header = translation.Left ?? "Left";
        Edges[ToolWindowEdge.Top].Header = translation.Top ?? "Top";
        Edges[ToolWindowEdge.Right].Header = translation.Right ?? "Right";
        Edges[ToolWindowEdge.Bottom].Header = translation.Bottom ?? "Bottom";
        Close.Header = translation.Close ?? "Close";

        var mode = _tools.ModeOf(_kind);
        var docked = _tools.EdgeOf(_kind);
        Windowed.IsChecked = mode is ToolWindowMode.Windowed;
        Floating.IsChecked = mode is ToolWindowMode.Floating;
        foreach (var (edge, item) in Edges)
        {
            item.IsChecked = docked == edge;
            item.IsEnabled = _tools.CanDockTo(_kind, edge);
        }
    }

    private MenuItem StateItem(ToolWindowMode mode, ToolWindowEdge? edge)
    {
        var item = new MenuItem { ToggleType = MenuItemToggleType.Radio };
        // Once the menu has closed, since the change moves the menu's own view to another window
        item.Click += (_, _) => Dispatcher.UIThread.Post(() => _ = _tools.ChangeStateAsync(_kind, mode, edge));
        return item;
    }
}
