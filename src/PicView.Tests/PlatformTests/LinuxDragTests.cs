#if LINUX
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using PicView.Core.DragAndDrop;
using PicView.Core.Linux.DragAndDrop;

namespace PicView.Tests.PlatformTests;

/// <summary>What a Gallery Item Drag gives other programs on Linux, and the image it shows on X11.</summary>
[Collection("Sequential")]
public class LinuxDragTests
{
    // A window may go while its size is asked for, which ends the process unless it is handled
    private static readonly ErrorHandler IgnoreErrors = static (_, _) => 0;

    private delegate int ErrorHandler(nint display, nint error);

    [Theory]
    [InlineData("/tmp/a b#ü%.png", "file:///tmp/a%20b%23%C3%BC%25.png\r\n")]
    [InlineData("/tmp/a%20b.png", "file:///tmp/a%2520b.png\r\n")]
    public void UriList_OfAFile_IsItsAddressOnALine(string path, string expected) =>
        Assert.Equal(expected, Encoding.UTF8.GetString(UriList.Of(path)));

    [Fact]
    public void MemoryFile_HasItsContentFromTheStart()
    {
        using var file = MemoryFile.Create("picview-test", [1, 2, 3]);
        var content = new byte[4];

        Assert.Equal(3, RandomAccess.Read(file, content, 0));
        Assert.Equal<byte>([1, 2, 3, 0], content);
    }

    [Fact]
    public void Show_HoldsTheImageAtThePointer_AndLetsThePointerThrough()
    {
        var display = Open();
        try
        {
            var root = XDefaultRootWindow(display);
            // A size no other window has, which is how it is found
            using (X11DragImage.Show(new DragImage(new byte[61 * 37 * 4], 61, 37, 20, 10, 1)))
            {
                var window = WaitForWindow(display, root, 61, 37, isThere: true);
                XQueryPointer(display, root, out _, out var under, out var x, out var y, out _, out _, out _);
                XGetGeometry(display, window, out _, out var left, out var top, out _, out _, out _, out _);

                Assert.Equal((x - 20, y - 10), (left, top));
                Assert.NotEqual(window, under);
            }

            WaitForWindow(display, root, 61, 37, isThere: false);
        }
        finally
        {
            XCloseDisplay(display);
        }
    }

    // Skips where there is no X server, or none that can show a see-through window
    private static nint Open()
    {
        nint display = 0;
        try
        {
            display = XOpenDisplay(0);
            XSetErrorHandler(IgnoreErrors);
        }
        catch (DllNotFoundException)
        {
            // No libX11
        }

        Assert.SkipWhen(display is 0, "There is no X server");
        if (XGetSelectionOwner(display, XInternAtom(display, "_NET_WM_CM_S0", 0)) is 0)
        {
            XCloseDisplay(display);
            Assert.Skip("The X server has no compositor");
        }

        return display;
    }

    private static nint WaitForWindow(nint display, nint root, uint width, uint height, bool isThere)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(5))
        {
            var found = Find(display, root, width, height);
            if (found is not 0 == isThere)
            {
                return found;
            }

            Thread.Sleep(20);
        }

        Assert.Fail(isThere ? "The image did not show" : "The image did not go");
        return 0;
    }

    private static nint Find(nint display, nint root, uint width, uint height)
    {
        XQueryTree(display, root, out _, out _, out var children, out var count);
        try
        {
            for (var i = 0; i < count; i++)
            {
                var window = Marshal.ReadIntPtr(children, i * nint.Size);
                if (XGetGeometry(display, window, out _, out _, out _, out var w, out var h, out _, out _) is not 0 &&
                    (w, h) == (width, height))
                {
                    return window;
                }
            }

            return 0;
        }
        finally
        {
            if (children is not 0)
            {
                XFree(children);
            }
        }
    }

    [DllImport("libX11.so.6")]
    private static extern nint XOpenDisplay(nint name);

    [DllImport("libX11.so.6")]
    private static extern nint XSetErrorHandler(ErrorHandler handler);

    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(nint display);

    [DllImport("libX11.so.6")]
    private static extern nint XDefaultRootWindow(nint display);

    [DllImport("libX11.so.6")]
    private static extern nint XInternAtom(nint display, string name, int onlyIfExists);

    [DllImport("libX11.so.6")]
    private static extern nint XGetSelectionOwner(nint display, nint selection);

    [DllImport("libX11.so.6")]
    private static extern int XQueryTree(nint display, nint window, out nint root, out nint parent, out nint children,
        out uint count);

    [DllImport("libX11.so.6")]
    private static extern int XGetGeometry(nint display, nint window, out nint root, out int x, out int y,
        out uint width, out uint height, out uint border, out uint depth);

    [DllImport("libX11.so.6")]
    private static extern int XQueryPointer(nint display, nint window, out nint root, out nint child, out int rootX,
        out int rootY, out int x, out int y, out uint mask);

    [DllImport("libX11.so.6")]
    private static extern int XFree(nint data);
}
#endif
