using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace PicView.Avalonia.Input;

/// <summary>
/// The menus, tool tips and drop-downs that are open, so a window can close its own.
/// </summary>
/// <remarks>
/// Avalonia closes a window before the popups it still has open. Wayland takes that as an error and ends the app's
/// connection, which leaves PicView running without a single window.
/// </remarks>
public static class OpenPopups
{
    // In the order they opened
    private static readonly List<Popup> Popups = [];
    private static bool _isFollowing;

    /// <summary>
    /// Starts keeping track of the popups that open in the app, and closes those of each window that opens from now on
    /// before the window itself. Call before the first one, on the UI thread; more calls do nothing.
    /// </summary>
    public static void Follow()
    {
        Dispatcher.UIThread.VerifyAccess();
        if (_isFollowing)
        {
            return;
        }

        _isFollowing = true;
        Popup.IsOpenProperty.Changed.AddClassHandler<Popup>(static (popup, _) =>
        {
            Popups.Remove(popup);
            if (popup.IsOpen)
            {
                Popups.Add(popup);
            }
        });
        Window.WindowOpenedEvent.AddClassHandler<Window>(static (window, _) =>
        {
            // A window that was hidden opens again
            window.Closing -= OnClosing;
            window.Closing += OnClosing;
        });
    }

    private static void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (sender is Window window)
        {
            CloseIn(window);
        }
    }

    /// <summary>
    /// Closes every popup open in <paramref name="window"/>, the newest first. Call on the UI thread, before the window
    /// closes or hides.
    /// </summary>
    public static void CloseIn(Window window)
    {
        // A copy, as closing one takes it off the list, and may close others
        foreach (var popup in Popups.ToArray().Reverse())
        {
            if (popup.IsOpen && IsIn(popup, window))
            {
                popup.Close();
            }
        }
    }

    /// <summary>
    /// Closes the context menus open in <paramref name="window"/>, for Escape, and says whether there were any. A menu
    /// closes itself when it has the keyboard, which it does not get on Linux, where the window under it keeps it. Call
    /// on the UI thread.
    /// </summary>
    public static bool CloseMenusIn(Window window)
    {
        var closedAny = false;
        foreach (var popup in Popups.ToArray().Reverse())
        {
            if (popup.Child is ContextMenu { IsOpen: true } menu && IsIn(popup, window))
            {
                menu.Close();
                closedAny = true;
            }
        }

        return closedAny;
    }

    private static bool IsIn(Popup popup, Window window) =>
        ReferenceEquals(popup.FindLogicalAncestorOfType<Window>(), window);
}
