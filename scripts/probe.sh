#!/usr/bin/env bash
# Turns the hook-input probe (cheap-agent-harness rollout step 0.5) on or off.
# Usage: scripts/probe.sh [--provider claude|codex|cursor] on|off|status
#
# claude (default): ~/.claude/settings.json, logs to ~/.agentic-workflow/probe/
# codex:  ~/.codex/hooks.json,  logs to ~/.agentic-workflow/probe/codex/
# cursor: ~/.cursor/hooks.json, logs to ~/.agentic-workflow/probe/cursor/
# The entries are `aw-hook install --packs probe` (docs/csharp/hooks.md): on adds them, off removes them, and no other hook changes.
# Env: AW_HOOK_BIN  the dispatcher to run (default $AW_STATE_DIR/bin/cs/current/aw-hook)
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# shellcheck source=../providers/lib.sh
source "$ROOT/providers/lib.sh"
aw_parse_provider_args "$@" || exit 1
set -- ${AW_ARGS[@]+"${AW_ARGS[@]}"}

AW_HOOK="${AW_HOOK_BIN:-$AW_STATE_DIR/bin/cs/current/aw-hook}"
LOG_DIR="~/.agentic-workflow/probe/"
PROVIDER_FLAG=""
if [ "$AW_PROVIDER" != claude ]; then
  LOG_DIR="$LOG_DIR$AW_PROVIDER/"
  PROVIDER_FLAG=" --provider $AW_PROVIDER"
fi
case "$AW_PROVIDER" in
  claude) CONFIG="${CLAUDE_SETTINGS_FILE:-$HOME/.claude/settings.json}" ;;
  codex) CONFIG="${CODEX_HOOKS_FILE:-${CODEX_HOME:-$HOME/.codex}/hooks.json}" ;;
  cursor) CONFIG="${CURSOR_HOOKS_FILE:-$HOME/.cursor/hooks.json}" ;;
esac

case "${1:-}" in
  on|off) [ -x "$AW_HOOK" ] || { echo "probe: $AW_HOOK is missing (fix: ./setup.sh, or scripts/install-cs.sh)" >&2; exit 1; } ;;
esac
case "${1:-}" in
  on)
    "$AW_HOOK" install --provider "$AW_PROVIDER" --packs probe
    echo "probe: on. Logs go to $LOG_DIR."
    echo "Leave it on for one working day, then run: scripts/probe.sh$PROVIDER_FLAG off"
    ;;
  off)
    "$AW_HOOK" install --provider "$AW_PROVIDER" --packs probe --uninstall
    echo "probe: off. Logs are kept in $LOG_DIR."
    ;;
  status)
    if [ -f "$CONFIG" ] && grep -q '# aw:probe"' "$CONFIG"; then
      jq -r '.hooks | to_entries[] | select([.value[] | .. | .command? // empty | strings | select(endswith("# aw:probe"))] | length > 0) | .key' "$CONFIG"
    else
      echo "probe: off"
    fi
    ;;
  *)
    echo "usage: scripts/probe.sh [--provider claude|codex|cursor] on|off|status" >&2
    exit 1
    ;;
esac
