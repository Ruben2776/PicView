using System.Runtime.CompilerServices;
using Avalonia.Input;
using NWayland.Protocols.Wayland;

namespace PicView.Avalonia.Linux.WindowImpl;

/// <summary>
/// What the desktop gave Avalonia to draw and drag with on Wayland. Its members are read by name, as in
/// <see cref="WaylandSurface"/>, so each one throws where Avalonia.Wayland no longer has it. Only for Avalonia's Wayland
/// thread.
/// </summary>
/// <param name="globals">Avalonia's own object.</param>
internal readonly struct WaylandGlobals(object globals)
{
    private const string Globals = "Avalonia.Wayland.Server.Transient.WaylandGlobals, Avalonia.Wayland";
    private const string Dispatcher = "Avalonia.Wayland.Server.Transient.WaylandInputDispatcher, Avalonia.Wayland";
    private const string Device = "Avalonia.Wayland.Server.Transient.Clipboard.WaylandDataDevice, Avalonia.Wayland";
    private const string Cookie = "Avalonia.Wayland.Server.Persistent.WaylandInputEventCookie, Avalonia.Wayland";

    public WlShm Shm => GetShm(globals);

    public WlCompositor Compositor => GetCompositor(globals);

    /// <summary>What makes data to drag. Null on a desktop without drag and drop.</summary>
    public WlDataDeviceManager? DataDeviceManager => GetDataDeviceManager(globals);

    /// <summary>What starts a drag. Null without a mouse and a keyboard.</summary>
    public WlDataDevice? DataDevice =>
        GetDataDevice(GetDispatcher(globals)) is { } device ? GetWlDevice(device) : null;

    /// <summary>
    /// Shows the cursor of a drag over something that takes what is dragged, or over something that does not.
    /// </summary>
    public void SetDragCursor(bool isTaken) =>
        SetDndCursor(GetDispatcher(globals), isTaken ? StandardCursorType.DragCopy : StandardCursorType.No);

    /// <summary>
    /// The number the desktop gave a press, which a drag has to name.
    /// </summary>
    /// <param name="cookie">The <see cref="PointerEventArgs.PlatformInputEventCookie"/> of the press.</param>
    public static uint SerialOf(object cookie) => GetSerial(cookie);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_WlShm")]
    private static extern WlShm GetShm([UnsafeAccessorType(Globals)] object globals);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_WlCompositor")]
    private static extern WlCompositor GetCompositor([UnsafeAccessorType(Globals)] object globals);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_DataDeviceManager")]
    private static extern WlDataDeviceManager? GetDataDeviceManager([UnsafeAccessorType(Globals)] object globals);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_InputDispatcher")]
    [return: UnsafeAccessorType(Dispatcher)]
    private static extern object GetDispatcher([UnsafeAccessorType(Globals)] object globals);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "GetDataDevice")]
    [return: UnsafeAccessorType(Device)]
    private static extern object? GetDataDevice([UnsafeAccessorType(Dispatcher)] object dispatcher);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "SetDndCursor")]
    private static extern void SetDndCursor([UnsafeAccessorType(Dispatcher)] object dispatcher,
        StandardCursorType cursor);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_device")]
    private static extern ref WlDataDevice GetWlDevice([UnsafeAccessorType(Device)] object device);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_serial")]
    private static extern ref uint GetSerial([UnsafeAccessorType(Cookie)] object cookie);
}
