#!/usr/bin/env bash
# Existing settings, toolkit entries, personal hooks, quoted paths and reversible fleet selection.
set -euo pipefail
cd "$(dirname "$0")/../.."
export TOOLKIT_DIR="$PWD"
work="$(mktemp -d)"
trap 'find "$work" -delete' EXIT
export HOME="$work" AW_STATE_DIR="$work/with spaces" CLAUDE_DIR="$work/.claude"
mkdir -p "$CLAUDE_DIR" "$AW_STATE_DIR/bin/cs/current"
ln -s /usr/bin/true "$AW_STATE_DIR/bin/cs/current/aw-hook"
source providers/claude/install.sh
source config/lib/merge-hook.sh
aw_dry() { return 1; }
settings="$CLAUDE_DIR/settings.json"
cat > "$settings" <<'JSON'
{"hooks":{"PreToolUse":[{"matcher":"Bash","hooks":[
  {"command":"~/.claude/hooks/block-push-main.sh"},
  {"command":"personal"},
  {"command":"~/.claude/hooks/custom.sh"},
  {"command":"~/.claude/hooks/fleet-state.sh # aw:fleet"},
  {"command":"old # aw:winch"}]}],
 "SessionStart":[{"hooks":[{"command":"~/.claude/hooks/hook-run.sh aw:judge-health ~/.claude/hooks/judge-health.sh"}]}]}}
JSON
WITH_FLEET=1 claude_native_hooks
jq -e '.hooks.PreToolUse[0] == {"matcher":"Bash","hooks":[{"command":"personal"},{"command":"~/.claude/hooks/custom.sh"}]}
  and (.hooks.PreToolUse[1].hooks[0].command | endswith("--only block-push-main,fleet-state,winch # aw:native"))
  and (.hooks.SessionStart[0].hooks[0].command | endswith("--only judge-health,retention # aw:native"))' "$settings" >/dev/null
bash -c "$(jq -r '.hooks.PreToolUse[1].hooks[0].command' "$settings")"
cp "$settings" "$work/first"
WITH_FLEET=1 claude_native_hooks
cmp "$settings" "$work/first"
WITH_FLEET=0 claude_native_hooks
jq -e '[.. | .command? // empty | select(contains("fleet-state"))] == []' "$settings" >/dev/null
echo "Claude native hook migration passed"
