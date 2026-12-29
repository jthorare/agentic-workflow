#!/usr/bin/env bash
# scripts/tests/install-desktop-app.test.sh — tests macOS Sindri.app bundling and Linux FreeDesktop (.desktop + hicolor
# icons) installation via scripts/lib/install-desktop-app.sh on BOTH macOS and Linux (using AW_DESKTOP_APP_OS).
# Run: bash scripts/tests/install-desktop-app.test.sh
set -uo pipefail

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ROOT="$(cd "$DIR/.." && pwd)"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
has() {
  case "$2" in *"$3"*) echo "ok - $1" ;; *) echo "not ok - $1"; echo "  missing: $3"; echo "  in: $2"; fail=1 ;; esac
}

WORK="$(mktemp -d)" && WORK="$(cd "$WORK" && pwd -P)" && [ -n "$WORK" ] || exit 1
cleanup() { find "$WORK" -delete 2> /dev/null || true; }
trap cleanup EXIT

# Helper functions expected by install-desktop-app.sh (normally defined by install-cs.sh).
say() { echo "install-cs: $*"; }
die() { echo "install-cs: $*" >&2; return 1; }
shq() { printf "'%s'" "$(printf '%s' "$1" | sed "s/'/'\\\\''/g")"; }

# shellcheck source=../lib/install-desktop-app.sh
source "$DIR/lib/install-desktop-app.sh"

# Seed a fake source tree that holds the real repo packaging assets.
TREE="$WORK/tree"
PKG="$TREE/src/Sindri/Aw.Sindri.Ui.Desktop/Packaging"
mkdir -p "$PKG/macOS" "$PKG/linux"
cp "$ROOT/src/Sindri/Aw.Sindri.Ui.Desktop/Packaging/macOS/Sindri.icns" "$PKG/macOS/"
cp "$ROOT/src/Sindri/Aw.Sindri.Ui.Desktop/Packaging/linux/"* "$PKG/linux/"

# --- 1. macOS: stage, verify, install, atomic upgrade, dry-run, skip ---
STATE_MAC="$WORK/mac-state"
BASE_MAC="$STATE_MAC/bin/cs"
STAMP="deadbeef00112233"
STAGE_MAC="$BASE_MAC/$STAMP"
mkdir -p "$STAGE_MAC"
printf '#!/usr/bin/env bash\necho sindri-ui-v1\n' > "$STAGE_MAC/sindri-ui"
chmod 755 "$STAGE_MAC/sindri-ui"
for lib in libAvaloniaNative.dylib libHarfBuzzSharp.dylib libSkiaSharp.dylib; do
  printf 'fake-%s' "$lib" > "$STAGE_MAC/$lib"
done
printf 'commit=89a851167b6dc977\nbuilt=2026-12-26T00:00:00Z\n' > "$STAGE_MAC/build-info"

AW_DESKTOP_APP_OS=Darwin aw_stage_desktop_app "$STAGE_MAC" "$TREE" "89a851167b6dc977"
check "macOS stage exits 0" "$?" "0"
check "macOS stage creates executable MacOS/sindri-ui" "$([ -x "$STAGE_MAC/Sindri.app/Contents/MacOS/sindri-ui" ] && echo yes || echo no)" "yes"
check "macOS stage copies libSkiaSharp.dylib into MacOS/" "$(cat "$STAGE_MAC/Sindri.app/Contents/MacOS/libSkiaSharp.dylib" 2> /dev/null)" "fake-libSkiaSharp.dylib"
check "macOS stage copies libAvaloniaNative.dylib into MacOS/" "$(cat "$STAGE_MAC/Sindri.app/Contents/MacOS/libAvaloniaNative.dylib" 2> /dev/null)" "fake-libAvaloniaNative.dylib"
check "macOS stage copies libHarfBuzzSharp.dylib into MacOS/" "$(cat "$STAGE_MAC/Sindri.app/Contents/MacOS/libHarfBuzzSharp.dylib" 2> /dev/null)" "fake-libHarfBuzzSharp.dylib"
check "macOS stage copies Sindri.icns into Resources/" "$(cmp -s "$STAGE_MAC/Sindri.app/Contents/Resources/Sindri.icns" "$PKG/macOS/Sindri.icns" && echo same || echo differs)" "same"
check "macOS stage writes 8-byte PkgInfo" "$(cat "$STAGE_MAC/Sindri.app/Contents/PkgInfo")" "APPL????"
check "macOS verify passes on staged bundle" "$(AW_DESKTOP_APP_OS=Darwin aw_verify_desktop_app "$STAGE_MAC" "$TREE" && echo ok || echo fail)" "ok"

APPS_DIR="$WORK/Applications"
out="$(AW_DESKTOP_APP_OS=Darwin AW_SINDRI_APP_DIR="$APPS_DIR" AW_CS_SKIP_DESKTOP_REGISTER=1 \
  aw_install_desktop_app "$STATE_MAC" "$BASE_MAC" "$STAMP" "$WORK/dotnet" "$WORK/localbin" 2>&1)"
check "macOS install exits 0" "$?" "0"
has "macOS install reports installed path" "$out" "desktop app -> $APPS_DIR/Sindri.app"
PLIST="$APPS_DIR/Sindri.app/Contents/Info.plist"
check "macOS installed bundle has Info.plist" "$([ -f "$PLIST" ] && echo yes || echo no)" "yes"
plist_text="$(cat "$PLIST")"
has "Info.plist sets CFBundleIdentifier dev.sindri.app" "$plist_text" "<string>dev.sindri.app</string>"
has "Info.plist sets CFBundleExecutable sindri-ui" "$plist_text" "<string>sindri-ui</string>"
has "Info.plist sets CFBundleIconFile Sindri" "$plist_text" "<string>Sindri</string>"
has "Info.plist registers sindri URL scheme" "$plist_text" "<string>sindri</string>"
has "Info.plist sets CFBundleVersion from commit" "$plist_text" "<string>89a851167b6d</string>"
has "Info.plist carries DOTNET_ROOT in LSEnvironment" "$plist_text" "<string>$WORK/dotnet</string>"
has "Info.plist carries custom AW_STATE_DIR in LSEnvironment" "$plist_text" "<string>$STATE_MAC</string>"
if command -v plutil > /dev/null 2>&1; then
  plutil -lint "$PLIST" > /dev/null 2>&1
  check "Info.plist passes plutil -lint" "$?" "0"
fi
python3 -c "import xml.etree.ElementTree as ET; ET.parse('$PLIST')" 2> /dev/null
check "Info.plist parses as valid XML" "$?" "0"

# Atomic upgrade over existing Sindri.app leaves no leftover temp dirs and updates the binary.
printf '#!/usr/bin/env bash\necho sindri-ui-v2\n' > "$STAGE_MAC/Sindri.app/Contents/MacOS/sindri-ui"
AW_DESKTOP_APP_OS=Darwin AW_SINDRI_APP_DIR="$APPS_DIR" AW_CS_SKIP_DESKTOP_REGISTER=1 \
  aw_install_desktop_app "$STATE_MAC" "$BASE_MAC" "$STAMP" "$WORK/dotnet" "$WORK/localbin" > /dev/null 2>&1
check "macOS upgrade updates Contents/MacOS/sindri-ui" "$("$APPS_DIR/Sindri.app/Contents/MacOS/sindri-ui")" "sindri-ui-v2"
check "macOS upgrade leaves no hidden temp dirs in target dir" "$(ls -A "$APPS_DIR" | grep -c '^\.Sindri\.app\.')" "0"

# Guard: custom AW_STATE_DIR without AW_SINDRI_APP_DIR installs under $AW_STATE_DIR/Applications, never /Applications.
target_guard="$(AW_DESKTOP_APP_OS=Darwin AW_SINDRI_APP_DIR="" aw_desktop_target_mac "$STATE_MAC")"
check "macOS custom AW_STATE_DIR isolates Sindri.app inside state dir" "$target_guard" "$STATE_MAC/Applications"

# Opt-out: AW_SINDRI_APP_DIR=none skips install (run inside an empty cwd so removing the guard would create ./none/Sindri.app).
NONE_CWD="$WORK/none-cwd"
mkdir -p "$NONE_CWD"
dry_none="$(AW_DESKTOP_APP_OS=Darwin AW_SINDRI_APP_DIR=none aw_install_desktop_app_dry "$STATE_MAC")"
has "macOS dry-run notes skip when AW_SINDRI_APP_DIR=none" "$dry_none" "would skip desktop app install"
out_none="$(cd "$NONE_CWD" && AW_DESKTOP_APP_OS=Darwin AW_SINDRI_APP_DIR=none aw_install_desktop_app "$STATE_MAC" "$BASE_MAC" "$STAMP" "$WORK/dotnet" "$WORK/localbin" 2>&1)"
check "AW_SINDRI_APP_DIR=none prints nothing" "$out_none" ""
check "AW_SINDRI_APP_DIR=none creates nothing in cwd" "$(ls -A "$NONE_CWD" | wc -l | tr -d ' ')" "0"
check "AW_SINDRI_APP_DIR=none does not create fallback state/Applications/Sindri.app" "$([ -e "$STATE_MAC/Applications/Sindri.app" ] && echo yes || echo no)" "no"

# On macOS, a failing codesign on a real Mach-O binary must fail closed, surface stderr, and leave the prior bundle intact.
if [ "$(uname -s)" = Darwin ] && [ -x /usr/bin/true ]; then
  SIGN_STATE="$WORK/sign-state"
  SIGN_BASE="$SIGN_STATE/bin/cs"
  SIGN_STAGE="$SIGN_BASE/$STAMP"
  SIGN_APPS="$WORK/sign-apps"
  SIGN_BIN="$WORK/fail-sign-bin"
  mkdir -p "$SIGN_STAGE/Sindri.app/Contents/MacOS" "$SIGN_APPS/Sindri.app/Contents" "$SIGN_BIN"
  cp /usr/bin/true "$SIGN_STAGE/Sindri.app/Contents/MacOS/sindri-ui"
  printf 'commit=89a851167b6dc977\n' > "$SIGN_STAGE/build-info"
  printf 'prior-marker\n' > "$SIGN_APPS/Sindri.app/Contents/marker"
  printf '#!/usr/bin/env bash\necho "simulated codesign boom" >&2\nexit 1\n' > "$SIGN_BIN/codesign"
  chmod 755 "$SIGN_BIN/codesign"
  sign_out="$(PATH="$SIGN_BIN:$PATH" AW_DESKTOP_APP_OS=Darwin AW_SINDRI_APP_DIR="$SIGN_APPS" AW_CS_SKIP_DESKTOP_REGISTER=1 \
    aw_install_desktop_app "$SIGN_STATE" "$SIGN_BASE" "$STAMP" "$WORK/dotnet" "$WORK/localbin" 2>&1)"
  sign_rc=$?
  check "macOS codesign failure on Mach-O exits non-zero" "$([ "$sign_rc" != 0 ] && echo yes || echo no)" "yes"
  has "macOS codesign failure surfaces stderr" "$sign_out" "simulated codesign boom"
  check "macOS codesign failure preserves existing Sindri.app" "$(cat "$SIGN_APPS/Sindri.app/Contents/marker" 2> /dev/null)" "prior-marker"
  check "macOS codesign failure leaves no stage temp dir" "$(ls -A "$SIGN_APPS" | grep -c '^\.Sindri\.app\.')" "0"
fi

# --- 2. Linux: stage, verify, .desktop + hicolor icons + launcher ---
STATE_LIN="$WORK/linux-state"
BASE_LIN="$STATE_LIN/bin/cs"
STAGE_LIN="$BASE_LIN/$STAMP"
mkdir -p "$STAGE_LIN"
printf '#!/usr/bin/env bash\necho "ran-ui dotnet=$DOTNET_ROOT judge=$AW_SINDRI_JUDGE packets=$AW_PACKETS_BIN evidence=$AW_UI_EVIDENCE_BIN arg=$*"\n' > "$STAGE_LIN/sindri-ui"
chmod 755 "$STAGE_LIN/sindri-ui"
ln -s "$STAMP" "$BASE_LIN/current"

AW_DESKTOP_APP_OS=Linux aw_stage_desktop_app "$STAGE_LIN" "$TREE" "89a851167b6dc977"
check "Linux stage exits 0" "$?" "0"
check "Linux stage copies sindri.svg" "$(cmp -s "$STAGE_LIN/desktop/sindri.svg" "$PKG/linux/sindri.svg" && echo same || echo differs)" "same"
check "Linux stage copies sindri-512.png" "$(cmp -s "$STAGE_LIN/desktop/sindri-512.png" "$PKG/linux/sindri-512.png" && echo same || echo differs)" "same"
check "Linux verify passes on staged assets" "$(AW_DESKTOP_APP_OS=Linux aw_verify_desktop_app "$STAGE_LIN" "$TREE" && echo ok || echo fail)" "ok"

XDG_DIR="$WORK/xdg-data"
out="$(AW_DESKTOP_APP_OS=Linux AW_SINDRI_APP_DIR="$XDG_DIR" AW_CS_SKIP_DESKTOP_REGISTER=1 \
  aw_install_desktop_app "$STATE_LIN" "$BASE_LIN" "$STAMP" "$WORK/dotnet" "$WORK/localbin" 2>&1)"
check "Linux install exits 0" "$?" "0"
has "Linux install reports desktop entry" "$out" "desktop entry -> $XDG_DIR/applications/dev.sindri.app.desktop"
DESKTOP="$XDG_DIR/applications/dev.sindri.app.desktop"
check "Linux .desktop file exists" "$([ -f "$DESKTOP" ] && echo yes || echo no)" "yes"
desktop_text="$(cat "$DESKTOP")"
has "Linux .desktop sets Name=Sindri" "$desktop_text" "Name=Sindri"
has "Linux .desktop sets Icon=dev.sindri.app" "$desktop_text" "Icon=dev.sindri.app"
has "Linux .desktop sets StartupWMClass=dev.sindri.app" "$desktop_text" "StartupWMClass=dev.sindri.app"
has "Linux .desktop registers sindri URI scheme" "$desktop_text" "MimeType=x-scheme-handler/sindri;"
has "Linux .desktop Exec points at sindri-desktop with %u" "$desktop_text" "Exec=\"$BASE_LIN/sindri-desktop\" %u"

check "Linux installs scalable SVG icon" "$(cmp -s "$XDG_DIR/icons/hicolor/scalable/apps/dev.sindri.app.svg" "$PKG/linux/sindri.svg" && echo same || echo differs)" "same"
for sz in 128 256 512; do
  check "Linux installs ${sz}x${sz} PNG icon" "$(cmp -s "$XDG_DIR/icons/hicolor/${sz}x${sz}/apps/dev.sindri.app.png" "$PKG/linux/sindri-$sz.png" && echo same || echo differs)" "same"
done

# The Linux desktop launcher sets DOTNET_ROOT and passes URI args through to current/sindri-ui without pinning sibling tool stamps.
check "Linux desktop launcher is executable" "$([ -x "$BASE_LIN/sindri-desktop" ] && echo yes || echo no)" "yes"
run_out="$(env -u DOTNET_ROOT -u AW_SINDRI_JUDGE -u AW_PACKETS_BIN -u AW_UI_EVIDENCE_BIN "$BASE_LIN/sindri-desktop" "sindri://item/ITM-9")"
has "Linux launcher sets DOTNET_ROOT" "$run_out" "dotnet=$WORK/dotnet"
has "Linux launcher does not pin AW_SINDRI_JUDGE" "$run_out" "judge= "
has "Linux launcher does not pin AW_PACKETS_BIN" "$run_out" "packets= "
has "Linux launcher does not pin AW_UI_EVIDENCE_BIN" "$run_out" "evidence= "
has "Linux launcher forwards sindri:// URI argument" "$run_out" "arg=sindri://item/ITM-9"

# Guard: custom AW_STATE_DIR isolates inside $AW_STATE_DIR/share even when XDG_DATA_HOME is exported in the ambient shell.
linux_guard="$(AW_DESKTOP_APP_OS=Linux AW_SINDRI_APP_DIR="" XDG_DATA_HOME="/home/live/.local/share" aw_desktop_target_linux "$STATE_LIN")"
check "Linux custom AW_STATE_DIR beats ambient XDG_DATA_HOME" "$linux_guard" "$STATE_LIN/share"
# Default AW_STATE_DIR still respects XDG_DATA_HOME.
linux_xdg="$(HOME="$WORK/fake-home" AW_DESKTOP_APP_OS=Linux AW_SINDRI_APP_DIR="" XDG_DATA_HOME="$WORK/custom-xdg" aw_desktop_target_linux "$WORK/fake-home/.agentic-workflow")"
check "Linux default AW_STATE_DIR respects XDG_DATA_HOME" "$linux_xdg" "$WORK/custom-xdg"

[ "$fail" = 0 ] && echo "all install-desktop-app tests passed" || { echo "install-desktop-app tests FAILED"; exit 1; }
