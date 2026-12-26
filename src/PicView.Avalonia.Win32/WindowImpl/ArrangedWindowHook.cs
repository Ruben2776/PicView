using Avalonia.Controls;
using PicView.Avalonia.CustomControls;
using PicView.Core.DebugTools;
using PicView.Core.WindowsNT;

namespace PicView.Avalonia.Win32.WindowImpl;

/// <summary>
/// Lets Windows arrange an AutoFit window, as Win+Left and Win+Right snap it to a side of its screen. Windows arranges
/// a window in its own thread with no message of its own, and would hold it to the size its Fit limits it to, after
/// which AutoFit places it back where it was. So the change that arranges it is caught as it comes, before Windows
/// reads those limits, and AutoFit is turned off as when the window is resized by hand.
/// </summary>
internal static class ArrangedWindowHook
{
    private const uint WM_WINDOWPOSCHANGING = 0x0046;

    // Set once IsWindowArranged turned out to be missing, before Windows 10 build 20348
    private static bool _isUnavailable;

    /// <summary>
    /// Follows <paramref name="window"/>'s native changes of size and position from now on. Call on the UI thread.
    /// </summary>
    public static void Attach(MainWindow window)
    {
        var wasArranged = false;
        Win32Properties.AddWndProcHookCallback(window,
            (IntPtr hWnd, uint msg, IntPtr _, IntPtr _, ref bool _) =>
            {
                if (msg is not WM_WINDOWPOSCHANGING || _isUnavailable)
                {
                    return IntPtr.Zero;
                }

                // Only as it becomes arranged, so a window the user gives AutoFit back while it is arranged keeps it
                var isArranged = IsArranged(hWnd);
                if (isArranged && !wasArranged && !window.IsChangingWindowState)
                {
                    // Only a Normal window with AutoFit changes; its limits are lifted before this change goes on
                    window.WindowModeSwitcher.ResizedByHand();
                }

                wasArranged = isArranged;
                return IntPtr.Zero;
            });
    }

    private static bool IsArranged(IntPtr hWnd)
    {
        try
        {
            return NativeMethods.IsWindowArranged(hWnd);
        }
        catch (EntryPointNotFoundException e)
        {
            _isUnavailable = true;
            DebugHelper.LogDebug(nameof(ArrangedWindowHook), nameof(IsArranged), e);
            return false;
        }
    }
}
