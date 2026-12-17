#!/usr/bin/env bash
# Done gate (Plan 5 Task 2): done-gate.sh (Stop, main sessions) +
# done-gate-annotate.sh (PostToolUse/Agent, subagents/teammates). Its own
# approval gate, in the style of install-wake-gating.sh.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SETTINGS_FILE="${CLAUDE_SETTINGS_FILE:-$HOME/.claude/settings.json}"
HOOKS_DIR="${CLAUDE_HOOKS_DIR:-$HOME/.claude/hooks}"
JUDGE_BIN="${AW_JUDGE_BIN:-judge}"
# shellcheck source=../config/lib/merge-hook.sh
source "$ROOT/config/lib/merge-hook.sh"
# shellcheck source=../config/hooks/adapters/install-lib.sh
source "$ROOT/config/hooks/adapters/install-lib.sh"
# Usage: scripts/install-done-gate.sh [--provider claude|codex|cursor|antigravity] [--uninstall]
export AW_PROVIDER_ANTIGRAVITY=1
aw_parse_provider_args "$@" || exit 1
set -- ${AW_ARGS[@]+"${AW_ARGS[@]}"}

if [ "${AW_DRY_RUN:-0}" = 1 ]; then
  action=install
  if [ "${1:-}" = --uninstall ]; then action=remove; fi
  echo "  [dry-run] would $action done-gate for $AW_PROVIDER"
  exit 0
fi

# Codex / Cursor / Antigravity: done-gate on Stop / stop through the provider adapter (agy's Stop event: continuationActive
# becomes stop_hook_active, and done-gate falls back to last_assistant_message when there's no transcript).
# done-gate-annotate has no equivalent (see config/hooks/adapters/README.md).
if [ "$AW_PROVIDER" != "claude" ]; then
  aw_hooks_init "$AW_PROVIDER"
  STOP_EVENT=Stop; [ "$AW_PROVIDER" = "cursor" ] && STOP_EVENT=stop
  if [ "${1:-}" = "--uninstall" ]; then
    aw_hook_unset "$STOP_EVENT" aw:done-gate
    echo "  done-gate: hook entry removed from $AW_HOOKS_CONFIG"
    exit 0
  fi
  if ! command -v "$JUDGE_BIN" > /dev/null 2>&1; then
    echo "  done-gate: refusing to install — judge is not installed (run ./setup.sh, or set AW_JUDGE_BIN)" >&2
    exit 1
  fi
  aw_hooks_stage
  aw_hook_set "$STOP_EVENT" aw:done-gate done-gate.sh "" 25
  aw_unsupported done-gate-annotate "no hook sees a finished subagent's result alongside its dispatch id"
  echo "  done-gate: done-gate ($STOP_EVENT) hook installed for $AW_PROVIDER in $AW_HOOKS_CONFIG"
  exit 0
fi

if [ "${1:-}" = "--uninstall" ]; then
  merge_hook "$SETTINGS_FILE" Stop aw:done-gate null
  merge_hook "$SETTINGS_FILE" PostToolUse aw:done-gate-annotate null
  echo "  done-gate: hook entries removed from $SETTINGS_FILE"
  exit 0
fi

if ! command -v "$JUDGE_BIN" > /dev/null 2>&1; then
  echo "  done-gate: refusing to install — judge is not installed (run ./setup.sh, or set AW_JUDGE_BIN)" >&2
  exit 1
fi

mkdir -p "$HOOKS_DIR"
aw_install_failopen_lib "$HOOKS_DIR"

# timeout: 25s. The hook ends itself after AW_DONE_GATE_BUDGET_MS (default 10s, ask-check's own timeBudgetMs) of wall-clock
# time and logs a failopen `timeout` row; the host timeout is a backstop at 2.5x that, so a stalled box doesn't kill the
# hook before it can say so (#3778).
cp "$ROOT/config/hooks/done-gate.sh" "$HOOKS_DIR/done-gate.sh"
chmod +x "$HOOKS_DIR/done-gate.sh"
STOP_ENTRY=$(jq -nc --arg c "$(aw_claude_hook_cmd "$HOOKS_DIR" aw:done-gate done-gate.sh) # aw:done-gate" '{hooks:[{type:"command",command:$c,timeout:25}]}')
merge_hook "$SETTINGS_FILE" Stop aw:done-gate "$STOP_ENTRY"

# done-gate-annotate.sh only ever calls `judge brief get` (a plain sqlite
# lookup, no model call) — no wide timeout needed, but set an explicit,
# generous one anyway so a slow disk/db doesn't get killed mid-annotation.
cp "$ROOT/config/hooks/done-gate-annotate.sh" "$HOOKS_DIR/done-gate-annotate.sh"
chmod +x "$HOOKS_DIR/done-gate-annotate.sh"
ANNOTATE_ENTRY=$(jq -nc --arg c "$HOOKS_DIR/done-gate-annotate.sh # aw:done-gate-annotate" '{matcher:"Agent", hooks:[{type:"command",command:$c,timeout:5}]}')
merge_hook "$SETTINGS_FILE" PostToolUse aw:done-gate-annotate "$ANNOTATE_ENTRY"

echo "  done-gate: done-gate (Stop), done-gate-annotate (PostToolUse/Agent) hooks installed"
