#!/usr/bin/env bash
# Tests for scripts/install-fleet.sh (the aw:fleet hook installer; session collector CO-1) and setup.sh --with-fleet.
# Run: bash scripts/tests/install-fleet.test.sh   Everything runs under a temp HOME; no real settings file is touched.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$DIR/../.." && pwd)"
INSTALL="$ROOT/scripts/install-fleet.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$WORK/state"
export CLAUDE_SETTINGS_FILE="$WORK/claude/settings.json"
export CLAUDE_HOOKS_DIR="$WORK/claude/hooks"
export CODEX_HOOKS_FILE="$WORK/codex/hooks.json"
export CURSOR_HOOKS_FILE="$WORK/cursor/hooks.json"
export AW_HOOKS_DIR="$WORK/aw-hooks"
mkdir -p "$WORK/claude"
EVENTS="SessionStart UserPromptSubmit PermissionRequest Notification PreToolUse PostToolUse Stop SessionEnd"
fleet_entries() { jq -r '[.hooks // {} | to_entries[] | .value[] | .hooks[] | .command | select(endswith("# aw:fleet"))] | length' "$1"; }

# A settings file with other people's hooks on the same events: the install must leave them alone.
cat > "$CLAUDE_SETTINGS_FILE" <<'JSON'
{"model": "x", "hooks": {
  "Stop": [{"hooks": [{"type": "command", "command": "~/.claude/hooks/done-gate.sh # aw:done-gate"}]}],
  "PostToolUse": [{"matcher": "Bash", "hooks": [{"type": "command", "command": "/usr/local/bin/theirs.sh"}]}],
  "Notification": [{"hooks": [{"type": "command", "command": "notify-send hi"}]}]
}}
JSON
jq -S . "$CLAUDE_SETTINGS_FILE" > "$WORK/before.json"

OUT="$(bash "$INSTALL" --provider claude 2>&1)"; RC=$?
check "install: exit 0" "$RC" "0"
check "install: the hook script is copied and executable" "$([ -x "$CLAUDE_HOOKS_DIR/fleet-state.sh" ] && echo yes || echo no)" "yes"
check "install: a copy of the repo's hook" "$(cmp -s "$CLAUDE_HOOKS_DIR/fleet-state.sh" "$ROOT/config/hooks/fleet-state.sh" && echo same || echo differs)" "same"
for e in $EVENTS; do
  check "install: $e has the aw:fleet entry" "$(jq -r --arg e "$e" '[.hooks[$e][].hooks[].command | select(endswith("# aw:fleet"))] | length' "$CLAUDE_SETTINGS_FILE")" "1"
done
check "install: PreToolUse matcher is .* (every tool)" "$(jq -r '[.hooks.PreToolUse[] | select(.hooks[0].command | endswith("# aw:fleet")) | .matcher] | join(",")' "$CLAUDE_SETTINGS_FILE")" ".*"
check "install: PostToolUse matcher is .* (every tool)" "$(jq -r '[.hooks.PostToolUse[] | select(.hooks[0].command | endswith("# aw:fleet")) | .matcher] | join(",")' "$CLAUDE_SETTINGS_FILE")" ".*"
check "install: the command runs the installed script" "$(jq -r '.hooks.SessionStart[] | select(.hooks[0].command | endswith("# aw:fleet")) | .hooks[0].command' "$CLAUDE_SETTINGS_FILE")" "$CLAUDE_HOOKS_DIR/fleet-state.sh # aw:fleet"
check "install: other hooks and keys survive" "$(jq -r '[.model, .hooks.Stop[0].hooks[0].command, .hooks.PostToolUse[0].hooks[0].command, .hooks.Notification[0].hooks[0].command] | join("|")' "$CLAUDE_SETTINGS_FILE")" "x|~/.claude/hooks/done-gate.sh # aw:done-gate|/usr/local/bin/theirs.sh|notify-send hi"

bash "$INSTALL" --provider claude >/dev/null 2>&1
check "install twice: still exactly one entry per event" "$(fleet_entries "$CLAUDE_SETTINGS_FILE")" "8"

OUT="$(bash "$INSTALL" --uninstall --provider claude 2>&1)"; RC=$?
check "uninstall: exit 0" "$RC" "0"
check "uninstall: no aw:fleet entry is left" "$(fleet_entries "$CLAUDE_SETTINGS_FILE")" "0"
check "uninstall: the settings are back to what they were, other entries untouched" "$(jq -S . "$CLAUDE_SETTINGS_FILE" | cmp -s - "$WORK/before.json" && echo same || echo differs)" "same"
check "uninstall: the copied script is removed" "$([ -e "$CLAUDE_HOOKS_DIR/fleet-state.sh" ] && echo left || echo gone)" "gone"
bash "$INSTALL" --uninstall --provider claude >/dev/null 2>&1
check "uninstall twice: exit 0" "$?" "0"

# Uninstall keeps the state files: they belong to the collector, which prunes them.
mkdir -p "$AW_STATE_DIR/fleet/claude-code"; echo '{}' > "$AW_STATE_DIR/fleet/claude-code/x.json"
bash "$INSTALL" --provider claude >/dev/null 2>&1; bash "$INSTALL" --uninstall --provider claude >/dev/null 2>&1
check "uninstall: the fleet state directory is left alone" "$([ -f "$AW_STATE_DIR/fleet/claude-code/x.json" ] && echo kept || echo gone)" "kept"

# No settings file yet: the install makes one with only the fleet entries.
rm -rf "$WORK/claude"
bash "$INSTALL" --provider claude >/dev/null 2>&1
check "install with no settings file: creates it, 8 entries" "$(fleet_entries "$CLAUDE_SETTINGS_FILE")" "8"
bash "$INSTALL" --uninstall --provider claude >/dev/null 2>&1

# Uninstall with no settings file at all: exit 0, and none is made.
rm -rf "$WORK/claude"
bash "$INSTALL" --uninstall --provider claude >/dev/null 2>&1
check "uninstall with no settings file: exit 0, none created" "$?:$([ -e "$CLAUDE_SETTINGS_FILE" ] && echo made || echo none)" "0:none"

# Codex, Cursor and Antigravity: the staged hook and one entry per native event, other entries untouched, uninstall removes only ours.
export ANTIGRAVITY_HOOKS_FILE="$WORK/agy/hooks.json"
mkdir -p "$WORK/codex" "$WORK/cursor" "$WORK/agy"
echo '{"hooks":{"Stop":[{"hooks":[{"type":"command","command":"theirs-codex.sh"}]}]}}' > "$CODEX_HOOKS_FILE"
echo '{"version":1,"hooks":{"stop":[{"command":"theirs-cursor.sh"}]}}' > "$CURSOR_HOOKS_FILE"
echo '{"theirs":{"Stop":[{"type":"command","command":"theirs-agy.sh"}]}}' > "$ANTIGRAVITY_HOOKS_FILE"
for p in codex cursor antigravity; do
  OUT="$(bash "$INSTALL" --provider "$p" 2>&1)"; RC=$?
  check "$p: exit 0 and says it installed" "$RC:$(printf '%s' "$OUT" | grep -c 'fleet: hook installed for')" "0:1"
done
check "non-claude: the hook is staged and executable" "$([ -x "$AW_HOOKS_DIR/fleet-state.sh" ] && [ -x "$AW_HOOKS_DIR/adapters/codex.sh" ] && echo yes || echo no)" "yes"
check "codex: 5 events, each with an aw:fleet entry through the adapter" "$(jq -r '[.hooks | to_entries[] | .value[] | .hooks[] | .command | select(endswith("# aw:fleet"))] | length' "$CODEX_HOOKS_FILE")" "5"
check "codex: the entry runs the codex adapter on fleet-state.sh" "$(jq -r '[.hooks.PermissionRequest[].hooks[].command | select(endswith("# aw:fleet"))][0] | (contains("adapters/codex.sh") and contains("fleet-state.sh"))' "$CODEX_HOOKS_FILE")" "true"
check "codex: the other Stop hook survives" "$(jq -r '[.hooks.Stop[].hooks[].command] | map(select(. == "theirs-codex.sh")) | length' "$CODEX_HOOKS_FILE")" "1"
check "cursor: 5 events, each with an aw:fleet entry" "$(jq -r '[.hooks | to_entries[] | .value[] | .command | select(endswith("# aw:fleet"))] | length' "$CURSOR_HOOKS_FILE")" "5"
check "cursor: the other stop hook survives" "$(jq -r '[.hooks.stop[].command] | map(select(. == "theirs-cursor.sh")) | length' "$CURSOR_HOOKS_FILE")" "1"
check "antigravity: SessionStart, PreInvocation, PostToolUse and Stop under the aw:fleet hook" "$(jq -r '.["aw:fleet"] | keys | join(",")' "$ANTIGRAVITY_HOOKS_FILE")" "PostToolUse,PreInvocation,SessionStart,Stop"
check "antigravity: the other hook survives" "$(jq -r '.theirs.Stop[0].command' "$ANTIGRAVITY_HOOKS_FILE")" "theirs-agy.sh"
for p in codex cursor antigravity; do bash "$INSTALL" --provider "$p" >/dev/null 2>&1; done
check "install twice: codex and cursor still have 5 entries each" "$(jq -r '[.hooks | to_entries[] | .value[] | .hooks[] | .command | select(endswith("# aw:fleet"))] | length' "$CODEX_HOOKS_FILE"):$(jq -r '[.hooks | to_entries[] | .value[] | .command | select(endswith("# aw:fleet"))] | length' "$CURSOR_HOOKS_FILE")" "5:5"
for p in codex cursor antigravity; do bash "$INSTALL" --uninstall --provider "$p" >/dev/null 2>&1; done
check "uninstall: codex has no aw:fleet entry, theirs stays" "$(jq -r '[.hooks | to_entries[] | .value[] | .hooks[] | .command] | map(select(endswith("# aw:fleet"))) | length' "$CODEX_HOOKS_FILE"):$(jq -r '.hooks.Stop[0].hooks[0].command' "$CODEX_HOOKS_FILE")" "0:theirs-codex.sh"
check "uninstall: cursor has no aw:fleet entry, theirs stays" "$(jq -r '[.hooks | to_entries[] | .value[] | .command] | map(select(endswith("# aw:fleet"))) | length' "$CURSOR_HOOKS_FILE"):$(jq -r '.hooks.stop[0].command' "$CURSOR_HOOKS_FILE")" "0:theirs-cursor.sh"
check "uninstall: antigravity has no aw:fleet hook, theirs stays" "$(jq -r '(has("aw:fleet") | tostring) + ":" + .theirs.Stop[0].command' "$ANTIGRAVITY_HOOKS_FILE")" "false:theirs-agy.sh"
OUT="$(AW_DRY_RUN=1 bash "$INSTALL" --provider cursor 2>&1)"
check "dry run: prints, installs nothing new" "$(printf '%s' "$OUT" | grep -c 'would install aw:fleet')" "1"

OUT="$(bash "$INSTALL" --provider bogus 2>&1)"; RC=$?
check "unknown provider: exit 1" "$RC" "1"

# --- setup.sh: fleet is default-on for every provider; --no-fleet skips it; --with-fleet is still accepted ---
mkdir -p "$WORK/shome"
# No published judge exists on a clean install. Use fresh destinations to detect preview writes.
export AW_HOOKS_DIR="$WORK/preview/hooks" ANTIGRAVITY_HOOKS_FILE="$WORK/preview/agy/hooks.json"
export AW_JUDGE_BIN="$WORK/missing-judge"
run_setup() { PATH="$PATH" HOME="$WORK/shome" AW_STATE_DIR="$WORK/sstate" AW_NO_SYSTEM_INSTALL=1 bash "$ROOT/setup.sh" --providers claude,codex,cursor,antigravity --dry-run "$@" 2>&1; }
OUT="$(run_setup)"; RC=$?
check "setup.sh --dry-run: exit 0" "$RC" "0"
check "setup.sh --dry-run: prints the fleet install for all four providers" "$(printf '%s' "$OUT" | grep -c 'would run scripts/install-fleet.sh --provider')" "4"
check "setup.sh --dry-run: antigravity is one of them" "$(printf '%s' "$OUT" | grep -c 'install-fleet.sh --provider antigravity')" "1"
OUT="$(run_setup --with-fleet)"; RC=$?
check "setup.sh --with-fleet --dry-run: still accepted, same four installs" "$RC:$(printf '%s' "$OUT" | grep -c 'would run scripts/install-fleet.sh --provider')" "0:4"
OUT="$(run_setup --no-fleet)"; RC=$?
check "setup.sh --no-fleet --dry-run: exit 0, no fleet install" "$RC:$(printf '%s' "$OUT" | grep -c 'install-fleet')" "0:0"
check "setup.sh --dry-run wrote nothing under the temp HOME" "$([ -e "$WORK/shome/.claude/settings.json" ] && echo written || echo none)" "none"
check "setup.sh --dry-run: no Antigravity files without judge" "$([ -e "$WORK/preview" ] && echo written || echo none)" "none"

# Use fresh destinations per installer. A real install must still check for judge.
# The installer uses command -v only. Pass the published judge for integration runs.
available_judge="${1:-/bin/bash}"
for hook in done-gate external-write-guard; do
  export AW_HOOKS_DIR="$WORK/$hook/hooks" ANTIGRAVITY_HOOKS_FILE="$WORK/$hook/agy/hooks.json"
  installer="$ROOT/scripts/install-$hook.sh"
  for judge in "$WORK/missing-judge" "$available_judge"; do
    OUT="$(AW_DRY_RUN=1 AW_JUDGE_BIN="$judge" bash "$installer" --provider antigravity 2>&1)"; RC=$?
    check "$hook preview with $judge: exit 0" "$RC" "0"
    check "$hook preview with $judge: no hooks written" "$([ -e "$WORK/$hook" ] && echo written || echo none)" "none"
  done
  OUT="$(AW_DRY_RUN=0 bash "$installer" --provider antigravity 2>&1)"; RC=$?
  check "$hook install without judge: refused" "$RC:$(printf '%s' "$OUT" | grep -c 'judge is not installed')" "1:1"
  check "$hook refusal: no hooks written" "$([ -e "$WORK/$hook" ] && echo written || echo none)" "none"
  OUT="$(AW_DRY_RUN=0 AW_JUDGE_BIN="$available_judge" bash "$installer" --provider antigravity 2>&1)"; RC=$?
  check "$hook install with $available_judge: writes hooks" "$RC:$(jq -r --arg key "aw:$hook" 'has($key)' "$ANTIGRAVITY_HOOKS_FILE")" "0:true"
done
exit $fail
