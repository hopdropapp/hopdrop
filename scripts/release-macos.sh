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
#
# If that release fails, commit the fix and run the script again with the same
# version: it deletes what the failed run published, moves the tag to the fix
# and pushes it, so the version is built again. A version that went all the
# way out (released, and in the update feed) is never released again.
set -euo pipefail

version="${1:-}"
if [[ ! "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]]; then
  echo "usage: $0 <version like 1.2.3 or 1.2.3-beta.1>" >&2
  exit 1
fi
root="$(cd "$(dirname "$0")/.." && pwd)"
repo=hopdropapp/hopdrop
tag="macos-v$version"
changelog=apple/CHANGELOG.md
git() { command git -C "$root" "$@"; }
die() { echo "$*" >&2; exit 1; }

[[ "$(git rev-parse --abbrev-ref HEAD)" == main ]] || die 'Release from main.'
git fetch --quiet --force origin main --tags
[[ "$(git rev-list --count HEAD..origin/main)" == 0 ]] || die 'main is behind origin/main: pull first.'

escaped="${version//./\\.}"
grep -Eq "^## \[?$escaped\]?[[:space:]]*$" "$root/$changelog" \
  || die "$changelog has no '## $version' section: write what changed first."

if [[ -n "$(git tag -l "$tag")" ]]; then
  # Releasing this version again, after a failed run.
  command -v gh >/dev/null || die 'Releasing a version again needs gh.'
  [[ -z "$(git status --porcelain --untracked-files=no)" ]] || die 'Commit the fix first.'
  [[ "$(git rev-parse "$tag^{commit}")" != "$(git rev-parse HEAD)" ]] \
    || die "$tag is already on this commit: commit the fix first."
  if gh release view "$tag" --repo "$repo" >/dev/null 2>&1; then
    if [[ "$version" == *-* ]] \
      || git show origin/main:apple/appcast.xml | grep -q "<sparkle:shortVersionString>$version</sparkle:shortVersionString>"; then
      die "$tag is already out. Release the next version instead."
    fi
    gh release delete "$tag" --repo "$repo" --cleanup-tag --yes
  elif [[ -n "$(git ls-remote --tags origin "refs/tags/$tag")" ]]; then
    git push origin ":refs/tags/$tag"
  fi
  git tag -f "$tag"
  git push origin main
  git push origin "$tag"
  echo "Pushed $tag again. Building: https://github.com/$repo/actions/workflows/release-macos.yml"
  exit 0
fi

# Only the changelog and what was staged on purpose go into the release commit.
other="$(git status --porcelain | grep -v -F "$changelog" | grep -v '^??' | grep -E '^.[^ ]' || true)"
[[ -z "$other" ]] || { printf 'Uncommitted changes besides the changelog:\n%s\n' "$other" >&2; exit 1; }

git add "$changelog"
git commit --allow-empty -m "chore(release): $tag"
git tag "$tag"
git push origin main
git push origin "$tag"
echo "Pushed $tag. Building: https://github.com/$repo/actions/workflows/release-macos.yml"
