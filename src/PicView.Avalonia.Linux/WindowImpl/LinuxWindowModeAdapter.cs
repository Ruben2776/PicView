using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Sizing;

namespace PicView.Avalonia.Linux.WindowImpl;

/// <summary>
/// What Linux does natively when a window changes Window Mode.
/// </summary>
public sealed class LinuxWindowModeAdapter : IWindowModeAdapter
{
    public bool SkipsInitialNativeState => false;

    /// <remarks>
    /// X11 and Wayland desktops answer later, and may refuse. A size given before the answer hangs off the screen on
    /// Wayland, and shrinks the window on X11.
    /// </remarks>
    public bool WaitsForNativeState => true;

    public void EnterNativeState(MainWindow window, WindowModeState state) =>
        WindowModeSwitcher.SetNativeState(window, state.Mode);
}
