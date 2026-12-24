#!/usr/bin/env bash
# aw:fleet — the session state hook for the Sindri session collector (spec 2026-10-16-sindri-session-collector-design.md 5.4).
# Usage: scripts/install-fleet.sh [--provider claude|codex|cursor|antigravity] [--uninstall]
# Default-on for all four harnesses (./setup.sh; opt out with ./setup.sh --no-fleet; --with-fleet is still accepted). The hook (config/hooks/fleet-state.sh) writes one small state file per session under
# $AW_FLEET_DIR (default $AW_STATE_DIR/fleet): the state (running, asking, idle, ended), never a prompt, tool input or message.
# Off switch: AW_FLEET_DISABLE=1 in a session, or this script with --uninstall (the state files stay; the collector prunes them).
# Codex, Cursor and Antigravity run the hook through their adapter (config/hooks/adapters/<provider>.sh), which turns the harness's own
# events into the Claude-shaped ones the hook reads and sets AW_HOOK_PROVIDER. The hook also records REX_BLOCK and AW_META_* (boards spec D6).
set -euo pipefail
export AW_PROVIDER_ANTIGRAVITY=1
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SETTINGS_FILE="${CLAUDE_SETTINGS_FILE:-$HOME/.claude/settings.json}"
HOOKS_DIR="${CLAUDE_HOOKS_DIR:-$HOME/.claude/hooks}"
# shellcheck source=../config/lib/merge-hook.sh
source "$ROOT/config/lib/merge-hook.sh"
# shellcheck source=../config/hooks/adapters/install-lib.sh
source "$ROOT/config/hooks/adapters/install-lib.sh"
aw_parse_provider_args "$@" || exit 1
set -- ${AW_ARGS[@]+"${AW_ARGS[@]}"}

# Claude Code's events (spec 5.2). PreToolUse and PostToolUse run on every tool call (they record the session's last tool), so the hook
# rewrites a running file in bash and runs jq only on a change of state.
EVENTS="SessionStart UserPromptSubmit PermissionRequest Notification PreToolUse PostToolUse Stop SessionEnd"

if [ "$AW_PROVIDER" != "claude" ]; then
  aw_hooks_init "$AW_PROVIDER"
  # The harness's own event names. PostToolUse is the last tool of a running session; the adapters turn every name below into the
  # Claude-shaped one (Cursor's no-asking harness has no PermissionRequest, Antigravity's PreInvocation is the turn's first call).
  case "$AW_PROVIDER" in
    codex) NATIVE="SessionStart UserPromptSubmit PermissionRequest PostToolUse Stop" ;;
    cursor) NATIVE="sessionStart beforeSubmitPrompt postToolUse stop sessionEnd" ;;
    antigravity) NATIVE="SessionStart PreInvocation PostToolUse Stop" ;;
  esac
  if [ "${1:-}" = "--uninstall" ]; then
    for e in $NATIVE; do aw_hook_unset "$e" aw:fleet; done
    echo "  fleet: hook entries removed for $AW_PROVIDER from $AW_HOOKS_CONFIG"
    exit 0
  fi
  if [ "${AW_DRY_RUN:-0}" = "1" ]; then
    echo "  [dry-run] would install aw:fleet (${NATIVE// /, }) for $AW_PROVIDER in $AW_HOOKS_CONFIG"
    exit 0
  fi
  aw_hooks_stage
  for e in $NATIVE; do
    matcher=""
    case "$AW_PROVIDER:$e" in codex:PostToolUse) matcher=".*" ;; esac
    aw_hook_set "$e" aw:fleet fleet-state.sh "$matcher"
  done
  echo "  fleet: hook installed for $AW_PROVIDER (${NATIVE// /, }) in $AW_HOOKS_CONFIG"
  echo "  fleet: state files go to ${AW_FLEET_DIR:-${AW_STATE_DIR:-~/.agentic-workflow}/fleet}; off: AW_FLEET_DISABLE=1 per session, or $0 --provider $AW_PROVIDER --uninstall"
  exit 0
fi

if [ "${1:-}" = "--uninstall" ]; then
  if [ -f "$SETTINGS_FILE" ]; then
    for e in $EVENTS; do merge_hook "$SETTINGS_FILE" "$e" aw:fleet null; done
  fi
  rm -f "$HOOKS_DIR/fleet-state.sh"
  echo "  fleet: hook entries removed from $SETTINGS_FILE"
  exit 0
fi

mkdir -p "$HOOKS_DIR"
cp "$ROOT/config/hooks/fleet-state.sh" "$HOOKS_DIR/fleet-state.sh"
chmod +x "$HOOKS_DIR/fleet-state.sh"
for e in $EVENTS; do
  matcher=""
  case "$e" in PreToolUse|PostToolUse) matcher=".*" ;; esac
  entry="$(jq -nc --arg cmd "$HOOKS_DIR/fleet-state.sh # aw:fleet" --arg m "$matcher" \
    '(if $m == "" then {} else {matcher: $m} end) + {hooks: [{type: "command", command: $cmd}]}')"
  merge_hook "$SETTINGS_FILE" "$e" aw:fleet "$entry"
done
echo "  fleet: hook installed for claude (${EVENTS// /, }) in $SETTINGS_FILE"
echo "  fleet: state files go to ${AW_FLEET_DIR:-${AW_STATE_DIR:-~/.agentic-workflow}/fleet}; off: AW_FLEET_DISABLE=1 per session, or $0 --uninstall"
