# On Linux a Window Takes Its Size After the Desktop Confirms Its Mode

On Windows and macOS a window is fullscreen or maximized as soon as PicView asks for it. X11 and Wayland desktops answer later, give the window its size with that answer, and may refuse. PicView used to size the window right after asking: on Wayland that size stuck, so fullscreen hung off the screen, and on X11 it was taken as a wish to leave fullscreen.

So an adapter says whether its desktop answers later, with `IWindowModeAdapter.WaitsForNativeState`, which is true on Linux only. `WindowModeSwitcher` then asks for the native state, leaves the window's size alone and without limits, and changes the **Window Mode** once the window reports that state. Until then the last request wins. After 500 ms without an answer, the window follows the native state it really has, so a desktop that refuses, as a tiling one may, does not leave PicView in a mode its window is not in.

A desktop also gives the size first: it tells a maximized window its Normal size with, or before, its Normal state, and it may do so by itself, as Alt+F10 does in GNOME. So the window's fitter fits nothing while `WindowModeSwitcher.IsBetweenModes`, or a Fit by the rules of the old mode would take that size away again. A Fit follows once the **Window Mode** has changed.

A fullscreen or maximized window gets no size limits from PicView, since the desktop gives it its size. On X11, GNOME takes new limits for a window that covers its whole monitor as a request to go fullscreen, so a window maximized on a monitor without a panel turned fullscreen. On Wayland, a window may be given the size of another monitor before it is told that it is there, and the limits of the old one would hold it back. Avalonia raises no event when Wayland names the new monitor, so the fitter looks at the window's screen with every frame, but not for an AutoFit window: one that grows reaches onto the monitor beside it, and would shrink for that, let go of it and grow again without end. For the same reason, an AutoFit window on Wayland only shrinks when its scaling changes, and fits a larger monitor with the next image.

Two more facts about a Linux desktop are answers of the Main Window itself, with the behavior of Windows and macOS as the default:

- `MainWindow.UsableArea` is the **Work Area** on Wayland, which reports a screen's full size but tells a window the largest size it may take. The Fit and the first window's size stay inside it.
- `MainWindow.DesktopMovesWindows` is true on X11, where the window manager pushes a growing window back onto the screen. A move within 500 ms of a change of size counts as the desktop's unless the user is dragging, and the AutoFit window goes back around the center it was settled at.

## Consequences

- A change of Window Mode on Linux ends after the call that asked for it. Code that needs the new mode follows `WindowModeState`; it does not read it right after asking.
- PicView cannot place a window on Wayland. `IPlatformSpecificService.PlacesWindows` says so, and **Stay Centered** and remembered positions are left out where it is false. `WindowSystem` in the settings lets the user choose X11 instead.
- Both 500 ms limits are guesses at how long a busy desktop takes. Too short, and a slow desktop's answer is taken as a refusal or as the user's own move; too long, and a refusal is noticed late.

## Considered Options

- Asking again after the desktop changed the window, without waiting: it works on neither, since the wrong size was already the answer to the desktop's first offer.
- Always using X11, through the compatibility layer on Wayland desktops: one behavior to keep, but PicView would be blurred at fractional scales.
