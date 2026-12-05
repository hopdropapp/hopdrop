#!/usr/bin/env bash
# Builds hopdrop-core for macOS and generates its Swift bindings.
#
#   scripts/build-core-apple.sh             # this Mac's architecture, release build
#   scripts/build-core-apple.sh --debug     # faster to build, for day-to-day work
#   scripts/build-core-apple.sh --universal # Apple silicon + Intel, for shipping
#
# Output (not checked in):
#   apple/Core/HopdropCoreFFI.xcframework   static library + C header + module map
#   apple/Core/Generated/hopdrop_core.swift  Swift API
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/apple/Core"
export PATH="$HOME/.cargo/bin:$PATH"
export MACOSX_DEPLOYMENT_TARGET=26.0
# Inside Xcode the environment describes the app target, not this build: pin the SDK.
unset LIBRARY_PATH CPATH
export SDKROOT="$(xcrun --sdk macosx --show-sdk-path)"

PROFILE=release
UNIVERSAL=0
for arg in "$@"; do
  case "$arg" in
    --debug) PROFILE=dev ;;
    --universal) UNIVERSAL=1 ;;
    *) echo "unknown option: $arg" >&2; exit 2 ;;
  esac
done
if [[ $UNIVERSAL == 1 ]]; then
  TARGETS=(aarch64-apple-darwin x86_64-apple-darwin)
elif [[ "$(uname -m)" == arm64 ]]; then
  TARGETS=(aarch64-apple-darwin)
else
  TARGETS=(x86_64-apple-darwin)
fi
DIR=$([[ $PROFILE == dev ]] && echo debug || echo release)

cd "$ROOT"

# Install the standard library for any target that is missing.
if command -v rustup >/dev/null; then
  INSTALLED=$(rustup target list --installed)
  for t in "${TARGETS[@]}"; do
    grep -qx "$t" <<<"$INSTALLED" || rustup target add "$t"
  done
fi

LIBS=()
for t in "${TARGETS[@]}"; do
  cargo build --profile "$PROFILE" -p hopdrop-core --target "$t"
  LIBS+=("$ROOT/target/$t/$DIR/libhopdrop_core.a")
done

WORK="$ROOT/target/apple"
rm -rf "$WORK" && mkdir -p "$WORK/headers" "$WORK/swift"
if [[ ${#LIBS[@]} -gt 1 ]]; then
  lipo -create "${LIBS[@]}" -output "$WORK/libhopdrop_core.a"
else
  cp "${LIBS[0]}" "$WORK/libhopdrop_core.a"
fi

cargo run -q -p uniffi-bindgen -- generate --library "${LIBS[0]}" --language swift --out-dir "$WORK/swift"
cp "$WORK/swift/hopdrop_coreFFI.h" "$WORK/headers/"
cp "$WORK/swift/hopdrop_coreFFI.modulemap" "$WORK/headers/module.modulemap"

mkdir -p "$OUT/Generated"
rm -rf "$OUT/HopdropCoreFFI.xcframework"
xcrun xcodebuild -create-xcframework -library "$WORK/libhopdrop_core.a" -headers "$WORK/headers" \
  -output "$OUT/HopdropCoreFFI.xcframework" >/dev/null
# Only touch the Swift file when it changes, so Xcode doesn't rebuild for nothing.
if ! cmp -s "$WORK/swift/hopdrop_core.swift" "$OUT/Generated/hopdrop_core.swift"; then
  cp "$WORK/swift/hopdrop_core.swift" "$OUT/Generated/hopdrop_core.swift"
fi
echo "hopdrop-core ready: $OUT"
