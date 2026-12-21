#!/usr/bin/env bash
# Tests for mac/scripts/publish-appcast-portable.sh and the sparkle-sign C tool.
# Uses RFC 8032 Ed25519 test vectors, so no Sparkle binaries are needed.
#
# Usage: ./test.sh
# Optional env: SPARKLE_ED25519_SRC=<Sparkle>/Vendor/ed25519-sparkle/src
#   (otherwise the source of the version pinned in mac/project.yml is downloaded once)
set -uo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PUBLISH="$HERE/../publish-appcast-portable.sh"
PROJECT_FILE="$HERE/../../project.yml"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
unset SPARKLE_PUBLIC_ED_KEY SPARKLE_PRIVATE_ED_KEY

# RFC 8032 section 7.1, TEST 1 (empty message) and TEST 2 (message 0x72)
SEED1=9d61b19deffd5a60ba844af492ec2cc44449c5697b326919703bac031cae7f60
PUB1=d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a
SIG1=e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e065224901555fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b
SEED2=4ccd089b28ff96da9db6c346ec114e0f5b8a319f35aba624da8cf6ed4fb8a6fb
PUB2=3d4017c3e843895a92b70aa74d1b7ebc9c982ccf2ec4968cc0cd55f12af4660c
SIG2=92a009a9f0d4cab8720e820b5f642540a2b27b5416503f8fb3762223ebdb69da085ac1e43e15996e458f3613d0f11d8c387b2eaeb4302aeeb00d291612bb0c00

FAILED=0
PASSED=0
pass() { PASSED=$((PASSED + 1)); echo "ok   - $1"; }
fail() { FAILED=$((FAILED + 1)); echo "FAIL - $1"; [[ -n "${2:-}" ]] && echo "       $2"; }
assert_eq() { [[ "$2" == "$3" ]] && pass "$1" || fail "$1" "expected [$3] got [$2]"; }
assert_contains() { [[ "$2" == *"$3"* ]] && pass "$1" || fail "$1" "expected to contain [$3] in [$2]"; }

hex2b64() { printf '%s' "$1" | xxd -r -p | base64 | tr -d '\n'; }

# Old 96-byte Sparkle key: clamped SHA-512(seed) (64 bytes) + public key (32 bytes)
old_format_key() {
  python3 -I - "$1" "$2" <<'PY'
import base64, hashlib, sys
seed, pub = bytes.fromhex(sys.argv[1]), bytes.fromhex(sys.argv[2])
h = bytearray(hashlib.sha512(seed).digest())
h[0] &= 248; h[31] &= 63; h[31] |= 64
print(base64.b64encode(bytes(h) + pub).decode(), end="")
PY
}

# --- Sparkle ed25519 sources ---
if [[ -z "${SPARKLE_ED25519_SRC:-}" ]]; then
  VERSION="$(awk '$0=="  Sparkle:"{f=1;next} f&&/^[^[:space:]]/{exit} f&&/from:/{sub(/.*from:[[:space:]]*/,"");print;exit}' "$PROJECT_FILE")"
  VERSION="${VERSION:-2.9.6}"
  curl -fsSL "https://github.com/sparkle-project/Sparkle/archive/refs/tags/${VERSION}.tar.gz" | tar -xz -C "$WORK"
  SPARKLE_ED25519_SRC="$WORK/Sparkle-${VERSION}/Vendor/ed25519-sparkle/src"
fi
export SPARKLE_ED25519_SRC

# --- Build the C tool ---
SIGN="$WORK/sparkle-sign"
# shellcheck disable=SC2046
cc -O2 -DED25519_NO_SEED -I"$SPARKLE_ED25519_SRC" -o "$SIGN" "$HERE/main.c" \
  $(ls "$SPARKLE_ED25519_SRC"/*.c | grep -v '/seed\.c$') || { echo "build failed"; exit 1; }

: > "$WORK/msg1"                 # empty file
printf '\x72' > "$WORK/msg2"     # single byte 0x72
printf '%s' "$SEED1" | xxd -r -p > "$WORK/seed1.bin"
printf '%s' "$SEED2" | xxd -r -p > "$WORK/seed2.bin"

echo "# sparkle-sign"
assert_eq "seed key: public key (RFC 8032 #1)" "$("$SIGN" "$WORK/seed1.bin" --public)" "$(hex2b64 $PUB1)"
assert_eq "seed key: signature (RFC 8032 #1)" "$("$SIGN" "$WORK/seed1.bin" "$WORK/msg1")" "$(hex2b64 $SIG1)"
assert_eq "seed key: signature (RFC 8032 #2)" "$("$SIGN" "$WORK/seed2.bin" "$WORK/msg2")" "$(hex2b64 $SIG2)"

old_format_key $SEED1 $PUB1 | base64 -d > "$WORK/old1.bin"
assert_eq "old 96-byte key: public key" "$("$SIGN" "$WORK/old1.bin" --public)" "$(hex2b64 $PUB1)"
assert_eq "old 96-byte key: same signature as seed key" "$("$SIGN" "$WORK/old1.bin" "$WORK/msg1")" "$(hex2b64 $SIG1)"

head -c 64 /dev/zero > "$WORK/bad.bin"
"$SIGN" "$WORK/bad.bin" "$WORK/msg1" >/dev/null 2>&1 && fail "64-byte key is rejected" || pass "64-byte key is rejected"
"$SIGN" "$WORK/seed1.bin" "$WORK/does-not-exist" >/dev/null 2>&1 && fail "missing file is rejected" || pass "missing file is rejected"

echo "# publish-appcast-portable.sh"
run_publish() { # <key> <file> <version> [out]
  SPARKLE_PRIVATE_ED_KEY="$1" bash "$PUBLISH" "$2" "$3" "${4:-$WORK/appcast.xml}" 2>&1
}
SEED1_B64="$(hex2b64 $SEED1)"

OUT="$(run_publish "$SEED1_B64" "$WORK/msg1" 0.9.12 "$WORK/a.xml")"; RC=$?
assert_eq "exit code 0 with seed key" "$RC" "0"
XML="$(cat "$WORK/a.xml")"
assert_contains "appcast has RFC signature" "$XML" "sparkle:edSignature=\"$(hex2b64 $SIG1)\""
assert_contains "appcast has file length" "$XML" 'length="0"'
assert_contains "appcast has short version" "$XML" "<sparkle:shortVersionString>0.9.12</sparkle:shortVersionString>"
assert_contains "appcast build number for stable 0.9.12" "$XML" "<sparkle:version>91299</sparkle:version>"
assert_contains "appcast download URL" "$XML" "releases/download/v0.9.12/msg1"

# Same key accepted with trailing newline/whitespace (as pasted into a secret)
run_publish "$SEED1_B64
" "$WORK/msg1" 0.9.12 "$WORK/b.xml" >/dev/null
assert_contains "key with trailing newline" "$(cat "$WORK/b.xml")" "$(hex2b64 $SIG1)"

run_publish "$(old_format_key $SEED2 $PUB2)" "$WORK/msg2" 1.0.0 "$WORK/c.xml" >/dev/null
assert_contains "old-format key signs correctly" "$(cat "$WORK/c.xml")" "$(hex2b64 $SIG2)"
assert_contains "appcast length of 1-byte file" "$(cat "$WORK/c.xml")" 'length="1"'

# Build numbers: major*1e6 + minor*1e4 + patch*100 + preType*30 + preNumber
build_number() {
  run_publish "$SEED1_B64" "$WORK/msg1" "$1" "$WORK/v.xml" >/dev/null
  sed -n 's/.*<sparkle:version>\(.*\)<\/sparkle:version>.*/\1/p' "$WORK/v.xml"
}
assert_eq "build number alpha.0" "$(build_number 1.2.3-alpha.0)" "1020300"
assert_eq "build number beta.2" "$(build_number 1.2.3-beta.2)" "1020332"
assert_eq "build number rc.1" "$(build_number 1.2.3-rc.1)" "1020361"
assert_eq "build number stable" "$(build_number 1.2.3)" "1020399"

# Public key check
SPARKLE_PUBLIC_ED_KEY="$(hex2b64 $PUB1)" run_publish "$SEED1_B64" "$WORK/msg1" 0.9.12 "$WORK/p.xml" >/dev/null && \
  pass "matching SPARKLE_PUBLIC_ED_KEY accepted" || fail "matching SPARKLE_PUBLIC_ED_KEY accepted"
SPARKLE_PUBLIC_ED_KEY="$(hex2b64 $PUB1)" run_publish "$(old_format_key $SEED1 $PUB1)" "$WORK/msg1" 0.9.12 "$WORK/p.xml" >/dev/null && \
  pass "matching public key accepted (old format)" || fail "matching public key accepted (old format)"
rm -f "$WORK/q.xml"
OUT="$(SPARKLE_PUBLIC_ED_KEY="$(hex2b64 $PUB2)" run_publish "$SEED1_B64" "$WORK/msg1" 0.9.12 "$WORK/q.xml")"; RC=$?
assert_eq "mismatching SPARKLE_PUBLIC_ED_KEY exits non-zero" "$([[ $RC -ne 0 ]] && echo yes || echo no)" "yes"
assert_contains "mismatch error message" "$OUT" "does not match SPARKLE_PUBLIC_ED_KEY"
assert_eq "no appcast written on key mismatch" "$([[ -e "$WORK/q.xml" ]] && echo yes || echo no)" "no"

# Failure modes
OUT="$(bash "$PUBLISH" "$WORK/msg1" 0.9.12 "$WORK/z.xml" 2>&1)"; RC=$?
assert_eq "missing private key fails" "$([[ $RC -ne 0 ]] && echo yes || echo no)" "yes"
assert_contains "missing key message" "$OUT" "SPARKLE_PRIVATE_ED_KEY is required"
OUT="$(run_publish "$SEED1_B64" "$WORK/nope.dmg" 0.9.12 "$WORK/z.xml")"; RC=$?
assert_eq "missing DMG fails" "$([[ $RC -ne 0 ]] && echo yes || echo no)" "yes"
OUT="$(run_publish "$(head -c 40 /dev/zero | base64)" "$WORK/msg1" 0.9.12 "$WORK/z.xml")"; RC=$?
assert_eq "wrong key length fails" "$([[ $RC -ne 0 ]] && echo yes || echo no)" "yes"

echo
echo "$PASSED passed, $FAILED failed"
[[ $FAILED -eq 0 ]]
