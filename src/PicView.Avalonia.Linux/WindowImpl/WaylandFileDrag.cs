using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Microsoft.Win32.SafeHandles;
using NWayland;
using NWayland.Protocols.Wayland;
using PicView.Core.DebugTools;
using PicView.Core.DragAndDrop;
using PicView.Core.Linux.DragAndDrop;

namespace PicView.Avalonia.Linux.WindowImpl;

/// <summary>
/// A copy of a file dragged out of a window on Wayland, with an image at the pointer. The desktop draws the image, but
/// only one that is given as the drag starts, and Avalonia gives none.
/// </summary>
internal sealed class WaylandFileDrag
{
    private readonly byte[] _files;
    private readonly DragImage _image;
    private readonly TaskCompletionSource<bool> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Only for Avalonia's Wayland thread
    private WlDataSource? _source;
    private WlSurface? _icon;
    private WaylandGlobals _globals;
    private bool _hasStarted;

    private WaylandFileDrag(string path, DragImage image)
    {
        _files = UriList.Of(path);
        _image = image;
    }

    /// <inheritdoc cref="PicView.Avalonia.Interfaces.IGalleryItemDragger.TryDragAsync"/>
    public static async Task<bool> TryRunAsync(Window window, PointerPressedEventArgs press, string path,
        DragImage image)
    {
        if (press.PlatformInputEventCookie is not { } cookie)
        {
            return false;
        }

        var drag = new WaylandFileDrag(path, image);
        if (!WaylandSurface.UseWithGlobals(window, (surface, globals) => drag.Start(surface, globals, cookie)))
        {
            return false;
        }

        // The desktop has the mouse during the drag, so the window only hears of a button when there is none: it was
        // released before the desktop was asked, which then ignores the request without a word
        void OnButton(object? sender, PointerEventArgs e)
        {
            drag._ended.TrySetResult(true);
            WaylandSurface.Use(window, _ => drag.LetGoUnlessStarted());
        }

        press.Pointer.Capture(null);
        window.AddHandler(InputElement.PointerReleasedEvent, OnButton, RoutingStrategies.Tunnel);
        window.AddHandler(InputElement.PointerPressedEvent, OnButton, RoutingStrategies.Tunnel);
        try
        {
            return await drag._ended.Task.ConfigureAwait(true);
        }
        finally
        {
            window.RemoveHandler(InputElement.PointerReleasedEvent, OnButton);
            window.RemoveHandler(InputElement.PointerPressedEvent, OnButton);
        }
    }

    private void Start(WlSurface? origin, WaylandGlobals? given, object cookie)
    {
        try
        {
            if (origin is null || given is not { DataDeviceManager: { } manager, DataDevice: { } device } globals)
            {
                _ended.TrySetResult(false);
                return;
            }

            _globals = globals;
            var serial = WaylandGlobals.SerialOf(cookie);
            _icon = globals.Compositor.CreateSurface(new IconListener());
            _source = manager.CreateDataSource(new SourceListener(this));
            _source.Offer(UriList.MimeType);
            _source.SetActions(WlDataDeviceManager.DndActionEnum.Copy);
            device.StartDrag(_source, origin, _icon, serial);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(WaylandFileDrag), nameof(Start), e);
            LetGo();
            _ended.TrySetResult(false);
            return;
        }

        try
        {
            // Only now, as the surface is an icon from here on
            DrawIcon(_globals.Shm, _icon);
        }
        catch (Exception e)
        {
            // The drag goes on without its image
            DebugHelper.LogDebug(nameof(WaylandFileDrag), nameof(DrawIcon), e);
        }
    }

    private void DrawIcon(WlShm shm, WlSurface icon)
    {
        // The desktop reads the pixels from a file in memory that both have open
        using var file = MemoryFile.Create("picview-drag-image", _image.Pixels);
        var pool = shm.CreatePool((int)file.DangerousGetHandle(), _image.Pixels.Length);
        var buffer = pool.CreateBuffer(0, _image.Width, _image.Height, _image.Width * 4,
            WlShm.FormatEnum.Argb8888, new BufferListener());
        pool.Destroy();

        // The size has to be a multiple of the scale, or the desktop ends the connection
        var scale = (int)_image.Scaling;
        if (scale < 1 || _image.Width % scale is not 0 || _image.Height % scale is not 0)
        {
            scale = 1;
        }

        icon.SetBufferScale(scale);
        var (x, y) = (-_image.HotSpotX / scale, -_image.HotSpotY / scale);
        if (icon.IsOffsetAvailable)
        {
            icon.Offset(x, y);
            icon.Attach(buffer, 0, 0);
        }
        else
        {
            icon.Attach(buffer, x, y);
        }

        icon.DamageBuffer(0, 0, _image.Width, _image.Height);
        icon.Commit();
    }

    private void LetGoUnlessStarted()
    {
        if (!_hasStarted)
        {
            LetGo();
        }
    }

    private void LetGo()
    {
        _source?.Destroy();
        _source = null;
        _icon?.Destroy();
        _icon = null;
    }

    private void Send(SafeFileHandle file)
    {
        // The program may take its time to read, so not on Avalonia's thread
        _ = Task.Run(async () =>
        {
            try
            {
                var stream = new FileStream(file, FileAccess.Write, 0);
                await using (stream.ConfigureAwait(false))
                {
                    await stream.WriteAsync(_files).ConfigureAwait(false);
                }
            }
            catch (Exception e)
            {
                DebugHelper.LogDebug(nameof(WaylandFileDrag), nameof(Send), e);
            }
        });
    }

    // The desktop's words come in where an exception would end PicView
    private void Guard(Action step)
    {
        _hasStarted = true;
        try
        {
            step();
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(WaylandFileDrag), nameof(Guard), e);
        }
    }

    private void End()
    {
        LetGo();
        _ended.TrySetResult(true);
    }

    // It is told nothing that matters here, but NWayland wants one
    private sealed class IconListener : WlSurface.Listener;

    private sealed class BufferListener : WlBuffer.Listener
    {
        protected override void Release(WlBuffer eventSender) => eventSender.Destroy();
    }

    private sealed class SourceListener(WaylandFileDrag drag) : WlDataSource.Listener
    {
        protected override void Target(WlDataSource eventSender, string? mimeType) => drag._hasStarted = true;

        protected override void Action(WlDataSource eventSender, WlDataDeviceManager.DndActionEnum dndAction) =>
            drag.Guard(() =>
                drag._globals.SetDragCursor(dndAction.HasFlag(WlDataDeviceManager.DndActionEnum.Copy)));

        protected override void Send(WlDataSource eventSender, string mimeType, WaylandFd fd)
        {
            var file = new SafeFileHandle(fd.Consume(), ownsHandle: true);
            drag.Guard(() => drag.Send(file));
        }

        // The button is up. The program still has to ask for the file, which it does when it wants to
        protected override void DndDropPerformed(WlDataSource eventSender) =>
            drag.Guard(() => drag._ended.TrySetResult(true));

        protected override void DndFinished(WlDataSource eventSender) => drag.Guard(drag.End);

        protected override void Cancelled(WlDataSource eventSender) => drag.Guard(drag.End);
    }
}
