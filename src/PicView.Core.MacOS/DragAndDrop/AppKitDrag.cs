using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using PicView.Core.DragAndDrop;

namespace PicView.Core.MacOS.DragAndDrop;

/// <summary>
/// Drags a copy of a file out of a window with AppKit's own dragging session, which shows an image at the pointer. AppKit
/// is called through the Objective-C runtime, and asks an object of a class that is made here what the drag allows.
/// </summary>
public static unsafe partial class AppKitDrag
{
    private const string ObjectiveCLib = "/usr/lib/libobjc.A.dylib";
    private const string CoreFoundationLib =
        "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CoreGraphicsLib =
        "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    private const nuint LeftMouseDown = 1;              // NSEventTypeLeftMouseDown
    private const nuint LeftMouseDragged = 6;           // NSEventTypeLeftMouseDragged
    private const nint OutsideApplication = 0;          // NSDraggingContextOutsideApplication
    private const nuint NoOperation = 0;                // NSDragOperationNone
    private const nuint CopyOperation = 1;              // NSDragOperationCopy
    private const uint BgraPremultiplied = 2 | 2 << 12; // kCGImageAlphaPremultipliedFirst | kCGBitmapByteOrder32Little
    private const uint Utf8Encoding = 0x08000100;       // kCFStringEncodingUTF8

    /// <summary>The length of the sides of a file's icon at the pointer, in points.</summary>
    private const double IconLength = 64;

    // Made once, as the class is, and never let go of: a session does not keep it alive
    private static nint _source;

    // Of the drag that is running. AppKit runs one at a time
    private static TaskCompletionSource<bool>? _ended;

    // NSRect
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rectangle
    {
        public double X;
        public double Y;
        public double Width;
        public double Height;
    }

    // NSPoint and NSSize
    [StructLayout(LayoutKind.Sequential)]
    private struct Pair
    {
        public double First;
        public double Second;
    }

    /// <summary>
    /// Drags a copy of a file until it is dropped or the drag is cancelled. Call on the main thread, while it handles
    /// the mouse event that starts the drag.
    /// </summary>
    /// <param name="view">The <c>NSView</c> the drag starts in, which counts from its top.</param>
    /// <param name="path">The full path of the file.</param>
    /// <param name="image">The image to show at the pointer, or null for the file's icon.</param>
    /// <returns>Whether the drag started, once it has ended.</returns>
    public static Task<bool> RunAsync(nint view, string path, DragImage? image)
    {
        var pool = objc_autoreleasePoolPush();
        try
        {
            // AppKit takes no other event to start a drag with, and ends the program for it
            var mouseEvent = Send(Send(objc_getClass("NSApplication"), "sharedApplication"), "currentEvent");
            if (view is 0 || mouseEvent is 0 ||
                SendForNumber(mouseEvent, "type") is not (LeftMouseDown or LeftMouseDragged))
            {
                return Task.FromResult(false);
            }

            if (_source is 0)
            {
                _source = CreateSource();
            }

            var item = _source is 0 ? 0 : CreateItem(view, mouseEvent, path, image);
            if (item is 0)
            {
                return Task.FromResult(false);
            }

            var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ended = ended;
            var items = Send(objc_getClass("NSArray"), "arrayWithObject:", item);
            objc_release(item);
            return objc_msgSend(view, sel_registerName("beginDraggingSessionWithItems:event:source:"), items,
                mouseEvent, _source) is 0
                ? Task.FromResult(false)
                : ended.Task;
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    /// <summary>
    /// Where the image is, in points from the top left of the view, when the pointer is at
    /// <paramref name="x"/>, <paramref name="y"/>.
    /// </summary>
    internal static Rectangle FrameOf(double x, double y, DragImage? image) => image is null
        ? new Rectangle { X = x - IconLength / 2, Y = y - IconLength / 2, Width = IconLength, Height = IconLength }
        : new Rectangle
        {
            X = x - image.HotSpotX / image.Scaling,
            Y = y - image.HotSpotY / image.Scaling,
            Width = image.Width / image.Scaling,
            Height = image.Height / image.Scaling
        };

    // The file with its image, an NSDraggingItem, which the caller lets go of
    private static nint CreateItem(nint view, nint mouseEvent, string path, DragImage? image)
    {
        var name = Encoding.UTF8.GetBytes(path);
        nint url;
        fixed (byte* start = name)
        {
            url = CFURLCreateFromFileSystemRepresentation(0, start, name.Length, 0);
        }

        if (url is 0)
        {
            return 0;
        }

        var item = Send(Send(objc_getClass("NSDraggingItem"), "alloc"), "initWithPasteboardWriter:", url);
        CFRelease(url);
        if (item is 0)
        {
            return 0;
        }

        var pointer = SendForPoint(view, sel_registerName("convertPoint:fromView:"),
            SendForPoint(mouseEvent, sel_registerName("locationInWindow")), 0);
        var frame = FrameOf(pointer.First, pointer.Second, image);
        var contents = image is null ? 0 : CreateImage(image, frame);
        SendFrame(item, sel_registerName("setDraggingFrame:contents:"), frame,
            contents is 0 ? IconOf(path) : contents);
        if (contents is not 0)
        {
            objc_release(contents);
        }

        return item;
    }

    // An NSImage, which the caller lets go of
    private static nint CreateImage(DragImage image, Rectangle frame)
    {
        nint data;
        fixed (byte* pixels = image.Pixels)
        {
            data = CFDataCreate(0, pixels, image.Pixels.Length);
        }

        var provider = CGDataProviderCreateWithCFData(data);
        var colors = CGColorSpaceCreateDeviceRGB();
        var bitmap = CGImageCreate((nuint)image.Width, (nuint)image.Height, 8, 32, (nuint)image.Width * 4, colors,
            BgraPremultiplied, provider, 0, 1, 0);
        CGColorSpaceRelease(colors);
        CGDataProviderRelease(provider);
        CFRelease(data);
        if (bitmap is 0)
        {
            return 0;
        }

        var created = SendForImage(Send(objc_getClass("NSImage"), "alloc"), sel_registerName("initWithCGImage:size:"),
            bitmap, new Pair { First = frame.Width, Second = frame.Height });
        CGImageRelease(bitmap);
        return created;
    }

    private static nint IconOf(string path)
    {
        var name = CFStringCreateWithCString(0, path, Utf8Encoding);
        if (name is 0)
        {
            return 0;
        }

        var icon = Send(Send(objc_getClass("NSWorkspace"), "sharedWorkspace"), "iconForFile:", name);
        CFRelease(name);
        return icon;
    }

    #region The dragging source

    // An object that answers for NSDraggingSource
    private static nint CreateSource()
    {
        var type = objc_allocateClassPair(objc_getClass("NSObject"), "PicViewFileDragSource", 0);
        if (type is 0)
        {
            return 0;
        }

        if (objc_getProtocol("NSDraggingSource") is var protocol and not 0)
        {
            class_addProtocol(type, protocol);
        }

        class_addMethod(type, sel_registerName("draggingSession:sourceOperationMaskForDraggingContext:"),
            (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, nuint>)&AllowedOperations, "Q@:@q");
        class_addMethod(type, sel_registerName("ignoreModifierKeysForDraggingSession:"),
            (delegate* unmanaged[Cdecl]<nint, nint, nint, byte>)&IgnoresKeys, "B@:@");
        class_addMethod(type, sel_registerName("draggingSession:endedAtPoint:operation:"),
            (delegate* unmanaged[Cdecl]<nint, nint, nint, Pair, nuint, void>)&Ended, "v@:@{CGPoint=dd}Q");
        objc_registerClassPair(type);
        return Send(Send(type, "alloc"), "init");
    }

    // Other programs may copy the file, and PicView's own windows take nothing
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nuint AllowedOperations(nint self, nint selector, nint session, nint context) =>
        context is OutsideApplication ? CopyOperation : NoOperation;

    // So it stays a copy, whatever is held down
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte IgnoresKeys(nint self, nint selector, nint session) => 1;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Ended(nint self, nint selector, nint session, Pair point, nuint operation) =>
        _ended?.TrySetResult(true);

    #endregion

    #region The Objective-C runtime

    private static nint Send(nint receiver, string message) => objc_msgSend(receiver, sel_registerName(message));

    private static nint Send(nint receiver, string message, nint argument) =>
        objc_msgSend(receiver, sel_registerName(message), argument);

    private static nuint SendForNumber(nint receiver, string message) =>
        (nuint)objc_msgSend(receiver, sel_registerName(message));

    [LibraryImport(ObjectiveCLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(ObjectiveCLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getProtocol(string name);

    [LibraryImport(ObjectiveCLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(ObjectiveCLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_allocateClassPair(nint superclass, string name, nuint extraBytes);

    [LibraryImport(ObjectiveCLib)]
    private static partial void objc_registerClassPair(nint type);

    [LibraryImport(ObjectiveCLib)]
    private static partial byte class_addProtocol(nint type, nint protocol);

    [LibraryImport(ObjectiveCLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte class_addMethod(nint type, nint selector, void* implementation, string types);

    [LibraryImport(ObjectiveCLib)]
    private static partial nint objc_autoreleasePoolPush();

    [LibraryImport(ObjectiveCLib)]
    private static partial void objc_autoreleasePoolPop(nint pool);

    [LibraryImport(ObjectiveCLib)]
    private static partial void objc_release(nint instance);

    // Each shape of message is its own function to the processor, so each has its own signature here
    [LibraryImport(ObjectiveCLib)]
    private static partial nint objc_msgSend(nint receiver, nint selector);

    [LibraryImport(ObjectiveCLib)]
    private static partial nint objc_msgSend(nint receiver, nint selector, nint argument);

    [LibraryImport(ObjectiveCLib)]
    private static partial nint objc_msgSend(nint receiver, nint selector, nint first, nint second, nint third);

    [LibraryImport(ObjectiveCLib, EntryPoint = nameof(objc_msgSend))]
    private static partial Pair SendForPoint(nint receiver, nint selector);

    [LibraryImport(ObjectiveCLib, EntryPoint = nameof(objc_msgSend))]
    private static partial Pair SendForPoint(nint receiver, nint selector, Pair point, nint view);

    [LibraryImport(ObjectiveCLib, EntryPoint = nameof(objc_msgSend))]
    private static partial void SendFrame(nint receiver, nint selector, Rectangle frame, nint contents);

    [LibraryImport(ObjectiveCLib, EntryPoint = nameof(objc_msgSend))]
    private static partial nint SendForImage(nint receiver, nint selector, nint bitmap, Pair size);

    #endregion

    #region Core Foundation and Core Graphics

    [LibraryImport(CoreFoundationLib)]
    private static partial void CFRelease(nint instance);

    [LibraryImport(CoreFoundationLib)]
    private static partial nint CFURLCreateFromFileSystemRepresentation(nint allocator, byte* path, nint length,
        byte isDirectory);

    [LibraryImport(CoreFoundationLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);

    [LibraryImport(CoreFoundationLib)]
    private static partial nint CFDataCreate(nint allocator, byte* bytes, nint length);

    [LibraryImport(CoreGraphicsLib)]
    private static partial nint CGDataProviderCreateWithCFData(nint data);

    [LibraryImport(CoreGraphicsLib)]
    private static partial void CGDataProviderRelease(nint provider);

    [LibraryImport(CoreGraphicsLib)]
    private static partial nint CGColorSpaceCreateDeviceRGB();

    [LibraryImport(CoreGraphicsLib)]
    private static partial void CGColorSpaceRelease(nint colors);

    [LibraryImport(CoreGraphicsLib)]
    private static partial nint CGImageCreate(nuint width, nuint height, nuint bitsPerComponent, nuint bitsPerPixel,
        nuint bytesPerRow, nint colors, uint bitmapInfo, nint provider, nint decode, byte shouldInterpolate,
        int intent);

    [LibraryImport(CoreGraphicsLib)]
    private static partial void CGImageRelease(nint image);

    #endregion
}
