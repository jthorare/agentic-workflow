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
claude_native_hooks 1
jq -e '.hooks.PreToolUse[0] == {"matcher":"Bash","hooks":[{"command":"personal"},{"command":"~/.claude/hooks/custom.sh"}]}
  and (.hooks.PreToolUse[1].hooks[0].command | endswith("--only block-push-main,fleet-state,winch # aw:native"))
  and (.hooks.SessionStart[0].hooks[0].command | endswith("--only judge-health,retention # aw:native"))' "$settings" >/dev/null
bash -c "$(jq -r '.hooks.PreToolUse[1].hooks[0].command' "$settings")"
cp "$settings" "$work/first"
claude_native_hooks 1
cmp "$settings" "$work/first"
claude_native_hooks 0
jq -e '[.. | .command? // empty | select(contains("fleet-state"))] == []' "$settings" >/dev/null
export AW_JUDGE_BIN=/usr/bin/true CLAUDE_SETTINGS_FILE="$settings" CLAUDE_HOOKS_DIR="$CLAUDE_DIR/hooks"
for installer in wake-gating trait-check fleet; do bash "scripts/install-$installer.sh" >/dev/null; done
bash scripts/probe.sh on >/dev/null
claude_native_hooks 1
cp "$settings" "$work/native"
bash scripts/install-wake-gating.sh >/dev/null
cmp "$settings" "$work/native"
for installer in wake-gating trait-check fleet; do bash "scripts/install-$installer.sh" --uninstall >/dev/null; done
jq -e '([.hooks[][] | .hooks[].command | select(test("send-gate|record-teammate-name|outbox-flush|trait-check|fleet-state"))] == [])
  and any(.hooks.PreToolUse[].hooks[].command; endswith("--only block-push-main,winch # aw:native"))' "$settings" >/dev/null
[ "$(bash scripts/probe.sh status | wc -l)" -eq 11 ]
jq -e 'all(.hooks.PreToolUse, .hooks.PostToolUse;
  [.[] | select(any(.hooks[].command; contains("probe-log"))) | .matcher] == ["Agent|SendMessage"])' "$settings" >/dev/null
bash scripts/probe.sh off >/dev/null
[ "$(bash scripts/probe.sh status)" = "probe: off" ]
jq -e 'all(.hooks[][].hooks[].command; contains("probe-log") | not)' "$settings" >/dev/null

# Older installs folded the probe into the unfiltered command.
sed 's/--only block-push-main,winch/--only block-push-main,probe-log,winch/' "$settings" > "$work/old"
cp "$work/old" "$settings"
[ "$(bash scripts/probe.sh status)" = PreToolUse ]
bash scripts/probe.sh off >/dev/null
jq -e 'all(.hooks[][].hooks[].command; contains("probe-log") | not)' "$settings" >/dev/null
echo "Claude native hook migration passed"
