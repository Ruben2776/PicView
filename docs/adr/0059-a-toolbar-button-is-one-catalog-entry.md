# A Toolbar Button Is One Catalog Entry

Each button the bottom bar can show is described once, in one Core table, and everything else is built from it. `ToolbarButtonCatalog` (`PicView.Core/Config`) holds the 48 `ToolbarButtonEntry`s in the order the picker lists them. An entry has its id, its label and its right-click menu; an ordinary one also has its Action and its icon, and states only where it differs from the common size, tooltip or behavior. One control, `ToolbarButton`, draws the 45 ordinary entries, in place of a `.axaml` and code-behind pair each. Zoom, Divider and One to One say that they bring their own control. `ToolbarButtonFactory` makes the button for an id and marks it with its entry, so the bar, the picker and the overflow menu read a button's entry instead of switching on its class. The drag ghost is made by the factory too. An id the catalog does not know still gives no button.

Two things are looked up instead of written down, so they cannot disagree with the entry. Whether a button is enabled comes from its Action through `ActionRules.RuleOf` (ADR-0054), with the toolbar's one rule of its own: a button that navigates is also enabled under the expanded gallery. There Previous, Next and their small versions move the selection, and First, Last and the ±10 and ±100 buttons show another file. `ToolbarButtonEntry.IsEnabled` answers it once, and `WatchEnabled` follows it across tab switches, which is what `ToolbarButton` subscribes to. The background shade comes from the menu. An overflow item takes its enabled state from its button as the menu opens; while the toolbar is edited, its Remove items stay enabled.

This answers ADR-0054's rejected attached property per item, which would have named the Action in a third place, with no compiled check of the name it binds. Here the Action is named once, the button's `CommandParameter` and its rule are both taken from it, and there is no bound name to check.

The Google Maps and Bing Maps buttons now run two Hidden Actions of their own, `OpenInGoogleMaps` and `OpenInBingMaps`, with the rule `HasFile`. Whether a photo has a location is known only by reading the file, so the disk is read on a click, never for availability. `MapActions` reads the Shown File's Exif profile off the UI thread with `MetadataReader.ReadExifProfile` (ADR-0055), drops the result if the window has closed or shows another file by then, and opens the map or says that the image has no location. It makes the `ExifViewModel` when Image Information has not, so closing a Main Window disposes it too. These two buttons do not repeat while held.

## Considered Options

- **One XAML file with every button.** The compiler would check the icon names, but Core cannot read it, so the ids would need a second list, and the picker and the overflow menu would have a harder time getting their labels.
- **Keep the button files and merge only the three switches** that made a button, labeled it and read its id. The smallest change, but a new button would still need its two files, its id and its registration.

## Consequences

- A new ordinary button is one entry: no new file, id constant, switch arm or project entry. An Action, a text or an icon it needs and PicView does not have is added as anywhere else.
- An id is saved in users' layouts, so it never changes once released. `ToolbarButtonCatalogTests` lists the 48 ids that must stay.
- Icons are named by text, which the compiler does not check. Tests fail on an entry whose icon is not found, whose Action does not exist or whose id is used twice.
- `ToolbarButtonIds` keeps constants only for the ids that code or tests name, and its `All` is the catalog's ids.
- Amends ADR-0054: ordinary toolbar buttons take their answer from `ToolbarButtonEntry.IsEnabled`, not from a binding, and `ToolbarButtonTests` checks them, since the contract test reads only XAML. One to One and the items in Zoom's own control stay in XAML.
