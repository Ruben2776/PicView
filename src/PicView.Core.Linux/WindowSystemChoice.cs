using PicView.Core.Config;

namespace PicView.Core.Linux;

/// <summary>
/// Chooses between X11 and Wayland from the setting and the two environment variables a desktop announces them with.
/// </summary>
public static class WindowSystemChoice
{
    /// <summary>
    /// Whether PicView starts with X11.
    /// </summary>
    /// <param name="setting">What the user chose.</param>
    /// <param name="display">DISPLAY, which names the X11 server.</param>
    /// <param name="waylandDisplay">WAYLAND_DISPLAY, which names the Wayland one.</param>
    public static bool UsesX11(LinuxWindowSystem setting, string? display, string? waylandDisplay) =>
        string.IsNullOrEmpty(waylandDisplay) || setting is LinuxWindowSystem.X11 && !string.IsNullOrEmpty(display);

    /// <summary>
    /// Whether the desktop has both, so there is something to choose.
    /// </summary>
    public static bool IsOffered(string? display, string? waylandDisplay) =>
        !string.IsNullOrEmpty(display) && !string.IsNullOrEmpty(waylandDisplay);
}
