using System.Runtime.InteropServices;

namespace PicView.Core.Linux.Cursor;

public partial class LinuxCursor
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

    [LibraryImport(LibX11)]
    private static partial IntPtr XOpenDisplay(IntPtr displayName);

    [LibraryImport(LibX11)]
    private static partial IntPtr XDefaultRootWindow(IntPtr display);

    [LibraryImport(LibX11)]
    private static partial int XWarpPointer(IntPtr display, IntPtr sourceWindow, IntPtr destinationWindow,
        int sourceX, int sourceY, uint sourceWidth, uint sourceHeight, int destinationX, int destinationY);

    [LibraryImport(LibX11)]
    private static partial int XFlush(IntPtr display);

    [LibraryImport(LibX11)]
    private static partial int XCloseDisplay(IntPtr display);
}