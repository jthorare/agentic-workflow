#!/usr/bin/env bash
# scripts/install-deps.sh — the external tools the toolkit shells out to, installed or checked once per box.
# Called by setup.sh; also runnable alone. Honors AW_DRY_RUN=1 (prints what it would do, writes nothing).
#
#   user-level, installed here (no root):
#     uv           Linux: astral.sh installer into ~/.local/bin; macOS: brew
#     graphify     the code index's feature-cluster tool, `uv tool install graphifyy==<pin> --exclude-newer <date>`;
#                  the pin is context/graphify.pin's graphify row (what `sindri index setup` installs)
#     code-index graphify  the new code index's own copy: a virtual environment at ${AW_STATE_DIR:-~/.agentic-workflow}/cache/code-index/
#                  graphify-<version>-<requirements sha12>/, `uv pip install --require-hashes` from context/code-index-requirements.txt
#                  with the lock's --exclude-newer date (context/code-index.lock, scripts/code-index-lock.sh); the build checks that binary
#     ollama model the lock's embedding model: `ollama pull <name>` when `ollama list` doesn't show the pinned digest (the build never pulls).
#                  Ollama itself is not installed here: without it, or without a running server, this step warns and skips (embeddings are optional)
#     temporal, temporal-test-server, vale   scripts/binaries-lock.sh fetch <name> (sha256-verified, idempotent) into
#                  ${AW_STATE_DIR:-~/.agentic-workflow}/cache/bin/<name>-<pin>/, where sindri serve, the tests and
#                  scripts/check-prose.sh look; `temporal --version` and `vale --version` are run afterwards and a failed
#                  fetch or a binary that won't run fails the script
#     tlc.sh doctor  the model check's tools (skills/formal-verify/scripts/tlc.sh; TLC_SH replaces the path, tests): its `java:` and
#                  `tla2tools:` lines are read (exit 3 when either is missing). A missing or older-than-11 java installs the `java`
#                  package (JDK 21, config/lib/sys-pkg.sh; Homebrew's keg-only openjdk@21 is then linked onto PATH); a missing
#                  jar runs `tlc.sh fetch` (pinned, sha256-verified, into ${AW_STATE_DIR:-~/.agentic-workflow}/cache/bin/)
#   systemd-run --user --scope is checked (a warning only: the Sindri sandbox's limits need a user manager; AW_DEPS_SYSTEMD_PROBE replaces the command, tests).
#   bwrap is also probed with a no-op sandbox (`bwrap --ro-bind / / true`); when that fails because AppArmor restricts
#   user namespaces (Ubuntu 24.04), the /etc/apparmor.d/bwrap profile is written and loaded with sudo, then probed again.
#   system packages, installed when missing through config/lib/sys-pkg.sh (sudo + apt-get/dnf/yum/pacman/zypper on
#   Linux, Homebrew on macOS, installing Homebrew itself when needed); AW_NO_SYSTEM_INSTALL=1 only prints the command:
#     Linux: bubblewrap (bwrap: graphify never runs unsandboxed), socat (the Sindri sandbox's forwarders), libsecret-tools (secret-tool: Sindri keychain:
#            pointers), clang + zlib1g-dev (NativeAOT), lsof, tmux, curl, git
#     macOS: tmux
#
#   bubblewrap and socat are SOFT until SB-5a wires the Sindri sandbox into a launch: installed when missing, but a failure to install them only warns (SOFT_PKGS below).
#   sqlite3 (Linux; macOS ships it) is SOFT too: the metrics and friction reports and the UI fixtures read databases with it.
#
# Exit: 0 everything present or installed, 1 something could not be installed (system package, AppArmor fix, user-level tool).
# Bash 3.2 compatible (macOS /bin/bash).
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
dry() { [ "${AW_DRY_RUN:-0}" = "1" ]; }
OS="${AW_DEPS_OS:-$(uname -s)}"
FAILED=0

case ":$PATH:" in *":$HOME/.local/bin:"*) ;; *) export PATH="$HOME/.local/bin:$PATH" ;; esac

echo "=== External tools (uv, graphify, Temporal, vale, system packages) ==="

# --- system packages: check, then install what is missing (config/lib/sys-pkg.sh: sudo on Linux, Homebrew on macOS) ---
# shellcheck source=config/lib/sys-pkg.sh
source "$ROOT/config/lib/sys-pkg.sh"
MISSING_PKGS=""
BWRAP_BROKEN=0
BWRAP_RESTRICTED=""
need() {   # <command> <logical package (sys-pkg.sh)> [<what needs it>]
  if command -v "$1" &>/dev/null; then echo "  $1: found"; else
    echo "  $1: MISSING${3:+ ($3)}"; MISSING_PKGS="$MISSING_PKGS $2"
  fi
}
check_system() {
  MISSING_PKGS=""
  if [ "$OS" = "Linux" ]; then
    need bwrap bubblewrap "network sandbox for graphify; it never runs unsandboxed"
    need socat socat "Sindri sandbox forwarders; without it a sandboxed launch is SND-LAUNCH-014 no-forwarder"
    need secret-tool secret-tool "Sindri keychain: pointers"
    need clang clang "NativeAOT publish"
    if [ -e "${AW_DEPS_ZLIB_H:-/usr/include/zlib.h}" ]; then echo "  zlib.h: found"; else
      echo "  zlib.h: MISSING (NativeAOT publish)"; MISSING_PKGS="$MISSING_PKGS zlib-dev"
    fi
    need lsof lsof "port and lock probes"
    need tmux tmux "Sindri sessions"
    need curl curl "downloads"
    need git git
    need sqlite3 sqlite3 "metrics and friction reports"
  elif [ "$OS" = "Darwin" ]; then
    need tmux tmux "Sindri sessions"
    need terminal-notifier terminal-notifier "clickable Sindri banners; without it Sindri shows none, since an osascript banner opens Script Editor"
  fi
}
# bwrap present is not enough: Ubuntu 24.04 (kernel.apparmor_restrict_unprivileged_userns=1, no profile for bwrap) refuses
# the user namespace, so graphify could never run. Probe a no-op sandbox; AW_DEPS_BWRAP_PROBE replaces the command (tests).
probe_bwrap() {
  BWRAP_BROKEN=0
  [ "$OS" = "Linux" ] && command -v bwrap &>/dev/null || return 0
  if _why="$(eval "${AW_DEPS_BWRAP_PROBE:-bwrap --ro-bind / / true}" 2>&1)"; then echo "  bwrap: sandbox works"; else
    echo "  bwrap: found but cannot create a sandbox (${_why:-no output})"; BWRAP_BROKEN=1
    _restrict=""; read -r _restrict <"${AW_DEPS_USERNS_FILE:-/proc/sys/kernel/apparmor_restrict_unprivileged_userns}" 2>/dev/null || true
    BWRAP_RESTRICTED="$_restrict"
  fi
}

# The sandbox's cgroup limits run through `systemd-run --user --scope`. Not a package to install (systemd is the base system),
# and the sandbox is not wired into a launch yet, so this only warns: a missing user manager is SND-LAUNCH-014 no-user-manager.
probe_systemd_run() {
  [ "$OS" = "Linux" ] || return 0
  if ! command -v systemd-run &>/dev/null; then
    echo "  systemd-run: MISSING (WARN: the Sindri sandbox's limits need a systemd user manager)"; return 0
  fi
  if eval "${AW_DEPS_SYSTEMD_PROBE:-systemd-run --user --scope --quiet true}" >/dev/null 2>&1; then echo "  systemd-run: user scope works"; else
    echo "  systemd-run: found but no user scope (WARN: the Sindri sandbox's limits need a systemd user manager; loginctl enable-linger \"\$USER\")"
  fi
}

# Installed when missing, but a failure to install them only warns. sqlite3: only reports and fixtures read it. bubblewrap and
# socat: until SB-5a wires the Sindri sandbox into a launch (take them off this list then).
SOFT_PKGS="bubblewrap socat sqlite3"
hard_missing() {   # the packages in $MISSING_PKGS that setup cannot go on without
  local p hard=""
  for p in $MISSING_PKGS; do case " $SOFT_PKGS " in *" $p "*) ;; *) hard="$hard $p" ;; esac; done
  echo "$hard"
}

check_system
if [ -n "$MISSING_PKGS" ]; then
  echo ""
  echo "  Installing missing system packages:$MISSING_PKGS"
  INITIAL_HARD="$(hard_missing)"
  if aw_sys_install $MISSING_PKGS && ! dry; then
    echo "  Checking again:"
    check_system
    if [ -n "$MISSING_PKGS" ]; then
      echo "  WARN: still missing after the install:$MISSING_PKGS"
      if [ -n "$(hard_missing)" ]; then FAILED=1; else echo "  (only $SOFT_PKGS: none of them is required, so setup goes on)"; fi
    fi
  elif ! dry; then
    if [ -n "$INITIAL_HARD" ]; then FAILED=1; else echo "  WARN: could not install$MISSING_PKGS (none of them is required, so setup goes on)"; fi
  fi
fi
probe_bwrap
probe_systemd_run

# --- uv ---
if command -v uv &>/dev/null; then
  echo "  uv: already installed ($(uv --version 2>/dev/null || echo 'unknown version'))"
elif dry; then
  echo "  [dry-run] would install uv (brew on macOS, astral.sh/uv/install.sh elsewhere)"
else
  echo "  Installing uv..."
  if [ "$OS" = "Darwin" ]; then aw_ensure_brew && brew install uv || true
  elif command -v curl &>/dev/null; then curl -LsSf https://astral.sh/uv/install.sh | sh || true; fi
  if command -v uv &>/dev/null; then echo "  uv: installed"; else
    echo "  WARN: uv install failed; install it (https://docs.astral.sh/uv/getting-started/installation/) and rerun"; FAILED=1
  fi
fi

# --- graphify at the pin context/graphify.pin declares ---
GPIN="$ROOT/context/graphify.pin"
PIN="$(awk '$1 == "graphify" && NF == 3 { print $2; exit }' "$GPIN" 2>/dev/null || true)"
PIN_DATE="$(awk '$1 == "graphify" && NF == 3 { print $3; exit }' "$GPIN" 2>/dev/null || true)"
if [ -z "$PIN" ] || [ -z "$PIN_DATE" ]; then
  echo "  WARN: context/graphify.pin has no graphify row; skipping graphify"; FAILED=1
elif command -v graphify &>/dev/null && [ "$(graphify --version 2>/dev/null | grep -oE '[0-9]+\.[0-9]+\.[0-9]+' | head -1)" = "$PIN" ]; then
  echo "  graphify: already installed ($PIN)"
elif dry; then
  echo "  [dry-run] would run: uv tool install graphifyy==$PIN --exclude-newer $PIN_DATE"
elif command -v uv &>/dev/null; then
  echo "  Installing graphifyy==$PIN (dependencies age-gated to $PIN_DATE)..."
  if uv tool install "graphifyy==$PIN" --exclude-newer "$PIN_DATE"; then echo "  graphify: installed ($PIN)"; else
    echo "  WARN: graphify install failed; run: uv tool install graphifyy==$PIN --exclude-newer $PIN_DATE"; FAILED=1
  fi
else
  echo "  WARN: graphify not installed (uv missing)"; FAILED=1
fi

# --- code index pins (context/code-index.lock): graphify in its own environment, the Ollama embedding model ---
CI_LOCK="$ROOT/scripts/code-index-lock.sh"
if ! bash "$CI_LOCK" check >/dev/null 2>&1; then
  echo "  WARN: context/code-index.lock fails scripts/code-index-lock.sh check; skipping the code index pins"; FAILED=1
else
  CI_VER="$(bash "$CI_LOCK" get graphify-version)"; CI_DATE="$(bash "$CI_LOCK" get graphify-date)"; CI_SHA="$(bash "$CI_LOCK" get requirements-sha256)"
  CI_ENV="${AW_STATE_DIR:-$HOME/.agentic-workflow}/cache/code-index/graphify-$CI_VER-${CI_SHA:0:12}"
  CI_REQ="$ROOT/context/code-index-requirements.txt"
  # The requirements are compiled for Python >= 3.11 (code-index.lock); without a pin uv takes whatever it finds first, e.g. a
  # managed 3.10, and the hash-pinned install can't resolve. uv downloads this Python when the box has none.
  CI_PY=3.12
  if [ -x "$CI_ENV/bin/graphify" ] && [ "$("$CI_ENV/bin/graphify" --version 2>/dev/null | grep -oE '[0-9]+\.[0-9]+\.[0-9]+' | head -1)" = "$CI_VER" ]; then
    echo "  code-index graphify: already installed ($CI_ENV)"
  elif dry; then
    echo "  [dry-run] would run: uv venv $CI_ENV --python $CI_PY && uv pip install --python $CI_ENV/bin/python --require-hashes -r $CI_REQ --exclude-newer $CI_DATE"
  elif command -v uv &>/dev/null; then
    echo "  Installing graphifyy==$CI_VER into $CI_ENV (hash-pinned, dependencies age-gated to $CI_DATE)..."
    # A venv's scripts name their own path, so it is built where it lives; an earlier half-built one is removed first.
    if { [ ! -e "$CI_ENV" ] || find "$CI_ENV" -delete; } && mkdir -p "$(dirname "$CI_ENV")" && uv venv --quiet "$CI_ENV" --python "$CI_PY" \
      && uv pip install --quiet --python "$CI_ENV/bin/python" --require-hashes -r "$CI_REQ" --exclude-newer "$CI_DATE" \
      && [ "$("$CI_ENV/bin/graphify" --version 2>/dev/null | grep -oE '[0-9]+\.[0-9]+\.[0-9]+' | head -1)" = "$CI_VER" ]; then
      echo "  code-index graphify: installed ($CI_ENV)"
    else
      echo "  WARN: code-index graphify install failed; rerun after: uv venv $CI_ENV --python $CI_PY && uv pip install --python $CI_ENV/bin/python --require-hashes -r $CI_REQ --exclude-newer $CI_DATE"; FAILED=1
    fi
  else
    echo "  WARN: code-index graphify not installed (uv missing)"; FAILED=1
  fi

  CI_MODEL="$(bash "$CI_LOCK" get model)"; CI_DIGEST="$(bash "$CI_LOCK" get model-digest)"; CI_ID="${CI_DIGEST#sha256:}"; CI_ID="${CI_ID:0:12}"
  if ! command -v ollama &>/dev/null; then
    echo "  WARN: ollama not installed; skipping the embedding model $CI_MODEL (install Ollama, https://ollama.com/download, and rerun)"
  elif dry; then
    echo "  [dry-run] would run: ollama pull $CI_MODEL (unless ollama list shows id $CI_ID)"
  elif ! _list="$(ollama list 2>&1)"; then
    echo "  WARN: the Ollama server does not answer; start it (the app, or \`ollama serve\`) and rerun to pull $CI_MODEL"
  elif printf '%s\n' "$_list" | awk -v m="$CI_MODEL" -v id="$CI_ID" '$1 == m && $2 == id { f = 1 } END { exit !f }'; then
    echo "  ollama model: already pulled ($CI_MODEL, $CI_ID)"
  else
    echo "  Pulling $CI_MODEL (about 275 MB)..."
    if ! ollama pull "$CI_MODEL"; then
      echo "  WARN: ollama pull $CI_MODEL failed; run it by hand"; FAILED=1
    else
      # The pin is the digest, and a moved tag pulls another one: read the list again and compare the ids.
      _got="$(ollama list 2>/dev/null | awk -v m="$CI_MODEL" '$1 == m { print $2; exit }')"
      if [ "$_got" = "$CI_ID" ]; then echo "  ollama model: pulled ($CI_MODEL, $CI_ID)"; else
        echo "  WARN: $CI_MODEL now has id ${_got:-none}, not the pinned $CI_ID (the tag moved?); update context/code-index.lock in a reviewed change"; FAILED=1
      fi
    fi
  fi
fi

# --- Temporal CLI + time-skipping test server, and vale (scripts/check-prose.sh) (binaries.lock) ---
for _bin in temporal temporal-test-server vale; do
  if dry; then
    echo "  [dry-run] would run: scripts/binaries-lock.sh fetch $_bin"
  elif _path="$(bash "$ROOT/scripts/binaries-lock.sh" fetch "$_bin")"; then
    # sindri serve and the tests look for the CLI at <AW_STATE_DIR>/cache/bin/temporal-<pin>/temporal (the path fetch printed)
    if [ "$_bin" = "temporal" ] || [ "$_bin" = "vale" ]; then
      if _v="$("$_path" --version 2>&1)"; then echo "  $_bin: $_path ($_v)"; else
        echo "  WARN: $_path does not run: $_v"; FAILED=1
      fi
    else
      echo "  $_bin: $_path"
    fi
  else
    echo "  WARN: scripts/binaries-lock.sh fetch $_bin failed"; FAILED=1
  fi
done

# --- TLA+ tools (the model check, sindri's step.model.check): java 11 or newer, and the pinned tla2tools.jar ---
TLC_SH="${TLC_SH:-$ROOT/skills/formal-verify/scripts/tlc.sh}"
tlc_doctor() {   # sets TLC_OUT and TLC_RC from `tlc.sh doctor`, and TLC_JAVA_OK / TLC_JAR_OK from its two lines
  TLC_RC=0; TLC_OUT="$(bash "$TLC_SH" doctor 2>&1)" || TLC_RC=$?
  TLC_JAVA_OK=0; TLC_JAR_OK=0
  printf '%s\n' "$TLC_OUT" | grep '^java: ok' >/dev/null && TLC_JAVA_OK=1
  printf '%s\n' "$TLC_OUT" | grep '^tla2tools: ok' >/dev/null && TLC_JAR_OK=1
  return 0
}
tlc_doctor
if [ "$TLC_RC" != "0" ] && [ "$TLC_RC" != "3" ]; then
  echo "  WARN: tlc.sh doctor failed (exit $TLC_RC): $(printf '%s\n' "$TLC_OUT" | tr '\n' ' ')"; FAILED=1
elif [ "$TLC_JAVA_OK" = "1" ] && [ "$TLC_JAR_OK" = "1" ]; then
  echo "  tlc: java and tla2tools.jar found"
else
  if [ "$TLC_JAVA_OK" = "1" ]; then echo "  java: found"; else
    echo "  java: MISSING or older than 11 (model check)"
    if aw_sys_install java && ! dry; then
      if [ "$OS" = "Darwin" ] && command -v brew &>/dev/null; then brew link --force openjdk@21 >/dev/null 2>&1 || true; fi
      tlc_doctor
      if [ "$TLC_JAVA_OK" = "1" ]; then echo "  java: installed"; else echo "  WARN: java still not usable after the install"; FAILED=1; fi
    elif ! dry; then FAILED=1; fi
    if dry && [ "$OS" = "Darwin" ]; then echo "  [dry-run] would run: brew link --force openjdk@21"; fi
  fi
  if [ "$TLC_JAR_OK" = "1" ]; then echo "  tla2tools.jar: found"; elif dry; then
    echo "  [dry-run] would run: skills/formal-verify/scripts/tlc.sh fetch"
  elif _jar="$(bash "$TLC_SH" fetch 2>&1)"; then echo "  tla2tools.jar: ${_jar##*$'\n'}"; else
    echo "  WARN: tlc.sh fetch failed: $(printf '%s\n' "$_jar" | tr '\n' ' ')"; FAILED=1
  fi
fi

# --- bwrap present but unusable: apply the AppArmor profile (root), probe again ---
BWRAP_PROFILE='abi <abi/4.0>,
include <tunables/global>
profile bwrap /usr/bin/bwrap flags=(unconfined) {
  userns,
  include if exists <local/bwrap>
}'
if [ "$BWRAP_BROKEN" = "1" ]; then
  echo ""
  if [ "$BWRAP_RESTRICTED" = "1" ]; then
    echo "  AppArmor blocks unprivileged user namespaces (kernel.apparmor_restrict_unprivileged_userns=1) and has no profile"
    echo "  for /usr/bin/bwrap, so graphify's sandbox cannot start. Adding the profile /etc/apparmor.d/bwrap:"
    printf '%s\n' "$BWRAP_PROFILE" | sed 's/^/    | /'
    if dry; then
      echo "  [dry-run] would run: sudo tee /etc/apparmor.d/bwrap; sudo apparmor_parser -r /etc/apparmor.d/bwrap"
      echo "  [dry-run] a real run would apply it and probe again"
    elif [ "${AW_NO_SYSTEM_INSTALL:-0}" = "1" ]; then
      echo "  AW_NO_SYSTEM_INSTALL=1, so nothing is applied. Write that profile with sudo tee, then run:"
      echo "    sudo apparmor_parser -r /etc/apparmor.d/bwrap"
      FAILED=1
    elif printf '%s\n' "$BWRAP_PROFILE" | aw_sys_root tee /etc/apparmor.d/bwrap >/dev/null \
      && aw_sys_root apparmor_parser -r /etc/apparmor.d/bwrap; then
      probe_bwrap
      [ "$BWRAP_BROKEN" = "1" ] && FAILED=1
    else
      echo "  WARN: applying the AppArmor profile failed"; FAILED=1
    fi
  else
    echo "  bwrap cannot create a sandbox and the AppArmor userns restriction is not the cause; run \`bwrap --ro-bind / / true\` and read its error."
    if dry; then echo "  [dry-run] a real run would stop here"; else FAILED=1; fi
  fi
fi

[ "$FAILED" = "0" ]
