# A Floating Tool Window Docks by Dragging to an Edge

A **Floating** Tool Window that is dragged by its background docks at an edge of its **Main Window** when it is dropped in that edge's **Dock Zone**. The zone is a band of 40 px along the edge, not the window's bounds. While the pointer is in a free zone, the room the tool would take is shown as a **Dock Preview**: a translucent accent fill with a solid accent outline. The preview covers the footprint the tool would get, which is its remembered size when it can resize, or the size of its content at that edge when it cannot.

A taken edge is refused: there is no preview and the drop stays Floating (ADR-0054). In a corner the nearest free edge wins. Holding Ctrl, or Cmd on macOS, suppresses docking for that drag. Floating is moved by PicView itself, by capturing the pointer and setting the window's position, so the preview can follow the pointer. On Wayland the window cannot be placed by the client, so the drag falls back to the system move and does not dock.

Undocking by dragging is not part of this decision. A Docked Tool Window is still undocked from its menu.

## Considered Options

- **Dock on the Main Window's bounds, with the drop point outside the window also docking.** Simpler to hit, but a drop that leaves the window would be ambiguous with a drop onto another monitor.
- **Show the preview as an outline only, without a fill.** Lighter, but a thin outline is easy to miss against the image.
- **Use the OS move loop and detect the edge from its end position.** Keeps the platform move, but the preview cannot follow the pointer while the window moves.
- **Undock by dragging a Docked Tool Window out.** Wanted later. The drop on an edge comes first.

## Consequences

- ADR-0054's note that drag-to-dock is wanted later is superseded by this decision for Floating tools only.
- The docked footprint is computed by the dock from the tool's view and remembered size, so the preview and the actual docking agree.
- Dragging a Floating window by its background is handled in the window itself, so it no longer depends on the platform move on Windows and macOS.
- Dropping onto an edge changes the tool's state through the same path as the menu, so the remembered edge and size are saved the same way.
