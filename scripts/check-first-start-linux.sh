#!/usr/bin/env bash
# Starts HexIDE and programs made with it as the first program after a font was added, on Linux: each time with an empty font cache of its own.
#
#   bash scripts/check-first-start-linux.sh --ide <HexIDE> [--runner <HexIDE.Standalone>] [--program <a made program>]...
#
# Before #9225 such a start ended with "free(): invalid pointer" before it showed a window, and the next one was fine, so nobody who tries twice sees it.
# CI runs this on the Debug build. Before a release, run it by hand on the downloaded package, with a program that its own Make wrote.
#
# Needs Xvfb, and FreeType 2.14 or newer with a libharfbuzz.so.0 beside it. Without those the fault can't happen, and the script says so and fails, unless ALLOW_UNPROVEN=1.
set -u
seconds="${FIRST_START_SECONDS:-20}"
work="$(mktemp -d)"
trap 'kill "${screen:-}" 2>/dev/null; rm -rf "$work"' EXIT
unset WAYLAND_DISPLAY FONTCONFIG_FILE

starts=()
while [ $# -gt 0 ]; do
    case "$1" in
        --ide|--runner|--program) [ -x "${2:-}" ] || { echo "Not a program: ${2:-}" >&2; exit 2; }; starts+=("$1" "$(realpath "$2")"); shift 2 ;;
        *) echo "Unknown: $1" >&2; exit 2 ;;
    esac
done
[ ${#starts[@]} -gt 0 ] || { sed -n 2,4p "$0" >&2; exit 2; }

# A form with a caption, so that text is drawn.
printf 'Type=Exe\r\nForm=Form1.frm\r\nStartup="Form1"\r\nName="FirstStart"\r\n' > "$work/FirstStart.vbp"
printf 'VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   "First start"\r\n   ClientHeight    =   1500\r\n   ClientWidth     =   3000\r\n   Begin VB.Label Label1 \r\n      Caption         =   "Some text"\r\n      Height          =   300\r\n      Left            =   100\r\n      Top             =   100\r\n      Width           =   2000\r\n   End\r\nEnd\r\nAttribute VB_Name = "Form1"\r\n' > "$work/Form1.frm"

for number in $(seq 90 120); do [ -e "/tmp/.X$number-lock" ] || break; done
Xvfb ":$number" -screen 0 1280x800x24 >/dev/null 2>&1 & screen=$!
export DISPLAY=":$number"
sleep 2

fonts="$(fc-list --format '%{file}\n' | sed 's#/[^/]*$##' | sort -u)"
[ -n "$fonts" ] || { echo "This machine has no fonts" >&2; exit 2; }
failed=0
unproven=0
first_start() { # <what> <command>...
    local what="$1" cache; shift
    cache="$(mktemp -d "$work/cache-XXXX")"
    { echo '<?xml version="1.0"?><!DOCTYPE fontconfig SYSTEM "fonts.dtd"><fontconfig>'
      while read -r folder; do echo "<dir>$folder</dir>"; done <<< "$fonts"
      echo "<cachedir>$cache</cachedir></fontconfig>"; } > "$work/fonts.conf"
    HOME="$work" FONTCONFIG_FILE="$work/fonts.conf" "$@" > "$work/output.txt" 2>&1 &
    local process=$! libraries=""
    for _ in $(seq "$seconds"); do
        sleep 1
        kill -0 "$process" 2>/dev/null || break
        libraries="$(cat "/proc/$process/maps" 2>/dev/null)"
    done
    if ! kill -0 "$process" 2>/dev/null; then
        wait "$process"; local code=$?
        echo "FAILED: $what ended by itself with $code within $seconds s: $(tail -n 1 "$work/output.txt")"
        failed=1
        return
    fi
    kill "$process" 2>/dev/null; wait "$process" 2>/dev/null
    local copies; copies="$(grep -o '/.*/libHarfBuzzSharp\.so' <<< "$libraries" | sort -u)"
    if [ "$(grep -c . <<< "$copies")" -gt 1 ]; then
        echo "FAILED: $what loaded its HarfBuzz twice, so the copy in use isn't the one that was loaded first:"; echo "$copies"
        failed=1
    elif [ -z "$(ls -A "$cache")" ]; then
        echo "UNPROVEN: $what started, but it read no fonts anew"
        unproven=1
    elif ! grep -q '/libharfbuzz\.so' <<< "$libraries"; then
        echo "UNPROVEN: $what started, but the system's HarfBuzz was never loaded, so there was nothing to get mixed up with"
        unproven=1
    elif [ -z "$copies" ]; then
        echo "UNPROVEN: $what started, but its own HarfBuzz wasn't loaded within $seconds s, so no text was drawn yet. Try a longer FIRST_START_SECONDS"
        unproven=1
    else
        echo "ok: $what started as the first program after a font was added"
    fi
}

for ((i = 0; i < ${#starts[@]}; i += 2)); do
    case "${starts[i]}" in
        --ide) first_start "the IDE" "${starts[i + 1]}" --newproject-unsaved --user-data-dir "$work/profile" ;;
        --runner) first_start "the runner" "${starts[i + 1]}" "$work/FirstStart.vbp" ;;
        --program) first_start "the made program $(basename "${starts[i + 1]}")" "${starts[i + 1]}" ;;
    esac
done
[ "$failed" = 0 ] || exit 1
[ "$unproven" = 0 ] || [ "${ALLOW_UNPROVEN:-0}" = 1 ] || exit 1
