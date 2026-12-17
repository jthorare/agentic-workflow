#!/usr/bin/env bash
# A hook that answers without reading its stdin keeps its answer through every provider adapter (issue 5399). The payload is larger
# than the pipe buffer, so the adapter's writer always dies of SIGPIPE; its status must not replace the hook's own.
# Run: bash config/hooks/tests/adapter-unread-stdin.test.sh
set -uo pipefail
ADAPTERS="$(cd "$(dirname "${BASH_SOURCE[0]}")/../adapters" && pwd)"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home" AW_STATE_DIR="$WORK/state"; mkdir -p "$HOME"
unset AW_JUDGE_CHILD AW_HOOK_COST_DISABLE

hook() { printf '#!/usr/bin/env bash\n%s\n' "$2" > "$WORK/$1.sh"; } # hook <name> <body>: a hook that never reads stdin
decision() { printf "printf '%%s' '{\"hookSpecificOutput\":{\"hookEventName\":\"PreToolUse\",\"permissionDecision\":\"%s\",\"permissionDecisionReason\":\"sure?\"}}'" "$1"; }
hook ask "$(decision ask)"
hook deny-json "$(decision deny)"
hook deny-exit "echo no >&2; exit 2"
hook crash "exit 7"
hook context 'echo "from the hook"'

head -c 200000 /dev/zero | tr '\0' a > "$WORK/command" # a pipe holds 64 KB
payload() { # payload <provider> <tool|start>
  case "$1.$2" in
    antigravity.tool) jq -nc --rawfile c "$WORK/command" '{conversationId: "s", hookEventName: "PreToolUse", toolCall: {id: "1", name: "run_command", args: {CommandLine: $c}}}' ;;
    codex.tool) jq -nc --rawfile c "$WORK/command" '{session_id: "s", hook_event_name: "PreToolUse", tool_name: "Bash", tool_input: {command: $c}}' ;;
    cursor.tool) jq -nc --rawfile c "$WORK/command" '{conversation_id: "s", hook_event_name: "beforeShellExecution", command: $c}' ;;
    antigravity.start) jq -nc --rawfile c "$WORK/command" '{conversationId: "s", hookEventName: "SessionStart", pad: $c}' ;;
    codex.start) jq -nc --rawfile c "$WORK/command" '{session_id: "s", hook_event_name: "SessionStart", pad: $c}' ;;
    cursor.start) jq -nc --rawfile c "$WORK/command" '{conversation_id: "s", hook_event_name: "sessionStart", pad: $c}' ;;
  esac > "$WORK/payload"
}
run() { # run <provider> <tool|start> <hook>: OUT, RC
  payload "$1" "$2"
  OUT="$(bash "$ADAPTERS/$1.sh" "$WORK/$3.sh" < "$WORK/payload" 2> "$WORK/err")"; RC=$?
}
says() { printf '%s' "$OUT" | jq -r '.decision // .permission // .hookSpecificOutput.permissionDecision // "nothing"' 2> /dev/null; }

for p in antigravity codex cursor; do
  run "$p" tool ask
  check "$p: an ask stays an ask" "$(says)" ask
  run "$p" tool deny-json
  check "$p: a deny as JSON stays a deny" "$(says)" deny
  run "$p" tool deny-exit
  if [ "$p" = codex ]; then check "codex: a deny by exit 2 stays a deny" "$RC" 2; else check "$p: a deny by exit 2 stays a deny" "$(says)" deny; fi
  run "$p" start context
  check "$p: session start context arrives" "$(printf '%s' "$OUT" | grep -c 'from the hook')" 1
  check "$p: none of these is logged as a crashed hook" "$(cat "$AW_STATE_DIR/logs/failopen.log" 2> /dev/null | grep -c 'hook-exit')" 0
  run "$p" tool crash
  check "$p: a hook that does crash is logged with its own exit code" "$(grep -c '"cause":"hook-exit-7"' "$AW_STATE_DIR/logs/failopen.log" 2> /dev/null)" 1
  mv "$AW_STATE_DIR/logs/failopen.log" "$WORK/failopen.$p.log" 2> /dev/null || true
done

[ "$fail" = 0 ] && echo "all passed"
exit "$fail"
