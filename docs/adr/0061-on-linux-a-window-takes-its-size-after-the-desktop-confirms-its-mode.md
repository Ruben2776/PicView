# On Linux a Window Takes Its Size After the Desktop Confirms Its Mode

On Windows and macOS a window is fullscreen or maximized as soon as PicView asks for it. X11 and Wayland desktops answer later, give the window its size with that answer, and may refuse. PicView used to size the window right after asking: on Wayland that size stuck, so fullscreen hung off the screen, and on X11 it was taken as a wish to leave fullscreen.

So an adapter says whether its desktop answers later, with `IWindowModeAdapter.WaitsForNativeState`, which is true on Linux only. `WindowModeSwitcher` then asks for the native state, leaves the window's size alone and without limits, and changes the **Window Mode** once the window reports that state. Until then the last request wins. After 500 ms without an answer, the window follows the native state it really has, so a desktop that refuses, as a tiling one may, does not leave PicView in a mode its window is not in.

A desktop also gives the size first: it tells a maximized window its Normal size with, or before, its Normal state, and it may do so by itself, as Alt+F10 does in GNOME. So the window's fitter fits nothing while `WindowModeSwitcher.IsBetweenModes`, or a Fit by the rules of the old mode would take that size away again. A Fit follows once the **Window Mode** has changed.

A fullscreen or maximized window gets no size limits from PicView, since the desktop gives it its size. On X11, GNOME takes new limits for a window that covers its whole monitor as a request to go fullscreen, so a window maximized on a monitor without a panel turned fullscreen. On Wayland, a window may be given the size of another monitor before it is told that it is there, and the limits of the old one would hold it back. Avalonia raises no event when Wayland names the new monitor, so the fitter looks at the window's screen with every frame, but not for an AutoFit window: one that grows reaches onto the monitor beside it, and would shrink for that, let go of it and grow again without end. For the same reason, an AutoFit window on Wayland only shrinks when its scaling changes, and fits a larger monitor with the next image.

Two more facts about a Linux desktop are answers of the Main Window itself, with the behavior of Windows and macOS as the default:

- `MainWindow.UsableArea` is the **Work Area** on Wayland, which reports a screen's full size but tells a window the largest size it may take. The Fit and the first window's size stay inside it.
- `MainWindow.DesktopMovesWindows` is true on X11, where the window manager pushes a growing window back onto the screen. A move within 500 ms of a change of size counts as the desktop's unless the user is dragging, and the AutoFit window goes back around the center it was settled at. X11 also reports PicView's own moves only after the window manager has made them, so the fitter publishes `Placed` once the window reports that place. Before, the cursor went back to where the clicked button was before the move.

On Wayland the desktop keeps the top left corner of a window that changes its size, and tells no one where that is, so an AutoFit window walked over the screen. PicView cannot place it, but it can ask to move it from wherever it is: `IWindowShifter` gives the surface an offset, half of what the size changed by. It must be part of the same frame as the new size, or the desktop leaves it out. So the fitter decides this one while the size changes, not after it as elsewhere, and only for a size that a Fit asked for: a size from the desktop, as for half of the screen, comes with its place.

Of several offsets in one frame Wayland keeps only the last, and several sizes can come before one frame: GNOME repeats the size it knows as a window comes to the front, and PicView may get to that only after it has fitted the next image. The window then takes the old size and the new one again, and moved twice as far as it should. So the fitter adds the shifts up and passes them on once, in the callback Avalonia runs right before it sends a frame (`Compositor.RequestCompositionUpdate`).

Avalonia's `Activate` does nothing on Wayland, and on X11 dates its request to the last key, so after a click the window manager leaves the window behind and only tells the user that it is ready. `IWindowActivator` replaces it on Linux: on Wayland with a token from the desktop for the window that has the keyboard, on X11 with a request dated now. When another program opens a file in the running PicView, the token is the one that program's desktop gave to the new process, which hands it over (ADR-0037).

## Consequences

- A change of Window Mode on Linux ends after the call that asked for it. Code that needs the new mode follows `WindowModeState`; it does not read it right after asking.
- PicView cannot place a window on Wayland. `IPlatformSpecificService.PlacesWindows` says so, and **Stay Centered** and remembered positions are left out where it is false. `WindowSystem` in the settings lets the user choose X11 instead.
- Moving an AutoFit window on Wayland is up to the desktop. GNOME does it. KWin's source does not seem to read the offset, so on Plasma the window is expected to keep its top left corner; that is not tested. PicView is also not told when GNOME pushes a window that grew past an edge back onto the screen, so it stays around its new place, where X11 returns it.
- The Wayland surface is read out of Avalonia by the names of its members (`WaylandSurface`). An update of Avalonia.Wayland may rename them; windows then keep their corner and are not brought to the front, and the log says so.
- Both 500 ms limits are guesses at how long a busy desktop takes. Too short, and a slow desktop's answer is taken as a refusal or as the user's own move; too long, and a refusal is noticed late.

## Considered Options

- Asking again after the desktop changed the window, without waiting: it works on neither, since the wrong size was already the answer to the desktop's first offer.
- Always using X11, through the compatibility layer on Wayland desktops: one behavior to keep, but PicView would be blurred at fractional scales.
