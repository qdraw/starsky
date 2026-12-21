#!/usr/bin/env bash
# Generates a Sparkle appcast XML for a signed DMG.
#
# Usage:
#   ./publish-appcast-portable.sh <dmg-path> <version> [output-path]
#
# Arguments:
#   dmg-path     - Path to the notarized .dmg file
#   version      - Release version string (e.g. 0.9.0-beta.0), without leading 'v'
#   output-path  - Where to write the appcast XML (default: appcast-macos.xml)
#
# Required env vars:
#   SPARKLE_PRIVATE_ED_KEY  - Base64-encoded Sparkle EdDSA private key file
# Optional env vars:
#   SPARKLE_PUBLIC_ED_KEY   - If set, verifies the private key matches it
#   SPARKLE_ED25519_SRC     - Path to Sparkle's Vendor/ed25519-sparkle/src (skips the download; used by tests)
# Requires: cc, curl, tar, base64 (works on macOS and Linux)
set -euo pipefail

DMG_PATH="${1:?Usage: publish-appcast-portable.sh <dmg-path> <version> [output-path]}"
VERSION="${2:?Usage: publish-appcast-portable.sh <dmg-path> <version> [output-path]}"
OUTPUT_PATH="${3:-appcast-macos.xml}"

# Derives a monotonically-increasing integer from a semver string, mirroring
# the formula in starsky-tools/build-tools/app-version-update.js:
#   major * 1_000_000 + minor * 10_000 + patch * 100 + preType * 30 + preNumber
#   preType: alpha=0, beta=1, rc=2, stable=3  (preNumber must be < 30)
#   Stable: preType=3, preNumber=9  →  always above any pre-release for same x.y.z
compute_build_number() {
  local version="$1"
  local major minor patch pre_type pre_num
  major="$(echo "$version" | sed 's/^\([0-9]*\)\..*/\1/')"
  minor="$(echo "$version" | sed 's/^[0-9]*\.\([0-9]*\)\..*/\1/')"
  patch="$(echo "$version" | sed 's/^[0-9]*\.[0-9]*\.\([0-9]*\).*/\1/')"
  local pre_label
  pre_label="$(echo "$version" | sed -n 's/^[0-9]*\.[0-9]*\.[0-9]*-\(.*\)/\1/p')"
  if [[ -z "$pre_label" ]]; then
    pre_type=3; pre_num=9
  elif [[ "$pre_label" == alpha.* ]]; then
    pre_type=0; pre_num="${pre_label#alpha.}"
  elif [[ "$pre_label" == beta.* ]]; then
    pre_type=1; pre_num="${pre_label#beta.}"
  elif [[ "$pre_label" == rc.* ]]; then
    pre_type=2; pre_num="${pre_label#rc.}"
  else
    echo "Warning: unrecognised pre-release label '$pre_label', treating as stable." >&2
    pre_type=3; pre_num=9
  fi
  echo $(( major * 1000000 + minor * 10000 + patch * 100 + pre_type * 30 + pre_num ))
}

BUILD_NUMBER="$(compute_build_number "$VERSION")"
echo "==> sparkle:version (CFBundleVersion) = $BUILD_NUMBER"

if [[ ! -f "$DMG_PATH" ]]; then
  echo "Error: DMG not found: $DMG_PATH" >&2
  exit 1
fi

# Sparkle's own sign_update is a macOS-only Swift tool (Keychain, AppKit XML). Its
# signing core is plain C, so we compile a tiny CLI against Sparkle's vendored
# ed25519 sources at the pinned release tag. Works on Linux and macOS, and handles
# both key formats (32-byte seed and the old 96-byte format).
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_FILE="$SCRIPT_DIR/../project.yml"
SPARKLE_VERSION="$(awk '
  $0 == "  Sparkle:" { in_sparkle = 1; next }
  in_sparkle && /^[^[:space:]]/ { exit }
  in_sparkle && /^[[:space:]]+from:[[:space:]]*/ {
    sub(/^[[:space:]]+from:[[:space:]]*/, "")
    print
    exit
  }
' "$PROJECT_FILE")"
if [[ -z "$SPARKLE_VERSION" ]]; then
  echo "Warning: Sparkle version not found in $PROJECT_FILE, using 2.9.6." >&2
  SPARKLE_VERSION="2.9.6"
fi

WORK_DIR="$(mktemp -d)"
trap 'rm -rf "$WORK_DIR"' EXIT

ED_SRC="${SPARKLE_ED25519_SRC:-}"
if [[ -z "$ED_SRC" ]]; then
  echo "==> Building sparkle-sign from Sparkle ${SPARKLE_VERSION} ed25519 sources"
  curl -fsSL "https://github.com/sparkle-project/Sparkle/archive/refs/tags/${SPARKLE_VERSION}.tar.gz" \
    | tar -xz -C "$WORK_DIR"
  ED_SRC="$WORK_DIR/Sparkle-${SPARKLE_VERSION}/Vendor/ed25519-sparkle/src"
fi
SIGN_BIN="$WORK_DIR/sparkle-sign"
# seed.c is excluded: it is only needed for key generation (ED25519_NO_SEED).
# shellcheck disable=SC2046
cc -O2 -DED25519_NO_SEED -I"$ED_SRC" -o "$SIGN_BIN" \
  "$SCRIPT_DIR/sparkle-sign/main.c" $(ls "$ED_SRC"/*.c | grep -v '/seed\.c$')

# Exported key file (generate_keys -x) is base64: 32 bytes (seed) or 96 bytes (old format).
KEY_BIN="$WORK_DIR/key.bin"
printf '%s' "${SPARKLE_PRIVATE_ED_KEY:?SPARKLE_PRIVATE_ED_KEY is required}" | tr -d '[:space:]' | base64 -d > "$KEY_BIN"

echo "==> Signing DMG: $DMG_PATH"
SIGNATURE="$("$SIGN_BIN" "$KEY_BIN" "$DMG_PATH")"
LENGTH="$(wc -c < "$DMG_PATH" | tr -d ' ')"
ED_SIGNATURE_AND_LENGTH="sparkle:edSignature=\"${SIGNATURE}\" length=\"${LENGTH}\""
if [[ ! "$ED_SIGNATURE_AND_LENGTH" =~ ^sparkle:edSignature=\"[A-Za-z0-9+/]{86}==\"[[:space:]]+length=\"[0-9]+\"$ ]]; then
  echo "Error: invalid EdDSA signature produced." >&2
  exit 1
fi

if [[ -n "${SPARKLE_PUBLIC_ED_KEY:-}" ]]; then
  # Sanity check: the secret private key must match the public key shipped in the app.
  if [[ "$("$SIGN_BIN" "$KEY_BIN" --public)" != "$SPARKLE_PUBLIC_ED_KEY" ]]; then
    echo "Error: private key does not match SPARKLE_PUBLIC_ED_KEY." >&2
    exit 1
  fi
fi

# --- Build appcast XML ---
DMG_NAME="$(basename "$DMG_PATH")"
DOWNLOAD_URL="https://github.com/qdraw/starsky/releases/download/v${VERSION}/${DMG_NAME}"
PUB_DATE="$(LC_ALL=C date -u "+%a, %d %b %Y %H:%M:%S +0000")"

echo "$ED_SIGNATURE_AND_LENGTH"
echo "--"

cat > "$OUTPUT_PATH" <<XML
<?xml version="1.0" encoding="utf-8"?>
<rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle">
  <channel>
    <title>Starsky</title>
    <item>
      <title>${VERSION}</title>
      <pubDate>${PUB_DATE}</pubDate>
      <sparkle:version>${BUILD_NUMBER}</sparkle:version>
      <sparkle:shortVersionString>${VERSION}</sparkle:shortVersionString>
      <sparkle:minimumSystemVersion>13.0.0</sparkle:minimumSystemVersion>
      <enclosure
        url="${DOWNLOAD_URL}"
        ${ED_SIGNATURE_AND_LENGTH}
        type="application/octet-stream" />
    </item>
  </channel>
</rss>
XML

echo "==> Appcast written to: $OUTPUT_PATH"
cat "$OUTPUT_PATH"

echo "done"