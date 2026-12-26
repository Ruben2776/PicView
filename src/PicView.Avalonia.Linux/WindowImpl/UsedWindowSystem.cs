using Avalonia.Controls;
using PicView.Core.Config;
using PicView.Core.Linux;

namespace PicView.Avalonia.Linux.WindowImpl;

/// <summary>
/// Knows whether PicView runs on X11 or Wayland. The environment only tells what the desktop has: PicView may have been
/// told to use X11 on a Wayland desktop, and falls back to X11 when Wayland does not answer.
/// </summary>
internal static class UsedWindowSystem
{
    private const string X11HandleDescriptor = "XID";

    private static string? Display => Environment.GetEnvironmentVariable("DISPLAY");
    private static string? WaylandDisplay => Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");

    /// <summary>
    /// Whether it is X11. What was asked for at start, until the first window tells.
    /// </summary>
    public static bool IsX11 { get; private set; }

    /// <summary>
    /// Whether the user can choose between the two on this desktop.
    /// </summary>
    public static bool IsOffered => WindowSystemChoice.IsOffered(Display, WaylandDisplay);

    /// <summary>
    /// Chooses the window system from the setting, before Avalonia starts.
    /// </summary>
    /// <returns>Whether to start with X11 only.</returns>
    public static bool Choose(LinuxWindowSystem setting) =>
        IsX11 = WindowSystemChoice.UsesX11(setting, Display, WaylandDisplay);

    /// <summary>
    /// Learns which one it is from a window, as soon as it is made.
    /// </summary>
    public static void ReadFrom(Window window) =>
        IsX11 = window.TryGetPlatformHandle()?.HandleDescriptor is X11HandleDescriptor;
}
