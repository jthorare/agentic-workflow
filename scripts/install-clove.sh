#!/usr/bin/env bash
# clove (https://clove.fast): copy-on-write git worktrees (~1s with dependencies installed).
# Installs the CLI when missing, wires shell integration, background service, and agent hooks
# (Claude Code, Codex, OpenCode, Pi via `clove agents install`), plus Antigravity clove skills
# and global instructions (`~/.gemini/GEMINI.md`).
#
#   macOS / Homebrew  brew install pierre-borckmans/tap/clove
#   Linux (no brew)   npm i -g @pborck/clove
#
# Fail-open: a failed install or missing user service manager warns and exits 0, so setup.sh goes on.
#
# Usage: scripts/install-clove.sh [--dry-run]
#   AW_DRY_RUN=1 is the same as --dry-run (setup.sh sets it).
set -euo pipefail

DRY="${AW_DRY_RUN:-0}"
for arg in "$@"; do
  case "$arg" in
    --dry-run) DRY=1 ;;
    *) echo "usage: install-clove.sh [--dry-run]" >&2; exit 1 ;;
  esac
done

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CLAUDE_DIR="${CLAUDE_DIR:-$HOME/.claude}"
ANTIGRAVITY_CONFIG_DIR="${ANTIGRAVITY_CONFIG_DIR:-$HOME/.gemini/config}"
ANTIGRAVITY_RULES_FILE="${ANTIGRAVITY_RULES_FILE:-$HOME/.gemini/GEMINI.md}"
OS="${AW_DEPS_OS:-$(uname -s)}"

# --- 1. Install clove CLI if missing ---
if command -v clove >/dev/null 2>&1; then
  echo "  clove: already installed ($(clove --version 2>/dev/null || echo 'unknown version'))"
elif [ "$DRY" = "1" ]; then
  if [ "$OS" = "Darwin" ] || command -v brew >/dev/null 2>&1; then
    echo "  [dry-run] would install clove via brew install pierre-borckmans/tap/clove"
  else
    echo "  [dry-run] would install clove via npm i -g @pborck/clove"
  fi
else
  if command -v brew >/dev/null 2>&1; then
    brew install pierre-borckmans/tap/clove || { echo "  WARN: clove: brew install failed (non-fatal)"; exit 0; }
  elif [ "$OS" = "Darwin" ]; then
    # shellcheck source=../config/lib/sys-pkg.sh
    source "$SCRIPT_DIR/config/lib/sys-pkg.sh"
    { aw_ensure_brew && brew install pierre-borckmans/tap/clove; } || { echo "  WARN: clove: brew install failed (non-fatal)"; exit 0; }
  elif command -v npm >/dev/null 2>&1; then
    npm i -g @pborck/clove || { echo "  WARN: clove: npm install failed (non-fatal)"; exit 0; }
  else
    echo "  WARN: clove: neither brew nor npm found; install manually from https://clove.fast/ (non-fatal)"
    exit 0
  fi

  if ! command -v clove >/dev/null 2>&1; then
    echo "  WARN: clove: binary not found on PATH after installation (non-fatal)"
    exit 0
  fi
  echo "  clove: installed ($(clove --version 2>/dev/null || echo 'unknown version'))"
fi

# --- 2. Shell integration, background service, and agent hooks ---
if [ "$DRY" = "1" ]; then
  echo "  [dry-run] would run clove shell-init --install, clove service install, clove agents install"
  if [ -d "$ANTIGRAVITY_CONFIG_DIR" ] || [ -f "$ANTIGRAVITY_RULES_FILE" ] || command -v agy >/dev/null 2>&1; then
    echo "  [dry-run] would link Antigravity clove skills into $ANTIGRAVITY_CONFIG_DIR/skills and upsert clove block in $ANTIGRAVITY_RULES_FILE"
  fi
  exit 0
fi

clove shell-init --install || echo "  WARN: clove: shell-init --install failed (non-fatal)"
clove service install || echo "  WARN: clove: service install skipped (no user service manager)"
clove agents install || echo "  WARN: clove: agents install failed (non-fatal)"

# --- 3. Antigravity (`agy`) skills and instructions ---
# `clove agents install` covers Claude Code, Codex, OpenCode and Pi, but not Antigravity yet.
if [ -d "$ANTIGRAVITY_CONFIG_DIR" ] || [ -f "$ANTIGRAVITY_RULES_FILE" ] || command -v agy >/dev/null 2>&1; then
  mkdir -p "$ANTIGRAVITY_CONFIG_DIR/skills"
  for skill in clove clove-tune; do
    if [ -d "$CLAUDE_DIR/skills/$skill" ]; then
      ln -sfn "$CLAUDE_DIR/skills/$skill" "$ANTIGRAVITY_CONFIG_DIR/skills/$skill"
    fi
  done

  CLOVE_BLOCK=$'<!-- clove:begin -->\n## clove\nIn repos clove manages (`clove repos` lists them) that are not in the Sindri profile, make worktrees with `clove new <branch> --json` (ready in ~1s with dependencies installed; prints the path), never `git worktree add`. In a Sindri-profiled repo (`sindri repo status` exits 0), the aw:worktree rule wins: `sindri worktree create <branch> --json`, not `clove new`. With `AW_SINDRI_DISABLE=1`, clove new applies everywhere. Run `clove guide` before using clove: it covers running commands in a clone, removing only your own clones, and finding clones the service pruned after their PR merged (`clove log`). Working on a clone'\''s PR, `clove prs --json` says if checks fail, review asks for changes or it conflicts.\n<!-- clove:end -->'

  # shellcheck source=../config/lib/json-config.sh
  source "$SCRIPT_DIR/config/lib/json-config.sh"
  tmp="$(mktemp)"
  if [ ! -f "$ANTIGRAVITY_RULES_FILE" ]; then
    printf '%s\n' "$CLOVE_BLOCK" > "$tmp"
  elif grep -q '<!-- clove:begin -->' "$ANTIGRAVITY_RULES_FILE"; then
    CLOVE_BLOCK="$CLOVE_BLOCK" awk '
      /<!-- clove:begin -->/ { print ENVIRON["CLOVE_BLOCK"]; skip = 1; next }
      /<!-- clove:end -->/   { skip = 0; next }
      !skip { print }
    ' "$ANTIGRAVITY_RULES_FILE" > "$tmp"
  elif grep -q '<!-- aw:memory:start -->' "$ANTIGRAVITY_RULES_FILE"; then
    # Place before aw:memory:start so tail truncation of large memory indices never drops clove instructions.
    CLOVE_BLOCK="$CLOVE_BLOCK" awk '
      !done && /<!-- aw:memory:start -->/ { print ENVIRON["CLOVE_BLOCK"]; print ""; done = 1 }
      { print }
    ' "$ANTIGRAVITY_RULES_FILE" > "$tmp"
  else
    { cat "$ANTIGRAVITY_RULES_FILE"; printf '\n%s\n' "$CLOVE_BLOCK"; } > "$tmp"
  fi
  aw_write_config "$ANTIGRAVITY_RULES_FILE" "$tmp" || { rm -f "$tmp"; echo "  WARN: clove: $ANTIGRAVITY_RULES_FILE not written"; exit 1; }
  rm -f "$tmp"
  echo "  clove: Antigravity skills and instructions wired ($ANTIGRAVITY_RULES_FILE)"
fi
