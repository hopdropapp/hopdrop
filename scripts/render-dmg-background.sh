#!/usr/bin/env bash
# Renders apple/Support/DiskImage/background.html into background.tiff, at
# 1x and 2x for Retina screens, with Google Chrome. Run it after changing the
# HTML, and commit both.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
dir="$root/apple/Support/DiskImage"
chrome="${CHROME:-/Applications/Google Chrome.app/Contents/MacOS/Google Chrome}"
[[ -x "$chrome" ]] || { echo "Set CHROME to Google Chrome's binary." >&2; exit 1; }
tmp="$(mktemp -d)"
for scale in 1 2; do
  "$chrome" --headless=new --disable-gpu --hide-scrollbars --force-device-scale-factor=$scale \
    --window-size=640,400 --screenshot="$tmp/bg$scale.png" "file://$dir/background.html" >/dev/null 2>&1
done
tiffutil -cathidpicheck "$tmp/bg1.png" "$tmp/bg2.png" -out "$dir/background.tiff"
rm -rf "$tmp"
