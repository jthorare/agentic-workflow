#!/usr/bin/env bash
# External-write guard (Plan 5 Task 3) + turn-origin lifecycle (Task 4):
# external-write-guard.sh (PreToolUse, matched external-write tools) +
# turn-origin.sh (UserPromptSubmit). Its own approval gate, in the style of
# install-wake-gating.sh.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SETTINGS_FILE="${CLAUDE_SETTINGS_FILE:-$HOME/.claude/settings.json}"
HOOKS_DIR="${CLAUDE_HOOKS_DIR:-$HOME/.claude/hooks}"
JUDGE_BIN="${AW_JUDGE_BIN:-judge}"
# shellcheck source=../config/lib/merge-hook.sh
source "$ROOT/config/lib/merge-hook.sh"
# shellcheck source=../config/hooks/adapters/install-lib.sh
source "$ROOT/config/hooks/adapters/install-lib.sh"
# Usage: scripts/install-external-write-guard.sh [--provider claude|codex|cursor|antigravity] [--uninstall]
export AW_PROVIDER_ANTIGRAVITY=1
aw_parse_provider_args "$@" || exit 1
set -- ${AW_ARGS[@]+"${AW_ARGS[@]}"}

if [ "${AW_DRY_RUN:-0}" = 1 ]; then
  action=install
  if [ "${1:-}" = --uninstall ]; then action=remove; fi
  echo "  [dry-run] would $action external-write-guard and turn-origin for $AW_PROVIDER"
  exit 0
fi

# Codex: PreToolUse(.*) + UserPromptSubmit. Cursor: beforeShellExecution
# (git push / gh pr) + beforeMCPExecution (Linear/Slack) + beforeSubmitPrompt.
# Antigravity: PreToolUse (every tool, matcher "*") + PreInvocation (the adapter maps the first model call of a turn to
# UserPromptSubmit for turn-origin).
if [ "$AW_PROVIDER" != "claude" ]; then
  aw_hooks_init "$AW_PROVIDER"
  case "$AW_PROVIDER" in
    codex) GUARD_EVENTS="PreToolUse"; ORIGIN_EVENT=UserPromptSubmit ;;
    antigravity) GUARD_EVENTS="PreToolUse"; ORIGIN_EVENT=PreInvocation ;;
    *) GUARD_EVENTS="beforeShellExecution beforeMCPExecution"; ORIGIN_EVENT=beforeSubmitPrompt ;;
  esac
  if [ "${1:-}" = "--uninstall" ]; then
    for ev in $GUARD_EVENTS; do aw_hook_unset "$ev" aw:external-write-guard; done
    aw_hook_unset "$ORIGIN_EVENT" aw:turn-origin
    echo "  external-write-guard: hook entries removed from $AW_HOOKS_CONFIG"
    exit 0
  fi
  if ! command -v "$JUDGE_BIN" > /dev/null 2>&1; then
    echo "  external-write-guard: refusing to install — judge is not installed (run ./setup.sh, or set AW_JUDGE_BIN)" >&2
    exit 1
  fi
  aw_hooks_stage
  for ev in $GUARD_EVENTS; do
    case "$AW_PROVIDER" in
      codex) aw_hook_set "$ev" aw:external-write-guard external-write-guard.sh ".*" ;;
      *) aw_hook_set "$ev" aw:external-write-guard external-write-guard.sh ;;  # cursor: no matcher; antigravity: "*" by default
    esac
  done
  aw_hook_set "$ORIGIN_EVENT" aw:turn-origin turn-origin.sh
  echo "  external-write-guard: external-write-guard ($GUARD_EVENTS), turn-origin ($ORIGIN_EVENT) hooks installed for $AW_PROVIDER in $AW_HOOKS_CONFIG"
  exit 0
fi

if [ "${1:-}" = "--uninstall" ]; then
  merge_hook "$SETTINGS_FILE" PreToolUse aw:external-write-guard null
  merge_hook "$SETTINGS_FILE" UserPromptSubmit aw:turn-origin null
  echo "  external-write-guard: hook entries removed from $SETTINGS_FILE"
  exit 0
fi

if ! command -v "$JUDGE_BIN" > /dev/null 2>&1; then
  echo "  external-write-guard: refusing to install — judge is not installed (run ./setup.sh, or set AW_JUDGE_BIN)" >&2
  exit 1
fi

mkdir -p "$HOOKS_DIR"
aw_install_failopen_lib "$HOOKS_DIR"

cp "$ROOT/config/hooks/external-write-guard.sh" "$HOOKS_DIR/external-write-guard.sh"
chmod +x "$HOOKS_DIR/external-write-guard.sh"
GUARD_ENTRY=$(jq -nc --arg c "$HOOKS_DIR/external-write-guard.sh # aw:external-write-guard" '{matcher:".*", hooks:[{type:"command",command:$c}]}')
merge_hook "$SETTINGS_FILE" PreToolUse aw:external-write-guard "$GUARD_ENTRY"

cp "$ROOT/config/hooks/turn-origin.sh" "$HOOKS_DIR/turn-origin.sh"
chmod +x "$HOOKS_DIR/turn-origin.sh"
ORIGIN_ENTRY=$(jq -nc --arg c "$(aw_claude_hook_cmd "$HOOKS_DIR" aw:turn-origin turn-origin.sh) # aw:turn-origin" '{hooks:[{type:"command",command:$c}]}')
merge_hook "$SETTINGS_FILE" UserPromptSubmit aw:turn-origin "$ORIGIN_ENTRY"

echo "  external-write-guard: external-write-guard (PreToolUse), turn-origin (UserPromptSubmit) hooks installed"
