using System.Runtime.InteropServices;

namespace PicView.Core.Linux.Cursor;

public class LinuxCursor
{
    private const string LibX11 = "libX11.so.6";

    /// <summary>
    ///     Moves the pointer to <paramref name="x" />, <paramref name="y" /> using XWarpPointer.
    ///     Pure Wayland sessions do not allow a client to warp the pointer, in which case
    ///     the call is a no-op.
    /// </summary>
    public static void SetCursorPos(double x, double y)
    {
        if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x) || double.IsInfinity(y))
        {
            return;
        }

        try
        {
            var display = XOpenDisplay(IntPtr.Zero);
            if (display == IntPtr.Zero)
            {
                return;
            }

            try
            {
                var root = XDefaultRootWindow(display);
                if (root == IntPtr.Zero)
                {
                    return;
                }

                XWarpPointer(display, IntPtr.Zero, root, 0, 0, 0, 0, (int)Math.Round(x), (int)Math.Round(y));
                XFlush(display);
            }
            finally
            {
                XCloseDisplay(display);
            }
        }
        catch (Exception)
        {
            // libX11 or an X display is not available (for example a pure Wayland session)
        }
    }

    [DllImport(LibX11, EntryPoint = "XOpenDisplay", SetLastError = false)]
    private static extern IntPtr XOpenDisplay(IntPtr displayName);

    [DllImport(LibX11, EntryPoint = "XDefaultRootWindow", SetLastError = false)]
    private static extern IntPtr XDefaultRootWindow(IntPtr display);

    [DllImport(LibX11, EntryPoint = "XWarpPointer", SetLastError = false)]
    private static extern int XWarpPointer(IntPtr display, IntPtr sourceWindow, IntPtr destinationWindow,
        int sourceX, int sourceY, uint sourceWidth, uint sourceHeight, int destinationX, int destinationY);

    [DllImport(LibX11, EntryPoint = "XFlush", SetLastError = false)]
    private static extern int XFlush(IntPtr display);

    [DllImport(LibX11, EntryPoint = "XCloseDisplay", SetLastError = false)]
    private static extern int XCloseDisplay(IntPtr display);
}