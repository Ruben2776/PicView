# A Docked Tool Window Tears Off by Dragging Its Drag Handle

A **Docked** Tool Window has a **Drag Handle**: a 12 px strip across the top of the tool at every edge, with grip dots that are always visible. Dragging the handle more than 20 px from the press tears the tool off into a **Floating** Tool Window under the pointer. The same gesture then continues as a Floating drag, so **Dock Zones** and the **Dock Preview** from ADR-0055 apply to it.

The handle's room is added to the tool. A top or bottom tool takes 12 px more height, while its remembered size stays without the handle. A left or right tool gives up 12 px of its height to the strip, since that height belongs to the window. Dropping the tool back on the edge it came from redocks it, so that edge is free again once the tool has torn off. Where the platform places a Floating window itself, the handle is shown. On Wayland it is hidden, since a drag there cannot tear off.

## Considered Options

- **Drag from anywhere on a Docked tool.** Simpler to find, but it competes with the tool's controls and text boxes.
- **Show the handle only on hover.** Cleaner, but the gesture would not be discoverable without hovering.
- **Overlay the handle on the tool's content.** Takes no room, but it can cover controls near the top.
- **Show an inert handle on Wayland.** Keeps the layout the same on every platform, but it promises a gesture that does not work there.

## Consequences

- ADR-0054 holds for a tool that is not being dragged: a Docked tool stays docked until it is torn off by its handle or closed.
- ADR-0055's rule that a taken edge is refused still applies, but the tool's own edge is free after a tear-off, so it can redock there.
- The handle's room is part of the tool's docked extent, so the Reserved Space and the Dock Preview of a top or bottom tool include it.
- Undocking from the menu is unchanged.
