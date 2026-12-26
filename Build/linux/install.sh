#!/bin/sh
# Installs PicView for the current user from an extracted release tarball.
#
#   ./install.sh              install (defaults to ~/.local, override with PREFIX=...)
#   ./install.sh --uninstall  remove a previous user install
#
# Installs into:
#   $PREFIX/share/picview/          application files
#   $PREFIX/bin/picview             launcher symlink
#   $PREFIX/share/applications/     desktop entry (menu + file manager "Open With")
#   $PREFIX/share/icons/hicolor/    application icons
set -eu

PREFIX="${PREFIX:-$HOME/.local}"
APP_DIR="$PREFIX/share/picview"
BIN_DIR="$PREFIX/bin"
APPLICATIONS_DIR="$PREFIX/share/applications"
DESKTOP_FILE="$APPLICATIONS_DIR/picview.desktop"
SELF_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)

uninstall() {
    rm -rf "$APP_DIR"
    rm -f "$BIN_DIR/picview" "$DESKTOP_FILE"
    find "$PREFIX/share/icons/hicolor" -type f -path '*/apps/picview.png' -delete 2>/dev/null || true
    refresh_caches
    echo "PicView removed from $PREFIX"
}

refresh_caches() {
    if command -v update-desktop-database >/dev/null 2>&1; then
        update-desktop-database -q "$APPLICATIONS_DIR" 2>/dev/null || true
    fi
    if command -v gtk-update-icon-cache >/dev/null 2>&1; then
        gtk-update-icon-cache -q -t -f "$PREFIX/share/icons/hicolor" 2>/dev/null || true
    fi
}

if [ "${1:-}" = "--uninstall" ]; then
    uninstall
    exit 0
fi

if [ ! -x "$SELF_DIR/PicView" ]; then
    echo "error: run install.sh from the extracted PicView directory (PicView executable not found next to it)" >&2
    exit 1
fi

# Replace any previous install so stale libraries from an older version are not left behind
rm -rf "$APP_DIR"
mkdir -p "$APP_DIR" "$BIN_DIR" "$APPLICATIONS_DIR"

for item in "$SELF_DIR"/*; do
    name=$(basename "$item")
    case "$name" in
        install.sh|icons|picview.desktop.in) continue ;;
    esac
    cp -a "$item" "$APP_DIR/"
done

for icon in "$SELF_DIR"/icons/hicolor/*/apps/picview.png; do
    [ -f "$icon" ] || continue
    size=$(basename "$(dirname "$(dirname "$icon")")")
    mkdir -p "$PREFIX/share/icons/hicolor/$size/apps"
    cp -f "$icon" "$PREFIX/share/icons/hicolor/$size/apps/picview.png"
done

sed -e "s|@EXEC@|$APP_DIR/PicView|g" -e "s|@ICON@|picview|g" \
    "$SELF_DIR/picview.desktop.in" > "$DESKTOP_FILE"
chmod 644 "$DESKTOP_FILE"

ln -sfn "$APP_DIR/PicView" "$BIN_DIR/picview"

refresh_caches
echo "PicView installed to $APP_DIR"
echo "Launch it from the application menu, or run: $BIN_DIR/picview <image>"