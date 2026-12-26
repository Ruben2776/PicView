namespace PicView.Core.Config;

/// <summary>
/// The window system PicView starts with on a Linux desktop that has two. The order is the order of the Settings
/// window's choices.
/// </summary>
public enum LinuxWindowSystem
{
    /// <summary>The desktop's own: Wayland where there is one, else X11.</summary>
    Automatic = 0,

    /// <summary>X11, also on a Wayland desktop, for what Wayland does not let a window do.</summary>
    X11 = 1
}
