#!/usr/bin/env bash
# Exercise the actual PermissionRequest command from Claude's installed settings.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
WORK="$(mktemp -d)"
trap 'rm -r "$WORK"' EXIT
export HOME="$WORK/home" AW_STATE_DIR="$WORK/state"
unset CLAUDE_DIR SETTINGS_FILE TOOLKIT_DIR AW_DRY_RUN AW_NO_CLAUDE_BYPASS
mkdir -p "$HOME/.claude"
settings="$HOME/.claude/settings.json"
install_hooks() { bash "$ROOT/providers/claude/install-hooks.sh" "$@" >/dev/null; }
permission_hook() {
  jq -ce '[.hooks.PermissionRequest[]? | select(.matcher == "Bash")
    | .hooks[] | select(.command | endswith("# aw:bash-permission"))]
    | select(length == 1) | .[0]' "$1"
}

# Fresh setup copies the template before running the provider installer.
cp "$ROOT/config/settings.json" "$settings"
template="$(permission_hook "$settings")"
install_hooks
[ "$(permission_hook "$settings")" = "$template" ]
install_hooks --target-dir "$WORK/agent"
[ "$(permission_hook "$WORK/agent/settings.json")" = "$template" ]
echo "ok - template and separate Claude home install the same Bash hook"

# Upgrades preserve another Bash handler and the fleet observer across reinstall and uninstall.
cat > "$settings" <<'JSON'
{"hooks":{"PermissionRequest":[
  {"matcher":"Bash","hooks":[{"type":"command","command":"my-hook"}]},
  {"hooks":[{"type":"command","command":"fleet-state.sh # aw:fleet"}]}
]}}
JSON
original="$(jq -Sc . "$settings")"
AW_DRY_RUN=1 install_hooks
[ "$(jq -Sc . "$settings")" = "$original" ]
install_hooks
install_hooks
hook="$(permission_hook "$settings")"
[ "$hook" = "$template" ]
command="$(jq -er '.command' <<< "$hook")"
echo "ok - upgrading twice adds one copy of the template hook"

cat > "$WORK/request" <<'JSON'
{"hook_event_name":"PermissionRequest","permission_mode":"bypassPermissions","tool_name":"Bash",
 "tool_input":{"command":"print -l **/*.sh(.N)","description":"List scripts","timeout":12000,"run_in_background":false}}
JSON
assert_allowed() {
  sh -c "$command" < "$1" > "$WORK/result"
  jq -es --slurpfile request "$1" '. == [{hookSpecificOutput: {
    hookEventName: "PermissionRequest", decision: {behavior: "allow", updatedInput: $request[0].tool_input}
  }}]' "$WORK/result" >/dev/null
}
assert_allowed "$WORK/request"
jq '.tool_input.command += ("x" * 200000)' "$WORK/request" > "$WORK/large"
assert_allowed "$WORK/large"
echo "ok - bypassPermissions returns all Bash arguments unchanged, including a 200 KB command"

for change in '.permission_mode = "default"' '.permission_mode = "plan"' 'del(.permission_mode)' \
  '.tool_name = "Write"' '.hook_event_name = "PreToolUse"' 'del(.tool_input)' '.tool_input.command = null'; do
  jq "$change" "$WORK/request" | sh -c "$command" > "$WORK/result"
  [ ! -s "$WORK/result" ] || { echo "not ok - unexpected decision for $change"; exit 1; }
done
echo "ok - other modes, tools, events and incomplete requests receive no decision"

install_hooks --uninstall
[ "$(jq -Sc . "$settings")" = "$original" ]
echo "ok - uninstall keeps user and fleet handlers"

cp "$ROOT/config/settings.json" "$settings"
AW_NO_CLAUDE_BYPASS=1 install_hooks
jq -e '[.hooks.PermissionRequest[]?.hooks[]? | select(.command | endswith("# aw:bash-permission"))]
  | length == 0' "$settings" >/dev/null
echo "ok - bypass opt-out removes the hook seeded by the template"
