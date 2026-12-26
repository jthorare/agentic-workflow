# shellcheck shell=bash
# scripts/lib/install-desktop-app.sh — macOS .app bundle and Linux FreeDesktop (.desktop + hicolor icons) packaging
# and installation for Sindri, sourced by scripts/install-cs.sh. Bash 3.2 compatible (macOS /bin/bash).
#
# Environment:
#   AW_SINDRI_APP_DIR            Override install target dir (macOS: dir holding Sindri.app; Linux: XDG data dir holding
#                                applications/ and icons/). Set to "none" to skip desktop app installation.
#   XDG_DATA_HOME                Standard Linux user data dir (default $HOME/.local/share) when AW_SINDRI_APP_DIR is unset.
#   AW_CS_SKIP_DESKTOP_REGISTER  Set to 1 to skip OS registration (lsregister, update-desktop-database, gtk-update-icon-cache).
#   AW_DESKTOP_APP_OS            Test seam: override `uname -s` (Darwin or Linux).

aw_desktop_os() {
  printf '%s\n' "${AW_DESKTOP_APP_OS:-$(uname -s)}"
}

aw_xml_escape() {
  printf '%s' "$1" | sed -e 's/&/\&amp;/g' -e 's/</\&lt;/g' -e 's/>/\&gt;/g' -e 's/"/\&quot;/g' -e "s/'/\&apos;/g"
}

aw_copy_fast() { # aw_copy_fast <src> <dst>
  if [ "$(uname -s)" = Darwin ]; then
    cp -c "$1" "$2" 2> /dev/null || cp -p "$1" "$2"
  else
    cp -p "$1" "$2"
  fi
}

aw_copy_dir_fast() { # aw_copy_dir_fast <src> <dst>
  if [ "$(uname -s)" = Darwin ]; then
    if cp -cR "$1" "$2" 2> /dev/null; then return 0; fi
    # Clear any partial copy from a failed clone before falling back so cp -R never nests $1 inside $2.
    rm -rf "$2"
  fi
  cp -R "$1" "$2"
}

# Atomic directory rename: reuse install-cs.sh's rename_dir when sourced from it, else fall back locally.
aw_rename_dir() {
  if declare -F rename_dir > /dev/null 2>&1; then
    rename_dir "$1" "$2"
  elif mv --version > /dev/null 2>&1; then
    mv -T "$1" "$2" 2> /dev/null
  else
    perl -e 'rename($ARGV[0], $ARGV[1]) or exit 1' "$1" "$2" 2> /dev/null
  fi
}

# Temp paths registered by aw_install_mac_app / aw_install_linux_desktop for cleanup on interrupt/failure.
AW_DESKTOP_TEMP_PATHS=()
aw_desktop_cleanup() {
  local p
  for p in "${AW_DESKTOP_TEMP_PATHS[@]+"${AW_DESKTOP_TEMP_PATHS[@]}"}"; do
    [ -n "$p" ] && [ -e "$p" ] && rm -rf "$p" 2> /dev/null || true
  done
  AW_DESKTOP_TEMP_PATHS=()
}

# aw_desktop_build_path <dotnet_root> <link_dir>: builds a clean, deduplicated PATH for GUI launches (Finder, Spotlight,
# Dock, or a Linux desktop launcher) that keeps standard system + Homebrew + user tool dirs alongside the current PATH.
aw_desktop_build_path() {
  local droot="$1" ldir="$2" out="" seg oldifs="$IFS"
  local raw="${ldir}:/opt/homebrew/bin:/opt/homebrew/sbin:/usr/local/bin:${droot}:${PATH:-}:/usr/bin:/bin:/usr/sbin:/sbin"
  IFS=:
  set -f
  for seg in $raw; do
    [ -n "$seg" ] || continue
    case ":$out:" in *":$seg:"*) continue ;; esac
    out="${out:+$out:}$seg"
  done
  set +f
  IFS="$oldifs"
  printf '%s' "$out"
}

# aw_write_info_plist <dest> <bundle_version> [<env_pairs_newline>]: writes macOS Sindri.app/Contents/Info.plist.
# Each line of env_pairs_newline is NAME=VALUE (optional; omitted in staged build, written during --link).
aw_write_info_plist() {
  local dest="$1" ver="$2" env_lines="${3:-}" v_esc line k v k_esc v2_esc
  v_esc="$(aw_xml_escape "$ver")"
  {
    cat <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key>
  <string>en</string>
  <key>CFBundleDisplayName</key>
  <string>Sindri</string>
  <key>CFBundleExecutable</key>
  <string>sindri-ui</string>
  <key>CFBundleIconFile</key>
  <string>Sindri</string>
  <key>CFBundleIdentifier</key>
  <string>dev.sindri.app</string>
  <key>CFBundleInfoDictionaryVersion</key>
  <string>6.0</string>
  <key>CFBundleName</key>
  <string>Sindri</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>CFBundleShortVersionString</key>
  <string>0.1.0</string>
  <key>CFBundleSignature</key>
  <string>????</string>
  <key>CFBundleVersion</key>
  <string>${v_esc}</string>
  <key>LSApplicationCategoryType</key>
  <string>public.app-category.developer-tools</string>
  <key>LSMinimumSystemVersion</key>
  <string>13.0</string>
  <key>NSHighResolutionCapable</key>
  <true/>
  <key>NSPrincipalClass</key>
  <string>NSApplication</string>
  <key>NSSupportsAutomaticGraphicsSwitching</key>
  <true/>
  <key>CFBundleURLTypes</key>
  <array>
    <dict>
      <key>CFBundleTypeRole</key>
      <string>Viewer</string>
      <key>CFBundleURLName</key>
      <string>dev.sindri.app.url</string>
      <key>CFBundleURLSchemes</key>
      <array>
        <string>sindri</string>
      </array>
    </dict>
  </array>
EOF
    if [ -n "$env_lines" ]; then
      printf '  <key>LSEnvironment</key>\n  <dict>\n'
      while IFS= read -r line; do
        [ -n "$line" ] || continue
        k="${line%%=*}"
        v="${line#*=}"
        k_esc="$(aw_xml_escape "$k")"
        v2_esc="$(aw_xml_escape "$v")"
        printf '    <key>%s</key>\n    <string>%s</string>\n' "$k_esc" "$v2_esc"
      done <<< "$env_lines"
      printf '  </dict>\n'
    fi
    printf '</dict>\n</plist>\n'
  } > "$dest"
}

# aw_stage_desktop_app <stage_dir> <tree_dir> <revision>
# Called during `install-cs.sh --publish`: builds <stage>/Sindri.app on macOS or stages Linux desktop icons in <stage>/desktop.
aw_stage_desktop_app() {
  local stage_dir="$1" tree_dir="$2" rev="$3" os ver pkg_dir app dylib f
  os="$(aw_desktop_os)"
  pkg_dir="$tree_dir/src/Sindri/Aw.Sindri.Ui.Desktop/Packaging"
  ver="${rev:0:12}"
  [ -n "$ver" ] || ver="0.1.0"

  case "$os" in
    Darwin)
      app="$stage_dir/Sindri.app"
      mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
      aw_copy_fast "$stage_dir/sindri-ui" "$app/Contents/MacOS/sindri-ui" || return 1
      chmod 755 "$app/Contents/MacOS/sindri-ui"
      # Native Avalonia/Skia libraries that sindri-ui dlopens beside itself.
      for dylib in "$stage_dir"/libAvaloniaNative.dylib "$stage_dir"/libHarfBuzzSharp.dylib "$stage_dir"/libSkiaSharp.dylib; do
        [ -f "$dylib" ] || continue
        aw_copy_fast "$dylib" "$app/Contents/MacOS/$(basename "$dylib")" || return 1
      done
      if [ -f "$pkg_dir/macOS/Sindri.icns" ]; then
        aw_copy_fast "$pkg_dir/macOS/Sindri.icns" "$app/Contents/Resources/Sindri.icns" || return 1
      fi
      printf 'APPL????' > "$app/Contents/PkgInfo"
      aw_write_info_plist "$app/Contents/Info.plist" "$ver"
      ;;
    Linux)
      if [ -d "$pkg_dir/linux" ]; then
        mkdir -p "$stage_dir/desktop"
        for f in "$pkg_dir/linux"/sindri.svg "$pkg_dir/linux"/sindri-512.png "$pkg_dir/linux"/sindri-256.png "$pkg_dir/linux"/sindri-128.png; do
          [ -f "$f" ] || continue
          aw_copy_fast "$f" "$stage_dir/desktop/$(basename "$f")" || return 1
        done
      fi
      ;;
  esac
}

# aw_verify_desktop_app <stage_dir> <tree_dir>
# Called during `install-cs.sh --publish` verify(): checks that the staged desktop bundle/assets are intact.
aw_verify_desktop_app() {
  local stage_dir="$1" tree_dir="$2" os pkg_dir
  os="$(aw_desktop_os)"
  pkg_dir="$tree_dir/src/Sindri/Aw.Sindri.Ui.Desktop/Packaging"
  case "$os" in
    Darwin)
      [ -x "$stage_dir/Sindri.app/Contents/MacOS/sindri-ui" ] || { echo "Sindri.app/Contents/MacOS/sindri-ui is missing or not executable"; return 1; }
      [ -f "$stage_dir/Sindri.app/Contents/Info.plist" ] || { echo "Sindri.app/Contents/Info.plist is missing"; return 1; }
      [ -f "$stage_dir/Sindri.app/Contents/PkgInfo" ] || { echo "Sindri.app/Contents/PkgInfo is missing"; return 1; }
      if [ -f "$pkg_dir/macOS/Sindri.icns" ] && [ ! -f "$stage_dir/Sindri.app/Contents/Resources/Sindri.icns" ]; then
        echo "Sindri.app/Contents/Resources/Sindri.icns is missing"; return 1
      fi
      ;;
    Linux)
      if [ -f "$pkg_dir/linux/sindri.svg" ] && [ ! -f "$stage_dir/desktop/sindri.svg" ]; then
        echo "desktop/sindri.svg is missing"; return 1
      fi
      ;;
  esac
  return 0
}

# aw_is_custom_state <state_dir>: returns 0 when AW_STATE_DIR points somewhere other than the default ~/.agentic-workflow.
aw_is_custom_state() {
  local default_state="$HOME/.agentic-workflow"
  [ "${1%/}" != "${default_state%/}" ]
}

# aw_desktop_target_mac <state_dir>: resolves the folder where Sindri.app is installed on macOS.
aw_desktop_target_mac() {
  local state_dir="$1"
  if [ -n "${AW_SINDRI_APP_DIR:-}" ]; then
    printf '%s\n' "$AW_SINDRI_APP_DIR"
    return 0
  fi
  # Guard scratch installs (e.g. tests setting AW_STATE_DIR=/tmp/...): never overwrite /Applications/Sindri.app.
  if aw_is_custom_state "$state_dir"; then
    printf '%s\n' "$state_dir/Applications"
    return 0
  fi
  if [ -d /Applications ] && [ -w /Applications ] && { [ ! -e /Applications/Sindri.app ] || [ -w /Applications/Sindri.app ]; }; then
    printf '%s\n' "/Applications"
  else
    printf '%s\n' "$HOME/Applications"
  fi
}

# aw_desktop_target_linux <state_dir>: resolves the XDG data root where applications/ and icons/ live on Linux.
aw_desktop_target_linux() {
  local state_dir="$1"
  if [ -n "${AW_SINDRI_APP_DIR:-}" ]; then
    printf '%s\n' "$AW_SINDRI_APP_DIR"
    return 0
  fi
  # Check custom AW_STATE_DIR before XDG_DATA_HOME so scratch installs never overwrite live ~/.local/share entries.
  if aw_is_custom_state "$state_dir"; then
    printf '%s\n' "$state_dir/share"
    return 0
  fi
  if [ -n "${XDG_DATA_HOME:-}" ]; then
    printf '%s\n' "$XDG_DATA_HOME"
    return 0
  fi
  printf '%s\n' "$HOME/.local/share"
}

# aw_install_desktop_app_dry <state_dir>
aw_install_desktop_app_dry() {
  local state_dir="$1" os target
  if [ "${AW_SINDRI_APP_DIR:-}" = none ]; then
    say "[dry-run] would skip desktop app install (AW_SINDRI_APP_DIR=none)"
    return 0
  fi
  os="$(aw_desktop_os)"
  case "$os" in
    Darwin)
      target="$(aw_desktop_target_mac "$state_dir")"
      say "[dry-run] would install $target/Sindri.app from $state_dir/bin/cs/current/Sindri.app"
      ;;
    Linux)
      target="$(aw_desktop_target_linux "$state_dir")"
      say "[dry-run] would install $target/applications/dev.sindri.app.desktop and hicolor icons"
      ;;
  esac
}

# aw_install_desktop_app <state_dir> <base_dir> <stamp> <dotnet_root> <link_dir>
# Called during `install-cs.sh --link`: installs /Applications/Sindri.app (macOS) or dev.sindri.app.desktop + icons (Linux).
aw_install_desktop_app() {
  local state_dir="$1" base_dir="$2" stamp="$3" droot="$4" ldir="$5" os
  if [ "${AW_SINDRI_APP_DIR:-}" = none ]; then return 0; fi
  os="$(aw_desktop_os)"
  case "$os" in
    Darwin) aw_install_mac_app "$state_dir" "$base_dir" "$stamp" "$droot" "$ldir" ;;
    Linux)  aw_install_linux_desktop "$state_dir" "$base_dir" "$stamp" "$droot" "$ldir" ;;
  esac
}

aw_is_macho() { # aw_is_macho <file>: returns 0 if file is a Mach-O executable (not a test stub script)
  [ -f "$1" ] || return 1
  case "$(file -b "$1" 2> /dev/null || true)" in
    *Mach-O*) return 0 ;;
    *) return 1 ;;
  esac
}

aw_install_mac_app() {
  local state_dir="$1" base_dir="$2" stamp="$3" droot="$4" ldir="$5"
  local src="$base_dir/$stamp/Sindri.app"
  [ -d "$src" ] || return 0
  local target_dir target stage_app backup_app ver rev env_lines gui_path lsreg
  target_dir="$(aw_desktop_target_mac "$state_dir")"
  target="$target_dir/Sindri.app"
  mkdir -p "$target_dir"

  rev="$(sed -n 's/^commit=//p' "$base_dir/$stamp/build-info" 2> /dev/null | head -1 || true)"
  ver="${rev:0:12}"
  [ -n "$ver" ] || ver="$stamp"

  gui_path="$(aw_desktop_build_path "$droot" "$ldir")"
  env_lines="$(printf 'DOTNET_ROOT=%s\nPATH=%s\n' "$droot" "$gui_path")"
  if aw_is_custom_state "$state_dir"; then
    env_lines="$(printf '%s\nAW_STATE_DIR=%s\n' "$env_lines" "$state_dir")"
  fi
  if [ -n "${AW_SINDRI_HOME:-}" ] && [ "${AW_SINDRI_HOME%/}" != "${state_dir%/}/sindri-app" ]; then
    env_lines="$(printf '%s\nAW_SINDRI_HOME=%s\n' "$env_lines" "$AW_SINDRI_HOME")"
  fi

  stage_app="$target_dir/.Sindri.app.stage.$$"
  backup_app="$target_dir/.Sindri.app.old.$$"
  AW_DESKTOP_TEMP_PATHS+=("$stage_app")
  rm -rf "$stage_app" "$backup_app"
  if ! aw_copy_dir_fast "$src" "$stage_app"; then
    rm -rf "$stage_app"
    die "staging $target failed" || return 1
  fi
  if ! aw_write_info_plist "$stage_app/Contents/Info.plist" "$ver" "$env_lines"; then
    rm -rf "$stage_app"
    die "writing Info.plist for $target failed" || return 1
  fi

  # Ad-hoc sign real Mach-O bundles so macOS treats the bundle consistently for Gatekeeper / Accessibility / Dock permissions.
  local sign_err
  if [ "$(uname -s)" = Darwin ] && command -v codesign > /dev/null 2>&1 && aw_is_macho "$stage_app/Contents/MacOS/sindri-ui"; then
    if ! sign_err="$(codesign --force --deep --sign - "$stage_app" 2>&1)"; then
      rm -rf "$stage_app"
      die "codesign failed for $target: $sign_err" || return 1
    fi
  fi

  # Atomic swap using rename(2) (aw_rename_dir never nests stage inside an existing directory).
  if [ -e "$target" ] || [ -L "$target" ]; then
    if ! aw_rename_dir "$target" "$backup_app"; then
      rm -rf "$stage_app"
      die "could not move existing $target aside" || return 1
    fi
  fi
  if ! aw_rename_dir "$stage_app" "$target"; then
    if [ -e "$backup_app" ] || [ -L "$backup_app" ]; then
      if ! aw_rename_dir "$backup_app" "$target"; then
        rm -rf "$stage_app"
        die "could not install $target and restoring the previous bundle failed (prior bundle left at $backup_app)" || return 1
      fi
    fi
    rm -rf "$stage_app"
    die "could not install $target" || return 1
  fi
  rm -rf "$backup_app" 2> /dev/null || true
  AW_DESKTOP_TEMP_PATHS=()

  # Register with LaunchServices so Spotlight, Finder and sindri:// URLs pick up the bundle immediately.
  if [ "${AW_CS_SKIP_DESKTOP_REGISTER:-0}" != 1 ] && [ "$(uname -s)" = Darwin ] && [ -z "${AW_SINDRI_APP_DIR:-}" ] && ! aw_is_custom_state "$state_dir"; then
    lsreg="/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister"
    if [ -x "$lsreg" ]; then
      "$lsreg" -f "$target" > /dev/null 2>&1 || true
    fi
  fi
  say "desktop app -> $target"
}

aw_install_linux_desktop() {
  local state_dir="$1" base_dir="$2" stamp="$3" droot="$4" ldir="$5"
  local xdg_data apps_dir icons_dir launcher tmp_launcher desktop tmp_desktop gui_path
  xdg_data="$(aw_desktop_target_linux "$state_dir")"
  apps_dir="$xdg_data/applications"
  icons_dir="$xdg_data/icons/hicolor"
  mkdir -p "$apps_dir"

  # Thin launcher beside bin/cs/current: exports DOTNET_ROOT and PATH (DetachedProcessStarter resolves sibling binaries
  # dynamically from current/sindri so upgrades while sindri-ui stays open never pin an old stamp), then execs current/sindri-ui.
  launcher="$base_dir/sindri-desktop"
  tmp_launcher="$(mktemp "$base_dir/.sindri-desktop.XXXXXX")"
  AW_DESKTOP_TEMP_PATHS+=("$tmp_launcher")
  gui_path="$(aw_desktop_build_path "$droot" "$ldir")"
  {
    echo '#!/usr/bin/env bash'
    echo '# install-cs: desktop launcher for sindri-ui; scripts/install-cs.sh writes it'
    echo "[ -n \"\${DOTNET_ROOT:-}\" ] || DOTNET_ROOT=$(shq "$droot")"
    echo 'export DOTNET_ROOT'
    echo "export PATH=\"\${PATH:+\$PATH:}\"$(shq "$gui_path")"
    if aw_is_custom_state "$state_dir"; then
      echo "[ -n \"\${AW_STATE_DIR:-}\" ] || AW_STATE_DIR=$(shq "$state_dir")"
      echo 'export AW_STATE_DIR'
    fi
    if [ -n "${AW_SINDRI_HOME:-}" ] && [ "${AW_SINDRI_HOME%/}" != "${state_dir%/}/sindri-app" ]; then
      echo "[ -n \"\${AW_SINDRI_HOME:-}\" ] || AW_SINDRI_HOME=$(shq "$AW_SINDRI_HOME")"
      echo 'export AW_SINDRI_HOME'
    fi
    echo "cur=\"\$(cd $(shq "$base_dir/current") 2> /dev/null && pwd -P)\" || { echo \"sindri-ui: no C# build is linked (run scripts/install-cs.sh)\" >&2; exit 1; }"
    echo 'exec "$cur/sindri-ui" "$@"'
  } > "$tmp_launcher" || { rm -f "$tmp_launcher"; die "writing $launcher failed" || return 1; }
  chmod 755 "$tmp_launcher" || { rm -f "$tmp_launcher"; die "chmod on $launcher failed" || return 1; }
  mv -f "$tmp_launcher" "$launcher" || { rm -f "$tmp_launcher"; die "installing $launcher failed" || return 1; }

  # Install hicolor icons (scalable SVG + 128/256/512 PNGs) if staged in this build.
  local desk_src="$base_dir/$stamp/desktop"
  if [ -d "$desk_src" ]; then
    if [ -f "$desk_src/sindri.svg" ]; then
      mkdir -p "$icons_dir/scalable/apps"
      install -m 644 "$desk_src/sindri.svg" "$icons_dir/scalable/apps/dev.sindri.app.svg"
    fi
    local sz
    for sz in 128 256 512; do
      if [ -f "$desk_src/sindri-$sz.png" ]; then
        mkdir -p "$icons_dir/${sz}x${sz}/apps"
        install -m 644 "$desk_src/sindri-$sz.png" "$icons_dir/${sz}x${sz}/apps/dev.sindri.app.png"
      fi
    done
  fi

  # Write FreeDesktop .desktop entry atomically.
  desktop="$apps_dir/dev.sindri.app.desktop"
  tmp_desktop="$(mktemp "$apps_dir/.dev.sindri.app.desktop.XXXXXX")"
  AW_DESKTOP_TEMP_PATHS+=("$tmp_desktop")
  local exec_q
  exec_q="$(printf '%s' "$launcher" | sed -e 's/\\/\\\\/g' -e 's/"/\\"/g')"
  cat > "$tmp_desktop" <<EOF || { rm -f "$tmp_desktop"; die "writing $desktop failed" || return 1; }
[Desktop Entry]
Type=Application
Version=1.0
Name=Sindri
GenericName=Agent Control Plane
Comment=Control plane and workspace for AI coding agents
Exec="${exec_q}" %u
Icon=dev.sindri.app
Terminal=false
Categories=Development;Utility;
Keywords=sindri;agent;workflow;board;ai;
StartupNotify=true
StartupWMClass=dev.sindri.app
MimeType=x-scheme-handler/sindri;
EOF
  chmod 644 "$tmp_desktop" || { rm -f "$tmp_desktop"; die "chmod on $desktop failed" || return 1; }
  mv -f "$tmp_desktop" "$desktop" || { rm -f "$tmp_desktop"; die "installing $desktop failed" || return 1; }
  AW_DESKTOP_TEMP_PATHS=()

  if [ "${AW_CS_SKIP_DESKTOP_REGISTER:-0}" != 1 ] && [ "$(uname -s)" = Linux ] && [ -z "${AW_SINDRI_APP_DIR:-}" ] && ! aw_is_custom_state "$state_dir"; then
    if command -v update-desktop-database > /dev/null 2>&1; then
      update-desktop-database -q "$apps_dir" 2> /dev/null || true
    fi
    if command -v gtk-update-icon-cache > /dev/null 2>&1 && [ -d "$icons_dir" ]; then
      gtk-update-icon-cache -f -t "$icons_dir" > /dev/null 2>&1 || true
    fi
  fi
  say "desktop entry -> $desktop"
}
