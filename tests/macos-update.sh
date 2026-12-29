#!/bin/sh
# Run on macOS. Exercise the actual installer without launching a GUI.
set -eu
root=$(mktemp -d /private/tmp/pig-update.XXXXXXXX)
trap 'rm -rf "$root"' EXIT
app="$root/我的 Pig.app"
mkdir "$app"
touch "$app/original"
new="$root/PigPigMe.app"
mkdir -p "$new/Contents/MacOS"
cp packaging/macos/Info.plist "$new/Contents/"
cp /usr/bin/true "$new/Contents/MacOS/PigPigMe.Desktop"
codesign --force --sign - "$new"
zip="$root/update.zip"
ditto -c -k --keepParent "$new" "$zip"

run() {
    /bin/sh -c '
        open() { [ ! -e "$app/original" ] && [ "$mode" = fail ] && return 1; return 0; }
        osascript() { :; }
        mode=$5
        . src/PigPigMe.Desktop/install-update.sh
    ' installer "$app" "$zip" "$1" 999999 "$2"
}

if run 0.2.0 ok </dev/null; then exit 1; fi
if run 0.1.0 ok </dev/null; then exit 1; fi
[ -f "$app/original" ]
if echo install | run 0.1.0 fail; then exit 1; fi
[ -f "$app/original" ] && [ -f "$zip" ] || exit 1
echo install | run 0.1.0 ok
[ ! -e "$app/original" ] && [ ! -e "$zip" ] || exit 1
codesign --verify --deep --strict "$app"
echo tampered >> "$new/Contents/Info.plist"
ditto -c -k --keepParent "$new" "$zip"
if echo install | run 0.1.0 ok; then exit 1; fi
echo broken > "$zip"
if echo install | run 0.1.0 ok; then exit 1; fi
codesign --verify --deep --strict "$app"
[ -z "$(find "$root" -name '.PigPigMe-update.*')" ]
echo 'macOS update checks passed'
