#!/usr/bin/env bash
# Sourced by failopen.test.sh. Synchronize on a running child. Native hooks
# have no Bash trap or separate watchdog sleep to instrument.
native_termination() {
  local hook="$1" payload="$2" target="$3" status="$4" cause="$5"
  local st hp child="" grand="" state="" i rc pid leaked="" pgid got
  st="$(mktemp -d)"
  printf '%s' "$payload" > "$st/in"
  perl -e 'setpgrp(0,0) or die $!; exec @ARGV' env AW_STATE_DIR="$st" CHILD_READY="$st/ready" \
    PATH="$NATIVE_BLOCK:$BASE_PATH" TMPDIR="$st/not-a-dir" AW_DONE_GATE_BUDGET_MS=15000 \
    AW_PROMPT_SORT_BUDGET_MS=15000 AW_SINDRI_TASKS_BUDGET_MS=15000 \
    bash "$HOOKS/$hook.sh" < "$st/in" > "$st/out" 2> "$st/err" &
  hp=$!
  for i in $(seq 1 160); do
    [ ! -s "$st/ready" ] && kill -0 "$hp" 2>/dev/null || break
    sleep 0.05
  done
  if [ -s "$st/ready" ]; then read -r child grand < "$st/ready"; fi
  pgid="$(ps -p "$child" -o pgid= 2>/dev/null | tr -d ' ')"
  if [ "$target" = group ]; then kill -TERM -- "-$hp" 2>/dev/null; else kill -TERM "$hp" 2>/dev/null; fi
  for i in $(seq 1 100); do kill -0 "$hp" 2>/dev/null || break; sleep 0.05; done
  if kill -0 "$hp" 2>/dev/null; then leaked=host; kill -9 "$hp" 2>/dev/null; fi
  { wait "$hp"; } 2>/dev/null; rc=$?
  for pid in "$child" "$grand"; do
    case "$pid" in ''|*[!0-9]*|0|1) leaked=setup; continue ;; esac
    for i in $(seq 1 25); do
      state="$(ps -o stat= -p "$pid" 2>/dev/null | tr -d ' ')"
      case "$state" in ''|Z*) break ;; esac
      sleep 0.05
    done
    case "$state" in ''|Z*) ;; *) leaked=descendant; kill -9 "$pid" 2>/dev/null ;; esac
  done
  got="$(jq -r '.hook + " " + .cause' "$st/logs/failopen.log" 2>/dev/null | paste -sd';' -)"
  if [ -n "$child" ] && [ "$pgid" = "$child" ] && [ "$pgid" != "$hp" ] && [ -z "$leaked" ] &&
     [ "$rc" = "$status" ] && [ "$got" = "$cause" ] && [ ! -s "$st/out" ] && [ ! -s "$st/err" ]; then
    echo "PASS: native $hook, TERM to $target ends the isolated group and grandchild"
  else
    echo "FAIL: native $hook, TERM to $target: rc=$rc child=$child pgid=$pgid leak=$leaked log=$got"; fail=1
  fi
}

native_without_shell_tools() {
  local hook="$1" payload="$2" mode="$3" rc="$4" cause="$5" st t got
  st="$(mktemp -d)"; t="$(mktemp -d)"
  printf '%s' "$payload" > "$t/in"
  bounded "$t/1" "$t/in" env AW_STATE_DIR="$st" PATH="$FAKE_BIN:$NO_JQ" JUDGE_MODE="$mode" bash "$HOOKS/$hook.sh"
  got="$(jq -r '.hook + " " + .cause' "$st/logs/failopen.log" 2>/dev/null | paste -sd';' -)"
  if [ "$(cat "$t/1.r")" = "$rc" ] && [ ! -s "$t/1.o" ] && [ "$got" = "$cause" ] &&
     { { [ "$rc" = 0 ] && [ ! -s "$t/1.e" ]; } || { [ "$rc" = 2 ] && [ -s "$t/1.e" ]; }; }; then
    echo "PASS: native $hook without jq or locks.sh (exit $rc)"
  else
    echo "FAIL: native $hook without jq or locks.sh: exit $(cat "$t/1.r"), log=$got"; fail=1
  fi
}

native_failopen_checks() {
  local NATIVE_BLOCK to
  NATIVE_BLOCK="$(mktemp -d)"
  cat > "$NATIVE_BLOCK/judge" <<'BLOCK'
#!/usr/bin/env bash
trap '' TERM INT
sleep 30 &
printf '%s %s\n' "$$" "$!" > "$CHILD_READY"
wait
BLOCK
  chmod +x "$NATIVE_BLOCK/judge"
  cp "$NATIVE_BLOCK/judge" "$NATIVE_BLOCK/git"
  for to in group pid; do
    native_termination send-gate "$SEND" "$to" 143 "send-gate host-term"
    native_termination scope-gate "$AGENT" "$to" 143 "scope-gate host-term"
    native_termination done-gate '{"session_id":"s1","last_assistant_message":"Still working."}' "$to" 0 "done-gate host-term"
    native_termination prompt-sort '{"session_id":"s1","prompt":"hi"}' "$to" 0 ""
    native_termination sindri-tasks '{"session_id":"s1"}' "$to" 0 ""
  done
  native_without_shell_tools send-gate "$SEND" send 0 ""
  native_without_shell_tools scope-gate "$AGENT" empty 0 "scope-gate judge-decision-missing"
  native_without_shell_tools outbox-flush '{"session_id":"s1","teammate_name":"t"}' empty 0 ""
  native_without_shell_tools external-write-guard '{"session_id":"s1","tool_name":"Bash","tool_input":{"command":"git status"}}' empty 0 ""
  native_without_shell_tools done-gate '{"session_id":"s1","last_assistant_message":"Still working."}' empty 0 ""
  native_without_shell_tools block-destructive '{"tool_name":"Bash","tool_input":{"command":"rm -rf /tmp/x"}}' empty 2 ""
  native_without_shell_tools block-push-main '{"tool_name":"Bash","tool_input":{"command":"git push origin HEAD:main"}}' empty 2 ""
  native_without_shell_tools detect-secrets '{"tool_name":"Bash","tool_input":{"command":"echo no-secrets"}}' empty 0 ""
}
