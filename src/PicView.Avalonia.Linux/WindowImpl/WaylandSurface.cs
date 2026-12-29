using System.Runtime.CompilerServices;
using Avalonia.Controls;
using NWayland.Protocols.Wayland;
using PicView.Core.DebugTools;

namespace PicView.Avalonia.Linux.WindowImpl;

/// <summary>
/// The Wayland surface of an Avalonia window, for what the protocol offers and Avalonia does not. Avalonia keeps it to
/// itself, so its members are read by name, as they are in Avalonia.Wayland 12.2.2; a version without them leaves the
/// window without what needs them, and is told in the log.
/// </summary>
internal static class WaylandSurface
{
    private const string WindowBase = "Avalonia.Wayland.WindowBaseImpl, Avalonia.Wayland";
    private const string Window = "Avalonia.Wayland.WindowImpl, Avalonia.Wayland";
    private const string Client = "Avalonia.Wayland.Server.WaylandWorkerClient, Avalonia.Wayland";
    private const string Proxy = "Avalonia.Wayland.Server.Persistent.WXdgShellSurfaceProxy, Avalonia.Wayland";
    private const string ShellSurface = "Avalonia.Wayland.Server.Persistent.IWXdgShellSurface, Avalonia.Wayland";
    private const string Surface = "Avalonia.Wayland.Server.Persistent.WSurface, Avalonia.Wayland";
    private const string Globals = "Avalonia.Wayland.Server.Transient.WaylandGlobals, Avalonia.Wayland";

    /// <summary>
    /// Runs <paramref name="use"/> with the surface of <paramref name="window"/> on Avalonia's Wayland thread, the only
    /// one that may use it. Not when the window has none, as on X11 or while it is hidden. Call on the UI thread.
    /// </summary>
    /// <param name="withNextFrame">Whether it runs as the window's next frame is taken over, so that what it asks of
    /// the surface shows together with that frame. Otherwise it runs as soon as it can.</param>
    public static void Use(Window window, Action<WlSurface> use, bool withNextFrame = false) =>
        Post(window, target =>
        {
            if (GetWlSurface(target) is { IsDisposed: false } surface)
            {
                use(surface);
            }
        }, withNextFrame);

    /// <summary>
    /// As <see cref="Use"/>, with what the desktop gave Avalonia as well. Both are null when the window lost its surface
    /// before it ran.
    /// </summary>
    /// <returns>Whether <paramref name="use"/> will run.</returns>
    public static bool UseWithGlobals(Window window, Action<WlSurface?, WaylandGlobals?> use) =>
        Post(window, target =>
        {
            if (GetWlSurface(target) is { IsDisposed: false } surface && GetGlobals(target) is { } globals)
            {
                use(surface, new WaylandGlobals(globals));
            }
            else
            {
                use(null, null);
            }
        }, withNextFrame: false);

    private static bool Post(Window window, Action<object> use, bool withNextFrame)
    {
        if (UsedWindowSystem.IsX11 || window.PlatformImpl is not { } impl)
        {
            return false;
        }

        try
        {
            if (GetProxy(impl) is not { } proxy || GetTarget(proxy) is not { } target)
            {
                return false;
            }

            void Run()
            {
                try
                {
                    use(target);
                }
                catch (Exception e)
                {
                    // Nothing here may take Avalonia's thread down
                    DebugHelper.LogDebug(nameof(WaylandSurface), nameof(Use), e);
                }
            }

            var client = GetClient(impl);
            if (withNextFrame)
            {
                PostWithCommit(client, Run);
            }
            else
            {
                PostOob(client, Run);
            }

            return true;
        }
        catch (Exception e) when (e is MissingMemberException or TypeLoadException or InvalidCastException)
        {
            DebugHelper.LogDebug(nameof(WaylandSurface), nameof(Use), e);
            return false;
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_SurfaceProxy")]
    [return: UnsafeAccessorType(Proxy)]
    private static extern object? GetProxy([UnsafeAccessorType(Window)] object window);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_Client")]
    [return: UnsafeAccessorType(Client)]
    private static extern object GetClient([UnsafeAccessorType(WindowBase)] object window);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_ProxyTarget")]
    [return: UnsafeAccessorType(ShellSurface)]
    private static extern object? GetTarget([UnsafeAccessorType(Proxy)] object proxy);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_WlSurface")]
    private static extern WlSurface? GetWlSurface([UnsafeAccessorType(Surface)] object surface);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_Globals")]
    [return: UnsafeAccessorType(Globals)]
    private static extern object? GetGlobals([UnsafeAccessorType(Surface)] object surface);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "PostOob")]
    private static extern void PostOob([UnsafeAccessorType(Client)] object client, Action action);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "PostWithCommit")]
    private static extern void PostWithCommit([UnsafeAccessorType(Client)] object client, Action action);
}
