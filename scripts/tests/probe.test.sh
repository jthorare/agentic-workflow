#!/usr/bin/env bash
# scripts/probe.sh on, status and off for Claude Code, Codex and Cursor, on a temp HOME: the probe's entries come and go, and the
# other hooks stay as they were. Without aw-hook it fails and names the fix.
# Run: AW_HOOK_BIN=<aw-hook> bash config/hooks/tests/run-native.sh scripts/tests/probe.test.sh
set -euo pipefail
PROBE="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/probe.sh"
fail=0
check() { if [ "$2" == "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; fi; }
WORK="$(mktemp -d)"
trap 'find "$WORK" -delete' EXIT
# Its own HOME and no caller's state dir, so a run by hand writes nothing into the real ones (#6143).
export HOME="$WORK/home" AW_STATE_DIR="$WORK/state"
unset CLAUDE_SETTINGS_FILE SETTINGS_FILE CLAUDE_DIR CODEX_HOOKS_FILE CODEX_HOME CURSOR_HOOKS_FILE
mkdir -p "$HOME/.claude" "$HOME/.codex" "$HOME/.cursor" "$AW_STATE_DIR/bin/cs/current"
ln -s "$AW_HOOK_BIN" "$AW_STATE_DIR/bin/cs/current/aw-hook"

for provider in claude codex cursor; do
  case "$provider" in
    claude) f="$HOME/.claude/settings.json" stop=Stop ;;
    codex) f="$HOME/.codex/hooks.json" stop=Stop ;;
    cursor) f="$HOME/.cursor/hooks.json" stop=stop ;;
  esac
  if [ "$provider" = cursor ]; then echo '{"version":1,"hooks":{"stop":[{"command":"/x/mine.sh"}]}}' > "$f"
  else echo '{"hooks":{"Stop":[{"hooks":[{"type":"command","command":"/x/mine.sh"}]}]}}' > "$f"; fi
  before="$(jq -Sc . "$f")"
  check "$provider: status before" "$(bash "$PROBE" --provider "$provider" status)" "probe: off"
  bash "$PROBE" --provider "$provider" on > /dev/null
  on="$(cat "$f")"
  check "$provider: on adds one probe entry on stop, beside the other hook" \
    "$(jq -r --arg e "$stop" '[.hooks[$e] | .. | .command? // empty | strings | sub(".*# ";"")] | join(",")' "$f")" "/x/mine.sh,aw:probe"
  check "$provider: status lists its events" "$(bash "$PROBE" --provider "$provider" status | grep -c "^$stop\$")" "1"
  bash "$PROBE" --provider "$provider" on > /dev/null
  check "$provider: a second on changes nothing" "$(cat "$f")" "$on"
  bash "$PROBE" --provider "$provider" off > /dev/null
  check "$provider: off gives the first file back" "$(jq -Sc . "$f")" "$before"
done

out="$(AW_HOOK_BIN="$WORK/gone" bash "$PROBE" on 2>&1)" && rc=0 || rc=$?
check "no aw-hook: exit 1 and the fix" "$rc:$(grep -c 'setup.sh' <<< "$out")" "1:1"
bash "$PROBE" nope > /dev/null 2>&1 && rc=0 || rc=$?
check "an unknown verb: exit 1" "$rc" "1"
exit "$fail"
