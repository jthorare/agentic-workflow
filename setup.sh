#!/usr/bin/env bash
# Agentic Workflow — one-command setup for Claude Code, Codex, Cursor and the Antigravity CLI (agy).
#
# Usage:
#   ./setup.sh [--providers claude,codex,cursor,antigravity] [--dry-run]
#   ./setup.sh --install-agents [--providers ...] [--dry-run]
#   ./setup.sh [--providers ...] --with-sindri   # accepted, does nothing (the C# Sindri itself is always installed)
#   ./setup.sh [--providers ...] --with-executor # turn the Executor gateway on: one MCP server for all your services (docs/csharp/executor.md)
#   ./setup.sh [--providers ...] --no-executor   # turn it off again: remove its MCP registrations, server and link
#   ./setup.sh [--providers ...] --no-onyx       # accepted, does nothing (setup no longer runs Onyx)
#   ./setup.sh [--providers ...] --with-meta     # also install the /meta harness: aw-meta CLI, hooks, launcher and the meta skill (opt-in)
#   ./setup.sh [--providers ...] --with-scope-gate  # also install the brief-scope gate on Agent dispatches (opt-in: 97.6% of its verdicts were rubber-stamps)
#   ./setup.sh [--providers ...] --no-fleet      # skip the aw:fleet session-state hook (default-on for claude, codex, cursor and antigravity; --with-fleet is accepted and does nothing)
#   ./setup.sh [--providers ...] --no-tldraw     # skip the tldraw offline app (the canvas agents draw diagrams on)
#   ./setup.sh [--providers ...] --no-clove      # skip installing clove (copy-on-write git worktrees)
#   ./setup.sh [--providers ...] --with-warp-layout  # macOS: also install the Warp window layout (Control-Option-1 through 0; opt-in, edits ~/.zshrc)
#   ./setup.sh [--providers ...] --with-mods     # also install the Claude Code mods in mods/ (pr-line, my-prs) through `claude plugin` (opt-in)
#   ./setup.sh [--providers ...] --with-tmux     # also install the toolkit's tmux config to ~/.tmux.conf (opt-in; old file backed up)
#   ./setup.sh [--providers ...] --with-memory-sync  # also copy Claude's memories to codex, cursor and antigravity as an index + files (opt-in; they can hold work details)
#   ./setup.sh [--providers ...] --with-planning # also link the planning skill pack (autoplan, the plan reviews, cso, system-design, formal-verify)
#   ./setup.sh [--providers ...] --with-scaffolds # also link the C# scaffold skill pack (new-package, new-slice, new-toolkit)
#   ./setup.sh [--providers ...] --with-design   # also link the design skill pack (web and desktop) and the external packs
#   ./setup.sh [--providers ...] --with-ios      # also link the iOS skill pack (design-*-ios), and, on macOS only, register the xcodebuildmcp MCP server and install Claude's swift-lsp plugin (both need Xcode)
#   ./setup.sh [--providers ...] --with-external # also link the external packs (impeccable, emil-design-eng, taste-skill, tdd-artifact, ui-sdk)
#   ./setup.sh [--providers ...] --with-extra    # also link the rarely used extra pack (meta, judge, bugFixOrchestrator, syncDocs, deslop, intent-layer-lint, ...)
#   ./setup.sh [--providers ...] --with-all      # link every skill pack (planning, scaffolds, design, ios, extra, external)
#     Without these, only the 21 core skills (+ bootstrap) are linked. Each run links the packs it names and unlinks the toolkit's
#     links of the others, and its last lines name every skill it unlinked with the flag that brings it back;
#     $AW_STATE_DIR/installed-packs records the packs. Pack lists: providers/skill-packs.sh.
#     Without the ios pack, a run also removes the xcodebuildmcp MCP server an older setup registered (every other server stays).
#   ./setup.sh [--providers ...] --prune-plugins # also remove the plugins an older setup installed and this one no longer does
#     (Claude: github, superpowers, compound-engineering with its compound-engineering-plugin marketplace, and swift-lsp without
#     the ios pack) and the unused stock plugins in the Codex and Cursor plugin caches (lists: providers/<name>/install.sh).
#     Every other plugin stays. Add --dry-run to see the list first.
#   ./setup.sh --profile <web-app|ios|personal> --target <dir> [--dry-run]
#
# --providers defaults to every provider whose CLI is installed
# (`claude`, `codex`, `cursor-agent`/`cursor`, `agy`). Shared steps (C# binaries,
# Serena image, external pack clone, rtk) run once;
# per-provider steps live in providers/<name>/install.sh.
#
# State stays under ~/.agentic-workflow (kept for compatibility):
#   ~/.agentic-workflow/toolkit    → this repo (skills read _shared via it)
#   ~/.agentic-workflow/providers  → "<name> <skills-dir>" per installed provider
set -euo pipefail
trap '[ -z "${AW_META_NOTE_FILE:-}" ] || rm -f "$AW_META_NOTE_FILE" 2>/dev/null; exit 130' INT
trap '[ -z "${AW_META_NOTE_FILE:-}" ] || rm -f "$AW_META_NOTE_FILE" 2>/dev/null; exit 143' TERM

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
TOOLKIT_DIR="$SCRIPT_DIR"
CLAUDE_DIR="$HOME/.claude"

ALL_PROVIDERS="claude codex cursor antigravity"

usage() {
  sed -n '2,44p' "$0" | sed 's/^# \{0,1\}//'
}

# System packages are installed when missing (config/lib/sys-pkg.sh: Homebrew on macOS, sudo + the distro's package
# manager on Linux). AW_NO_SYSTEM_INSTALL=1 prints the commands instead; --dry-run runs nothing.
# shellcheck source=config/lib/sys-pkg.sh
source "$SCRIPT_DIR/config/lib/sys-pkg.sh"
case " $* " in *" --dry-run "*) _aw_pre_dry=1 ;; *) _aw_pre_dry=0 ;; esac
AW_DRY_RUN="$_aw_pre_dry" aw_ensure_brew || { echo "FATAL: Homebrew is required on macOS (https://brew.sh)."; exit 1; }

# jq: required by the installer (settings/MCP config merges) and by the statusline
if ! command -v jq &>/dev/null; then
  echo "Installing jq (required by the installer and the statusline)..."
  AW_DRY_RUN="$_aw_pre_dry" aw_sys_install jq || { echo "FATAL: jq could not be installed (see above)."; exit 1; }
  if [ "$_aw_pre_dry" = "0" ] && ! command -v jq &>/dev/null; then echo "FATAL: jq is still missing after the install."; exit 1; fi
  if [ "$_aw_pre_dry" = "1" ] && ! command -v jq &>/dev/null; then echo "  (dry run: jq is needed to go further)"; exit 0; fi
fi

# --- --profile <name> [--target <dir>] [--dry-run] ---
# Applies a repo profile's skillOverrides via the native settings.local.json
# mechanism (see config/lib/apply-profile.sh). Claude Code only — skillOverrides
# is a Claude settings key. Gated on config/lib/diff-skill-pairs.sh for the 14
# camelCase/kebab-case skill pairs — refuses to write if any of the 11
# assumed-safe case-fold pairs unexpectedly DIFFERS.
if [ "${1:-}" = "--profile" ]; then
  PROFILE_NAME="${2:-}"
  TARGET_DIR=""
  DRY_RUN=0
  shift 2 || true
  while [ $# -gt 0 ]; do
    case "$1" in
      --target) TARGET_DIR="$2"; shift 2 ;;
      --dry-run) DRY_RUN=1; shift ;;
      *) shift ;;
    esac
  done

  if [ -z "$PROFILE_NAME" ] || [ -z "$TARGET_DIR" ]; then
    echo "usage: setup.sh --profile <web-app|ios|personal> --target <dir> [--dry-run]"
    exit 1
  fi

  PROFILE_FILE="$SCRIPT_DIR/config/profiles/$PROFILE_NAME.json"
  if [ ! -f "$PROFILE_FILE" ]; then
    echo "no such profile: $PROFILE_NAME (looked for $PROFILE_FILE)"
    exit 1
  fi

  source "$SCRIPT_DIR/scripts/find-duplicate-skills.sh"
  source "$SCRIPT_DIR/config/lib/diff-skill-pairs.sh"
  source "$SCRIPT_DIR/config/lib/apply-profile.sh"

  AW_SKILLS_DIR="$HOME/.claude/skills"
  WA_SKILLS_DIR="$TARGET_DIR/.claude/skills"

  echo "=== diff-skill-pairs: checking the 14 known camelCase/kebab-case skill pairs ==="
  if [ -d "$AW_SKILLS_DIR" ] && [ -d "$WA_SKILLS_DIR" ]; then
    PAIRS_FILE="$(mktemp)"
    AW_LIST="$(mktemp)"; WA_LIST="$(mktemp)"
    ls "$AW_SKILLS_DIR" > "$AW_LIST" 2>/dev/null || true
    ls "$WA_SKILLS_DIR" > "$WA_LIST" 2>/dev/null || true
    find_duplicate_skills "$AW_LIST" "$WA_LIST" > "$PAIRS_FILE" || true
    EXACT_NAME_PAIRS="autoplan cso"
    diff_skill_pairs "$AW_SKILLS_DIR" "$WA_SKILLS_DIR" "$PAIRS_FILE" | while IFS=$'\t' read -r verdict a b; do
      echo "  $verdict	$a	$b"
      if skill_pair_refuse "$verdict" "$a" "$EXACT_NAME_PAIRS"; then
        echo "REFUSE	$verdict	$a" >> "$PAIRS_FILE.refuse"
      fi
    done
    if [ -f "$PAIRS_FILE.refuse" ]; then
      echo "REFUSING: a case-fold pair's kebab-case copy is MISSING — turning off the camelCase copy would remove the skill entirely. Resolve by hand before re-running."
      cat "$PAIRS_FILE.refuse"
      rm -f "$PAIRS_FILE" "$AW_LIST" "$WA_LIST" "$PAIRS_FILE.refuse"
      exit 1
    fi
    rm -f "$PAIRS_FILE" "$AW_LIST" "$WA_LIST"
  else
    echo "  (skipping: skills dirs not found at $AW_SKILLS_DIR or $WA_SKILLS_DIR)"
  fi

  REPO_SLUG="$(basename "$(dirname "$TARGET_DIR")")-$(basename "$TARGET_DIR")"
  MANIFEST_DIR="$HOME/.agentic-workflow/managed/profiles"
  MANIFEST_FILE="$MANIFEST_DIR/$REPO_SLUG.json"
  SETTINGS_FILE="$TARGET_DIR/.claude/settings.local.json"

  if [ "$DRY_RUN" -eq 1 ]; then
    echo "=== --dry-run: would apply $PROFILE_FILE to $SETTINGS_FILE (manifest: $MANIFEST_FILE) ==="
    TMP_SETTINGS="$(mktemp)"
    if [ -f "$SETTINGS_FILE" ]; then cp "$SETTINGS_FILE" "$TMP_SETTINGS"; else echo '{}' > "$TMP_SETTINGS"; fi
    TMP_MANIFEST="$(mktemp)"
    if [ -f "$MANIFEST_FILE" ]; then cp "$MANIFEST_FILE" "$TMP_MANIFEST"; else echo '{}' > "$TMP_MANIFEST"; fi
    apply_profile "$TMP_SETTINGS" "$PROFILE_FILE" "$TMP_MANIFEST"
    diff <(cat "$SETTINGS_FILE" 2>/dev/null || echo '{}') "$TMP_SETTINGS" || true
    rm -f "$TMP_SETTINGS" "$TMP_MANIFEST"
    exit 0
  fi

  mkdir -p "$MANIFEST_DIR" "$(dirname "$SETTINGS_FILE")"
  apply_profile "$SETTINGS_FILE" "$PROFILE_FILE" "$MANIFEST_FILE"
  echo "applied $PROFILE_NAME profile to $SETTINGS_FILE"
  echo "=== resolved skillOverrides (user > shared-project > local) ==="
  jq -s '.[0] * .[1] * .[2]' "$HOME/.claude/settings.json" "$TARGET_DIR/.claude/settings.json" "$SETTINGS_FILE" 2>/dev/null | jq '.skillOverrides' || true
  exit 0
fi

# --- General flags ---
MODE="install"
PROVIDERS_ARG=""
AW_DRY_RUN=0
WITH_SINDRI=0
WITH_EXECUTOR=""   # empty: leave the Executor gateway as it is
WITH_META=0
WITH_FLEET=1
WITH_MODS=0
WITH_SCOPE_GATE=0
WITH_TLDRAW=1
WITH_CLOVE=1
WITH_TMUX=0
WITH_WARP_LAYOUT=0
WITH_MEMORY_SYNC=0
AW_PACKS="core"
AW_PRUNE_PLUGINS=0
while [ $# -gt 0 ]; do
  case "$1" in
    --providers) PROVIDERS_ARG="${2:-}"; shift 2 || { echo "--providers needs a value"; exit 1; } ;;
    --providers=*) PROVIDERS_ARG="${1#--providers=}"; shift ;;
    --install-agents) MODE="agents"; shift ;;
    --dry-run) AW_DRY_RUN=1; shift ;;
    --with-sindri) WITH_SINDRI=1; echo "--with-sindri: accepted, does nothing (the C# Sindri is always installed)"; shift ;;
    --with-meta) WITH_META=1; AW_PACKS="$AW_PACKS meta"; shift ;;
    --no-onyx) shift ;;
    --with-executor) WITH_EXECUTOR=1; shift ;;
    --no-executor) WITH_EXECUTOR=0; shift ;;
    --with-fleet) WITH_FLEET=1; shift ;;
    --no-fleet) WITH_FLEET=0; shift ;;
    --with-mods) WITH_MODS=1; shift ;;
    --with-scope-gate) WITH_SCOPE_GATE=1; shift ;;
    --no-tldraw) WITH_TLDRAW=0; shift ;;
    --no-clove) WITH_CLOVE=0; shift ;;
    --with-tmux) WITH_TMUX=1; shift ;;
    --with-warp-layout) WITH_WARP_LAYOUT=1; shift ;;
    --with-memory-sync) WITH_MEMORY_SYNC=1; shift ;;
    --with-planning) AW_PACKS="$AW_PACKS planning"; shift ;;
    --with-scaffolds) AW_PACKS="$AW_PACKS scaffolds"; shift ;;
    --with-design) AW_PACKS="$AW_PACKS design external"; shift ;;
    --with-ios) AW_PACKS="$AW_PACKS ios"; shift ;;
    --with-external) AW_PACKS="$AW_PACKS external"; shift ;;
    --with-extra) AW_PACKS="$AW_PACKS extra"; shift ;;
    --with-all) AW_PACKS="$AW_PACKS planning scaffolds design ios extra external"; shift ;;
    --prune-plugins) AW_PRUNE_PLUGINS=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *) echo "unknown option: $1"; echo ""; usage; exit 1 ;;
  esac
done
AW_WITH_SCOPE_GATE="$WITH_SCOPE_GATE"
export AW_DRY_RUN TOOLKIT_DIR AW_PRUNE_PLUGINS AW_WITH_SCOPE_GATE

# shellcheck source=providers/lib.sh
source "$SCRIPT_DIR/providers/lib.sh"
# shellcheck source=config/lib/install-agents.sh
source "$SCRIPT_DIR/config/lib/install-agents.sh"
for _p in $ALL_PROVIDERS; do
  # shellcheck disable=SC1090
  source "$SCRIPT_DIR/providers/$_p/install.sh"
done

# Resolve the provider list: explicit --providers, else detect installed CLIs.
PROVIDERS=""
if [ -n "$PROVIDERS_ARG" ]; then
  for _p in $(printf '%s' "$PROVIDERS_ARG" | tr ',' ' '); do
    case " $ALL_PROVIDERS " in
      *" $_p "*) PROVIDERS="$PROVIDERS $_p" ;;
      *) echo "unknown provider: $_p (expected: $(echo $ALL_PROVIDERS | tr ' ' ','))"; exit 1 ;;
    esac
  done
else
  for _p in $ALL_PROVIDERS; do
    if "${_p}_detect"; then PROVIDERS="$PROVIDERS $_p"; fi
  done
fi
PROVIDERS="$(echo $PROVIDERS)"
if [ -z "$PROVIDERS" ]; then
  echo "No supported agent CLI found (claude, codex, cursor-agent, agy). Install one, or pass --providers."
  exit 1
fi
for _p in $PROVIDERS; do
  "${_p}_detect" || echo "WARN: --providers includes $_p but its CLI is not on PATH; installing files anyway"
done
export AW_PROVIDERS="$PROVIDERS"
# The opt-in lever scripts (install-meta, install-headroom) take --provider claude|codex|cursor only; Antigravity
# gets a skip line from each step below instead.
LEVER_PROVIDERS="$(echo $(for _p in $PROVIDERS; do [ "$_p" = antigravity ] || echo "$_p"; done))"
aw_lever_skip_note() { case " $PROVIDERS " in *" antigravity "*) echo "  $1: skipped for antigravity (not mapped yet)" ;; esac; }

# A writer that left a config file alone set config_refused. Says so and fails, at every end of a run that writes.
aw_report_refused() {
  [ "${config_refused:-0}" = 0 ] && return 0
  echo ""
  echo "A config file was left alone (see the lines above that name it). Fix it, then run setup again."
  return 1
}

# --- --install-agents ---
# Installs config/agents/*.md (lean pinned-model agent types) for each provider:
#   claude → ~/.claude/agents/*.md (verbatim)
#   codex  → ~/.codex/agents/*.toml (translated)
#   cursor → ~/.cursor/agents/*.md (translated frontmatter)
#   antigravity → skipped (agy's subagent types are built in)
# Ownership tracked in ~/.agentic-workflow/managed/agents[-<provider>].json.
if [ "$MODE" = "agents" ]; then
  echo "=== Agentic Workflow: installing lean agent types ($PROVIDERS) ==="
  for _p in $PROVIDERS; do
    "${_p}_install_agents"
  done
  aw_report_refused || exit 1
  exit 0
fi

# Skill packs (#4927): the native skills to link come from the packs turned on above (core always). The lists, and
# DEPRECATED_SKILLS, live in providers/skill-packs.sh so providers/install-skills.sh reads the same ones.
# Note: skills/_shared/ is in no pack. It is not linked into any provider's skills dir; skills read it through the
# stable path $HOME/.agentic-workflow/toolkit/skills/_shared (toolkit symlink created below).
# shellcheck source=providers/skill-packs.sh
source "$SCRIPT_DIR/providers/skill-packs.sh"
# One copy of each pack, in AW_ALL_PACKS order (no case inside $(...): bash 3.2 ends $( at a bare pattern's ')').
_aw_packs=""
for _pk in $AW_ALL_PACKS $AW_PACK_MARKERS; do
  if aw_pack_on "$_pk"; then _aw_packs="$_aw_packs $_pk"; fi
done
AW_PACKS="${_aw_packs# }"
aw_set_managed_skills
aw_set_all_native_skills
if aw_pack_on external; then AW_UNLINK_EXTERNAL=0; else AW_UNLINK_EXTERNAL=1; fi
export AW_UNLINK_EXTERNAL

echo "=== Agentic Workflow Setup ==="
echo "  providers: $PROVIDERS"
aw_dry && echo "  mode:      DRY RUN — nothing will be written"
echo ""

# Prism provisions its startup skill into the shared native-skills directory.
( DEPRECATED_SKILLS=(prism-startup prismStatus); aw_remove_deprecated_skills "$HOME/.agents/skills" )

# Also clean up the old impeccable-cache directory from the previous setup.sh era
if [ -d "$HOME/.claude/impeccable-cache" ]; then
  aw_run rm -rf "$HOME/.claude/impeccable-cache"
  echo "  removed legacy impeccable-cache directory"
fi

# --- Stable paths ---
echo "Creating stable paths..."
aw_run mkdir -p "$AW_STATE_ROOT"
echo "  $AW_STATE_ROOT/: output + state directory"
aw_link_toolkit

# --- External tools: uv, graphify (pinned), Temporal binaries, system packages, the NativeAOT toolchain ---
# User-level installs happen here; missing system packages are installed through config/lib/sys-pkg.sh (sudo on Linux).
# Before the C# install: its publish needs the toolchain this installs.
echo ""
bash "$SCRIPT_DIR/scripts/install-deps.sh" || { echo "FATAL: external tools missing (see above). Fix, then re-run setup.sh."; exit 1; }

# --- The C# toolkit (cutover spec 7.1, 8): publish, drop the TypeScript install, link, check ---
# install-cs.sh --publish changes nothing on PATH (a failure stops here with the box untouched); cutover-clean-ts.sh
# --pre-link removes the TS state the C# judge would refuse; install-cs.sh --link switches the wrappers; cutover-clean-ts.sh
# --post-link finishes and checks `judge health`. The lever installers run after, because they need `judge` on PATH.
# cutover-clean-ts.sh exits 1 (refused, nothing changed) or 3 (stopped partway): setup stops and no lever installer runs.
echo ""
echo "=== The C# toolkit ==="
_cs_rc=0
bash "$SCRIPT_DIR/scripts/install-cs.sh" --publish $(aw_dry && echo --dry-run) || _cs_rc=$?
if [ "$_cs_rc" = 130 ] || [ "$_cs_rc" = 143 ]; then exit "$_cs_rc"; fi
if [ "$_cs_rc" != 0 ]; then
  echo "FATAL: the C# publish failed (see above); nothing on PATH changed. Fix, then re-run setup.sh."
  exit 1
fi
aw_cutover() { # <--pre-link|--post-link>
  local flag="$1" rc=0
  if [ ! -f "$SCRIPT_DIR/scripts/cutover-clean-ts.sh" ] && aw_dry; then
    echo "  [dry-run] would run scripts/cutover-clean-ts.sh $flag"
    return 0
  fi
  bash "$SCRIPT_DIR/scripts/cutover-clean-ts.sh" "$flag" $(aw_dry && echo --dry-run) || rc=$?
  if [ "$rc" != "0" ]; then
    echo "FATAL: cutover-clean-ts.sh $flag exited $rc (see above; the log path is printed above). No lever installer ran. Re-run ./setup.sh." >&2
    exit 1
  fi
}
aw_cutover --pre-link
_cs_rc=0
bash "$SCRIPT_DIR/scripts/install-cs.sh" --link $(aw_dry && echo --dry-run) || _cs_rc=$?
if [ "$_cs_rc" = 130 ] || [ "$_cs_rc" = 143 ]; then exit "$_cs_rc"; fi
if [ "$_cs_rc" != 0 ]; then
  echo "FATAL: linking the C# wrappers failed (see above). Re-run ./setup.sh."
  exit 1
fi
# The Executor gateway (#5510): only on request until the write guard sees through it (docs/csharp/executor.md). A plain run only
# removes what the gateway before it left (#5783), whose program this build no longer has.
if [ -n "$WITH_EXECUTOR" ]; then
  _executor_args=(--providers "${PROVIDERS// /,}")
  [ "$WITH_EXECUTOR" = 1 ] || _executor_args+=(--uninstall)
  aw_dry && _executor_args+=(--dry-run)
  bash "$SCRIPT_DIR/scripts/install-executor.sh" "${_executor_args[@]}" || echo "  WARN: the Executor gateway was not changed completely (see above; non-fatal)"
else
  bash "$SCRIPT_DIR/scripts/install-executor.sh" --retire-old $(aw_dry && echo --dry-run) || echo "  WARN: an entry of the older Executor gateway is left (see above; non-fatal)"
fi
aw_cutover --post-link

# --- Serena MCP (Docker image + wrapper) ---
echo ""
echo "=== Serena prerequisites ==="
if ! command -v docker &>/dev/null; then
  echo "Installing Docker (Serena runs in a container)..."
  aw_sys_install docker || { echo "FATAL: Docker could not be installed (see above)."; exit 1; }
  if ! aw_dry; then
    # Homebrew links the CLI from the app bundle; make sure this shell sees it
    [ -x /Applications/Docker.app/Contents/Resources/bin/docker ] && export PATH="$PATH:/Applications/Docker.app/Contents/Resources/bin"
    command -v docker &>/dev/null || { echo "FATAL: docker is still missing after the install."; exit 1; }
  fi
fi
# The daemon must be up: start it when it isn't (Docker Desktop on macOS, the systemd service on Linux).
if ! aw_dry && command -v docker &>/dev/null && ! docker info &>/dev/null; then
  if [ "$(uname)" = "Darwin" ]; then
    echo "Starting Docker Desktop (the first start asks you to accept its terms)..."
    open -a Docker 2>/dev/null || open -a "Docker Desktop" 2>/dev/null || true
  else
    echo "Starting the Docker service and adding $USER to the docker group..."
    aw_sys_root systemctl enable --now docker || true
    id -nG "$USER" 2>/dev/null | tr ' ' '\n' | grep -qx docker || aw_sys_root usermod -aG docker "$USER" || true
  fi
  for _i in $(seq 1 60); do docker info &>/dev/null && break; sleep 2; done
  if ! docker info &>/dev/null; then
    if [ "$(uname)" != "Darwin" ] && aw_sys_root docker info &>/dev/null; then
      echo "FATAL: Docker is running, but this shell is not in the docker group yet. Log out and back in (or run: newgrp docker), then re-run setup.sh."
    else
      echo "FATAL: the Docker daemon did not come up within 2 minutes. Start Docker, then re-run setup.sh."
    fi
    exit 1
  fi
fi

# Derive version from committed wrapper — single source of truth, no dual-maintenance
SERENA_VERSION=$(grep '^BASE_VERSION=' "$SCRIPT_DIR/scripts/serena-docker" \
  | sed 's/BASE_VERSION="//;s/".*//')
if [ -z "$SERENA_VERSION" ]; then
  echo "FATAL: Could not parse BASE_VERSION from scripts/serena-docker"; exit 1
fi

if aw_dry; then
  echo "  [dry-run] would build serena-local:${SERENA_VERSION} if missing (+ -csharp / -swift variants when detected)"
  echo "  [dry-run] would install scripts/serena-docker → $HOME/.local/bin/serena-docker"
else
  echo "=== Building Serena base image (TS + Python) ==="
  if ! docker image inspect "serena-local:${SERENA_VERSION}" &>/dev/null; then
    echo "Building serena-local:${SERENA_VERSION} (~5 min)..."
    docker build \
      --pull \
      --progress plain \
      --build-arg BASE_TAG="${SERENA_VERSION}" \
      -t "serena-local:${SERENA_VERSION}" \
      -f "$SCRIPT_DIR/Dockerfile.serena" \
      "$SCRIPT_DIR" \
      || { echo "FATAL: Base image build failed."; exit 1; }
    echo "Built serena-local:${SERENA_VERSION}"
  else
    echo "serena-local:${SERENA_VERSION} already exists, skipping"
  fi

  echo "=== Building Serena C# extension image (opt-in) ==="
  # Auto-detect C# projects or honour BUILD_CSHARP=1 env var override
  _build_csharp=0
  if [ "${BUILD_CSHARP:-0}" = "1" ]; then
    _build_csharp=1
  elif find "$SCRIPT_DIR" -maxdepth 3 \( -name "*.csproj" -o -name "*.cs" \) -print -quit 2>/dev/null | grep -q .; then
    _build_csharp=1
  fi

  if [ "$_build_csharp" = "1" ]; then
    if ! docker image inspect "serena-local:${SERENA_VERSION}-csharp" &>/dev/null; then
      echo "Building serena-local:${SERENA_VERSION}-csharp (~15 min — .NET SDK download)..."
      # No --pull here: this image's FROM is the local serena-local:${SERENA_VERSION}
      # (not a registry image), so --pull would force Docker to resolve it against
      # docker.io and fail with "pull access denied". The base build above uses --pull
      # because its FROM is the remote ghcr.io/oraios/serena. (Matches the Swift build.)
      docker build \
        --progress plain \
        --build-arg LOCAL_TAG="${SERENA_VERSION}" \
        -t "serena-local:${SERENA_VERSION}-csharp" \
        -f "$SCRIPT_DIR/Dockerfile.serena-csharp" \
        "$SCRIPT_DIR" \
        || { echo "FATAL: C# image build failed."; exit 1; }
      echo "Built serena-local:${SERENA_VERSION}-csharp"
    else
      echo "serena-local:${SERENA_VERSION}-csharp already exists, skipping"
    fi
  else
    echo "=== Skipping C# Serena image (no .csproj/.cs found) ==="
    echo "To build later, run: BUILD_CSHARP=1 ./setup.sh"
  fi

  echo "=== Building Serena Swift extension image (opt-in) ==="
  # Auto-detect Swift projects or honour BUILD_SWIFT=1 env var override
  # The Swift image adds socat + a sourcekit-lsp shim; sourcekit-lsp itself runs on the host.
  _build_swift=0
  if [ "${BUILD_SWIFT:-0}" = "1" ]; then
    _build_swift=1
  elif find "$SCRIPT_DIR" -maxdepth 4 -name "*.swift" -print -quit 2>/dev/null | grep -q .; then
    _build_swift=1
  fi

  if [ "$_build_swift" = "1" ]; then
    # Ensure socat is available on the host — required for the host-side LSP bridge process
    if ! command -v socat &>/dev/null; then
      echo "Installing socat (required for Swift LSP bridge)..."
      if ! aw_sys_install socat; then
        echo "WARN: socat could not be installed (see above); skipping Swift image build."
        _build_swift=0
      fi
    fi
    if [ "$_build_swift" = "1" ]; then
      if ! docker image inspect "serena-local:${SERENA_VERSION}-swift" &>/dev/null; then
        echo "Building serena-local:${SERENA_VERSION}-swift (socat + sourcekit-lsp shim)..."
        docker build \
          --progress plain \
          --build-arg LOCAL_TAG="${SERENA_VERSION}" \
          -t "serena-local:${SERENA_VERSION}-swift" \
          -f "$SCRIPT_DIR/Dockerfile.serena-swift" \
          "$SCRIPT_DIR" \
          || { echo "FATAL: Swift image build failed."; exit 1; }
        echo "Built serena-local:${SERENA_VERSION}-swift"
      else
        echo "serena-local:${SERENA_VERSION}-swift already exists, skipping"
      fi
    fi
  else
    echo "=== Skipping Swift Serena image (no *.swift found) ==="
    echo "To build later, run: BUILD_SWIFT=1 ./setup.sh"
  fi

  echo "=== Installing serena-docker wrapper ==="
  mkdir -p "$HOME/.local/bin"
  cp "$SCRIPT_DIR/scripts/serena-docker" "$HOME/.local/bin/serena-docker"
  chmod +x "$HOME/.local/bin/serena-docker"
fi

# Ensure ~/.local/bin is in PATH for the rest of this script and future shells
if ! echo "$PATH" | tr ':' '\n' | grep -qx "$HOME/.local/bin"; then
  export PATH="$HOME/.local/bin:$PATH"
  if aw_dry; then
    echo "  [dry-run] would add ~/.local/bin to PATH in ~/.bashrc / ~/.zshrc"
  else
    LOCAL_BIN_LINE='export PATH="$HOME/.local/bin:$PATH"'
    _added_local_bin=false
    for _rc in "$HOME/.bashrc" "$HOME/.zshrc"; do
      if [ -f "$_rc" ] && ! grep -qF '.local/bin' "$_rc" 2>/dev/null; then
        printf '\n# Added by Agentic Workflow setup.sh\n%s\n' "$LOCAL_BIN_LINE" >> "$_rc"
        _added_local_bin=true
      fi
    done
    if [ "$_added_local_bin" = true ]; then
      echo "  ~/.local/bin added to PATH (updated shell profile)"
    else
      echo "  ~/.local/bin added to PATH (this session only)"
    fi
  fi
fi

# --- Dembrandt CLI ---
echo ""
echo "Installing Dembrandt CLI..."
DEMBRANDT_VERSION="0.7.0"
if command -v dembrandt &>/dev/null; then
  echo "  dembrandt: already installed ($(dembrandt --version 2>/dev/null || echo 'unknown version'))"
elif aw_dry; then
  echo "  [dry-run] would run: npm install -g dembrandt@$DEMBRANDT_VERSION"
else
  npm install -g "dembrandt@$DEMBRANDT_VERSION" 2>&1 && \
    echo "  dembrandt: installed globally ($DEMBRANDT_VERSION)" || \
    echo "  dembrandt: failed to install (non-fatal, install manually: npm install -g dembrandt)"
fi

# --- External Skill Packs (clone once; linked per provider below) ---
echo ""
echo "=== Fetching external skill packs ==="

AW_EXTERNAL_SKILL_DIRS=""
if aw_pack_on external; then
  EXTERNAL_DIR="$AW_STATE_ROOT/external-skills"
  aw_run mkdir -p "$EXTERNAL_DIR"

  source "$SCRIPT_DIR/scripts/lib/external-packs.sh"

  if [ -f "$SCRIPT_DIR/EXTERNAL_PINS.env" ]; then
    # Safe parser: read only well-formed KEY=value lines and validate SHA format.
    # Avoids `source`'ing the file as bash (which would evaluate arbitrary commands
    # smuggled in by a malicious commit to EXTERNAL_PINS.env).
    read_pin() {
      local key="$1"
      local value
      # grep -m1 stops after first match (avoids concatenation on duplicate keys);
      # cut -d= -f2- preserves everything after the first '=' so values containing '=' survive.
      value=$(grep -m1 "^${key}=" "$SCRIPT_DIR/EXTERNAL_PINS.env" 2>/dev/null | cut -d= -f2- | tr -d '[:space:]')
      if [[ "$value" =~ ^[0-9a-f]{7,40}$ ]] || [[ "$value" == "HEAD" ]]; then
        echo "$value"
      else
        echo "BAD:$key"   # a typo or a missing row must not unpin the pack: fetch_external_pack keeps the checkout
      fi
    }
    fetch_external_pack "pbakaus/impeccable"   "$(read_pin IMPECCABLE_PIN)"
    fetch_external_pack "emilkowalski/skill"   "$(read_pin EMIL_PIN)"
    fetch_external_pack "Leonxlnx/taste-skill" "$(read_pin TASTE_PIN)"
    fetch_external_pack "heyitsalec/tdd-artifact" "$(read_pin TDD_ARTIFACT_PIN)"
  else
    echo "  WARN: EXTERNAL_PINS.env missing at $SCRIPT_DIR; skipping external pack install"
  fi
  # vercel-labs/ui (ui-sdk): unpinned by the owner's decision (2026-11-13). It follows the upstream default branch on every run.
  # The repo has no license file, so it is fetched at setup time only and nothing of it is committed here.
  # Only packages/core/skills is linked: .agents/skills holds the repo's contributor skills.
  fetch_external_pack "vercel-labs/ui" "HEAD" "packages/core/skills"
else
  echo "  skipped (opt-in: --with-external, --with-design or --with-all); links into external-skills/ are removed"
fi
export AW_EXTERNAL_SKILL_DIRS

# --- rtk ---
echo ""
echo "=== Installing rtk ==="
if command -v rtk &>/dev/null; then
  echo "  rtk: already installed ($(rtk --version 2>/dev/null || echo 'unknown version'))"
elif [ -x "$HOME/.local/bin/rtk" ]; then
  echo "  rtk: already installed at ~/.local/bin/rtk ($("$HOME/.local/bin/rtk" --version 2>/dev/null || echo 'unknown version'))"
elif aw_dry; then
  echo "  [dry-run] would install rtk (brew on macOS, install.sh elsewhere)"
else
  if [ "$(uname)" = "Darwin" ]; then
    { aw_ensure_brew && brew install rtk; } || { echo "FATAL: rtk installation failed."; exit 1; }
  else
    curl -fsSL https://raw.githubusercontent.com/rtk-ai/rtk/refs/heads/master/install.sh | sh \
      || { echo "FATAL: rtk installation failed."; exit 1; }
  fi
  # The installer may place rtk in ~/.local/bin which isn't necessarily in PATH
  if ! command -v rtk &>/dev/null && ! [ -x "$HOME/.local/bin/rtk" ]; then
    echo "FATAL: rtk not found after installation."; exit 1
  fi
  echo "  rtk: installed"
fi

# --- MCP server catalog (registered with every selected provider) ---
XCODEBUILDMCP_VERSION="2.3.0"  # pin: bump here when upgrading (keep config/mcp.json in sync)

# serena always. xcodebuildmcp belongs to the ios pack (#4940): registered on macOS under --with-ios or --with-all, and
# removed from an existing install when the pack is off.
# AW_MCP_RETIRED holds the servers the toolkit no longer ships: each provider removes them from an existing install
# (agentic-bridge, the MCP bridge, retired 2026-10-10: never used; the ledger and judge's outbox carry agent handoffs;
# headroom, the content compression MCP server, retired 2026-10-18: about 4.2 GB of RAM per Claude session; it returns only
# as the proxy wrapper below).
aw_set_mcp_catalog "$XCODEBUILDMCP_VERSION"
# The bridge package itself: after the pull only its ignored output (dist, node_modules, bridge.db) is left.
aw_remove_retired_dir "$SCRIPT_DIR" mcp-bridge

# --- Per-provider install ---
REGISTRY_ENTRIES=()
for _p in $PROVIDERS; do
  "${_p}_install"
  REGISTRY_ENTRIES+=("$_p $("${_p}_skills_dir")")
done

# --- Installed skill packs (read by providers/install-skills.sh and the check below) ---
echo ""
echo "Recording the installed skill packs ($AW_PACKS)..."
if aw_dry; then
  echo "  [dry-run] would write $AW_STATE_ROOT/installed-packs: $AW_PACKS"
else
  mkdir -p "$AW_STATE_ROOT"
  printf '%s\n' $AW_PACKS > "$AW_STATE_ROOT/installed-packs"
  echo "  $AW_STATE_ROOT/installed-packs: $AW_PACKS"
fi

# --- Permission mode (owner, 2026-10-14): every Claude session starts in bypassPermissions, so lanes never run in
# different modes (cross-session messages are held across a mode mismatch). After the provider installs, so a fresh
# ~/.claude/settings.json exists. AW_NO_CLAUDE_BYPASS=1 skips this default and tells
# providers/claude/install-hooks.sh to remove the Bash PermissionRequest hook. ---
if [[ " $PROVIDERS " == *" claude "* ]]; then
  # shellcheck source=config/lib/claude-bypass.sh
  source "$SCRIPT_DIR/config/lib/claude-bypass.sh"
  aw_claude_bypass "$CLAUDE_DIR/settings.json" || config_refused=1
fi

# --- Meta harness (opt-in: ./setup.sh --with-meta; owner decision 2026-10-14). After install-deps (its NativeAOT publish
# needs clang and zlib) and after the provider install (its hooks merge into the settings that install copies from the
# template). Each selected provider gets its own hooks: Claude Code the meta gates, Codex and Cursor the lane hooks for
# non-Claude Meta lanes (the Codex /hooks trust step is printed). The binary is published once, by the first provider ---
META_RC=0
if [ "$WITH_META" = "1" ]; then
  # shellcheck source=config/lib/setup-meta-step.sh
  source "$SCRIPT_DIR/config/lib/setup-meta-step.sh"
  if aw_dry; then
    for _p in $LEVER_PROVIDERS; do echo "  [dry-run] would run scripts/install-meta.sh --provider $_p"; done
  else
    # any install-meta failure (exit 3, a refused worktree or a tree that is not the team's repo, an unsupported OS, a failed
    # publish) fails setup at its end with install-meta's message: there is no quiet skip, so a reinstall never leaves an old
    # binary in place without saying so (#2283)
    # (set -e must not end setup here: the rc is kept, the rest of setup runs, and the exit code and message come last)
    aw_setup_meta_step "$SCRIPT_DIR" $LEVER_PROVIDERS || META_RC=$?
    if [ "$META_RC" = 130 ] || [ "$META_RC" = 143 ]; then exit "$META_RC"; fi
  fi
  aw_lever_skip_note meta
fi

# --- Session state hook (default-on, all four providers; skip with --no-fleet): the aw:fleet hook writes one small state file per session
# (running, asking, idle, ended; never a prompt or tool input) for Sindri's session collector, with REX_BLOCK and AW_META_* from the
# agent's environment. Per provider, after the provider install, since its entries merge into the settings that install copies from the template. ---
if [ "$WITH_FLEET" = "1" ]; then
  for _p in $PROVIDERS; do
    if aw_dry; then
      echo "  [dry-run] would run scripts/install-fleet.sh --provider $_p"
    else
      bash "$SCRIPT_DIR/scripts/install-fleet.sh" --provider "$_p"
    fi
  done
fi

# Fold the toolkit hooks into one dispatch per event after all selected installers have run.
case " $PROVIDERS " in
  *" claude "*) claude_native_hooks "$WITH_FLEET" ;;
esac

# --- Claude Code mods (opt-in: ./setup.sh --with-mods): mods/pr-line and mods/my-prs through `claude plugin marketplace add` and
# `claude plugin install`. Once, not per provider (mods are Claude Code's). Fail-open: a failure warns and setup goes on. ---
if [ "$WITH_MODS" = "1" ]; then
  echo ""
  echo "=== Claude Code mods ==="
  if aw_dry; then
    bash "$SCRIPT_DIR/scripts/install-mods.sh" --dry-run || echo "  WARN: mods: install-mods.sh failed (non-fatal)"
  else
    bash "$SCRIPT_DIR/scripts/install-mods.sh" || echo "  WARN: mods: install-mods.sh failed (non-fatal)"
  fi
fi

# --- headroom, as a proxy wrapper only (no MCP server; it stays in AW_MCP_RETIRED above): installs the CLI when missing and the
# `aw-headroom claude|codex` launcher, which chains a loopback headroom proxy in front of the upstream the tool already uses
# (e.g. EasyCLIProxyAPI). Per provider, after the provider installs; Cursor gets a skip line. Fail-open: a failure warns and
# setup goes on. ---
echo ""
echo "=== headroom proxy wrapper ==="
aw_lever_skip_note headroom
for _p in $LEVER_PROVIDERS; do
  if aw_dry; then
    bash "$SCRIPT_DIR/scripts/install-headroom.sh" --provider "$_p" --dry-run || echo "  WARN: headroom: install-headroom.sh --provider $_p failed (non-fatal)"
  else
    bash "$SCRIPT_DIR/scripts/install-headroom.sh" --provider "$_p" || echo "  WARN: headroom: install-headroom.sh --provider $_p failed (non-fatal)"
  fi
done

# --- tldraw offline (skip: --no-tldraw): the desktop whiteboard agents drive to draw diagrams. Installs the app (brew cask on
# macOS, the pinned AppImage on Linux) and reports whether the app's own agent skills are in place; those come only from the
# app's Develop → Install Agent Skills, which the script prints as the next step. Once, not per provider: the app installs
# for every provider at once. Fail-open: a failure warns and setup goes on. ---
if [ "$WITH_TLDRAW" = "1" ]; then
  echo ""
  echo "=== tldraw offline ==="
  bash "$SCRIPT_DIR/scripts/install-tldraw.sh" || echo "  WARN: tldraw: install-tldraw.sh failed (non-fatal)"
fi

# --- clove (skip: --no-clove): copy-on-write git worktrees (~1s with deps). Installs the CLI (brew on macOS/brew,
# npm @pborck/clove elsewhere), shell-init, background service, agent hooks (Claude/Codex/OpenCode/Pi), and
# Antigravity clove skills + GEMINI.md block. Fail-open: a failure warns and setup goes on. ---
if [ "$WITH_CLOVE" = "1" ]; then
  echo ""
  echo "=== clove ==="
  if aw_dry; then
    bash "$SCRIPT_DIR/scripts/install-clove.sh" --dry-run || echo "  WARN: clove: install-clove.sh failed (non-fatal)"
  else
    bash "$SCRIPT_DIR/scripts/install-clove.sh" || echo "  WARN: clove: install-clove.sh failed (non-fatal)"
  fi
fi

# --- Warp screen layout (opt-in: ./setup.sh --with-warp-layout): Control-Option-1 through 0 tiles open windows of the default terminal. Once, not
# per provider. It compiles Swift and appends a block to ~/.zshrc, so it never runs by default. The mover inherits Accessibility
# from the terminal that runs setup, so run setup from your terminal or Cursor. Fail-open: a failure warns and setup goes on. ---
if [ "$WITH_WARP_LAYOUT" = "1" ]; then
  echo ""
  echo "=== Warp screen layout ==="
  if aw_dry; then
    bash "$SCRIPT_DIR/scripts/warp-screen-layout/install.sh" --dry-run || echo "  WARN: warp-screen-layout: install.sh failed (non-fatal)"
  else
    bash "$SCRIPT_DIR/scripts/warp-screen-layout/install.sh" || echo "  WARN: warp-screen-layout: install.sh failed (non-fatal)"
  fi
else
  echo ""
  echo "=== Warp screen layout ==="
  echo "  skipped (opt-in: --with-warp-layout)"
fi

# --- tmux config (opt-in: ./setup.sh --with-tmux): writes
# config/tmux/tmux.conf to ~/.tmux.conf, backing up a different file to ~/.tmux.conf.aw-bak first. Once, not per provider.
# It never starts tmux or edits a shell rc. Fail-open: a failure warns and setup goes on. ---
if [ "$WITH_TMUX" = "1" ]; then
  echo ""
  echo "=== tmux config ==="
  bash "$SCRIPT_DIR/scripts/install-tmux.sh" || echo "  WARN: tmux: install-tmux.sh failed (non-fatal)"
fi

# --- Claude memories for the other tools (opt-in: ./setup.sh --with-memory-sync): mirrors Claude's memory files to
# ~/.agentic-workflow/memory/ and writes an index of them into codex (AGENTS.md block), antigravity (GEMINI.md block) and cursor
# (~/.cursor/rules/aw-memory.mdc). Only for the selected providers that are not claude. Once per setup run, one-way. Memories
# can hold work details, so it never runs by default. The index stays within 2048 bytes. Each project's MEMORY.md size is printed;
# setup never rewrites that file (sync-memories.sh --compact-claude-memory does). Fail-open: a failure warns and setup goes on. ---
echo ""
echo "=== Claude memories for other tools ==="
if [ "$WITH_MEMORY_SYNC" = "1" ]; then
  _mem_targets="$(echo $(for _p in $PROVIDERS; do [ "$_p" = claude ] || echo "$_p"; done) | tr ' ' ',')"
  if [ -z "$_mem_targets" ]; then
    echo "  skipped: no provider besides claude selected"
  elif aw_dry; then
    bash "$SCRIPT_DIR/scripts/sync-memories.sh" --dry-run --pointer-budget 2048 --providers "$_mem_targets" || echo "  WARN: memory sync: sync-memories.sh failed (non-fatal)"
  else
    bash "$SCRIPT_DIR/scripts/sync-memories.sh" --pointer-budget 2048 --providers "$_mem_targets" || echo "  WARN: memory sync: sync-memories.sh failed (non-fatal)"
  fi
else
  echo "  skipped (opt-in: --with-memory-sync)"
fi

# --- Provider registry (read by the skill preamble) ---
echo ""
echo "Writing provider registry..."
aw_write_provider_registry "${REGISTRY_ENTRIES[@]}"

# --- Skills linked? (moved here from the skill preamble: a skill never asks the user to run setup) ---
echo ""
echo "Checking that every skill of the installed packs ($AW_PACKS) is linked for each provider..."
if aw_dry; then
  echo "  [dry-run] would check $((${#MANAGED_SKILLS[@]} + 1)) skills in each provider's skills dir"
else
  _missing=0
  for _entry in "${REGISTRY_ENTRIES[@]}"; do
    _pdir="${_entry#* }"
    for _s in "${MANAGED_SKILLS[@]}" bootstrap; do
      [ -d "$_pdir/$_s" ] || { echo "  WARN: ${_entry%% *}: skill $_s is not linked in $_pdir"; _missing=1; }
    done
  done
  [ "$_missing" = "0" ] && echo "  ok"
fi

echo ""
echo "=== Setup Complete ==="
echo ""
echo "Skills installed ($((${#MANAGED_SKILLS[@]} + 1)) native = ${#MANAGED_SKILLS[@]} from the packs + bootstrap):"
for _pk in $AW_ALL_PACKS; do
  if [ "$_pk" = external ]; then
    _pk_list="impeccable, emil-design-eng, taste-skill, tdd-artifact, ui-sdk"
  else
    _pk_list="$(aw_pack_skills "$_pk" | paste -sd, - | sed 's/,/, /g')"
  fi
  [ "$_pk" = core ] && _pk_list="$_pk_list, bootstrap"
  if aw_pack_on "$_pk"; then _pk_state="on"; else
    _pk_state="off (--with-$_pk or --with-all)"
  fi
  printf '  %-10s %s\n' "$_pk:" "$_pk_state"
  printf '%s\n' "$_pk_list" | fold -s -w 100 | sed -e 's/ *$//' -e 's/^/             /'
done
echo ""
echo "Providers:          $PROVIDERS"
for _entry in "${REGISTRY_ENTRIES[@]}"; do
  printf '  %-17s %s\n' "${_entry%% *}:" "${_entry#* }"
done
echo "Toolkit path:       $AW_STATE_ROOT/toolkit → $TOOLKIT_DIR"
echo "Output directory:   ~/.agentic-workflow/<repo-slug>/"
echo "MCP registered:     $(printf '%s' "$AW_MCP_SERVERS" | jq -r 'map(.name) | join(", ")')"
case " $PROVIDERS " in *" claude "*)
  echo "Claude statusline:  $CLAUDE_DIR/statusline.sh"
  echo "Claude plugins:     $(claude_plugins_wanted | sed 's/@[^ ]*//g; s/ /, /g')" ;;
esac
echo "Custom agents:      run ./setup.sh --install-agents to install lean agent types"
# Every skill this run unlinked because its pack is off, with the flag that links it again. A box upgraded from the
# 39-skill core loses planning, scaffolds, extra and two design skills on its first plain run; this says so last.
aw_print_unlinked_skills
aw_report_refused || true
# The meta step's failure (if any) comes last, after everything else has been installed.
if [ "$WITH_META" = "1" ]; then aw_setup_meta_finish "$META_RC" || exit "$?"; fi
[ "${config_refused:-0}" = 0 ] || exit 1
