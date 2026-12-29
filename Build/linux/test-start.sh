#!/bin/sh
# Checks that PicView starts and shows a picture.
#
#   ./test-start.sh x11 <program>       on the X11 server in DISPLAY; needs xwininfo
#   ./test-start.sh wayland <program>   on the Wayland desktop in WAYLAND_DISPLAY
#
# Works in a temporary home, so the user's settings stay as they are.
set -eu

USAGE="usage: test-start.sh x11|wayland <program>"
SYSTEM=${1:?$USAGE}
PROGRAM=${2:?$USAGE}
PICTURE="start check.png"
PID=
ROOT=$(mktemp -d)

stop() {
    if [ -n "$PID" ]; then
        kill "$PID" 2>/dev/null || true
        wait "$PID" 2>/dev/null || true
    fi
    rm -rf "$ROOT"
}
trap stop EXIT

case "$SYSTEM" in
    x11)
        : "${DISPLAY:?needs an X11 server}"
        unset WAYLAND_DISPLAY
        ;;
    wayland)
        : "${WAYLAND_DISPLAY:?needs a Wayland desktop}"
        unset DISPLAY
        # Nothing outside of a program can list its windows on Wayland, but it can be made to log what it asks for
        export WAYLAND_DEBUG=client
        ;;
    *)
        echo "$USAGE" >&2
        exit 2
        ;;
esac

# Whether a window with the picture's name in its title is on the screen
is_shown() {
    if [ "$SYSTEM" = x11 ]; then
        window=$(xwininfo -root -tree | sed -n "s/^ *\(0x[0-9a-f]*\) \".*$PICTURE.*/\1/p" | head -n 1)
        [ -n "$window" ] && xwininfo -id "$window" | grep -q IsViewable
    else
        grep -qF "$PICTURE" "$ROOT/log" && grep -q 'wl_surface.*\.attach(wl_buffer' "$ROOT/log"
    fi
}

fail() {
    echo "FAILED on $SYSTEM: $1" >&2
    tail -n 40 "$ROOT/log" >&2
    exit 1
}

export HOME="$ROOT/home"
unset XDG_CONFIG_HOME XDG_DATA_HOME XDG_CACHE_HOME
mkdir "$HOME"
echo 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==' |
    base64 -d > "$ROOT/$PICTURE"
"$PROGRAM" "$ROOT/$PICTURE" > "$ROOT/log" 2>&1 &
PID=$!

seconds=0
until is_shown; do
    kill -0 "$PID" 2>/dev/null || fail "PicView ended"
    [ "$seconds" -lt 30 ] || fail "no window after $seconds seconds"
    sleep 1
    seconds=$((seconds + 1))
done
# Some errors only show once the window is there
sleep 2
kill -0 "$PID" 2>/dev/null || fail "PicView ended after showing its window"
echo "PicView shows a picture on $SYSTEM"
