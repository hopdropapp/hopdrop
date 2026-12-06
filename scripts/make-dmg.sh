#!/usr/bin/env bash
# Makes Hopdrop's disk image: the app beside a link to Applications, laid
# out on apple/Support/DiskImage/background.tiff (see settings.py there).
# It doesn't sign or notarize; the workflows do that after.
#
#   scripts/make-dmg.sh path/to/Hopdrop.app Hopdrop-1.2.3-macos.dmg
#
# Needs python3 3.11 or newer on PATH, for dmgbuild.
set -euo pipefail

DMGBUILD_VERSION=2.0.0

app="${1:?usage: $0 <Hopdrop.app> <output.dmg>}"
dmg="${2:?usage: $0 <Hopdrop.app> <output.dmg>}"
root="$(cd "$(dirname "$0")/.." && pwd)"
settings="$root/apple/Support/DiskImage/settings.py"
[[ -d "$app" ]] || { echo "No app at $app" >&2; exit 1; }

venv="$(mktemp -d)/dmgbuild"
python3 -m venv "$venv"
"$venv/bin/pip" install --quiet --disable-pip-version-check "dmgbuild==$DMGBUILD_VERSION"

# hdiutil now and then finds the volume busy on CI runners: try again.
for attempt in 1 2 3; do
  if "$venv/bin/dmgbuild" -s "$settings" -D app="$app" -D settings="$settings" Hopdrop "$dmg"; then break; fi
  [[ $attempt == 3 ]] && exit 1
  sleep 5
done
rm -rf "$(dirname "$venv")"
