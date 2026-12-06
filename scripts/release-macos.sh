#!/usr/bin/env bash
# Releases Hopdrop for macOS: a "chore(release): macos-v<version>" commit,
# tagged macos-v<version>, pushed to main. The tag starts
# .github/workflows/release-macos.yml, which builds, signs, notarizes and
# publishes the release, then adds it to the update feed (apple/appcast.xml).
#
#   scripts/release-macos.sh 0.1.2
#   scripts/release-macos.sh 0.2.0-beta.1     # a pre-release, left out of the feed
#
# Write the "## <version>" section of apple/CHANGELOG.md first; the script
# commits it (with anything else already staged) as the release commit.
set -euo pipefail

version="${1:-}"
if [[ ! "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]]; then
  echo "usage: $0 <version like 1.2.3 or 1.2.3-beta.1>" >&2
  exit 1
fi
root="$(cd "$(dirname "$0")/.." && pwd)"
tag="macos-v$version"
changelog=apple/CHANGELOG.md
git() { command git -C "$root" "$@"; }

[[ "$(git rev-parse --abbrev-ref HEAD)" == main ]] || { echo 'Release from main.' >&2; exit 1; }
git fetch --quiet origin main --tags
[[ "$(git rev-list --count HEAD..origin/main)" == 0 ]] || { echo 'main is behind origin/main: pull first.' >&2; exit 1; }
[[ -z "$(git tag -l "$tag")" ]] || { echo "$tag already exists." >&2; exit 1; }

escaped="${version//./\\.}"
grep -Eq "^## \[?$escaped\]?[[:space:]]*$" "$root/$changelog" \
  || { echo "$changelog has no '## $version' section: write what changed first." >&2; exit 1; }
# Only the changelog and what was staged on purpose go into the release commit.
other="$(git status --porcelain | grep -v -F "$changelog" | grep -v '^??' | grep -E '^.[^ ]' || true)"
[[ -z "$other" ]] || { printf 'Uncommitted changes besides the changelog:\n%s\n' "$other" >&2; exit 1; }

git add "$changelog"
git commit --allow-empty -m "chore(release): $tag"
git tag "$tag"
git push origin main
git push origin "$tag"
echo "Pushed $tag. Building: https://github.com/hopdropapp/hopdrop/actions/workflows/release-macos.yml"
