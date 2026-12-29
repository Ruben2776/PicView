using Avalonia.Controls;
using NWayland;
using NWayland.Protocols.Wayland;
using NWayland.Protocols.XdgActivationV1;
using PicView.Core.DebugTools;

namespace PicView.Avalonia.Linux.WindowImpl;

/// <summary>
/// Brings a window to the front on Wayland, which Avalonia does not do. A program may only do so with a token from the
/// desktop, which it gives for the window that has the keyboard, and to a program that is started from it: so PicView can
/// bring up its own windows while one of them is in use, or when another program starts it again, and otherwise the
/// desktop tells the user that the window wants attention.
/// </summary>
internal static class WaylandActivation
{
    /// <summary>
    /// Asks the desktop to bring <paramref name="window"/> to the front. Call on the UI thread.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="token">The token another PicView process was started with and handed over, or null to ask for one.
    /// </param>
    public static void Activate(Window window, string? token) =>
        WaylandSurface.Use(window, surface => Request.Start(surface, token));

    /// <summary>
    /// One request. It runs on Avalonia's Wayland thread, asks for what it needs in turn, and lets go of it at the end.
    /// </summary>
    private sealed class Request
    {
        private const string ActivationInterface = "xdg_activation_v1";
        private const string SeatInterface = "wl_seat";

        // The versions that can be let go of
        private const uint SeatVersion = 5;

        private readonly WlSurface _target;
        private readonly WlDisplay _display;
        private readonly WlEventQueue _queue;
        private WlRegistry? _registry;
        private XdgActivationV1? _activation;
        private XdgActivationTokenV1? _token;
        private WlSeat? _seat;
        private WlKeyboard? _keyboard;

        // The surface that has the keyboard, and the number the desktop gave the event that told so
        private (WlSurface Surface, uint Serial)? _focus;

        private Request(WlSurface target)
        {
            _target = target;
            _display = target.Display;
            _queue = target.Queue;
        }

        public static void Start(WlSurface target, string? token)
        {
            var request = new Request(target);
            request._registry = request._display.GetRegistry(new Globals(request), request._queue);
            if (token is not null)
            {
                request.WhenAnswered(() => request.UseToken(token));
                return;
            }

            // Each answer comes after everything the desktop had to say about what was asked before it: what it
            // offers, then what its seat has, then which surface has the keyboard
            request.WhenAnswered(() => request.WhenAnswered(() => request.WhenAnswered(request.AskForToken)));
        }

        private void WhenAnswered(Action next) => _display.Sync(new Answer(this, next), _queue);

        // The desktop's answers come in outside of WaylandSurface.Use, where an exception would end PicView
        private void Guard(Action step)
        {
            try
            {
                step();
            }
            catch (Exception e)
            {
                DebugHelper.LogDebug(nameof(WaylandActivation), nameof(Activate), e);
            }
        }

        private void AskForToken()
        {
            if (_activation is null)
            {
                Finish();
                return;
            }

            _token = _activation.GetActivationToken(new TokenListener(this), _queue);
            if (_focus is { Surface.IsDisposed: false } focus && _seat is not null)
            {
                _token.SetSerial(focus.Serial, _seat);
                _token.SetSurface(focus.Surface);
            }

            _token.Commit();
        }

        private void UseToken(string token)
        {
            if (!_target.IsDisposed)
            {
                _activation?.Activate(token, _target);
            }

            Finish();
        }

        private void Finish()
        {
            _token?.Destroy();
            _activation?.Destroy();
            _keyboard?.Release();
            _seat?.Release();
            _registry?.Dispose();
        }

        private void Meet(WlRegistry registry, uint name, string offered, uint version)
        {
            switch (offered)
            {
                case ActivationInterface when _activation is null:
                    _activation = XdgActivationV1.Bind(registry, name, 1, new ActivationListener(), _queue);
                    break;
                case SeatInterface when _seat is null && version >= SeatVersion:
                    _seat = WlSeat.Bind(registry, name, SeatVersion, new SeatListener(this), _queue);
                    break;
            }
        }

        private sealed class Answer(Request request, Action next) : WlCallback.Listener
        {
            protected override void Done(WlCallback eventSender, uint callbackData) => request.Guard(next);
        }

        private sealed class Globals(Request request) : WlRegistry.Listener
        {
            protected override void Global(WlRegistry eventSender, uint name, string @interface, uint version) =>
                request.Guard(() => request.Meet(eventSender, name, @interface, version));
        }

        // It is told nothing, but NWayland wants one
        private sealed class ActivationListener : XdgActivationV1.Listener;

        private sealed class SeatListener(Request request) : WlSeat.Listener
        {
            protected override void Capabilities(WlSeat eventSender, WlSeat.CapabilityEnum capabilities)
            {
                if (request._keyboard is null && capabilities.HasFlag(WlSeat.CapabilityEnum.Keyboard))
                {
                    request.Guard(() => request._keyboard =
                        eventSender.GetKeyboard(new KeyboardListener(request), request._queue));
                }
            }
        }

        // A new keyboard is told at once which of PicView's surfaces has it, if one does
        private sealed class KeyboardListener(Request request) : WlKeyboard.Listener
        {
            protected override void Keymap(WlKeyboard eventSender, WlKeyboard.KeymapFormatEnum format, WaylandFd fd,
                uint size) => fd.Dispose();

            protected override void Enter(WlKeyboard eventSender, uint serial, WlSurface surface,
                ReadOnlySpan<byte> keys) => request._focus = (surface, serial);

            protected override void Leave(WlKeyboard eventSender, uint serial, WlSurface surface) =>
                request._focus = null;
        }

        private sealed class TokenListener(Request request) : XdgActivationTokenV1.Listener
        {
            protected override void Done(XdgActivationTokenV1 eventSender, string token) =>
                request.Guard(() => request.UseToken(token));
        }
    }
}
