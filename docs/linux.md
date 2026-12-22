# Linux

Linux support is a preview and mostly untested. The `Release PicView Linux (preview)` workflow is started by hand,
builds the x64 and arm64 release tarballs and uploads them to the workflow run.

The `Build PicView Linux` workflow builds packages for every push/PR to `dev` and uploads them as workflow artifacts:

| Artifact | Description |
| --- | --- |
| `picview_<version>_amd64.deb` / `picview_<version>_arm64.deb` | Debian package. Installs to `/opt/picview`, registers `picview` on `PATH`, a desktop entry and icons. |
| `PicView-v<version>-linux-x64.tar.gz` / `-linux-arm64.tar.gz` | Portable tarball. Extract it and run `./install.sh` to install for the current user (`~/.local` by default, or `PREFIX=...`). |
| `PicView-v<version>-linux-<platform>/` | The raw publish output, plus `install.sh`, the desktop entry template and icons. |

## Building locally

Requirements: .NET 11 SDK. Native AOT (the default) additionally needs a C toolchain and linker (`clang`,
`gcc`, `binutils`); building a `.deb` needs `dpkg-deb`.

```bash
bash Build/Build-Avalonia.Linux.sh --platform x64 --output Build/PicView-v5.3.1-linux-x64
```

This produces:

- `Build/PicView-v5.3.1-linux-x64/` – the publish output (including `install.sh`, `picview.desktop.in`, `icons/`)
- `Build/PicView-v5.3.1-linux-x64.tar.gz`
- `Build/picview_<version>_amd64.deb`

Options:

- `--platform x64|arm64` – target architecture (required)
- `--output <dir>` – output directory (required)
- `--version <version>` – version string (defaults to `VersionPrefix[-VersionSuffix]` from `src/Directory.Build.props`)
- `--no-aot` – publish without Native AOT (for hosts without a C toolchain; larger output)

Motion-photo playback uses the optional `picview-ffmpeg` library. Build it for the target with
`Build/Build-FFmpegNative.ps1 -Targets linux-x64`; it is picked up from `Build/ffmpeg-native/linux-<platform>/`
automatically. Without it, motion photos degrade to still images. The CI workflow builds and caches it.

## Installing

Debian package:

```bash
sudo apt install ./picview_5.3.1~development-build_amd64.deb
```

Portable tarball:

```bash
tar -xzf PicView-v5.3.1-development-build-linux-x64.tar.gz
./PicView-v5.3.1-development-build-linux-x64/install.sh
# remove with:
# ./PicView-v5.3.1-development-build-linux-x64/install.sh --uninstall
```

## Status and known limitations

- Verified on X11 (including under Xvfb); Wayland has not been tested yet.
- In-app updating is not implemented on Linux yet. When a newer version is found, Check for updates opens
  https://picview.org/download instead.
- Desktop integration implemented on Linux:
  - Delete (move to the freedesktop.org trash, following `XDG_DATA_HOME`) and permanent delete.
  - **Open with**: lists installed applications that declare the file's MIME type in their `.desktop` entry
    (found with `xdg-mime` and the XDG application directories) and launches them with the entry's `Exec`
    command. "Open with default app" uses `xdg-open`.
  - **File properties**: asks the desktop's file manager to show the item's properties through the
    `org.freedesktop.FileManager1` D-Bus interface (Nautilus, Nemo, Caja, Dolphin, Thunar, PCManFM and others).
  - **Set as wallpaper**: GNOME-based desktops (`gsettings`), KDE Plasma, Xfce, LXDE/LXQt and Deepin.
  - **Set as lock screen**: GNOME, Cinnamon, MATE and Deepin where the desktop exposes it through
    `gsettings`; other desktops report unsupported.
  - **Printing**: printers, the default printer and paper sizes are read from CUPS through `libcups.so.2`
    (PPD `PageSize` options), and jobs are submitted as PDF with `cupsPrintFile`. When `libcups` is missing
    the Print window still offers Save as PDF.
  - **Cut** falls back to copying the file, matching macOS. Moving the pointer uses X11 `XWarpPointer`
    and is a no-op on pure Wayland sessions.
- **7z and cb7 archives** are extracted with a 7-Zip compatible command line tool found on `PATH` (`7zz`, `7z`
  or `7za`, for example from the `7zip` or `p7zip-full` package). Without one, these archives cannot be opened.
  Other archive formats are read in-app.
  - **Shell thumbnails**: reads the thumbnails the desktop has already cached following the freedesktop.org
    thumbnail specification (`$XDG_CACHE_HOME/thumbnails`, validated against the file's URI and modification
    time). PicView does not generate cache entries itself; missing or stale ones fall back to the built-in decoders.
  - **File associations**: registers or removes PicView as the default handler for an extension by updating
    the `MimeType` list of a user-level `picview.desktop` entry (copied from the installed entry when there
    is one) and the user's `mimeapps.list` (`Default Applications` and `Added Associations`), following the
    freedesktop.org desktop entry and MIME applications associations specifications.
- Still stubbed on Linux: taskbar progress.
