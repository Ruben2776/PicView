using System.Runtime.InteropServices;
using PicView.Core.DebugTools;
using PicView.Core.DragAndDrop;

namespace PicView.Core.Linux.DragAndDrop;

/// <summary>
/// The image that follows the pointer while something is dragged on X11, which has no such image of its own: a program
/// shows a window that the pointer goes through. It has its own connection to the X server, on a thread of its own, so it
/// keeps up while the user interface is busy.
/// </summary>
public sealed unsafe partial class X11DragImage : IDisposable
{
    private const string LibX11 = "libX11.so.6";
    private const string LibXext = "libXext.so.6";

    private const int DepthWithAlpha = 32;
    private const int TrueColor = 4;
    private const int ZPixmap = 2;
    private const int InputOutput = 1;
    private const int ShapeInput = 2;
    private const int PropModeReplace = 0;
    private const nint AtomType = 4;                                             // XA_ATOM
    private const nuint WindowAttributes = 1 << 0 | 1 << 3 | 1 << 9 | 1 << 13;   // The ones CreateWindow sets
    private const uint LeftButtonMask = 1 << 8;

    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(8);

    private readonly DragImage _image;
    private readonly ManualResetEventSlim _isEnded = new();

    private X11DragImage(DragImage image) => _image = image;

    /// <summary>
    /// Shows <paramref name="image"/> at the pointer until the left mouse button is released or this is disposed. Shows
    /// nothing without an X server, or where windows cannot be see-through because nothing composites them.
    /// </summary>
    public static X11DragImage Show(DragImage image)
    {
        var shown = new X11DragImage(image);
        new Thread(shown.Run) { IsBackground = true, Name = nameof(X11DragImage) }.Start();
        return shown;
    }

    /// <summary>Hides the image.</summary>
    public void Dispose() => _isEnded.Set();

    private void Run()
    {
        try
        {
            var display = XOpenDisplay(0);
            if (display is 0)
            {
                return;
            }

            try
            {
                Follow(display);
            }
            finally
            {
                // The window and all that was made for it go with the connection
                XCloseDisplay(display);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            DebugHelper.LogDebug(nameof(X11DragImage), nameof(Run), e);
        }
    }

    private void Follow(nint display)
    {
        var screen = XDefaultScreen(display);
        var root = XRootWindow(display, screen);
        if (XGetSelectionOwner(display, XInternAtom(display, $"_NET_WM_CM_S{screen}", 0)) is 0 ||
            XMatchVisualInfo(display, screen, DepthWithAlpha, TrueColor, out var visual) is 0)
        {
            return;
        }

        var window = CreateWindow(display, root, visual.Visual);
        var isShown = false;
        var wasPressed = false;
        do
        {
            // The pointer is on another screen when this is false
            if (XQueryPointer(display, root, out _, out _, out var x, out var y, out _, out _, out var state) is 0)
            {
                continue;
            }

            // The drag itself goes on until the program it was dropped on has the file
            var isPressed = (state & LeftButtonMask) is not 0;
            if (wasPressed && !isPressed)
            {
                return;
            }

            wasPressed = isPressed;
            XMoveWindow(display, window, x - _image.HotSpotX, y - _image.HotSpotY);
            if (!isShown)
            {
                XMapRaised(display, window);
                isShown = true;
            }

            XFlush(display);
        } while (!_isEnded.Wait(FrameTime));
    }

    private nint CreateWindow(nint display, nint root, nint visual)
    {
        var attributes = new SetWindowAttributes
        {
            BackgroundPixmap = CreatePixmap(display, root, visual),
            OverrideRedirect = 1, // The window manager leaves it alone
            Colormap = XCreateColormap(display, root, visual, 0)
        };
        var window = XCreateWindow(display, root, 0, 0, (uint)_image.Width, (uint)_image.Height, 0, DepthWithAlpha,
            InputOutput, visual, WindowAttributes, in attributes);
        // No part of it takes the pointer, so what is below it is what the drag is over
        XShapeCombineRectangles(display, window, ShapeInput, 0, 0, 0, 0, 0, 0);
        var type = XInternAtom(display, "_NET_WM_WINDOW_TYPE_DND", 0);
        XChangeProperty(display, window, XInternAtom(display, "_NET_WM_WINDOW_TYPE", 0), AtomType, 32,
            PropModeReplace, in type, 1);
        return window;
    }

    private nint CreatePixmap(nint display, nint root, nint visual)
    {
        var pixmap = XCreatePixmap(display, root, (uint)_image.Width, (uint)_image.Height, DepthWithAlpha);
        var context = XCreateGC(display, pixmap, 0, 0);
        fixed (byte* pixels = _image.Pixels)
        {
            var image = XCreateImage(display, visual, DepthWithAlpha, ZPixmap, 0, pixels, (uint)_image.Width,
                (uint)_image.Height, 32, _image.Width * 4);
            XPutImage(display, pixmap, context, image, 0, 0, 0, 0, (uint)_image.Width, (uint)_image.Height);
            // Only the description of the pixels, which are not Xlib's to free
            XFree(image);
        }

        return pixmap;
    }

    // XVisualInfo
    [StructLayout(LayoutKind.Sequential)]
    private struct VisualInfo
    {
        public nint Visual;
        public nint VisualId;
        public int Screen;
        public int Depth;
        public int Class;
        public nuint RedMask;
        public nuint GreenMask;
        public nuint BlueMask;
        public int ColormapSize;
        public int BitsPerRgb;
    }

    // XSetWindowAttributes
    [StructLayout(LayoutKind.Sequential)]
    private struct SetWindowAttributes
    {
        public nint BackgroundPixmap;
        public nuint BackgroundPixel;
        public nint BorderPixmap;
        public nuint BorderPixel;
        public int BitGravity;
        public int WinGravity;
        public int BackingStore;
        public nuint BackingPlanes;
        public nuint BackingPixel;
        public int SaveUnder;
        public nint EventMask;
        public nint DoNotPropagateMask;
        public int OverrideRedirect;
        public nint Colormap;
        public nint Cursor;
    }

    [LibraryImport(LibX11)]
    private static partial nint XOpenDisplay(nint displayName);

    [LibraryImport(LibX11)]
    private static partial int XCloseDisplay(nint display);

    [LibraryImport(LibX11)]
    private static partial int XDefaultScreen(nint display);

    [LibraryImport(LibX11)]
    private static partial nint XRootWindow(nint display, int screen);

    [LibraryImport(LibX11, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XInternAtom(nint display, string name, int onlyIfExists);

    [LibraryImport(LibX11)]
    private static partial nint XGetSelectionOwner(nint display, nint selection);

    [LibraryImport(LibX11)]
    private static partial int XMatchVisualInfo(nint display, int screen, int depth, int visualClass,
        out VisualInfo found);

    [LibraryImport(LibX11)]
    private static partial nint XCreateColormap(nint display, nint window, nint visual, int allocate);

    [LibraryImport(LibX11)]
    private static partial nint XCreateWindow(nint display, nint parent, int x, int y, uint width, uint height,
        uint borderWidth, int depth, uint windowClass, nint visual, nuint attributeMask,
        in SetWindowAttributes attributes);

    [LibraryImport(LibX11)]
    private static partial int XChangeProperty(nint display, nint window, nint property, nint type, int format,
        int mode, in nint data, int count);

    [LibraryImport(LibX11)]
    private static partial nint XCreatePixmap(nint display, nint drawable, uint width, uint height, uint depth);

    [LibraryImport(LibX11)]
    private static partial nint XCreateGC(nint display, nint drawable, nuint valueMask, nint values);

    [LibraryImport(LibX11)]
    private static partial nint XCreateImage(nint display, nint visual, uint depth, int format, int offset,
        byte* data, uint width, uint height, int bitmapPad, int bytesPerLine);

    [LibraryImport(LibX11)]
    private static partial int XPutImage(nint display, nint drawable, nint context, nint image, int sourceX,
        int sourceY, int x, int y, uint width, uint height);

    [LibraryImport(LibX11)]
    private static partial int XFree(nint data);

    [LibraryImport(LibX11)]
    private static partial int XQueryPointer(nint display, nint window, out nint root, out nint child, out int rootX,
        out int rootY, out int x, out int y, out uint state);

    [LibraryImport(LibX11)]
    private static partial int XMoveWindow(nint display, nint window, int x, int y);

    [LibraryImport(LibX11)]
    private static partial int XMapRaised(nint display, nint window);

    [LibraryImport(LibX11)]
    private static partial int XFlush(nint display);

    [LibraryImport(LibXext)]
    private static partial void XShapeCombineRectangles(nint display, nint window, int kind, int x, int y,
        nint rectangles, int count, int operation, int ordering);
}
