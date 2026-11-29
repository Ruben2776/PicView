using Avalonia.Controls;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Sizing;

namespace PicView.Avalonia.Win32.WindowImpl;

/// <summary>
/// What Windows does natively when a window changes Window Mode.
/// </summary>
public sealed class Win32WindowModeAdapter : IWindowModeAdapter
{
    public bool SkipsInitialNativeState => false;

    public void EnterNativeState(MainWindow window, WindowModeState state) =>
        WindowModeSwitcher.SetNativeState(window, state.Mode);

    /// <summary>
    /// Windows maximizes a window no larger than the maximum size it has as it maximizes, which is its Fit's in an
    /// AutoFit window, and does nothing when a maximized window is maximized again. So it is restored and maximized
    /// again, now without those limits, to take the work area.
    /// </summary>
    public void ReenterNativeState(MainWindow window, WindowModeState state)
    {
        if (state.Mode is not WindowMode.Maximized || window.WindowState is not WindowState.Maximized)
        {
            return;
        }

        window.WindowState = WindowState.Normal;
        WindowModeSwitcher.SetNativeState(window, state.Mode);
    }
}
