#!/bin/sh
# Checks that installing twice and uninstalling keep the user's settings.
#
#   ./test-install.sh <package folder>   the folder a release tarball extracts to
#
# Works on a copy in a temporary home, so nothing outside of it changes.
set -eu

PACKAGE=$(CDPATH= cd -- "${1:?usage: test-install.sh <package folder>}" && pwd)
ROOT=$(mktemp -d)
trap 'rm -rf "$ROOT"' EXIT

export HOME="$ROOT/a home"
unset PREFIX XDG_CONFIG_HOME
mkdir -p "$HOME"
cp -a "$PACKAGE" "$ROOT/package"
INSTALL="$ROOT/package/install.sh"
APP="$HOME/.local/share/picview"

fail() {
    echo "FAILED: $1" >&2
    exit 1
}

holds() {
    [ "$(cat "$2" 2>/dev/null)" = "$1" ] || fail "$2 does not hold $1"
}

"$INSTALL" >/dev/null
[ -x "$APP/PicView" ] || fail "PicView is not installed"
[ "$(readlink "$HOME/.local/bin/picview")" = "$APP/PicView" ] || fail "the launcher does not lead to PicView"
grep -qF "Exec=\"$APP/PicView\" %F" "$HOME/.local/share/applications/picview.desktop" || fail "the menu entry does not start PicView"
if command -v desktop-file-validate >/dev/null 2>&1; then
    desktop-file-validate "$HOME/.local/share/applications/picview.desktop" || fail "the menu entry is not valid"
fi

# What an older version leaves behind
mkdir -p "$APP/Config/Languages"
echo mine > "$APP/Config/UserSettings.json"
echo keys > "$APP/Config/keybindings.json"
echo old > "$APP/Config/Languages/old.json"
echo old > "$APP/libold.so"
# The same settings, made by trying PicView in the extracted folder first
mkdir -p "$ROOT/package/Config"
echo tried > "$ROOT/package/Config/UserSettings.json"
echo tried > "$ROOT/package/Config/FileHistory.json"
echo new > "$ROOT/package/new-file"

"$INSTALL" >/dev/null
holds mine "$APP/Config/UserSettings.json"
holds keys "$APP/Config/keybindings.json"
holds tried "$APP/Config/FileHistory.json"
holds new "$APP/new-file"
[ ! -e "$APP/libold.so" ] || fail "an old library is still there"
[ ! -e "$APP/Config/Languages/old.json" ] || fail "an old language file is still there"

# An install that stops halfway loses nothing
chmod 000 "$ROOT/package/new-file"
if [ "$(id -u)" -ne 0 ] && "$INSTALL" >/dev/null 2>&1; then
    fail "an install that cannot read its files says it worked"
fi
chmod 644 "$ROOT/package/new-file"
holds mine "$APP/Config/UserSettings.json"
"$INSTALL" >/dev/null

"$INSTALL" --uninstall > "$ROOT/said"
holds mine "$APP/Config/UserSettings.json"
grep -qF "$APP/Config" "$ROOT/said" || fail "uninstalling does not say where the settings are"
[ "$(find "$APP" -type f | wc -l)" -eq 3 ] || fail "uninstalling left program files behind"
[ ! -e "$HOME/.local/bin/picview" ] || fail "the launcher is still there"
[ ! -e "$HOME/.local/share/applications/picview.desktop" ] || fail "the menu entry is still there"

rm -r "$APP" "$ROOT/package/Config"
"$INSTALL" >/dev/null
"$INSTALL" --uninstall >/dev/null
[ ! -e "$APP" ] || fail "uninstalling without settings leaves the program folder"
# A second time there is nothing to remove
"$INSTALL" --uninstall >/dev/null

echo ok
