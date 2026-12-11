# PicView — with a 360° panorama viewer

[PicView](https://github.com/Ruben2776/PicView) is a fast, keyboard-driven image viewer for Windows, Linux and macOS,
written in C# with Avalonia. This fork keeps the viewer as it is and adds one thing: **spherical 360° panoramas can be
looked around inside**, instead of being shown as a flat, stretched strip.

> Built on Avalonia 12.2.1 / .NET 11. The panorama work is isolated in `PicView.Core/Panorama` (detection, geometry,
> projection) and `PicView.Avalonia/Panorama` (control, image loading, manager), so nothing else in the viewer changed
> behaviour. The reasoning behind the design is in
> [`docs/adr/0056-a-panorama-is-drawn-as-a-sphere-under-the-image.md`](docs/adr/0056-a-panorama-is-drawn-as-a-sphere-under-the-image.md).

## What it does

- Draws an equirectangular photo as a sphere you stand inside: straight lines stay straight, the horizon stays level,
  and the left and right edges join up seamlessly.
- Remembers where the camera was pointing when the file records it, so the sphere opens towards the original heading
  instead of always facing forward.
- Understands cropped panoramas. A photo that GPano metadata says was cut out of a larger sphere is mapped where it
  belongs, and the part that was cut away stays black rather than being smeared across the view.
- Keeps the sphere usable while it loads: the first frames are drawn at half resolution so dragging stays responsive,
  then sharpen once the view stops.

## Opening a panorama

Panoramas are recognised two ways, in this order:

1. **Metadata.** Google's GPano XMP packet (`UsePanoramaViewer`, `ProjectionType=equirectangular`, …), which phone
   cameras, 360 cameras and stitchers write.
2. **Shape.** A photo that is 2:1 and at least 1500 px wide, which is what an equirectangular panorama always is.
   Files that declare a different projection (cylindrical, cubemap) are left to the flat viewer.

With the setting below on — it is on by default — such a photo opens as a sphere by itself, as soon as you navigate to
it. Nothing has to be pressed.

**Settings → Image → “Open 2:1 photos as panoramas automatically”** turns that off. With it off, panoramas open flat
like any other picture and can be opened by hand with the `P` key or the panorama entry in the menu.

Closing the sphere (`Esc` or *Exit panorama*) is remembered for the picture you closed it on, so it stays flat while you
keep looking at it; navigate to another picture and the decision starts again.

## Controls

| Action | Input |
| --- | --- |
| Look around | Drag with the left mouse button |
| Turn in 10° steps | `←` `→`, and `↑` `↓` to tilt |
| Zoom in / out (narrow / widen the field of view) | Mouse wheel, or the slider in the toolbar |
| Start / stop the slow drift around the sphere | `Space`, or *Auto rotate* in the toolbar |
| Look straight ahead again | *Reset view* in the toolbar |
| Leave the sphere | `Esc`, *Exit panorama* in the toolbar, or `P` |
| Open / close a panorama by hand | `P` |

The toolbar shows the heading and the vertical field of view as you move (`yaw° · fov°`), and the field of view can be
set anywhere between 15° and 100°.

While the sphere is open it takes the arrow keys, `Space` and `Esc`, so they turn the view instead of navigating
between files; the rest of the viewer's shortcuts still work. Wheel zoom, pinch and panning of the flat picture are
suspended, because the sphere covers them.

## Supported files

Any format the viewer already decodes through Magick.NET — JPEG, PNG, WebP, TIFF, AVIF, HEIC and the rest. EXIF
orientation is applied first, so a panorama that a phone saved rotated is still mapped correctly. Images wider than
4096 px are downscaled for the sphere to keep memory and per-frame cost sane; the flat viewer is unaffected.

## Building and testing

The repository needs the .NET 11 SDK (`global.json` pins it) and, for the release build, the MSVC linker.

```powershell
# build
dotnet build src/PicView.slnx -c Debug

# the panorama tests only
dotnet test src/PicView.Tests/PicView.Tests.csproj -c Debug -- --filter-class "*Panorama*"
```

A portable Windows build, without the native-AOT step (no MSVC needed):

```powershell
dotnet publish src/PicView.Avalonia.Win32/PicView.Avalonia.Win32.csproj `
  -r win-x64 --self-contained true -c Release -o out `
  -p:PublishAot=false -p:PublishTrimmed=false -p:PublishReadyToRun=false
```

## Licence

Unchanged from upstream PicView; see [`LICENSE.txt`](LICENSE.txt).