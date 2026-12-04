# A Panorama Is Drawn as a Sphere Under the Image

A 360 photo is an equirectangular image: the whole sphere flattened into a 2:1 picture, so a flat viewer shows it stretched past the point of reading. **PicView** therefore opens one as a sphere the view is turned inside of. Drag turns it, the wheel widens or narrows the view, Space starts a slow drift, the arrow keys step it and Escape closes it, all of which the **Input Mode** `Panorama` claims, so none of it reaches the picture's own Actions while it is up.

The sphere is not a second viewer: `PanoramaView` is an overlay inside `ImageViewer`, above the flat picture, and the picture's zoom and pan are disabled while it is shown. `PanoramaManager` is the only thing that opens and closes it, from `Actions.Panorama` and from the menu button, and `ImageViewer.UpdatePanorama` closes it when the tab shows another image, so the sphere never outlives the image it belongs to.

## Considered Options

- **A separate `TabViewKind` and view for the sphere**, as the crop has. It would need its own navigation, gallery, title and history wiring for something that is a way of looking at the same image, not a different image, and switching tabs would lose which way the view was turned.
- **A WebView running a JavaScript panorama viewer**, which is what most desktop viewers do. It would add a browser engine, HTTP or file-URL handling and a JavaScript build to a project that is AOT-published, for a projection that is thirty lines of arithmetic.
- **Rotating the flat image while keeping it flat** (a perspective warp of the picture), which is what a "perspective correction" tool does. It cannot show what is behind the viewer, so turning past the edge of the picture would stop, and the poles would still smear.

## Consequences

- `PanoramaRenderer` (Core) is a pure `byte[]` in, `byte[]` out projection over `Parallel.For`, so it is testable without a window and AOT-safe: no `unsafe`, no reflection. Core keeps the geometry (`PanoramaGeometry`) and the detection (`PanoramaDetector`); the Avalonia project only reads the file into BGRA (`PanoramaImageSource`) and blits the frame (`PanoramaControl`).
- Detection reads the `GPano` XMP packet first, and falls back to the 2:1 shape that every stitched panorama has, since only some cameras and editors write the metadata. A packet that declares another projection — cylindrical, cubemap — is left to the flat viewer whatever its shape.
- Images wider than 4096 pixels are scaled down on load, so a 12000 pixel phone panorama does not need 90 MB and a redraw stays in the few milliseconds a drag needs. The frame is drawn at half resolution while the view moves and sharpened once it stands still.
- `ActionRule.CanPanorama` makes the button and the Keybind unavailable for anything that is not a still panorama, and `Actions.Panorama` is a Keybind of the ordinary layer, defaulting to `P`. Keybindings files from before it existed gain that default through `Keymap.WithPanoramaKeybind`, as earlier Actions did (ADR-0004), leaving a key the user rebound alone.
- The Input Mode ranks above the gallery's own modes but below `Crop` and the dialogs, so cropping a panorama still works and a dialog still keeps the keys it edits with.