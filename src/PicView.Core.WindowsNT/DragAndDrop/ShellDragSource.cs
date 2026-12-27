using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace PicView.Core.WindowsNT.DragAndDrop;

[GeneratedComInterface]
[Guid("00000121-0000-0000-C000-000000000046")]
internal partial interface IDropSource
{
    [PreserveSig]
    int QueryContinueDrag([MarshalAs(UnmanagedType.Bool)] bool isEscapePressed, uint keys);

    [PreserveSig]
    int GiveFeedback(uint effect);
}

[GeneratedComInterface]
[Guid("0000012B-0000-0000-C000-000000000046")]
internal partial interface IDropSourceNotify
{
    [PreserveSig]
    int DragEnterTarget(nint window);

    [PreserveSig]
    int DragLeaveTarget();
}

[GeneratedComInterface]
[Guid("4657278B-411B-11D2-839A-00C04FD918D0")]
internal partial interface IDropTargetHelper
{
    [PreserveSig]
    int DragEnter(nint window, nint dataObject, in ShellDragSource.ScreenPoint point, uint effect);

    [PreserveSig]
    int DragLeave();

    [PreserveSig]
    int DragOver(in ShellDragSource.ScreenPoint point, uint effect);
}

/// <summary>
/// Decides when a drag of the shell ends, and shows the drag's image over every window that does not do so itself. The
/// shell leaves the image to the window below the pointer, and few besides Explorer show it, PicView's own among them.
/// </summary>
/// <param name="window">The handle of the window the drag starts in.</param>
/// <param name="dataObject">The data object that is dragged, which has to outlive this.</param>
[GeneratedComClass]
internal sealed unsafe partial class ShellDragSource(nint window, nint dataObject)
    : IDropSource, IDropSourceNotify, IDisposable
{
    internal const int Ok = 0;
    internal const int Drop = 0x00040100;               // DRAGDROP_S_DROP
    internal const int Cancel = 0x00040101;             // DRAGDROP_S_CANCEL
    internal const int UseDefaultCursors = 0x00040102;  // DRAGDROP_S_USEDEFAULTCURSORS

    private const uint LeftButton = 0x1;                // MK_LBUTTON
    private const uint ClsctxInprocServer = 0x1;
    private const uint AspectContent = 0x1;             // DVASPECT_CONTENT
    private const uint GlobalMemory = 0x1;              // TYMED_HGLOBAL
    private const int DataObjectGetData = 3;            // Vtable slot, after IUnknown's three
    private const int ArrowCursor = 32512;              // IDC_ARROW
    private const uint NoDescription = 0xFFFFFFFF;      // DROPIMAGE_INVALID

    private const uint UpdateImageWindow = 0x0400 + 3;  // DDWM_UPDATEWINDOW, which draws the label at the image again

    private static readonly Guid ClsidDragDropHelper = new(0x4657278A, 0x411B, 0x11D2, 0x83, 0x9A, 0x0, 0xC0, 0x4F, 0xD9, 0x18, 0xD0) /* 4657278A-411B-11D2-839A-00C04FD918D0 */;
    private static readonly Guid IidDropTargetHelper = new(0x4657278B, 0x411B, 0x11D2, 0x83, 0x9A, 0x0, 0xC0, 0x4F, 0xD9, 0x18, 0xD0) /* 4657278B-411B-11D2-839A-00C04FD918D0 */;

    // Where the shell keeps what it knows of the image, in the data object
    private static readonly ushort IsShownFormat = (ushort)RegisterClipboardFormat("IsShowingLayered");
    private static readonly ushort ImageWindowFormat = (ushort)RegisterClipboardFormat("DragWindow");
    private static readonly ushort DescriptionFormat = (ushort)RegisterClipboardFormat("DropDescription");

    private readonly IDropTargetHelper? _helper = CreateHelper();

    /// <summary>
    /// Whether the image is shown from here, and not by the window below the pointer.
    /// </summary>
    internal bool IsImageShown { get; private set; }

    // POINT
    [StructLayout(LayoutKind.Sequential)]
    internal struct ScreenPoint
    {
        public int X;
        public int Y;
    }

    // FORMATETC
    [StructLayout(LayoutKind.Sequential)]
    private struct Format
    {
        public ushort Id;
        public nint Device;
        public uint Aspect;
        public int Index;
        public uint Medium;
    }

    // STGMEDIUM
    [StructLayout(LayoutKind.Sequential)]
    private struct Medium
    {
        public uint Kind;
        public nint Memory;
        public nint Owner;
    }

    public int QueryContinueDrag(bool isEscapePressed, uint keys)
    {
        if (!isEscapePressed && (keys & LeftButton) is not 0)
        {
            return Ok;
        }

        // Not left on the screen while the window below the pointer takes the file
        HideImage();
        return isEscapePressed ? Cancel : Drop;
    }

    public int GiveFeedback(uint effect)
    {
        GetCursorPos(out var pointer);
        if (IsImageShown)
        {
            _helper!.DragOver(in pointer, effect);
        }
        else if (Read(IsShownFormat) is null or 0)
        {
            IsImageShown = _helper is not null && _helper.DragEnter(window, dataObject, in pointer, effect) >= 0;
        }

        if (Read(DescriptionFormat) is null or NoDescription || Read(ImageWindowFormat) is not { } imageWindow)
        {
            return UseDefaultCursors;
        }

        // The window below the pointer has the image's label say what a drop does, so the pointer does not have to
        SendMessage((nint)imageWindow, UpdateImageWindow, 0, 0);
        SetCursor(LoadCursor(0, ArrowCursor));
        return Ok;
    }

    // Comes before the window hears of the drag, so its own image never meets this one
    public int DragEnterTarget(nint target)
    {
        HideImage();
        return Ok;
    }

    public int DragLeaveTarget()
    {
        HideImage();
        return Ok;
    }

    public void Dispose() => HideImage();

    private void HideImage()
    {
        if (!IsImageShown)
        {
            return;
        }

        IsImageShown = false;
        _helper!.DragLeave();
    }

    private static IDropTargetHelper? CreateHelper()
    {
        if (CoCreateInstance(in ClsidDragDropHelper, 0, ClsctxInprocServer, in IidDropTargetHelper, out var created) < 0)
        {
            return null;
        }

        var helper = ComInterfaceMarshaller<IDropTargetHelper>.ConvertToManaged((void*)created);
        Marshal.Release(created);
        return helper;
    }

    // The first number of what the data object has in a format, or null when it has none
    private uint? Read(ushort id)
    {
        var format = new Format { Id = id, Aspect = AspectContent, Index = -1, Medium = GlobalMemory };
        Medium medium;
        if (((delegate* unmanaged[Stdcall]<nint, Format*, Medium*, int>)(*(void***)dataObject)[DataObjectGetData])(
                dataObject, &format, &medium) is not Ok)
        {
            return null;
        }

        var memory = GlobalLock(medium.Memory);
        uint? number = memory is null || GlobalSize(medium.Memory) < sizeof(uint) ? null : *(uint*)memory;
        GlobalUnlock(medium.Memory);
        ReleaseStgMedium(&medium);
        return number;
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    [LibraryImport("ole32.dll")]
    private static partial void ReleaseStgMedium(Medium* medium);

    [LibraryImport("kernel32.dll")]
    private static partial void* GlobalLock(nint memory);

    [LibraryImport("kernel32.dll")]
    private static partial int GlobalUnlock(nint memory);

    [LibraryImport("kernel32.dll")]
    private static partial nuint GlobalSize(nint memory);

    [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormat(string name);

    [LibraryImport("user32.dll")]
    private static partial int GetCursorPos(out ScreenPoint point);

    [LibraryImport("user32.dll", EntryPoint = "LoadCursorW")]
    private static partial nint LoadCursor(nint module, nint name);

    [LibraryImport("user32.dll")]
    private static partial nint SetCursor(nint cursor);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint window, uint message, nint first, nint second);
}
