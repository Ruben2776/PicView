using Avalonia.Controls;

namespace PicView.Avalonia.Views.UC.Menus;

/// <summary>
/// Gives toolbar buttons their context menu. The app has one menu of each kind, made the first time a button that uses
/// it is right-clicked, which every such button shares.
/// </summary>
internal static class ToolbarContextMenu
{
    /// <summary>
    /// Sets <typeparamref name="TMenu"/> on <paramref name="button"/> when it is first right-clicked, and opens it.
    /// Once set, the menu opens itself. It is taken off when the button leaves the screen, since a menu keeps every
    /// control it is set on, so a button that is gone, such as a drag ghost, can be collected.
    /// </summary>
    internal static void Use<TMenu>(Control button) where TMenu : ContextMenu, new()
    {
        button.ContextRequested += static (sender, e) =>
        {
            if (sender is not Control { ContextMenu: null } control)
            {
                return;
            }

            // The menu set here missed this request, so it is opened by hand
            var menu = Shared<TMenu>.Menu ??= new TMenu();
            control.ContextMenu = menu;
            menu.Open(control);
            e.Handled = true;
        };
        button.DetachedFromVisualTree += static (sender, _) => ((Control)sender!).ContextMenu = null;
    }

    private static class Shared<TMenu> where TMenu : ContextMenu
    {
        internal static TMenu? Menu;
    }
}
