#!/usr/bin/env bash
# Tests for config/hooks/detect-secrets.sh (#4765). Run: bash config/hooks/tests/detect-secrets.test.sh
# A block exits 2 with the reason on stderr (Claude Code shows only stderr on a deny) and nothing on stdout.
# Secrets are built from pieces so the secret scrubber finds none in this file.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$(cd "$DIR/.." && pwd)/detect-secrets.sh"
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

# run_hook <command>: sets rc, out (stdout), err (stderr).
run_hook() {
  local payload; payload="$(jq -nc --arg c "$1" '{tool_name:"Bash",tool_input:{command:$c}}')"
  printf '%s' "$payload" | bash "$HOOK" > "$WORK/out" 2> "$WORK/err"
  rc=$?; out="$(cat "$WORK/out")"; err="$(cat "$WORK/err")"
}
blocked() {
  run_hook "$2"
  check "$1: blocked (exit 2)" "$rc" "2"
  check "$1: BLOCKED line on stderr" "$(printf '%s' "$err" | grep -c '^BLOCKED:')" "1"
  check "$1: Suggestion line on stderr" "$(printf '%s' "$err" | grep -c '^Suggestion:')" "1"
  check "$1: nothing on stdout" "$out" ""
}

blocked "AWS key" "echo AKIA""ABCDEFGHIJKLMNOP"
blocked "GitHub token" "echo gh""p_$(printf 'a%.0s' $(seq 36))"
blocked "Bearer token" "curl -H 'Authorization: Bearer ""abcdefghijklmnopqrstuvwxyz' https://x.test"
blocked "secret assignment" "export API_KEY=""abcdefghijklmnopqrstuvwxyz"

run_hook "ls -la"
check "plain command: allowed (exit 0)" "$rc" "0"
check "plain command: no output" "$out$err" ""
exit $fail
