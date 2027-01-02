#!/usr/bin/env bash
# With AW_STATE_DIR set, no hook writes to ~/.agentic-workflow, and `aw-hook install --target-dir` writes to that folder only.
# Run: AW_HOOK_BIN=<aw-hook> bash config/hooks/tests/run-native.sh config/hooks/tests/state-dir.test.sh
set -euo pipefail
WORK="$(cd "$(mktemp -d)" && pwd -P)"
trap 'find "$WORK" -delete 2> /dev/null' EXIT
export HOME="$WORK/home" AW_STATE_DIR="$WORK/state"
unset CLAUDE_DIR CLAUDE_SETTINGS_FILE SETTINGS_FILE CODEX_HOME CODEX_HOOKS_FILE CURSOR_HOOKS_FILE ANTIGRAVITY_HOOKS_FILE
mkdir -p "$HOME/.agentic-workflow" "$AW_STATE_DIR/bin/cs/current"
ln -s "$AW_HOOK_BIN" "$AW_STATE_DIR/bin/cs/current/aw-hook"
for event in session-start user-prompt-submit pre-tool-use post-tool-use subagent-start stop; do
  for provider in claude codex cursor antigravity; do
    echo '{"session_id":"s1","prompt":"hi","tool_name":"Bash","tool_input":{"command":"ls"}}' |
      "$AW_HOOK_BIN" "$event" --provider "$provider" > /dev/null 2>&1 || true
  done
done
for provider in claude codex cursor antigravity; do
  "$AW_HOOK_BIN" install --provider "$provider" --target-dir "$WORK/target-$provider" > "$WORK/out" 2>&1 || { echo "FAIL: $provider: $(cat "$WORK/out")"; exit 1; }
done
left="$(find "$HOME" -type f)"
[ -z "$left" ] && [ "$(ls -A "$HOME")" = .agentic-workflow ] || { echo "FAIL: written to HOME: $left $(ls -A "$HOME")"; exit 1; }
[ -n "$(find "$AW_STATE_DIR" -type f)" ] || { echo "FAIL: no hook wrote state at all"; exit 1; }
echo "PASS: hooks and installs stay inside AW_STATE_DIR and --target-dir"
