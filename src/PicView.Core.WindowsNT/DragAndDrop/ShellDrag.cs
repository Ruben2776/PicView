using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using PicView.Core.DebugTools;
using PicView.Core.DragAndDrop;

namespace PicView.Core.WindowsNT.DragAndDrop;

/// <summary>
/// Drags a copy of a file out of PicView with the shell's own data object, which holds the image to show at the pointer
/// and the text next to it that says where the file goes. <see cref="ShellDragSource"/> follows the drag.
/// </summary>
public static unsafe partial class ShellDrag
{
    private static readonly Guid IidShellItem = new(0x43826D1E, 0xE718, 0x42EE, 0xBC, 0x55, 0xA1, 0xE2, 0x61, 0xC3, 0x7B, 0xFE) /* 43826D1E-E718-42EE-BC55-A1E261C37BFE */;
    private static readonly Guid BhidDataObject = new(0xB8C0BD9F, 0xED24, 0x455C, 0x83, 0xE6, 0xD5, 0x39, 0xC, 0x4F, 0xE8, 0xC4) /* B8C0BD9F-ED24-455C-83E6-D5390C4FE8C4 */;
    private static readonly Guid IidDataObject = new(0x10E, 0x0, 0x0, 0xC0, 0x0, 0x0, 0x0, 0x0, 0x0, 0x0, 0x46) /* 0000010E-0000-0000-C000-000000000046 */;
    private static readonly Guid ClsidDragDropHelper = new(0x4657278A, 0x411B, 0x11D2, 0x83, 0x9A, 0x0, 0xC0, 0x4F, 0xD9, 0x18, 0xD0) /* 4657278A-411B-11D2-839A-00C04FD918D0 */;
    private static readonly Guid IidDragSourceHelper2 = new(0x83E07D0D, 0xC5F, 0x4163, 0xBF, 0x1A, 0x60, 0xB2, 0x74, 0x5, 0x1E, 0x40) /* 83E07D0D-0C5F-4163-BF1A-60B274051E40 */;

    // Vtable slots, counted from IUnknown's three
    private const int ShellItemBindToHandler = 3;
    private const int DragSourceHelperInitializeFromBitmap = 3;
    private const int DragSourceHelper2SetFlags = 5;    // after IDragSourceHelper's two

    private const uint ClsctxInprocServer = 0x1;
    private const uint AllowDropDescriptionText = 0x1;  // DSH_ALLOWDROPDESCRIPTIONTEXT
    private const uint DropEffectCopy = 0x1;
    private const uint NoColorKey = 0xFFFFFFFF;         // CLR_NONE

    // SHDRAGIMAGE
    [StructLayout(LayoutKind.Sequential)]
    private struct ShellDragImage
    {
        public int Width;
        public int Height;
        public int HotSpotX;
        public int HotSpotY;
        public nint Bitmap;
        public uint ColorKey;
    }

    // BITMAPINFOHEADER, which is all of a BITMAPINFO without a palette
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ColorsUsed;
        public uint ColorsImportant;
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string path, nint bindContext, in Guid iid, out nint item);

    [LibraryImport("shell32.dll")]
    private static partial int SHDoDragDrop(nint window, nint dataObject, nint dropSource, uint allowed,
        out uint effect);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateDIBSection(nint deviceContext, in BitmapInfoHeader info, uint usage,
        out void* bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint handle);

    /// <summary>
    /// Drags a copy of a file until it is dropped or the drag is cancelled. Call it on the UI thread, which has OLE,
    /// while the left mouse button is down; the thread keeps handling its messages until the drag ends.
    /// </summary>
    /// <param name="window">The handle of the window the drag starts in.</param>
    /// <param name="path">The full path of the file.</param>
    /// <param name="image">The image to show at the pointer, or null for the one the shell has for the file.</param>
    /// <returns>Whether the drag started.</returns>
    public static bool Run(nint window, string path, DragImage? image)
    {
        if (!TryCreateDataObject(path, out var data))
        {
            return false;
        }

        try
        {
            if (image is not null)
            {
                TrySetImage(data, image);
            }

            using var source = new ShellDragSource(window, data);
            var dropSource = ComInterfaceMarshaller<IDropSource>.ConvertToUnmanaged(source);
            try
            {
                var result = SHDoDragDrop(window, data, (nint)dropSource, DropEffectCopy, out _);
                LogFailure(result, nameof(Run));
                return result >= 0;
            }
            finally
            {
                ComInterfaceMarshaller<IDropSource>.Free(dropSource);
            }
        }
        finally
        {
            Marshal.Release(data);
        }
    }

    /// <summary>
    /// Makes the data object Explorer itself uses for a file.
    /// </summary>
    /// <returns>Whether <paramref name="dataObject"/> was made, which the caller then releases.</returns>
    internal static bool TryCreateDataObject(string path, out nint dataObject)
    {
        dataObject = 0;
        var result = SHCreateItemFromParsingName(path, 0, in IidShellItem, out var item);
        if (result < 0)
        {
            LogFailure(result, nameof(TryCreateDataObject));
            return false;
        }

        try
        {
            fixed (Guid* handler = &BhidDataObject, iid = &IidDataObject)
            fixed (nint* created = &dataObject)
            {
                result = ((delegate* unmanaged[Stdcall]<nint, nint, Guid*, Guid*, nint*, int>)
                    Slot(item, ShellItemBindToHandler))(item, 0, handler, iid, created);
            }

            LogFailure(result, nameof(TryCreateDataObject));
            return result >= 0;
        }
        finally
        {
            Marshal.Release(item);
        }
    }

    /// <summary>
    /// Gives a data object the image the shell shows at the pointer while it is dragged.
    /// </summary>
    /// <returns>Whether it has the image.</returns>
    internal static bool TrySetImage(nint dataObject, DragImage image)
    {
        var bitmap = CreateBitmap(image);
        if (bitmap is 0)
        {
            return false;
        }

        var result = CoCreateInstance(in ClsidDragDropHelper, 0, ClsctxInprocServer, in IidDragSourceHelper2,
            out var helper);
        if (result >= 0)
        {
            // Lets the window below the pointer say what a drop does, as "Copy to Pictures". It has to come first
            ((delegate* unmanaged[Stdcall]<nint, uint, int>)Slot(helper, DragSourceHelper2SetFlags))(helper,
                AllowDropDescriptionText);
            var dragImage = new ShellDragImage
            {
                Width = image.Width,
                Height = image.Height,
                HotSpotX = image.HotSpotX,
                HotSpotY = image.HotSpotY,
                Bitmap = bitmap,
                ColorKey = NoColorKey
            };
            result = ((delegate* unmanaged[Stdcall]<nint, ShellDragImage*, nint, int>)
                Slot(helper, DragSourceHelperInitializeFromBitmap))(helper, &dragImage, dataObject);
            Marshal.Release(helper);
        }

        if (result >= 0)
        {
            // The bitmap is the shell's now
            return true;
        }

        LogFailure(result, nameof(TrySetImage));
        DeleteObject(bitmap);
        return false;
    }

    private static nint CreateBitmap(DragImage image)
    {
        var info = new BitmapInfoHeader
        {
            Size = (uint)sizeof(BitmapInfoHeader),
            Width = image.Width,
            Height = -image.Height, // Negative for the top row first
            Planes = 1,
            BitCount = 32
        };
        var bitmap = CreateDIBSection(0, in info, 0, out var bits, 0, 0);
        if (bitmap is not 0)
        {
            ToShell(image.Pixels, new Span<byte>(bits, image.Pixels.Length));
        }

        return bitmap;
    }

    /// <summary>
    /// Undoes the multiplication of the colors by the alpha, which the shell does itself, and raises the alpha by a third,
    /// as the shell takes a quarter off. An image that covers more than three quarters of what is below it comes out at that.
    /// </summary>
    /// <param name="pixels">Blue, green, red and alpha of each pixel.</param>
    /// <param name="shell">Where the result goes, which may be <paramref name="pixels"/>.</param>
    internal static void ToShell(ReadOnlySpan<byte> pixels, Span<byte> shell)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = pixels[i + 3];
            shell[i + 3] = (byte)Math.Min(0xFF, (alpha * 4 + 1) / 3);
            for (var channel = i; channel < i + 3; channel++)
            {
                shell[channel] = alpha is 0
                    ? (byte)0
                    : (byte)Math.Min(0xFF, (pixels[channel] * 0xFF + alpha / 2) / alpha);
            }
        }
    }

    private static void* Slot(nint instance, int slot) => (*(void***)instance)[slot];

    private static void LogFailure(int result, string method)
    {
        if (Marshal.GetExceptionForHR(result) is { } failure)
        {
            DebugHelper.LogDebug(nameof(ShellDrag), method, failure);
        }
    }
}
