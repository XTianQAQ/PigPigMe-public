#!/bin/sh
# Run from the embedded resource. stdin authorizes installation after staging.
set -eu
export PATH=/usr/bin:/bin:/usr/sbin:/sbin
umask 077
app=$1
package=$2
version=$3
pid=$4
parent=${app%/*}
case "$app" in /*.app) ;; *) exit 1 ;; esac
[ -d "$app" ] && [ ! -L "$app" ] || exit 1
stage=$(mktemp -d "$parent/.PigPigMe-update.XXXXXXXX") || exit 1
old="$stage/previous.app"
new="$stage/unpacked/PigPigMe.app"
cleanup() {
    # Never delete the original if restoration failed.
    if [ ! -e "$old" ]; then rm -rf "$stage"; fi
}
trap cleanup EXIT
trap '' HUP
ditto -x -k "$package" "$stage/unpacked"
plist="$new/Contents/Info.plist"
binary="$new/Contents/MacOS/PigPigMe.Desktop"
[ -d "$new" ] && [ ! -L "$new" ] && [ -x "$binary" ] && [ ! -L "$binary" ] || exit 1
[ "$(plutil -extract CFBundleIdentifier raw "$plist")" = com.pigpigme.desktop ] || exit 1
[ "$(plutil -extract CFBundleExecutable raw "$plist")" = PigPigMe.Desktop ] || exit 1
[ "$(plutil -extract CFBundleShortVersionString raw "$plist")" = "$version" ] || exit 1
codesign --verify --deep --strict "$new"
trap 'exit 1' PIPE
echo ready
read -r reply && [ "$reply" = install ] || exit 1
exec </dev/null >/dev/null 2>&1
remaining=60
while kill -0 "$pid" 2>/dev/null; do
    [ "$remaining" -gt 0 ] || exit 1
    sleep 1
    remaining=$((remaining - 1))
done

# Both moves stay on the installation volume.
if mv "$app" "$old"; then
    if mv "$new" "$app"; then
        if open -n "$app"; then
            rm -f "$package"
            rm -rf "$old"
            exit 0
        fi
        mv "$app" "$new" || exit 1
    fi
    mv "$old" "$app" || { open -R "$old"; exit 1; }
fi
open -n "$app"
osascript -e 'display alert "PigPigMe 更新失败" message "已保留原版本，请检查应用目录权限后重试。"'
exit 1
