# Linux

PicView runs on x64 and arm64 Linux with glibc 2.38 or newer: Ubuntu 24.04, Debian 13, Fedora 39 and anything later.
It works on Wayland and on X11. It is tested on GNOME.

The `Release PicView Linux` workflow is started by hand, builds the x64 and arm64 packages of a release and uploads them
to the workflow run. The `Build PicView Linux` workflow runs for every push/PR to `dev`: it runs the tests, builds the
packages, installs both, starts the installed PicView on X11 and on Wayland, and uploads the packages as workflow artifacts:

| Artifact | Description |
| --- | --- |
| `picview_<version>_amd64.deb` / `picview_<version>_arm64.deb` | Debian package. Installs to `/opt/picview`, registers `picview` on `PATH`, a desktop entry and icons. |
| `PicView-v<version>-linux-x64.tar.gz` / `-linux-arm64.tar.gz` | Portable tarball. Extract it and run `./install.sh` to install for the current user (`~/.local` by default, or `PREFIX=...`). |
| `PicView-v<version>-linux-<platform>/` | The raw publish output, plus `install.sh`, the desktop entry template and icons. |

## Building locally

Requirements: .NET 11 SDK. Native AOT (the default) additionally needs a C toolchain and linker (`clang`,
`gcc`, `binutils`); building a `.deb` needs `dpkg-deb`.

```bash
bash Build/Build-Avalonia.Linux.sh --platform x64 --output Build/PicView-v6.0.0-linux-x64
```

This produces:

- `Build/PicView-v6.0.0-linux-x64/` – the publish output (including `install.sh`, `picview.desktop.in`, `icons/`)
- `Build/PicView-v6.0.0-linux-x64.tar.gz`
- `Build/picview_<version>_amd64.deb`

Options:

- `--platform x64|arm64` – target architecture (required)
- `--output <dir>` – output directory (required)
- `--version <version>` – version string (defaults to `VersionPrefix[-VersionSuffix]` from `src/Directory.Build.props`)
- `--no-aot` – publish without Native AOT (for hosts without a C toolchain; larger output)

Motion-photo playback uses the optional `picview-ffmpeg` library. Build it for the target with
`Build/Build-FFmpegNative.ps1 -Targets linux-x64`; it is picked up from `Build/ffmpeg-native/linux-<platform>/`
automatically. Without it, motion photos degrade to still images. The CI workflow builds and caches it.

The `.deb` names the libraries PicView opens in `Depends`. PicView opens them by name while it runs, so no tool finds them:
a new one has to be added to `Build/Build-Avalonia.Linux.sh` by hand. The needed glibc version is read from the built files.

## Installing

Debian package, for Ubuntu, Debian and their relatives:

```bash
sudo apt install ./picview_6.0.0_amd64.deb
```

Tarball, for every distribution, installed for the current user:

```bash
tar -xzf PicView-v6.0.0-linux-x64.tar.gz
./PicView-v6.0.0-linux-x64/install.sh
```

To update, install the newer package the same way; the settings stay. PicView does not update itself on Linux: **Check for
updates** opens https://picview.org/download when there is a newer version. To remove it, run `sudo apt remove picview`, or
`install.sh --uninstall` from the extracted folder.

PicView also runs from the extracted folder without installing. **File associations** needs an installed PicView, since
the desktop finds a program by its menu entry.

## Settings

The settings are in `~/.config/Ruben2776/PicView/Config` (under `$XDG_CONFIG_HOME` when it is set), or in the `Config`
folder next to the program when that was chosen in the settings.

## Wayland and X11

PicView uses Wayland when the desktop does. On a Wayland desktop, **Settings > Window > Window system** can make it use X11
instead, from the next start. Wayland does not let a program place its windows, know where they are, or keep them on top, so
there:

- **Keep window centered** is not offered, and windows open where the desktop puts them.
- With **Auto-fit window**, PicView asks the desktop to keep the window around its center as its size changes. GNOME
  does; KDE Plasma may keep the top left corner instead.
- **Stay on top of other windows** does nothing; the desktop's own window menu may offer it.
- The pointer is not moved along with the toolbar buttons when the window changes its size.

Where the desktop does not blur what is behind a window, PicView's windows get a solid background. The image window is
see-through only when **Settings > Appearance > Window background** is set to **Transparent**.

## Desktop integration

- Delete (move to the freedesktop.org trash, following `XDG_DATA_HOME`) and permanent delete.
- **Open with**: lists installed applications that declare the file's MIME type in their `.desktop` entry
  (found with `xdg-mime` and the XDG application directories) and launches them with the entry's `Exec`
  command. "Open with default app" uses `xdg-open`.
- **File properties**: asks the desktop's file manager to show the item's properties through the
  `org.freedesktop.FileManager1` D-Bus interface (Nautilus, Nemo, Caja, Dolphin, Thunar, PCManFM and others).
- **File associations**: chooses the types PicView opens by default, through `xdg-mime` and the user's `mimeapps.list`.
- **Set as wallpaper**: GNOME, Cinnamon, MATE (`gsettings`) and KDE Plasma take the chosen style (fill, fit, stretch,
  center, tile); Xfce, LXDE, LXQt and Deepin use their own. An edited or converted picture is kept in
  `~/.local/share/backgrounds`, so it is still there after a restart.
- **Set as lock screen**: GNOME, Cinnamon, MATE and Deepin where the desktop exposes it through
  `gsettings`; other desktops report unsupported.
- **Printing**: printers, the default printer and paper sizes are read from CUPS through `libcups.so.2`
  (PPD `PageSize` options), and jobs are submitted as PDF with `cupsPrintFile`. When `libcups` is missing
  the Print window still offers Save as PDF.
- **Cut** puts the file on the clipboard with the marks GNOME, Cinnamon, MATE, Xfce and KDE file managers read, so
  pasting there moves it.
- **Dragging a gallery item** to a file manager copies its file there. On X11 PicView draws the image at the pointer itself,
  which needs a compositor; without one only the cursor shows.
- **7z and cb7 archives** are extracted with a 7-Zip compatible command line tool found on `PATH` (`7zz`, `7z`
  or `7za`, for example from the `7zip` or `p7zip-full` package). Without one, these archives cannot be opened.
  Other archive formats are read in-app.
- **New and deleted pictures** show up while a folder is open. Linux limits how many folder watches a user's programs may
  have (`fs.inotify.max_user_instances`, often 128). When other programs have used them all, PicView still opens and
  browses, but shows such changes only after opening the folder again.
- **Shell thumbnails**: reads the thumbnails the desktop has already cached following the freedesktop.org
  thumbnail specification (`$XDG_CACHE_HOME/thumbnails`, validated against the file's URI and modification
  time). PicView does not generate cache entries itself; missing or stale ones fall back to the built-in decoders.

## Not on Linux

- Progress on the taskbar button.
- Following the file manager's sorting, as no Linux file manager tells it.
- Updating from inside PicView.
