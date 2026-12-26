# A Tool Window Is Windowed, Floating or Docked

A **Tool Window** that works on what its **Main Window** shows has a **Tool Window State**: **Windowed**, **Floating**, or **Docked** at the left or right side. Windowed is the platform window with its custom title bar, as before. Floating is the same view in one shared window with no decorations and no header, owned by its Main Window on every platform, macOS included. Docked is the same view inside its Main Window. The view is the unit that moves: the platform windows stay as title bar wrappers and are used for Windowed only, and one headerless host window in `PicView.Avalonia` serves Floating for every tool.

No state has a header of the framework's own. A right-click menu on the view, the same in all three states, offers Windowed, Floating, the two sides and Close; a Windowed tool's title bar may offer the same choices too. The choices are radio items bound to the state on the tool's view model, so a tool that moves on its own, by a drag that docks or tears it off, shows its new state in every menu. A Floating window is moved by dragging its empty background. Escape and the tool's own Action close it in every state.

Resize closes after a save when it is Windowed or Floating, as a dialog does. Docked, it stays open and starts over from the image as saved, since a tool kept at the side is there for the next image too. In every state it follows the active tab, starting over from what that shows.

A Main Window holds at most one Tool Window per side. A taken side is disabled in the menu; nothing is displaced. A Docked Tool Window sits at the window's side, the whole height of the window, outside the per-tab **Docked Gallery**, and spans every tab. It is **Reserved Space**, so an **AutoFit** window grows by its width.

A Docked Tool Window's width is set in one of three ways, chosen per tool:

- **By a splitter.** The width is remembered per tool.
- **By its content.** A tool that cannot resize docks at the width of its content, with no splitter, and takes at most a share of the window's width, so it narrows as the window does, but never less than its view's most compact layout needs.
- **By the Unused Space.** A tool with a docked width, such as Image Information, has no splitter and takes the room the image does not use, never less than its least width; the image always keeps a little room. In a window that keeps its size it takes the **Unused Space** beside the image, with no most, so it grows and narrows as the window is resized or another image is shown, and the image gives up width only once the tool is at its least. Beside an **AutoFit** window it takes the screen's Unused Space instead, up to a most of its own, less what a tool at the other side takes, and the window grows by it, so on a wide screen it stays wide whatever image is shown. With no image to go by it takes its preferred width, and gives that up first as the window narrows. While it is docked, the Main Window cannot be made narrower than its least width, the other side's tool and the image's little room.

The width a tool with a docked width takes is worked out from the image before the image is fitted, so a new image, a resize or a zoom fits the window and the image once. A view that changes its layout with its width (an Adaptive View) picks the layout from what its content needs, not from a fixed breakpoint; a section of it that needs more width than the rest stacks on its own, so it does not turn the whole view compact. It is not part of **Interface Visibility**: it stays shown in fullscreen and when the interface is hidden.

The state belongs to the tool, not to a Main Window. It is stored app-wide in the tool's own config, beside its remembered bounds, and saved when it changes. The config is what a tool opens as: changing an open Tool Window changes only that one, and the same tool open in another Main Window stays as it is. With nothing remembered a tool opens Windowed. A tool remembered as Docked whose side is taken in this Main Window opens Windowed that once, and its config is not rewritten. Windowed and Floating share one remembered size and position.

Which state a tool opens in, which sides are free, and what a change of state does are decided by a pure rule in `PicView.Core`, tested without a window, as `RememberedPlacement` is (ADR-0018).

Image Information, Effects, Resize Image, Convert and Print will have a state. Batch Resize does not, since it belongs to no Main Window, and neither do the **App Windows**. This decision ships the framework only: the Core rule, the config fields, the dock host installed in the three platform Main Windows and counted as Reserved Space, the Floating host and the menu. No tool is moved onto it yet; each follows in its own slice.

## Considered Options

- **Two states, Docked and Floating, with Floating being today's window.** The first reading of the request. Floating without decorations is a third thing: the decorated window stays as the default, as Rider's Window, Float and Dock modes do.
- **A slim header on Floating and Docked**, with title, menu and close. Clearer what a panel is, but it costs height beside the image and Floating was asked for without one. The menu is the context menu instead.
- **An in-window overlay for Floating.** The same on every platform, but it cannot leave the Main Window's bounds or move to another monitor.
- **Strip the platform windows and float those.** Each of the fifteen windows would have to expose its title bar to the framework. One shared host keeps them plain wrappers.
- **Several Tool Windows per side**, tabbed or split. Needs a tool tab strip or nested splitters. One per side is enough for the tools there are.
- **Docking at the top and bottom as well.** It was built first, but the tools' forms are laid out for the height of a side: a strip along the top or bottom scrolled most of a form and took height from the image. Letting each tool choose its edges kept a choice no tool wanted, so the top and bottom were dropped.
- **Displace the Tool Window on a taken side**, by floating, swapping or closing it. Each moves or loses something the user did not touch. Refusing the side does not.
- **The state as a Window Setting**, per Main Window like the Docked Gallery's edge (ADR-0041). A tool would then open differently depending on which window opened it. The tool's config already holds its bounds, and the state joins them.
- **Every open instance follows a change of state.** Keeps windows identical, but resizes Main Windows the user is not looking at.
- **Keep Effects one for the whole app once it can dock.** Docked, it would either sit in one Main Window while editing another, or jump between windows as they activate.
- **Drag to dock with drop previews in this slice.** Wanted later. The menu comes first, and the host is built so that a drag can ask it which sides are free.

## Consequences

- `SecondaryWindowPlacement` stays what ADR-0018 says it is, a decorated window's placement. The Tool Window State sits above it: Windowed and Floating use the remembered bounds, Docked does not.
- A tool on the framework is described by a `ToolWindowSpec`, which creates its view itself. Its platform window no longer declares the view: it is an `IToolWindowShell` that is given the view and lets go of it. The view has no window of its own to inherit a data context from, so the spec sets it on the view.
- Windowed and Floating are still windows of the Main Window's `SecondaryWindowOpener`, so they are placed, remembered, closed by Escape and closed with their Main Window as before. A change of state closes one window and opens the other without closing the tool.
- Tool Windows docked at the sides take the Main Window's whole height, so the Reserved Space they take is a width only.
- A Main Window sees every key first, so it asks its Docked Tool Windows before its Keybinds: Escape closes the Docked Tool Window that has focus, and a text box in it keeps the keys it types with. Other keys stay the Main Window's Keybinds also while a Docked Tool Window has focus.
- A Floating window that can resize is resized by dragging its border, since it has no decorations to do it.
- When Effects is moved onto the framework it becomes one per Main Window, working on that window's active tab, and no longer follows the **Active Main Window**. The glossary's Tool Window and Active Main Window entries change in that slice, not this one.
- The title bar menus of the platform windows, such as Effects' Save, Copy and Clear Effects, are not reachable when Floating or Docked. A tool that needs them puts them in its view's context menu when it is moved onto the framework.
- A Floating window has no minimize button. It is owned, so it minimizes with its Main Window.
- On macOS a Floating window is a child of its Main Window and moves with it, unlike Windowed Resize, Convert and Print, which stay unowned there.
- Two tools can both be remembered as Docked at the same side. Whichever opens second in a Main Window opens Windowed.
- With several Main Windows open, the stored state is the one changed last in any of them.
- A Docked Tool Window in fullscreen takes room from the image; the user closes it with its Action or its menu.
- Docking or undocking changes the Reserved Space, so the Main Window is fitted again (ADR-0026), with AutoFit on or off.
- A tool sized by the Unused Space changes width with the image, so the Reserved Space changes on navigation too. It was first given a fixed preferred width that the window gave up first; that left room unused beside a small image and squeezed a large one, and did not let Image Information reach its two columns.
- The config files gain fields and keep their version; a config without them reads as Windowed.
