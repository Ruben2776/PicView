using System.Runtime.InteropServices;

namespace PicView.Core.Linux.Windows;

/// <summary>
/// Brings a window to the front on X11, as the user's own act. Window managers leave a window behind, and only tell the
/// user about it, when the request is older than the last thing the user did, and Avalonia dates its requests to the
/// last key pressed, also after a click.
/// </summary>
public static partial class X11WindowActivation
{
    private const string LibX11 = "libX11.so.6";

    private const int ClientMessage = 33;
    private const int FromAnApplication = 1;
    private const int PropModeAppend = 2;
    private const nint PropertyChangeMask = 1 << 22;
    private const nint SubstructureMask = 1 << 19 | 1 << 20;

    /// <summary>
    /// Asks the window manager to activate <paramref name="window"/> now.
    /// </summary>
    /// <param name="window">The X11 id of the window.</param>
    /// <returns>Whether it could be asked. Not without an X server.</returns>
    public static bool TryActivate(IntPtr window)
    {
        try
        {
            var display = XOpenDisplay(IntPtr.Zero);
            if (display == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                var root = XDefaultRootWindow(display);
                var request = new ClientMessageEvent
                {
                    Type = ClientMessage,
                    Window = window,
                    MessageType = XInternAtom(display, "_NET_ACTIVE_WINDOW", 0),
                    Format = 32,
                    Source = FromAnApplication,
                    Time = CurrentTime(display, root)
                };
                var isSent = XSendEvent(display, root, 0, SubstructureMask, ref request) != 0;
                XFlush(display);
                return isSent;
            }
            finally
            {
                XCloseDisplay(display);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    // The server tells its time only with an event, so it is given a change to report on a window of its own, which goes
    // with the connection
    private static nint CurrentTime(IntPtr display, IntPtr root)
    {
        var window = XCreateSimpleWindow(display, root, -1, -1, 1, 1, 0, 0, 0);
        XSelectInput(display, window, PropertyChangeMask);
        var name = XInternAtom(display, "WM_NAME", 0);
        XChangeProperty(display, window, name, XInternAtom(display, "STRING", 0), 8, PropModeAppend, [], 0);
        XWindowEvent(display, window, PropertyChangeMask, out var changed);
        return changed.Time;
    }

    // Both are as large as Xlib's XEvent, which it reads and writes whole
    [StructLayout(LayoutKind.Sequential, Size = 192)]
    private struct PropertyEvent
    {
        public int Type;
        public nint Serial;
        public int IsSent;
        public IntPtr Display;
        public IntPtr Window;
        public nint Atom;
        public nint Time;
        public int State;
    }

    [StructLayout(LayoutKind.Sequential, Size = 192)]
    private struct ClientMessageEvent
    {
        public int Type;
        public nint Serial;
        public int IsSent;
        public IntPtr Display;
        public IntPtr Window;
        public nint MessageType;
        public int Format;
        public nint Source;
        public nint Time;
        public nint ActiveWindow;
    }

    [LibraryImport(LibX11)]
    private static partial IntPtr XOpenDisplay(IntPtr displayName);

    [LibraryImport(LibX11)]
    private static partial IntPtr XDefaultRootWindow(IntPtr display);

    [LibraryImport(LibX11, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XInternAtom(IntPtr display, string name, int onlyIfExists);

    [LibraryImport(LibX11)]
    private static partial IntPtr XCreateSimpleWindow(IntPtr display, IntPtr parent, int x, int y, uint width,
        uint height, uint borderWidth, nuint border, nuint background);

    [LibraryImport(LibX11)]
    private static partial int XSelectInput(IntPtr display, IntPtr window, nint mask);

    [LibraryImport(LibX11)]
    private static partial int XChangeProperty(IntPtr display, IntPtr window, nint property, nint type, int format,
        int mode, byte[] data, int count);

    [LibraryImport(LibX11)]
    private static partial int XWindowEvent(IntPtr display, IntPtr window, nint mask, out PropertyEvent found);

    [LibraryImport(LibX11)]
    private static partial int XSendEvent(IntPtr display, IntPtr window, int propagate, nint mask,
        ref ClientMessageEvent sent);

    [LibraryImport(LibX11)]
    private static partial int XFlush(IntPtr display);

    [LibraryImport(LibX11)]
    private static partial int XCloseDisplay(IntPtr display);
}
