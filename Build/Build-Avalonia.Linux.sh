#!/usr/bin/env bash
# Builds and packages PicView for Linux.
#
#   ./Build-Avalonia.Linux.sh --platform x64   --output Build/PicView-v5.3.1-linux-x64
#   ./Build-Avalonia.Linux.sh --platform arm64 --output Build/PicView-v5.3.1-linux-arm64
#
# Output:
#   <output>/                                  publish output + install.sh + desktop template + icons
#   <output>.tar.gz                            portable archive (extract, then run ./install.sh)
#   <parent of output>/picview_<ver>_<arch>.deb   Debian package (when dpkg-deb is available)
#
# Options:
#   --platform x64|arm64   Target architecture (required)
#   --output <dir>         Directory to populate (required)
#   --version <version>    Version used for the .deb; defaults to src/Directory.Build.props
#   --no-aot               Publish without Native AOT (for hosts without a C toolchain/linker)
set -euo pipefail
# What is made here gets installed for every user of a system, whatever the builder lets others write
umask 022

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
LINUX_DIR="$SCRIPT_DIR/linux"
PROJECT="$REPO_ROOT/src/PicView.Avalonia.Linux/PicView.Avalonia.Linux.csproj"
CORE_PROJECT="$REPO_ROOT/src/PicView.Core/PicView.Core.csproj"
VERSION_PROPS="$REPO_ROOT/src/Directory.Build.props"

PLATFORM=""
OUTPUT=""
VERSION=""
NO_AOT=false

usage() {
    sed -n '2,16p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
}

while [ $# -gt 0 ]; do
    case "$1" in
        --platform) PLATFORM="${2:-}"; shift 2 ;;
        --output) OUTPUT="${2:-}"; shift 2 ;;
        --version) VERSION="${2:-}"; shift 2 ;;
        --no-aot) NO_AOT=true; shift ;;
        -h|--help) usage; exit 0 ;;
        *) echo "error: unknown argument: $1" >&2; usage >&2; exit 2 ;;
    esac
done

if [ -z "$PLATFORM" ] || [ -z "$OUTPUT" ]; then
    echo "error: --platform and --output are required" >&2
    usage >&2
    exit 2
fi

case "$PLATFORM" in
    x64)
        DEB_ARCH="amd64"
        MAGICK_PACKAGE="Magick.NET-Q8-x64"
        ;;
    arm64)
        DEB_ARCH="arm64"
        MAGICK_PACKAGE="Magick.NET-Q8-arm64"
        ;;
    *)
        echo "error: unsupported platform '$PLATFORM' (expected x64 or arm64)" >&2
        exit 2
        ;;
esac

if ! command -v dotnet >/dev/null 2>&1; then
    echo "error: dotnet SDK not found on PATH (requires .NET 11 SDK)" >&2
    exit 1
fi

# Version: explicit --version, otherwise VersionPrefix[-VersionSuffix] from Directory.Build.props
if [ -z "$VERSION" ]; then
    version_prefix="$(sed -n 's/.*<VersionPrefix>\(.*\)<\/VersionPrefix>.*/\1/p' "$VERSION_PROPS" | head -1 | tr -d '\r')"
    version_suffix="$(sed -n 's/.*<VersionSuffix>\(.*\)<\/VersionSuffix>.*/\1/p' "$VERSION_PROPS" | head -1 | tr -d '\r')"
    if [ -n "$version_suffix" ]; then
        VERSION="$version_prefix-$version_suffix"
    else
        VERSION="$version_prefix"
    fi
fi
if [ -z "$VERSION" ]; then
    echo "error: could not determine version from $VERSION_PROPS; pass --version" >&2
    exit 1
fi

# Debian versions use '~' for pre-releases, e.g. 5.3.1~development-build sorts before 5.3.1
DEB_VERSION="${VERSION/-/\~}"

# Resolve output to an absolute path so tar/dpkg-deb work regardless of the caller's cwd
OUTPUT="${OUTPUT%/}"
mkdir -p "$(dirname "$OUTPUT")"
OUTPUT_DIR="$(cd "$(dirname "$OUTPUT")" && pwd)/$(basename "$OUTPUT")"
OUTPUT_PARENT="$(dirname "$OUTPUT_DIR")"
TARBALL="${OUTPUT_DIR}.tar.gz"
DEB_PATH="$OUTPUT_PARENT/picview_${DEB_VERSION}_${DEB_ARCH}.deb"

# Keep picview-ffmpeg optional; motion photos degrade to still images without it
FFMPEG_LIB="$SCRIPT_DIR/ffmpeg-native/linux-$PLATFORM/libpicviewffmpeg.so"
if [ ! -f "$FFMPEG_LIB" ]; then
    echo "note: $FFMPEG_LIB not found; packaging without motion-photo FFmpeg library"
fi

# PicView.Core references a platform-specific Magick.NET package; switch it for arm64
# (same as the macOS build script) and restore the file however this script exits.
CORE_BACKUP=""
cleanup() {
    if [ -n "$CORE_BACKUP" ] && [ -f "$CORE_BACKUP" ]; then
        cp "$CORE_BACKUP" "$CORE_PROJECT"
        rm -f "$CORE_BACKUP"
    fi
}
trap cleanup EXIT
if [ "$PLATFORM" = "arm64" ]; then
    CORE_BACKUP="$(mktemp)"
    cp "$CORE_PROJECT" "$CORE_BACKUP"
    sed -i "s|Include=\"Magick.NET-Q8-x64\"|Include=\"$MAGICK_PACKAGE\"|" "$CORE_PROJECT"
    if ! grep -q "Include=\"$MAGICK_PACKAGE\"" "$CORE_PROJECT"; then
        echo "error: could not switch Magick.NET package to $MAGICK_PACKAGE in $CORE_PROJECT" >&2
        exit 1
    fi
fi

echo "==> Publishing PicView $VERSION for linux-$PLATFORM"
rm -rf "$OUTPUT_DIR"
publish_args=(
    publish "$PROJECT"
    --configuration Release
    --runtime "linux-$PLATFORM"
    --self-contained true
    "-p:Platform=$PLATFORM"
    --output "$OUTPUT_DIR"
)
if [ "$NO_AOT" = true ]; then
    publish_args+=("-p:PublishAot=false")
fi
dotnet "${publish_args[@]}"

if [ ! -x "$OUTPUT_DIR/PicView" ]; then
    echo "error: publish did not produce $OUTPUT_DIR/PicView" >&2
    exit 1
fi

# Debug symbols are not needed in the distributed packages
find "$OUTPUT_DIR" -type f -name '*.pdb' -delete

cp "$LINUX_DIR/install.sh" "$OUTPUT_DIR/install.sh"
cp "$LINUX_DIR/picview.desktop.in" "$OUTPUT_DIR/picview.desktop.in"
cp -R "$LINUX_DIR/icons" "$OUTPUT_DIR/icons"
chmod +x "$OUTPUT_DIR/PicView" "$OUTPUT_DIR/install.sh"
chmod -R u+rwX,go+rX,go-w "$OUTPUT_DIR"

# Sanity check: generated desktop entry must be valid
if command -v desktop-file-validate >/dev/null 2>&1; then
    check_dir="$(mktemp -d)"
    sed -e "s|@EXEC@|/opt/picview/PicView|g" -e "s|@ICON@|picview|g" \
        "$LINUX_DIR/picview.desktop.in" > "$check_dir/picview.desktop"
    desktop-file-validate "$check_dir/picview.desktop"
    rm -rf "$check_dir"
fi

echo "==> Creating ${TARBALL}"
rm -f "$TARBALL"
tar -C "$OUTPUT_PARENT" -czf "$TARBALL" "$(basename "$OUTPUT_DIR")"

if command -v dpkg-deb >/dev/null 2>&1; then
    echo "==> Creating ${DEB_PATH}"
    deb_root="$(mktemp -d)"
    chmod 0755 "$deb_root"
    mkdir -p "$deb_root/opt/picview" "$deb_root/usr/bin" \
        "$deb_root/usr/share/applications" "$deb_root/DEBIAN"

    # Application files (portable-install helpers are not part of the system package)
    tar -C "$OUTPUT_DIR" \
        --exclude=install.sh --exclude=picview.desktop.in --exclude=icons \
        -cf - . | tar -C "$deb_root/opt/picview" -xf -
    ln -s /opt/picview/PicView "$deb_root/usr/bin/picview"

    sed -e "s|@EXEC@|/opt/picview/PicView|g" -e "s|@ICON@|picview|g" \
        "$LINUX_DIR/picview.desktop.in" > "$deb_root/usr/share/applications/picview.desktop"
    chmod 644 "$deb_root/usr/share/applications/picview.desktop"

    for icon in "$LINUX_DIR"/icons/hicolor/*/apps/picview.png; do
        [ -f "$icon" ] || continue
        size="$(basename "$(dirname "$(dirname "$icon")")")"
        mkdir -p "$deb_root/usr/share/icons/hicolor/$size/apps"
        cp "$icon" "$deb_root/usr/share/icons/hicolor/$size/apps/picview.png"
    done

    # The libraries PicView opens by name, which no tool can read from it, so a new one has to be added by hand. ICU has
    # its version in its name: these are the releases from Ubuntu 24.04 on, and the next ones.
    depends="libdbus-1-3, libegl1, libfontconfig1, libgl1, libice6"
    depends="$depends, libicu80 | libicu79 | libicu78 | libicu77 | libicu76 | libicu75 | libicu74"
    depends="$depends, libsm6, libssl3t64 | libssl3, libwayland-client0, libwayland-cursor0, libwayland-egl1, libx11-6"
    depends="$depends, libxcursor1, libxext6, libxfixes3, libxi6, libxkbcommon0, libxrandr2"
    # The oldest glibc the program and its libraries work with
    glibc="$(find "$deb_root/opt/picview" -type f \( -name PicView -o -name '*.so' \) \
        -exec grep -aoh 'GLIBC_2\.[0-9]*' {} + | sort -uV | tail -1 | sed 's/GLIBC_//')"
    if [ -z "$glibc" ]; then
        echo "error: could not read the needed glibc version from $OUTPUT_DIR" >&2
        exit 1
    fi

    installed_size="$(du -sk "$deb_root" | cut -f1)"
    cat > "$deb_root/DEBIAN/control" <<EOF
Package: picview
Version: $DEB_VERSION
Section: graphics
Priority: optional
Architecture: $DEB_ARCH
Maintainer: Ruben Hyldgaard Negendahl <ruben2776@users.noreply.github.com>
Installed-Size: $installed_size
Depends: libc6 (>= $glibc), $depends
Recommends: 7zip | p7zip-full, libcups2t64 | libcups2, xdg-utils
Homepage: https://github.com/Ruben2776/PicView
Description: Fast, free and customizable picture viewer
 PicView is a fast, free and fully customizable picture viewer supporting
 virtually all image file types, including (animated) WEBP, GIF, SVG, AVIF,
 HEIC, PSD and archives such as CBZ and CBR.
EOF

    cat > "$deb_root/DEBIAN/postinst" <<'EOF'
#!/bin/sh
set -e
if [ "$1" = "configure" ]; then
    if command -v update-desktop-database >/dev/null 2>&1; then
        update-desktop-database -q /usr/share/applications || true
    fi
    if command -v gtk-update-icon-cache >/dev/null 2>&1; then
        gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || true
    fi
fi
exit 0
EOF
    cat > "$deb_root/DEBIAN/postrm" <<'EOF'
#!/bin/sh
set -e
if [ "$1" = "remove" ] || [ "$1" = "purge" ]; then
    if command -v update-desktop-database >/dev/null 2>&1; then
        update-desktop-database -q /usr/share/applications || true
    fi
    if command -v gtk-update-icon-cache >/dev/null 2>&1; then
        gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || true
    fi
fi
exit 0
EOF
    chmod 0755 "$deb_root/DEBIAN/postinst" "$deb_root/DEBIAN/postrm"

    if dpkg-deb --help 2>&1 | grep -q -- '--root-owner-group'; then
        dpkg-deb --root-owner-group --build "$deb_root" "$DEB_PATH" >/dev/null
    else
        dpkg-deb --build "$deb_root" "$DEB_PATH" >/dev/null
    fi
    rm -rf "$deb_root"
else
    echo "note: dpkg-deb not found; skipping .deb package"
fi

echo "==> Done"
echo "    $OUTPUT_DIR"
echo "    $TARBALL"
if [ -f "$DEB_PATH" ]; then
    echo "    $DEB_PATH"
fi