# The Interface Follows the Direction of PicView's Language, the Image Does Not

In Hebrew, Arabic and Persian the interface is laid out from right to left. The direction is that of the language chosen in PicView, not the system's: `TranslationManager.IsRightToLeft` is set with the loaded language, and `InterfaceDirection` keeps it in one application resource, `InterfaceFlowDirection`. The themes of `Window`, `ContextMenu`, `ToolTip`, `FlyoutPresenter` and `MenuFlyoutPresenter` read it, so a language change turns the open windows too. App Start applies the stored language's direction before the first window is made, since the language itself loads later on another thread. In a left to right language the resource is never set.

What names a side of the screen stays where it is. `NavigableView` is left to right, and with it the image, the gallery, the compare bar, the zoom preview and the click arrows over the image, so Next is at the right as the Right arrow key is. Only its hover bar, a toolbar, follows the interface. `CropControl`, the clock and the parts of a date are left to right. `ToolWindowDock` is too, since Docked Left and Docked Right name real sides. The content and the tools in it follow the interface. The window buttons of macOS stay at the left, also those shown while the interface is hidden, so its title bars and the previews of them hold those apart from the rest.

Avalonia mirrors every shape and no image or text, which decides the rest by accident unless it is said:

- An icon that points where its button goes says so: `IsIconDirectional` on `IconButton` and `TextIconButton`, the class `directional` on a menu item's image. It is mirrored. Any other icon looks the same in every language, as a turning arrow or a logo must. A `PathIcon` does so by itself; a plain `Path` that is not in a menu item has the class `notMirrored`, unless it looks like its own mirror image.
- A text's own padding stays where it is. A text with uneven sides uses a margin, or the class `windowTitle` for a title with a background.
- A value that is not a sentence is left to right: a file or folder name, a path, a size, a coordinate, a signed number. Otherwise its digits and signs change places: "001.jpg" reads "jpg.001", "1.5 MB" reads "MB 1.5" and "-50" reads "50-". A text of its own sets `FlowDirection="LeftToRight"`, with `HorizontalAlignment="Left"` where it should still start at the right, and a button that shows one has the class `leftToRightText`. Inside a sentence, such as a title or a message, the name goes through `LeftToRightText.Isolate`, which puts invisible marks around it, and a mark comes before the size. A number with a translated unit, as the megapixels, already reads as the language does and is left alone.
- The resize grip is at the other corner, and resizes that corner (class `resizeGrip`).

## Considered Options

- **Follow the system's direction.** PicView's language is chosen apart from it, so Hebrew text would sit in a left to right window, or the other way around.
- **Mirror everything.** The simplest, but it mirrors the drawing coordinates of crop, zoom, compare and docking too, and puts Next at the left while the Right arrow key still goes there.
- **Set the direction on each window in code.** Menus and tooltips have their own windows and would each need it, and a new window would be forgotten.

## Consequences

- A new button whose icon points to the next or previous item needs `IsIconDirectional`, for a toolbar button in its catalog entry. A test compares the toolbar buttons and the menus with a list, and another finds the icons of the main views that are mirrored but should not be.
- A new control that places things by screen coordinates under a mirrored parent sets `FlowDirection="LeftToRight"` on itself.
- A new text that shows such a value needs the same, which no test can notice by itself. `RightToLeftValueTests` has the ones there are.
- A picture taken of a part of the interface lacks the mirroring of what it is in. `DraggableTabControl.CaptureVisual` adds it for a dragged tab.
- The Next and Previous buttons of the toolbars change sides in these languages, while the arrow keys and the click arrows do not.
- A wrapped line of right to left text keeps the space it wraps at, which could cut off its first letter, so wrapped texts are not clipped in these languages.
- A font with the letters of these languages is taller than the app's own, so a control with text gets a `MinHeight` rather than a `Height`.
- Checked by headless tests and rendered views, those in Persian also by its translator. The app itself has not yet been run in these languages on any platform.
