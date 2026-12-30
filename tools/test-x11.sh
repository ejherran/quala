#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-or-later
set -euo pipefail

# Never send synthetic input to the caller's desktop. Always start a private
# display with a known resolution, no window manager and fresh preferences.
exe=$(realpath "${1:?Se requiere la ruta al ejecutable Linux de Quala}")
test -x "$exe"
unset WAYLAND_DISPLAY AVALONIA_SCREEN_SCALE_FACTORS AVALONIA_GLOBAL_SCALE_FACTOR
xvfb-run -a -s '-screen 0 1600x900x24 -nolisten tcp' timeout 90s bash -euo pipefail -s -- "$exe" <<'SESSION'
exe=$1
# Older xdotool builds add Alt when they resolve F7 by name on XKB
# layouts with multiple F7 levels. Use the server's actual keycode.
f7=$(xmodmap -pk | awk '$3 == "(F7)" {print $1}')
if [[ ! "$f7" =~ ^[0-9]+$ ]]; then
    echo 'No se pudo identificar la tecla F7 de Xvfb.' >&2
    exit 1
fi
work=$(mktemp -d -t quala-x11.XXXXXXXX)
export HOME="$work"
export XDG_DATA_HOME="$HOME/data" XDG_CONFIG_HOME="$HOME/config" XDG_CACHE_HOME="$HOME/cache"
app=
cleanup() {
    if [[ -n "$app" ]]; then kill "$app" 2>/dev/null || true; fi
    rm -rf -- "${work:?}"
}
trap cleanup EXIT
trap 'exit 1' TERM
windows() { xwininfo -root -tree | grep -F '("Quala" "Quala")' || true; }
wait_for() {
    local title=$1 state=$2 id
    for ((i=0; i<150; i++)); do
        kill -0 "$app"
        id=$(windows | awk -v name="$title" 'index($0,name) { print $1; exit }')
        if [[ "$state" == closed && -z "$id" ]]; then return; fi
        if [[ "$state" == open && -n "$id" ]]; then
            if xdotool windowfocus "$id" 2>/dev/null &&
               [[ "$(xdotool getwindowfocus -f)" == "$((id))" ]]; then return; fi
        fi
        sleep .1
    done
    echo "Tiempo agotado ($title, $state)" >&2
    windows >&2
    return 1
}
dismiss() {
    wait_for "$1" open
    sleep .5
    xdotool key --delay 100 Escape
    wait_for "$1" closed
    sleep .4
}
"$exe" &
app=$!
wait_for '"Quala":' open
# Exercise the command pipe and wait for a full selection cycle before
# testing global keys. The X11 window can be mapped during startup.
echo 'X11 · Selección desde otra instancia y cancelación'
timeout 5s "$exe" --capture
dismiss 'Seleccionar'
wait_for '"Quala":' open
id=$(windows | awk '/"Quala":/ {print $1; exit}')
geometry=$(xdotool getwindowgeometry --shell "$id")
left=$(awk -F= '/^X=/ {print $2}' <<< "$geometry")
top=$(awk -F= '/^Y=/ {print $2}' <<< "$geometry")
echo 'X11 · F7 y selección de la frase de práctica'
xdotool key --clearmodifiers --delay 100 "$f7"
wait_for 'Seleccionar' open
sleep .4
# Practice image origin (24,63) in the unscaled home window.
xdotool mousemove "$((left+89))" "$((top+181))" mousedown 1 sleep .15 \
    mousemove "$((left+407))" "$((top+217))" sleep .15 mouseup 1
dismiss 'Traducci'
echo 'X11 · Mayús + F7'
wait_for '"Quala":' open
xdotool key --clearmodifiers --delay 100 "shift+$f7"
dismiss 'Traducci'
echo 'X11 · Repetición desde otra instancia'
timeout 5s "$exe" --repeat
dismiss 'Traducci'
xdotool mousemove "$((left+456))" "$((top+29))" click 1
wait "$app"
app=
echo 'X11 validado con selección, repetición, Escape, segunda instancia y cierre.'
SESSION
