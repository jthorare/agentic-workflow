#!/usr/bin/env bash
# HOOK-FAILOPEN coverage for every hook that can fail open
# (spec 2026-10-09-agent-readiness-design.md §4c, B5).
#
# Each case runs the real hook twice from an installed-style layout (hooks next
# to lib/): the current hook with lib/failopen.sh, and the baseline copy of the
# same hook from before the logging was added (fixtures/failopen-baseline/,
# origin/main at 2004bdc). Logging is the only allowed difference, so:
#   - stdout, stderr (stage path and bash's "line N:" normalized, "write error: Broken pipe" lines dropped) and the exit
#     code must be byte-identical between the two runs;
#   - every run is bounded (10 s): a hang counts as exit 142 and fails;
#   - the run with the lib appends exactly the expected HOOK-FAILOPEN lines
#     ("-" = a normal path that must log nothing, "?" = don't check the log);
#   - no log line ever carries payload content.
# Run: bash config/hooks/tests/failopen.test.sh
set -uo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
HOOKS="$ROOT/config/hooks"
LIBDIR="$ROOT/config/lib"
fail=0
# The cases set a lane's variables themselves ($LANE); the suite must not inherit another lane's or a Sindri launch's.
# AW_META_DIR too: it would move the lane reply marker out of each case's AW_STATE_DIR into one shared dir, so a run (or a parallel run) that records a reply makes the next skip lane-reply.
unset TMUX TMUX_PANE AW_META_DIR AW_META_CONFIG AW_META_TEAM AW_META_LANE AW_META_LANE_PID AW_META_LANE_AGENT AW_META_LANE_PROC AW_META_CALLER_PATH AW_SINDRI_CHILD AW_SINDRI_LAUNCH AW_SINDRI_HOME AW_LAUNCHER_CONFIG AW_JUDGE_CHILD
SECRET="SENTINEL-PAYLOAD-7f3a"

BASELINE="$HOOKS/tests/fixtures/failopen-baseline"

# stage_current <with-locks 0|1> / stage_baseline <with-locks 0|1> — a temp
# hooks dir laid out the way the installers lay it out (hooks, adapters/, lib/).
stage_current() {
  local d; d="$(mktemp -d)"
  # Some probes edit Bash source, e.g. insert an unbound variable or
  # pause the trap at a particular line. Run those on the actual scripts.
  local source="$HOOKS"
  if [ "${SHELL_FIXTURE:-0}" = 1 ]; then source="${AW_NATIVE_SOURCE_HOOKS:-$HOOKS}"; fi
  cp "$source"/*.sh "$d/"
  mkdir -p "$d/lib" "$d/adapters"
  cp "$HOOKS/adapters/"*.sh "$d/adapters/"
  [ "$1" = 1 ] && cp "$LIBDIR/locks.sh" "$d/lib/locks.sh"
  cp "$LIBDIR/failopen.sh" "$d/lib/failopen.sh"
  # COSTLIB=1: also the hook cost writer (issue 4256), so the adapters append a record; their output must not change.
  [ "${COSTLIB:-0}" = 1 ] && cp "$LIBDIR/hook-cost.sh" "$d/lib/hook-cost.sh"
  printf '%s' "$d"
}
stage_baseline() {
  local d; d="$(mktemp -d)"
  cp "$BASELINE"/*.sh "$d/"
  mkdir -p "$d/lib" "$d/adapters"
  cp "$BASELINE/adapters/"*.sh "$d/adapters/"
  [ "$1" = 1 ] && cp "$BASELINE/lib/locks.sh" "$d/lib/locks.sh"
  printf '%s' "$d"
}

# path_without <tool...> — a PATH dir holding every tool in /usr/bin and /bin
# (and jq's dir) except the named ones.
path_without() {
  local d f name skip; d="$(mktemp -d)"
  for f in /usr/bin/* /bin/* "$(dirname "$(command -v jq)")"/jq; do
    name="$(basename "$f")"; skip=0
    for t in "$@"; do [ "$name" = "$t" ] && skip=1; done
    [ "$skip" = 1 ] || [ -e "$d/$name" ] || ln -s "$f" "$d/$name"
  done
  printf '%s' "$d"
}

FAKE_BIN="$(mktemp -d)"
JQ_DIR="$(dirname "$(command -v jq)")"
BASE_PATH="/usr/bin:/bin:$JQ_DIR"
# judge stub: JUDGE_MODE picks the behavior for every subcommand.
# It reads all of stdin first, like the real judge: the hooks run `printf | judge` under pipefail, so a stub that answers
# without reading lets printf die of SIGPIPE (141) whenever the stub wins the race. On a loaded box that is a different
# cause or decision in the current run and the baseline run, a flake in the comparison below, not a hook difference.
cat > "$FAKE_BIN/judge" <<'EOF'
#!/usr/bin/env bash
cat > /dev/null
case "${JUDGE_MODE:-}" in
  exit1) exit 1 ;;
  garbage) echo 'not-json'; exit 0 ;;
  empty) echo '{}'; exit 0 ;;
  nobrief)
    [ "$1" = brief ] && { echo "no brief for tool_use_id: $3" >&2; exit 1; }
    exit 0 ;;
  *) echo "{\"decision\":\"$JUDGE_MODE\"}"; exit 0 ;;
esac
EOF
chmod +x "$FAKE_BIN/judge"
NO_JUDGE_BIN="$(mktemp -d)"
# jq wrapper that fails one chosen invocation (FAIL_JQ_ON = a substring of its args).
JQ_FAIL_BIN="$(mktemp -d)"
cat > "$JQ_FAIL_BIN/jq" <<EOF
#!/usr/bin/env bash
case "\$*" in *"\${FAIL_JQ_ON:-@@never@@}"*) exit 5 ;; esac
exec "$(command -v jq)" "\$@"
EOF
chmod +x "$JQ_FAIL_BIN/jq"

# bounded <out-prefix> <stdin-file> <cmd...> — run with a 10 s watchdog; writes
# <out>.o, <out>.e and <out>.r (142 when the watchdog had to kill it).
bounded() {
  local out="$1" in="$2"; shift 2
  "$@" < "$in" > "$out.o" 2> "$out.e" &
  local p=$! i=0
  while kill -0 "$p" 2>/dev/null; do
    if [ "$i" -ge 200 ]; then kill -9 "$p" 2>/dev/null; wait "$p" 2>/dev/null; echo 142 > "$out.r"; return; fi
    sleep 0.05; i=$((i + 1))
  done
  wait "$p"; echo $? > "$out.r"
}

# run_case <name> <hook path inside the stage dir> <stdin> <expected> [VAR=value ...]
# Env: CASE_PATH (default fake judge on PATH), LOCKS (default 1), WANT_RC,
# NO_HOME=1 (HOME and AW_STATE_DIR unset), FIFO_LOG=1 (logs/failopen.log is a
# FIFO), HOOK_ARGS (adapter argv), INJECT (a line inserted after INPUT=$(cat) or input=$(cat)
# in both copies of the hook).
run_case() {
  local name="$1" hook="$2" input="$3" want="$4"; shift 4
  local cur base st t envs=() log got r1 r2
  local SHELL_FIXTURE=0
  if [ -n "${INJECT:-}" ] || [ "${LOCKS:-1}" = 0 ] || [ "${CASE_PATH:-}" = "${NO_CAT:-unused}" ]; then
    SHELL_FIXTURE=1
  fi
  cur="$(stage_current "${LOCKS:-1}")"; base="$(stage_baseline "${LOCKS:-1}")"
  st="$(mktemp -d)"; t="$(mktemp -d)"
  if [ -n "${INJECT:-}" ]; then
    for d in "$cur" "$base"; do
      sed -i.bak -E "/^(INPUT|input)=/a\\
$INJECT
" "$d/$hook"
    done
  fi
  if [ "${FIFO_LOG:-0}" = 1 ]; then mkdir -p "$st/logs"; mkfifo "$st/logs/failopen.log"; fi
  printf '%s' "$input" > "$t/in"
  if [ "${NO_HOME:-0}" = 1 ]; then envs=(-u HOME -u AW_STATE_DIR); else envs=(AW_STATE_DIR="$st"); fi
  # shellcheck disable=SC2086
  bounded "$t/1" "$t/in" env ${envs[@]+"${envs[@]}"} PATH="${CASE_PATH:-$FAKE_BIN:$BASE_PATH}" "$@" bash "$cur/$hook" ${HOOK_ARGS:-}
  # shellcheck disable=SC2086
  bounded "$t/2" "$t/in" env ${envs[@]+"${envs[@]}"} PATH="${CASE_PATH:-$FAKE_BIN:$BASE_PATH}" "$@" bash "$base/$hook" ${HOOK_ARGS:-}
  r1="$(cat "$t/1.r")"; r2="$(cat "$t/2.r")"
  # A reader that exits without reading stdin (a missing judge, a hook that exits 3) races the writer's printf: on a loaded
  # box bash adds "printf: write error: Broken pipe" to stderr in one run and not the other. That is harness timing, not
  # hook behavior, so those lines are dropped from the comparison; rc and stdout still must match.
  sed -e "s#$cur#<stage>#g" -e 's#line [0-9]*:#line N:#g' -e '/write error: Broken pipe$/d' "$t/1.e" > "$t/1.en"
  sed -e "s#$base#<stage>#g" -e 's#line [0-9]*:#line N:#g' -e '/write error: Broken pipe$/d' "$t/2.e" > "$t/2.en"
  if [ "${AW_NATIVE_CONTRACT:-}" = 1 ] && [ "$SHELL_FIXTURE" = 0 ]; then
    # With HOME and AW_STATE_DIR unset a few old scripts abort in set -u.
    # Require a silent fail-open instead of a Bash diagnostic on the native path.
    if [ "${NO_HOME:-0}" = 1 ] && [ "$r2" = 1 ] && [ ! -s "$t/2.o" ] &&
       grep -q 'HOME: unbound variable$' "$t/2.en"; then
      if [ "$r1" != 0 ] || [ -s "$t/1.o" ] || [ -s "$t/1.e" ]; then
        echo "FAIL: $name — expected silent native fail-open without a state root"; fail=1; return
      fi
      echo "PASS: $name (native, no state root)"
      return
    fi
    # The native Claude codec never grants blanket permission to a tool in dontAsk mode.
    # Map only the legacy neutral response. All denial text and exit codes still have to match.
    if [ "$(cat "$t/2.o")" = '{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow"}}' ]; then
      : > "$t/2.o"
    fi
    # The JSON reader writes a cause code in failopen.log instead of jq's parse diagnostic.
    sed '/^jq: parse error:/d' "$t/2.en" > "$t/expected"; mv "$t/expected" "$t/2.en"
  fi
  if ! cmp -s "$t/1.o" "$t/2.o" || ! cmp -s "$t/1.en" "$t/2.en" || [ "$r1" != "$r2" ]; then
    echo "FAIL: $name — differs from the baseline (origin/main) hook"
    echo "  current:  rc=$r1 out=$(cat "$t/1.o") err=$(cat "$t/1.en")"
    echo "  baseline: rc=$r2 out=$(cat "$t/2.o") err=$(cat "$t/2.en")"
    fail=1; return
  fi
  if [ -n "${WANT_RC:-}" ] && [ "$r1" != "$WANT_RC" ]; then
    echo "FAIL: $name — expected exit $WANT_RC, got $r1"; fail=1; return
  fi
  log="$st/logs/failopen.log"
  got=""; [ -f "$log" ] && got="$(jq -r 'select(.event == "HOOK-FAILOPEN") | .hook + " " + .cause' "$log" 2>/dev/null | paste -sd';' -)"
  case "$want" in
    "?") ;;
    "-") [ -z "$got" ] || { echo "FAIL: $name — expected no HOOK-FAILOPEN, got: $got"; fail=1; return; } ;;
    *) [ "$got" = "$want" ] || { echo "FAIL: $name — expected '$want', got '$got'"; fail=1; return; } ;;
  esac
  if [ -f "$log" ] && grep -q "$SECRET" "$log"; then
    echo "FAIL: $name — payload content reached the log"; fail=1; return
  fi
  # WANT_COSTS=N: the current run appended N hook cost records (issue 4256), none of them with payload content.
  if [ -n "${WANT_COSTS:-}" ]; then
    got="$(cat "$st/hook-costs/"*.jsonl 2> /dev/null | wc -l | tr -d ' ')"
    [ "$got" = "$WANT_COSTS" ] || { echo "FAIL: $name — expected $WANT_COSTS cost records, got $got"; fail=1; return; }
    if grep -rqF "$SECRET" "$st/hook-costs" 2> /dev/null; then
      echo "FAIL: $name — payload content reached hook-costs/"; fail=1; return
    fi
  fi
  echo "PASS: $name (rc=$r1)"
}

SEND="{\"session_id\":\"s1\",\"tool_name\":\"SendMessage\",\"tool_input\":{\"to\":\"main\",\"message\":\"$SECRET progress\"}}"

# --- send-gate.sh (PreToolUse SendMessage) ---
CASE_PATH="$NO_JUDGE_BIN:$BASE_PATH" run_case "send-gate: judge missing" send-gate.sh "$SEND" "send-gate judge-exit-127"
run_case "send-gate: judge exits 1" send-gate.sh "$SEND" "send-gate judge-exit-1" JUDGE_MODE=exit1
run_case "send-gate: judge prints garbage" send-gate.sh "$SEND" "send-gate judge-output-unparsable" JUDGE_MODE=garbage
run_case "send-gate: judge gives no decision" send-gate.sh "$SEND" "send-gate judge-decision-missing" JUDGE_MODE=empty
run_case "send-gate: empty stdin" send-gate.sh "" "send-gate empty-input"
run_case "send-gate: unparsable stdin" send-gate.sh "$SECRET {" "send-gate input-unparsable"
run_case "send-gate: SendMessage without a message" send-gate.sh '{"session_id":"s1","tool_name":"SendMessage","tool_input":{"to":"main"}}' "send-gate field-missing"
LOCKS=0 run_case "send-gate: locks lib missing" send-gate.sh "$SEND" "send-gate locks-lib-missing"
run_case "send-gate: control message is not a failure" send-gate.sh '{"session_id":"s1","tool_name":"SendMessage","tool_input":{"type":"shutdown_request"}}' "-"
run_case "send-gate: send decision logs nothing" send-gate.sh "$SEND" "-" JUDGE_MODE=send
run_case "send-gate: drop decision logs nothing" send-gate.sh "$SEND" "-" JUDGE_MODE=drop
run_case "send-gate: unknown decision fails closed (queued), logs nothing" send-gate.sh "$SEND" "-" JUDGE_MODE=maybe

# --- scope-gate.sh (PreToolUse Agent) ---
AGENT="{\"session_id\":\"s1\",\"tool_name\":\"Agent\",\"tool_use_id\":\"tu1\",\"tool_input\":{\"subagent_type\":\"x\",\"description\":\"g\",\"prompt\":\"$SECRET\"}}"
CASE_PATH="$NO_JUDGE_BIN:$BASE_PATH" run_case "scope-gate: judge missing" scope-gate.sh "$AGENT" "scope-gate judge-exit-127"
run_case "scope-gate: judge exits 1" scope-gate.sh "$AGENT" "scope-gate judge-exit-1" JUDGE_MODE=exit1
run_case "scope-gate: judge prints garbage" scope-gate.sh "$AGENT" "scope-gate judge-output-unparsable" JUDGE_MODE=garbage
run_case "scope-gate: judge gives no decision" scope-gate.sh "$AGENT" "scope-gate judge-decision-missing" JUDGE_MODE=empty
run_case "scope-gate: unknown decision" scope-gate.sh "$AGENT" "scope-gate judge-decision-unknown" JUDGE_MODE=maybe
run_case "scope-gate: unparsable stdin" scope-gate.sh "nope" "scope-gate input-unparsable"
run_case "scope-gate: empty stdin" scope-gate.sh "" "scope-gate empty-input"
run_case "scope-gate: Agent call without tool_use_id" scope-gate.sh '{"tool_name":"Agent","tool_input":{}}' "scope-gate field-missing"
run_case "scope-gate: missing decision denies, logs nothing" scope-gate.sh "$AGENT" "-" JUDGE_MODE=missing

# --- external-write-guard.sh (PreToolUse gh pr merge|comment|review, Linear, Slack) ---
SESS="$(mktemp -d)"; printf 'not json' > "$SESS/s9.json"
run_case "external-write-guard: matched write without session id" external-write-guard.sh \
  '{"tool_name":"Bash","tool_input":{"command":"gh pr merge 1"}}' "external-write-guard session-id-missing"
run_case "external-write-guard: session state unreadable" external-write-guard.sh \
  '{"session_id":"s9","tool_name":"Bash","tool_input":{"command":"gh pr merge 1"}}' "external-write-guard session-state-unreadable" AW_JUDGE_SESSIONS_DIR="$SESS"
run_case "external-write-guard: unparsable stdin" external-write-guard.sh "$SECRET" "external-write-guard input-unparsable"
run_case "external-write-guard: empty stdin" external-write-guard.sh "" "external-write-guard empty-input"
run_case "external-write-guard: unmatched tool logs nothing" external-write-guard.sh '{"tool_name":"Bash","tool_input":{"command":"ls"}}' "-"

# --- done-gate.sh (Stop) ---
NOASSIST="$(mktemp)"; echo '{"type":"user","message":{"content":"hi"}}' > "$NOASSIST"
BROKEN="$(mktemp)"; echo '{"type":"assistant", broken' > "$BROKEN"
CLAIM="$(mktemp)"; echo '{"type":"assistant","message":{"content":[{"type":"text","text":"All done."}]}}' > "$CLAIM"
WORKING="$(mktemp)"; echo '{"type":"assistant","message":{"content":[{"type":"text","text":"Still working on the parser."}]}}' > "$WORKING"
run_case "done-gate: transcript unreadable" done-gate.sh '{"session_id":"s1","transcript_path":"/nonexistent/t.jsonl"}' "done-gate transcript-unreadable"
run_case "done-gate: no assistant line" done-gate.sh "{\"session_id\":\"s1\",\"transcript_path\":\"$NOASSIST\"}" "done-gate no-assistant-line"
run_case "done-gate: assistant line unparsable" done-gate.sh "{\"session_id\":\"s1\",\"transcript_path\":\"$BROKEN\"}" "done-gate transcript-line-unparsable"
run_case "done-gate: unparsable stdin" done-gate.sh "$SECRET" "done-gate input-unparsable"
run_case "done-gate: empty stdin" done-gate.sh "" "done-gate empty-input"
run_case "done-gate: ask-check judge fails" done-gate.sh "{\"session_id\":\"s1\",\"transcript_path\":\"$WORKING\"}" "done-gate judge-brief-exit-1;done-gate judge-ask-check-exit-1" JUDGE_MODE=exit1
run_case "done-gate: brief lookup judge fails" done-gate.sh "{\"session_id\":\"s1\",\"transcript_path\":\"$CLAIM\"}" "done-gate judge-brief-exit-1" JUDGE_MODE=exit1
CASE_PATH="$NO_JUDGE_BIN:$BASE_PATH" run_case "done-gate: judge missing for the brief" done-gate.sh "{\"session_id\":\"s1\",\"transcript_path\":\"$CLAIM\"}" "done-gate judge-brief-exit-127"
run_case "done-gate: no brief is not a failure" done-gate.sh "{\"session_id\":\"s1\",\"transcript_path\":\"$CLAIM\"}" "-" JUDGE_MODE=nobrief
run_case "done-gate: re-invocation logs nothing" done-gate.sh '{"stop_hook_active":true}' "-"
run_case "done-gate: no claim source logs nothing" done-gate.sh '{"session_id":"s1"}' "-"

# --- outbox-flush.sh (TeammateIdle) ---
OUTBOX="$(mktemp -d)"; printf 'not json\n' > "$OUTBOX/s1.jsonl"
run_case "outbox-flush: outbox unreadable" outbox-flush.sh '{"session_id":"s1","teammate_name":"t"}' "outbox-flush outbox-unreadable" AW_OUTBOX_DIR="$OUTBOX"
run_case "outbox-flush: unparsable stdin" outbox-flush.sh "$SECRET" "outbox-flush input-unparsable"
run_case "outbox-flush: empty stdin" outbox-flush.sh "" "outbox-flush empty-input"

# --- jq missing (#5297) ---
# Not a run_case: the baseline copies print "jq: command not found" on stderr, which is the bug. Each hook lets the call through,
# prints nothing on stderr and logs one jq-missing row. The PreToolUse hooks still answer allow on stdout.
NO_JQ="$(path_without jq)"
if [ "${AW_NATIVE_CONTRACT:-}" = 1 ]; then
  . "$HOOKS/tests/native-failopen.sh"
  native_failopen_checks
fi
# The following probes remove the Bash parser and locks library, replace
# watchdog sleeps, and inject a pause in shell trap code. Keep them intact.
SHELL_FIXTURE=1
no_jq() { # <hook> <stdin> <expected stdout> [expected log, default one jq-missing row]   Env: LOCKS (default 1)
  local cur st t got want="${4-$1 jq-missing}" name="$1: jq missing"
  [ "${LOCKS:-1}" = 1 ] || name="$name, locks.sh missing too"
  cur="$(stage_current "${LOCKS:-1}")"; st="$(mktemp -d)"; t="$(mktemp -d)"
  printf '%s' "$2" > "$t/in"
  bounded "$t/1" "$t/in" env AW_STATE_DIR="$st" PATH="$FAKE_BIN:$NO_JQ" bash "$cur/$1.sh"
  got="rc=$(cat "$t/1.r") out=$(cat "$t/1.o") err=$(cat "$t/1.e") log=$(jq -r '.hook + " " + .cause' "$st/logs/failopen.log" 2> /dev/null | paste -sd';' -)"
  if [ "$got" = "rc=0 out=$3 err= log=$want" ]; then echo "PASS: $name"; else
    echo "FAIL: $name — expected exit 0, stdout '$3', empty stderr and the log '$want'"; echo "  got: $got"; fail=1
  fi
}
ALLOW='{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow"}}'
no_jq done-gate "{\"session_id\":\"s1\",\"transcript_path\":\"$CLAIM\"}" ""
no_jq outbox-flush '{"session_id":"s1","teammate_name":"t"}' ""
no_jq send-gate "$SEND" "$ALLOW"
no_jq scope-gate "$AGENT" "$ALLOW"
no_jq external-write-guard '{"session_id":"s1","tool_name":"Bash","tool_input":{"command":"gh pr merge 1"}}' "$ALLOW"
# #5356: these two have no logger, so they log nothing.
no_jq done-gate-annotate '{"tool_use_id":"tu1","tool_response":{"result":"done"}}' "" ""
no_jq subagent-start-map '{"agent_id":"a1","agent_type":"builder","session_id":"s1","prompt_id":"p1"}' "" ""
# Without locks.sh send-gate answers before its own jq check, with the same allow and warning as on a box that has jq.
LOCKS=0 no_jq send-gate "$SEND" "${ALLOW%\}},\"systemMessage\":\"send-gate: locks.sh missing, wake gating disabled\"}" "send-gate locks-lib-missing"

# --- A host that starts the hook with TERM ignored (#5356) ---
# The watchdog and its sleep inherit the ignored TERM, so only a KILL ends them. The stub sleep records its own pid and its parent's
# (the watchdog) when it gets the 60 s budget; the stub jq waits for that record, so the watchdog is up before the hook ends it.
# Both must be gone within 1 s of the hook's end: a watchdog that is gone can't write its `timeout` row later.
WD_BIN="$(mktemp -d)"
printf '#!/usr/bin/env bash\n[ "$1" != 60.000 ] || echo "$$ $PPID" > "$WD_PIDS"\nexec "%s" "$@"\n' "$(type -P sleep)" > "$WD_BIN/sleep"
printf '#!/usr/bin/env bash\nfor _ in {1..100}; do [ ! -s "$WD_PIDS" ] || break; sleep 0.05; done\nexec "%s" "$@"\n' "$(type -P jq)" > "$WD_BIN/jq"
chmod +x "$WD_BIN/sleep" "$WD_BIN/jq"
term_ignored() { # <hook> <budget variable> <stdin>
  local cur st t got sl="" wd="" left=none i
  cur="$(stage_current 1)"; st="$(mktemp -d)"; t="$(mktemp -d)"
  printf '%s' "$3" > "$t/in"
  ( trap '' TERM; bounded "$t/1" "$t/in" env AW_STATE_DIR="$st" WD_PIDS="$t/pids" "$2=60000" PATH="$WD_BIN:$FAKE_BIN:$BASE_PATH" bash "$cur/$1.sh" )
  read -r sl wd < "$t/pids" 2> /dev/null
  if [ -z "$sl" ] || [ -z "$wd" ]; then left="not started"; else
    for i in 1 2 3 4 5 6 7 8 9 10; do kill -0 "$wd" 2> /dev/null || kill -0 "$sl" 2> /dev/null || break; sleep 0.1; done
    if kill -0 "$wd" 2> /dev/null; then left="watchdog"; kill -9 "$wd"; fi
    if kill -0 "$sl" 2> /dev/null; then left="$left+sleep"; kill -9 "$sl"; fi
  fi
  got="rc=$(cat "$t/1.r") out=$(cat "$t/1.o") err=$(cat "$t/1.e") left=$left log=$(cat "$st/logs/failopen.log" 2> /dev/null)"
  if [ "$got" = "rc=0 out= err= left=none log=" ]; then echo "PASS: $1: TERM ignored by the host, the watchdog ends with the hook"; else
    echo "FAIL: $1: TERM ignored by the host — expected exit 0, no output, no process left and no log row"; echo "  got: $got"; fail=1
  fi
}
term_ignored done-gate AW_DONE_GATE_BUDGET_MS '{"session_id":"s1"}'
term_ignored prompt-sort AW_PROMPT_SORT_BUDGET_MS '{"session_id":"s1","prompt":"hi"}'
term_ignored sindri-tasks AW_SINDRI_TASKS_BUDGET_MS '{"session_id":"s1"}'

# A TERM while the hook ends its watchdog (#5356): bash runs the trap once `pkill` returns, when the watchdog is stopped and not yet
# killed. A stopped process doesn't act on TERM, so the trap must KILL it, or it stays for good. The stub pkill makes that gap 0.5 s.
# The hook runs in its own session: in a group of this session, the kernel would end the stopped process itself (HUP and CONT to a
# group that loses its last parent here) and hide the leak.
WD_SLOW="$(mktemp -d)"
printf '#!/usr/bin/env bash\n: > "$WD_PIDS.pkill"\nsleep 0.5\nexec "%s" "$@"\n' "$(type -P pkill)" > "$WD_SLOW/pkill"; chmod +x "$WD_SLOW/pkill"
term_in_gap() { # <hook> <budget variable> <stdin> <group|pid> <expected log>
  local cur st t p got sl="" wd="" left=none gap=no i=0
  cur="$(stage_current 1)"; st="$(mktemp -d)"; t="$(mktemp -d)"
  printf '%s' "$3" > "$t/in"
  perl -MPOSIX=setsid -e 'setsid(); exec @ARGV' env AW_STATE_DIR="$st" WD_PIDS="$t/pids" "$2=60000" PATH="$WD_SLOW:$WD_BIN:$FAKE_BIN:$BASE_PATH" bash "$cur/$1.sh" < "$t/in" > "$t/o" 2> "$t/e" &
  p=$!
  while [ ! -e "$t/pids.pkill" ] && [ "$i" -lt 400 ] && kill -0 "$p" 2> /dev/null; do sleep 0.05; i=$((i + 1)); done
  [ ! -e "$t/pids.pkill" ] || gap=yes
  if [ "$4" = group ]; then kill -TERM -- "-$p" 2> /dev/null; else kill -TERM "$p" 2> /dev/null; fi
  i=0; while kill -0 "$p" 2> /dev/null && [ "$i" -lt 200 ]; do sleep 0.05; i=$((i + 1)); done
  kill -9 "$p" 2> /dev/null; wait "$p" 2> /dev/null; got="rc=$?"
  read -r sl wd < "$t/pids" 2> /dev/null
  if [ -z "$wd" ]; then left="not started"; else
    for i in 1 2 3 4 5 6 7 8 9 10; do kill -0 "$wd" 2> /dev/null || kill -0 "$sl" 2> /dev/null || break; sleep 0.1; done
    if kill -0 "$wd" 2> /dev/null; then left="watchdog"; kill -9 "$wd"; fi
    if kill -0 "$sl" 2> /dev/null; then left="$left+sleep"; kill -9 "$sl"; fi
  fi
  got="$got gap=$gap out=$(cat "$t/o") err=$(cat "$t/e") left=$left log=$(jq -r '.hook + " " + .cause' "$st/logs/failopen.log" 2> /dev/null)"
  if [ "$got" = "rc=0 gap=yes out= err= left=none log=$5" ]; then echo "PASS: $1: TERM to the $4 while it ends its watchdog leaves no process"; else
    echo "FAIL: $1: TERM to the $4 while it ends its watchdog — expected exit 0, no output, no process left and the log '$5'"; echo "  got: $got"; fail=1
  fi
}
for to in group pid; do
  term_in_gap done-gate AW_DONE_GATE_BUDGET_MS '{"session_id":"s1"}' "$to" "done-gate host-term"
  term_in_gap prompt-sort AW_PROMPT_SORT_BUDGET_MS '{"session_id":"s1","prompt":"hi"}' "$to" ""
  term_in_gap sindri-tasks AW_SINDRI_TASKS_BUDGET_MS '{"session_id":"s1"}' "$to" ""
done

SHELL_FIXTURE=0

# --- meta-stop-gate.sh (Stop) and meta-outbox.sh (PostToolUse SendMessage), against a stub aw-meta ---
printf '#!/usr/bin/env bash\ncat > /dev/null\nexit "${META_MODE:-0}"\n' > "$FAKE_BIN/aw-meta"
chmod +x "$FAKE_BIN/aw-meta"
META_STOP='{"session_id":"s1","transcript_path":"/t/s1.jsonl","stop_hook_active":false}'
META_SEND='{"session_id":"s1","tool_name":"SendMessage","tool_input":{"to":"x","message":"y"}}'
run_case "meta-stop-gate: unparsable stdin" meta-stop-gate.sh "$SECRET" "meta-stop-gate input-unparsable" AW_META_BIN="$FAKE_BIN/aw-meta"
run_case "meta-stop-gate: empty stdin" meta-stop-gate.sh "" "meta-stop-gate empty-input" AW_META_BIN="$FAKE_BIN/aw-meta"
run_case "meta-stop-gate: no transcript_path" meta-stop-gate.sh '{"session_id":"s1"}' "meta-stop-gate field-missing" AW_META_BIN="$FAKE_BIN/aw-meta"
run_case "meta-stop-gate: aw-meta errors" meta-stop-gate.sh "$META_STOP" "meta-stop-gate meta-exit-2" AW_META_BIN="$FAKE_BIN/aw-meta" META_MODE=2
run_case "meta-stop-gate: nothing owed logs nothing" meta-stop-gate.sh "$META_STOP" "-" AW_META_BIN="$FAKE_BIN/aw-meta"
# HOME, AW_STATE_DIR and AW_META_BIN all unset (#4613): no path to aw-meta is left, so the hook has nothing to gate and
# exits 0. An empty AW_META_BIN reads as unset in the hook's ${AW_META_BIN:-...}. The second row takes the tmux team lookup too.
NO_HOME=1 WANT_RC=0 run_case "meta-stop-gate: HOME, AW_STATE_DIR and AW_META_BIN unset" meta-stop-gate.sh "$META_STOP" "-" AW_META_BIN=
NO_HOME=1 WANT_RC=0 run_case "meta-stop-gate: HOME, AW_STATE_DIR and AW_META_BIN unset, on a tmux socket" meta-stop-gate.sh "$META_STOP" "-" AW_META_BIN= TMUX=/tmp/tmux-0/teamx,1,0
run_case "meta-outbox: empty stdin" meta-outbox.sh "" "meta-outbox empty-input" AW_META_BIN="$FAKE_BIN/aw-meta"
run_case "meta-outbox: aw-meta errors" meta-outbox.sh "$META_SEND" "meta-outbox meta-exit-2" AW_META_BIN="$FAKE_BIN/aw-meta" META_MODE=2
run_case "meta-outbox: recorded send logs nothing" meta-outbox.sh "$META_SEND" "-" AW_META_BIN="$FAKE_BIN/aw-meta"
# Like meta-stop-gate (#4613): with HOME, AW_STATE_DIR and AW_META_BIN all unset there is no aw-meta to record with, exit 0.
NO_HOME=1 WANT_RC=0 run_case "meta-outbox: HOME, AW_STATE_DIR and AW_META_BIN unset" meta-outbox.sh "$META_SEND" "-" AW_META_BIN=
NO_HOME=1 WANT_RC=0 run_case "meta-outbox: HOME, AW_STATE_DIR and AW_META_BIN unset, on a tmux socket" meta-outbox.sh "$META_SEND" "-" AW_META_BIN= TMUX=/tmp/tmux-0/teamx,1,0
# --- meta-lane-gate.sh (non-Claude lane hook) and session-id-report.sh (SessionStart), in a lane ---
LANE="AW_META_TEAM=t1 AW_META_LANE=api AW_META_LANE_PID=$$ AW_META_LANE_AGENT=codex AW_META_LANE_PROC=codex"
META_LANE_PROMPT='{"hook_event_name":"UserPromptSubmit","session_id":"s1","prompt":"hi"}'
META_LANE_STOP="{\"hook_event_name\":\"Stop\",\"session_id\":\"s1\",\"stop_hook_active\":false,\"last_assistant_message\":\"done\\nREPLY TO META: $SECRET ok\"}"
# shellcheck disable=SC2086
run_case "meta-lane-gate: unparsable stdin" meta-lane-gate.sh "$SECRET" "meta-lane-gate input-unparsable" $LANE AW_META_BIN="$FAKE_BIN/aw-meta"
# shellcheck disable=SC2086
run_case "meta-lane-gate: empty stdin" meta-lane-gate.sh "" "meta-lane-gate empty-input" $LANE AW_META_BIN="$FAKE_BIN/aw-meta"
# shellcheck disable=SC2086
run_case "meta-lane-gate: lane-inbox errors" meta-lane-gate.sh "$META_LANE_PROMPT" "meta-lane-gate lane-inbox-exit-2" $LANE AW_META_BIN="$FAKE_BIN/aw-meta" META_MODE=2
# shellcheck disable=SC2086
run_case "meta-lane-gate: lane-stop-check errors, lane-reply errors" meta-lane-gate.sh "$META_LANE_STOP" "meta-lane-gate lane-reply-exit-2;meta-lane-gate lane-stop-check-exit-2" $LANE AW_META_BIN="$FAKE_BIN/aw-meta" META_MODE=2
# shellcheck disable=SC2086
run_case "meta-lane-gate: nothing owed logs nothing" meta-lane-gate.sh "$META_LANE_STOP" "-" $LANE AW_META_BIN="$FAKE_BIN/aw-meta"
# shellcheck disable=SC2086
run_case "meta-board-line: unparsable stdin" meta-board-line.sh "$SECRET" "meta-board-line input-unparsable" $LANE AW_META_BIN="$FAKE_BIN/aw-meta"
# shellcheck disable=SC2086
run_case "meta-board-line: board-line errors" meta-board-line.sh "$META_LANE_PROMPT" "meta-board-line board-line-exit-2" $LANE AW_META_BIN="$FAKE_BIN/aw-meta" META_MODE=2
# shellcheck disable=SC2086
run_case "meta-board-line: unchanged board logs nothing" meta-board-line.sh "$META_LANE_PROMPT" "-" $LANE AW_META_BIN="$FAKE_BIN/aw-meta"
run_case "meta-board-line: outside a lane logs nothing" meta-board-line.sh "$SECRET" "-" AW_META_BIN="$FAKE_BIN/aw-meta" META_MODE=2
# In a lane session with HOME, AW_STATE_DIR and AW_META_BIN all unset (#4613): no aw-meta to ask, exit 0.
# shellcheck disable=SC2086
NO_HOME=1 WANT_RC=0 run_case "meta-board-line: a lane session, HOME, AW_STATE_DIR and AW_META_BIN unset" meta-board-line.sh "$META_LANE_PROMPT" "-" $LANE AW_META_BIN=
# shellcheck disable=SC2086
run_case "meta-lane-gate: outside a lane logs nothing" meta-lane-gate.sh "$SECRET" "-" AW_META_BIN="$FAKE_BIN/aw-meta" META_MODE=2
# shellcheck disable=SC2086
run_case "session-id-report: unparsable stdin" session-id-report.sh "$SECRET" "session-id-report input-unparsable" $LANE
# shellcheck disable=SC2086
run_case "session-id-report: empty stdin" session-id-report.sh "" "session-id-report empty-input" $LANE
# shellcheck disable=SC2086
run_case "session-id-report: no session_id" session-id-report.sh '{"hook_event_name":"SessionStart"}' "session-id-report field-missing" $LANE
# shellcheck disable=SC2086
run_case "session-id-report: an id that is not an id" session-id-report.sh '{"session_id":"../x y"}' "session-id-report id-invalid" $LANE
# shellcheck disable=SC2086
run_case "session-id-report: a lane name that is a path" session-id-report.sh '{"session_id":"abc-123"}' "session-id-report lane-name-invalid" AW_META_TEAM=t1 AW_META_LANE=.. AW_META_LANE_PID=$$
# shellcheck disable=SC2086
run_case "session-id-report: a recorded id logs nothing" session-id-report.sh '{"session_id":"abc-123"}' "-" $LANE
run_case "session-id-report: outside a lane logs nothing" session-id-report.sh "$SECRET" "-"
# HOME and AW_STATE_DIR unset in a lane session (#4627): both hooks exit 0. With AW_META_DIR set the lane state still has a place, so
# they carry on: meta-lane-gate finds no aw-meta (AW_META_BIN unset too) and session-id-report records the id there.
NO_STATE_META="$(mktemp -d)"
# shellcheck disable=SC2086
NO_HOME=1 WANT_RC=0 run_case "meta-lane-gate: AW_META_DIR set, HOME, AW_STATE_DIR and AW_META_BIN unset" meta-lane-gate.sh "$META_LANE_PROMPT" "-" $LANE AW_META_DIR="$NO_STATE_META" AW_META_BIN=
# shellcheck disable=SC2086
NO_HOME=1 WANT_RC=0 run_case "session-id-report: AW_META_DIR set, HOME and AW_STATE_DIR unset" session-id-report.sh '{"session_id":"abc-123"}' "-" $LANE AW_META_DIR="$NO_STATE_META"
if [ "$(cat "$NO_STATE_META/lane-sessions/api" 2> /dev/null)" = abc-123 ]; then
  echo "PASS: session-id-report: AW_META_DIR set, HOME and AW_STATE_DIR unset records the id under AW_META_DIR"
else
  echo "FAIL: session-id-report: AW_META_DIR set, HOME and AW_STATE_DIR unset — no id under AW_META_DIR"; fail=1
fi
# With no state directory at all the default path would be /.agentic-workflow. Neither hook may make, write or remove anything
# under it: mkdir, mktemp and unlink are stubs that record such a call and refuse it (every write in the hooks follows a mkdir).
ROOTW_BIN="$(mktemp -d)"
for tool in mkdir mktemp unlink; do
  cat > "$ROOTW_BIN/$tool" <<EOF
#!/usr/bin/env bash
for a in "\$@"; do case "\$a" in /.agentic-workflow*) printf '%s %s\n' "$tool" "\$a" >> "\$ROOTW_LOG"; exit 1 ;; esac; done
exec "$(type -P "$tool")" "\$@"
EOF
  chmod +x "$ROOTW_BIN/$tool"
done
# no_root_write <name> <hook> <stdin> [VAR=value ...]: exit 0, no output, no recorded call.
no_root_write() {
  local name="$1" hook="$2" input="$3"; shift 3
  local cur t rc
  cur="$(stage_current 1)"; t="$(mktemp -d)"
  printf '%s' "$input" > "$t/in"
  bounded "$t/1" "$t/in" env -u HOME -u AW_STATE_DIR ROOTW_LOG="$t/log" PATH="$ROOTW_BIN:$FAKE_BIN:$BASE_PATH" "$@" bash "$cur/$hook"
  rc="$(cat "$t/1.r")"
  if [ "$rc" != 0 ] || [ -s "$t/1.o" ] || [ -s "$t/1.e" ]; then
    echo "FAIL: $name — expected exit 0 and no output, got rc=$rc out=$(cat "$t/1.o") err=$(sed "s#$cur#<stage>#g" "$t/1.e")"; fail=1; return
  fi
  if [ -s "$t/log" ]; then
    echo "FAIL: $name — touched the root directory: $(paste -sd';' "$t/log")"; fail=1; return
  fi
  echo "PASS: $name (rc=$rc)"
}
# shellcheck disable=SC2086
no_root_write "meta-lane-gate: a prompt, no state directory: nothing under /" meta-lane-gate.sh "$META_LANE_PROMPT" $LANE AW_META_BIN="$FAKE_BIN/aw-meta"
# shellcheck disable=SC2086
no_root_write "meta-lane-gate: a stop with a reply, no state directory: nothing under /" meta-lane-gate.sh "$META_LANE_STOP" $LANE AW_META_BIN="$FAKE_BIN/aw-meta"
# shellcheck disable=SC2086
no_root_write "session-id-report: a reported id, no state directory: nothing under /" session-id-report.sh '{"hook_event_name":"SessionStart","session_id":"abc-123"}' $LANE
no_root_write "session-id-report: a nested agent, no state directory: nothing under /" session-id-report.sh '{"hook_event_name":"SessionStart","session_id":"abc-123"}' AW_META_TEAM=t1 AW_META_LANE=api
no_root_write "session-id-report: a Sindri launch, no state directory: nothing under /" session-id-report.sh '{"session_id":"abc-123"}' AW_SINDRI_LAUNCH=launch-9

# --- sindri-tasks.sh (UserPromptSubmit): logs nothing, so its baseline is itself ---
WANT_RC=0 run_case "sindri-tasks: unparsable stdin" sindri-tasks.sh "$SECRET {" "-"
WANT_RC=0 run_case "sindri-tasks: empty stdin" sindri-tasks.sh "" "-"
WANT_RC=0 run_case "sindri-tasks: no session id" sindri-tasks.sh '{"prompt":"hi"}' "-"

# --- Bash safety hooks (PreToolUse Bash) ---
NO_CAT="$(path_without cat)"
for h in block-destructive block-push-main detect-secrets; do
  run_case "$h: unparsable stdin" "$h.sh" "$SECRET rm -rf /" "$h input-unparsable"
  run_case "$h: empty stdin" "$h.sh" "" "$h empty-input"
  run_case "$h: Bash call without a command string" "$h.sh" '{"tool_name":"Bash","tool_input":{"cmd":"x"}}' "$h field-missing"
  run_case "$h: normal command logs nothing" "$h.sh" '{"tool_name":"Bash","tool_input":{"command":"ls"}}' "-"
  # These three run under set -e. On bash 3.2 an EXIT trap there turns a set -u
  # abort into exit 0, so they have no crash trap: a crash keeps its exit code
  # and is not counted (documented in .agents/rules/hooks-protocol.md).
  CASE_PATH="$NO_CAT" WANT_RC=127 run_case "$h: crash keeps its exit code (not counted)" "$h.sh" '{"tool_input":{"command":"ls"}}' "-"
  INJECT=': "$AW_NOPE_UNSET"' WANT_RC=1 run_case "$h: set -u abort keeps exit 1" "$h.sh" '{"tool_input":{"command":"ls"}}' "-"
done
# No fail-open hook has an EXIT trap: on bash 3.2 a trap turns a set -u abort
# under set -e into exit 0. A crash keeps its exit code and is not counted under Claude Code.
# The only trap is on TERM (host-term, tested below).
INJECT='exit 3' WANT_RC=3 run_case "send-gate: crash keeps its exit code (not counted)" send-gate.sh "$SEND" "-"
INJECT=': "${AW_NOPE_UNSET:?}"' WANT_RC=1 run_case "scope-gate: unbound abort keeps exit 1 (not counted)" scope-gate.sh "$AGENT" "-"

# Host timeout under Claude Code (measured on 2.1.333, #4621 item 15): the host sends TERM to the whole process
# GROUP of its `sh -c`, so a slow foreground command dies at once even under a TERM trap. A hook that logs
# `host-term` and re-raises TERM is therefore as fast as one with no trap and keeps its exit status. These rows
# send TERM to a hook running in its own group, with every foreground command slow (stub jq and judge, 4 s).
# The first rows measure the four trap/target combinations on a plain script and pin the finding.
GROUP_BIN="$(mktemp -d)"; REAL_JQ="$(PATH="$BASE_PATH" command -v jq)"
printf '#!/usr/bin/env bash\n: > "$TERM_MARK"\nsleep 4\nexec "%s" "$@"\n' "$REAL_JQ" > "$GROUP_BIN/jq"
printf '#!/usr/bin/env bash\n: > "$TERM_MARK"\ncat > /dev/null\nsleep 4\necho "{\\"decision\\":\\"send\\"}"\n' > "$GROUP_BIN/judge"
chmod +x "$GROUP_BIN/jq" "$GROUP_BIN/judge"
# term_run <script> <stdin text> <group|pid> — runs <script> in its own process group and sends TERM to the group or to
# the bash pid only, 0.5 s after the start and not before a slow command runs (the stub writes $TERM_MARK, waited for up
# to 10 s: on a loaded box 0.5 s can end before the hook has set its trap). Sets T_MS (TERM to exit, so a slow start
# isn't counted), T_RC, T_OUT (stdout bytes), T_ROWS (host-term rows logged), T_MARK (yes when a slow command ran before the
# TERM; no means the script was stuck somewhere else, so the sample proves nothing) and T_LEFT (files left in its TMPDIR).
now_ms() { perl -MTime::HiRes=time -e 'printf "%d", time*1000'; }
term_run() {
  local in st of p t1 t2 i=0; in="$(mktemp)"; printf '%s' "$2" > "$in"; st="$(mktemp -d)"; of="$(mktemp)"; mkdir "$st/tmp"
  perl -e 'setpgrp(0,0); exec @ARGV' env PATH="$GROUP_BIN:$BASE_PATH" AW_STATE_DIR="$st" LOGF="$st/m.log" TERM_MARK="$st/mark" TMPDIR="$st/tmp" bash "$1" < "$in" > "$of" 2>/dev/null &
  p=$!
  sleep 0.5
  while [ ! -e "$st/mark" ] && [ "$i" -lt 200 ] && kill -0 "$p" 2>/dev/null; do sleep 0.05; i=$((i + 1)); done
  T_MARK=no; [ ! -e "$st/mark" ] || T_MARK=yes
  i=0; t1="$(now_ms)"
  if [ "$3" = group ]; then kill -TERM -- "-$p" 2>/dev/null; else kill -TERM "$p" 2>/dev/null; fi
  while kill -0 "$p" 2>/dev/null; do
    [ "$i" -ge 200 ] && { kill -9 -- "-$p" 2>/dev/null; break; }
    sleep 0.05; i=$((i + 1))
  done
  { wait "$p"; } 2>/dev/null; T_RC=$?
  t2="$(now_ms)"
  T_MS=$((t2 - t1)); T_OUT="$(wc -c < "$of" | tr -d ' ')"
  T_ROWS="$(cat "$st/logs/failopen.log" "$st/m.log" 2>/dev/null | grep -c 'host-term\|^row$')"
  T_LEFT="$(find "$st/tmp" -mindepth 1 | wc -l | tr -d ' ')"
}
# term_pair <trapped script> <script with no trap> <stdin text> <exit code> — TERM to the group of each. Returns 0 when
# the trapped script has that exit code, no stdout and one host-term row, its baseline exits 143, and it ends at most
# 300 ms after the baseline does. One late scheduling slice on a loaded box can add more than 300 ms to one sample
# (#5371), so a miss on time alone measures BOTH again, up to TERM_TRIES times. A hook that really waits misses each
# time. A wrong exit code, stdout or row count returns 1 at once, and so does a script that never ran a slow command (P_WHY
# mark). Sets P_TRIES, P_WHY (mark|result|time) and P_SEEN.
TERM_RUN=term_run; TERM_TRIES=3
term_pair() {
  local ms rc out rows mark
  P_TRIES=0; P_WHY=""; P_SEEN=""
  while [ "$P_TRIES" -lt "$TERM_TRIES" ]; do
    P_TRIES=$((P_TRIES + 1))
    "$TERM_RUN" "$1" "$3" group; ms=$T_MS; rc=$T_RC; out=$T_OUT; rows=$T_ROWS; mark=$T_MARK
    "$TERM_RUN" "$2" "$3" group
    P_SEEN="${P_SEEN:+$P_SEEN; }$ms ms vs $T_MS ms, rc=$rc out=$out rows=$rows mark=$mark, baseline rc=$T_RC mark=$T_MARK"
    if [ "$mark$T_MARK" != yesyes ]; then P_WHY=mark; return 1; fi
    if [ "$rc" != "$4" ] || [ "$out" != 0 ] || [ "$rows" != 1 ] || [ "$T_RC" != 143 ]; then P_WHY=result; return 1; fi
    if [ "$ms" -le $((T_MS + 300)) ]; then P_WHY=""; return 0; fi
    P_WHY="time"
  done
  return 1
}
MEAS="$(mktemp -d)"
printf '#!/usr/bin/env bash\nout="$(judge < /dev/null)"\necho "$out"\n' > "$MEAS/notrap.sh"
printf '#!/usr/bin/env bash\ntrap '"'"'echo row >> "$LOGF"; trap - TERM; kill -TERM $$'"'"' TERM\nout="$(judge < /dev/null)"\necho "$out"\n' > "$MEAS/trap.sh"
if term_pair "$MEAS/trap.sh" "$MEAS/notrap.sh" "" 143; then
  echo "PASS: a log-and-re-raise TERM trap is as fast as no trap when the group gets TERM, one row, exit 143 (try $P_TRIES: $P_SEEN)"
else
  echo "FAIL: TERM trap under a group TERM — $P_WHY, try $P_TRIES: $P_SEEN"; fail=1
fi
# The trapped script must wait for the 4 s command, which began up to about 0.5 s before the TERM: 2500 ms from TERM to exit
# shows the wait. The one with no trap must not wait. Load can delay the TERM or the exit, so each limit gets the same 3 tries.
C_TRY=0; C_MS=0
while [ "$C_MS" -lt 2500 ] && [ "$C_TRY" -lt 3 ]; do C_TRY=$((C_TRY + 1)); term_run "$MEAS/trap.sh" "" pid; C_MS=$T_MS; C_ROWS=$T_ROWS; done
D_TRY=0; D_MS=2000
while [ "$D_MS" -ge 2000 ] && [ "$D_TRY" -lt 3 ]; do D_TRY=$((D_TRY + 1)); term_run "$MEAS/notrap.sh" "" pid; D_MS=$T_MS; done
if [ "$C_MS" -ge 2500 ] && [ "$C_ROWS" = 1 ] && [ "$D_MS" -lt 2000 ]; then
  echo "PASS: TERM to the bash pid alone still waits for the foreground command under a trap (${C_MS} ms; no trap ${D_MS} ms)"
else
  echo "FAIL: TERM to the pid alone — trap ${C_MS} ms rows=$C_ROWS (try $C_TRY), no trap ${D_MS} ms (try $D_TRY)"; fail=1
fi

# term_pair itself. First a real wait: the foreground command ignores TERM for 2.5 s, so the trap runs late (one try, to
# keep the suite short). Then canned samples "ms:rc:out:rows[:no]" (no = no slow command ran), trapped script and baseline in turn.
printf '#!/usr/bin/env bash\ntrap '"'"'echo row >> "$LOGF"; trap - TERM; kill -TERM $$'"'"' TERM\nout="$(trap "" TERM; : > "$TERM_MARK"; sleep 2.5)"\necho "$out"\n' > "$MEAS/waits.sh"
TERM_TRIES=1
if ! term_pair "$MEAS/waits.sh" "$MEAS/notrap.sh" "" 143 && [ "$P_WHY" = time ]; then
  echo "PASS: term_pair: a trap that waits for its foreground command misses on time ($P_SEEN)"
else
  echo "FAIL: term_pair: a trap that waits for its foreground command must miss on time — '$P_WHY': $P_SEEN"; fail=1
fi
TERM_TRIES=3
canned_run() { local s="${SAMPLES%% *}"; SAMPLES="${SAMPLES#* }"; IFS=: read -r T_MS T_RC T_OUT T_ROWS T_MARK <<< "$s"; T_MARK="${T_MARK:-yes}"; }
# pair_case <name> <want: ok|time|result|mark> <want tries> <samples>
pair_case() {
  local got=ok; SAMPLES="$4 "
  TERM_RUN=canned_run
  term_pair x y "" 143 || got="$P_WHY"
  TERM_RUN=term_run
  if [ "$got $P_TRIES" = "$2 $3" ]; then echo "PASS: term_pair: $1"; else
    echo "FAIL: term_pair: $1 — want $2 at try $3, got $got at try $P_TRIES: $P_SEEN"; fail=1
  fi
}
B=115:143:0:0
pair_case "one slow sample, then a normal one, passes" ok 2 "509:143:0:1 $B 139:143:0:1 $B"
pair_case "a slow sample on every try fails" time 3 "509:143:0:1 $B 509:143:0:1 $B 509:143:0:1 $B 139:143:0:1 $B"
pair_case "a wrong exit code fails at once" result 1 "139:0:0:1 $B 139:143:0:1 $B"
pair_case "stdout fails at once" result 1 "139:143:5:1 $B 139:143:0:1 $B"
pair_case "a missing row fails at once, on a slow sample too" result 1 "509:143:0:0 $B 139:143:0:1 $B"
pair_case "a hook that never ran a slow command fails at once" mark 1 "139:143:0:1:no $B 139:143:0:1 $B"
pair_case "a baseline that never ran a slow command fails at once" mark 1 "139:143:0:1 $B:no 139:143:0:1 $B"
pair_case "a wrong exit code on the second try fails there" result 2 "509:143:0:1 $B 139:0:0:1 $B 139:143:0:1 $B"

# These cases intercept jq, patch the shell trap and inspect Bash job state.
# Native process-group teardown is checked in native_failopen_checks above.
SHELL_FIXTURE=1
# The five hooks with a TERM trap: the real hook against the baseline copy (no trap), TERM to the group.
# done-gate's wrapper (absent from the old baseline copy) already exits 0 on TERM, so it must exit 0 and is not compared on status.
for pair in "send-gate.sh:$SEND" "scope-gate.sh:$AGENT" \
            "done-gate.sh:{\"session_id\":\"s1\",\"last_assistant_message\":\"Still working on the parser.\"}" \
            "external-write-guard.sh:{\"session_id\":\"s1\",\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"gh pr merge 1\"}}" \
            "outbox-flush.sh:{\"session_id\":\"s1\"}"; do
  h="${pair%%:*}"; payload="${pair#*:}"
  cur="$(stage_current 1)"; base="$(stage_baseline 1)"
  want_rc=143; [ "$h" = done-gate.sh ] && want_rc=0
  if term_pair "$cur/$h" "$base/$h" "$payload" "$want_rc"; then
    echo "PASS: $h: TERM to the group ends as fast as the baseline, no stdout, one host-term row (try $P_TRIES: $P_SEEN)"
  else
    echo "FAIL: $h: TERM to the group — $P_WHY, try $P_TRIES: $P_SEEN"; fail=1
  fi
done
# The hooks with a watchdog start the inner script and then need their TERM trap. A TERM right after that start must find the
# trap: the copy under test pauses 1 s there, and the TERM comes in that pause. The hook exits 0 and removes its temp dir.
term_early() { # <hook> <stdin> <host-term rows>
  local cur got
  cur="$(stage_current 1)"
  sed -i.bak '/^  _aw_child=\$!$/a\
sleep 1
' "$cur/$1.sh"
  if [ "$(grep -c '^sleep 1$' "$cur/$1.sh")" != 1 ]; then echo "FAIL: $1: no place for the pause after the start of the inner script"; fail=1; return; fi
  term_run "$cur/$1.sh" "$2" group
  got="rc=$T_RC out=$T_OUT rows=$T_ROWS left=$T_LEFT mark=$T_MARK"
  if [ "$got" = "rc=0 out=0 rows=$3 left=0 mark=yes" ]; then echo "PASS: $1: TERM right after the inner script starts finds the trap ($got)"; else
    echo "FAIL: $1: TERM right after the inner script starts — want rc=0 out=0 rows=$3 left=0 mark=yes, got $got"; fail=1
  fi
}
term_early done-gate '{"session_id":"s1","last_assistant_message":"Still working on the parser."}' 1
term_early prompt-sort '{"session_id":"s1","prompt":"hi"}' 0
term_early sindri-tasks '{"session_id":"s1"}' 0
# bash sets $! at the fork, and the wrapper copies it into _aw_child (or _aw_wd) one command later. A TERM between the two must
# still end what was forked. The copy under test waits there without end, and the TERM goes to the wrapper's pid only: a script
# forked a moment ago can miss the host's group TERM, so the wrapper has to kill it. `scripts` counts the hook's own bashes still
# running in its session up to 5 s after the hook ended. A watchdog's sleep is no bash and ends by itself.
HANG_BIN="$(mktemp -d)"
printf '#!/usr/bin/env bash\n: > "$TERM_MARK"\nexec sleep 60\n' > "$HANG_BIN/jq"; chmod +x "$HANG_BIN/jq"
hook_scripts() { ps -Aww -o pgid= -o pid= -o stat= -o args= | awk -v g="$1" -v f="$2" '$1 == g && $3 !~ /^Z/ && index($0, f) { n++ } END { print n + 0 }'; }
term_unset() { # <hook> <_aw_child|_aw_wd> <stdin> <host-term rows>
  local cur st p q i rc=hang n mark=no got
  cur="$(stage_current 1)"; st="$(mktemp -d)"; mkdir "$st/tmp"; printf '%s' "$3" > "$st/in"
  sed -i.bak '/^  '"$2"'=\$!$/i\
while :; do : > "$TERM_PAUSE"; sleep 0.05; done
' "$cur/$1.sh"
  if [ "$(grep -c '^while :; do : > "$TERM_PAUSE"' "$cur/$1.sh")" != 1 ]; then echo "FAIL: $1: no place for the pause before $2 is set"; fail=1; return; fi
  perl -MPOSIX=setsid -e 'setsid() > 0 or die; exec @ARGV' env PATH="$HANG_BIN:$BASE_PATH" AW_STATE_DIR="$st" TMPDIR="$st/tmp" TERM_MARK="$st/mark" TERM_PAUSE="$st/pause" \
    AW_DONE_GATE_BUDGET_MS=60000 AW_PROMPT_SORT_BUDGET_MS=60000 AW_SINDRI_TASKS_BUDGET_MS=60000 bash "$cur/$1.sh" < "$st/in" > "$st/out" 2> "$st/err" &
  p=$!
  i=0; while { [ ! -e "$st/mark" ] || [ ! -e "$st/pause" ]; } && [ "$i" -lt 400 ] && kill -0 "$p" 2>/dev/null; do sleep 0.05; i=$((i + 1)); done
  [ ! -e "$st/mark" ] || mark=yes
  kill -TERM "$p" 2>/dev/null
  i=0; while kill -0 "$p" 2>/dev/null && [ "$i" -lt 200 ]; do sleep 0.05; i=$((i + 1)); done
  if ! kill -0 "$p" 2>/dev/null; then { wait "$p"; } 2>/dev/null; rc=$?; fi
  i=0; while n="$(hook_scripts "$p" "$cur/$1.sh")"; [ "$n" != 0 ] && [ "$i" -lt 50 ]; do sleep 0.1; i=$((i + 1)); done
  for q in $(ps -A -o pgid= -o pid= | awk -v g="$p" '$1 == g { print $2 }'); do kill -9 "$q" 2>/dev/null; done
  { wait "$p"; } 2>/dev/null
  got="rc=$rc out=$(wc -c < "$st/out" | tr -d ' ') err=$(wc -c < "$st/err" | tr -d ' ') rows=$(cat "$st/logs/failopen.log" 2>/dev/null | grep -c host-term) left=$(find "$st/tmp" -mindepth 1 | wc -l | tr -d ' ') scripts=$n mark=$mark"
  if [ "$got" = "rc=0 out=0 err=0 rows=$4 left=0 scripts=0 mark=yes" ]; then echo "PASS: $1: TERM after the fork and before $2 is set leaves no script ($got)"; else
    echo "FAIL: $1: TERM after the fork and before $2 is set — want rc=0 out=0 err=0 rows=$4 left=0 scripts=0 mark=yes, got $got"; fail=1
  fi
}
for v in _aw_child _aw_wd; do
  term_unset done-gate "$v" '{"session_id":"s1","last_assistant_message":"Still working on the parser."}' 1
  term_unset prompt-sort "$v" '{"session_id":"s1","prompt":"hi"}' 0
  term_unset sindri-tasks "$v" '{"session_id":"s1"}' 0
done
# A group TERM can be lost twice: in the script forked a moment ago, and in the wrapper when bash 3.2 blocks in wait with its trap
# pending. The watchdog must outlive it and end the script on the budget. The row sends TERM to the watchdog and its sleep only.
term_watchdog() { # <hook> <stdin>
  local cur st p i=0 wd="" rc got
  cur="$(stage_current 1)"; st="$(mktemp -d)"; printf '%s' "$2" > "$st/in"
  perl -e 'setpgrp(0,0); exec @ARGV' env PATH="$HANG_BIN:$BASE_PATH" AW_STATE_DIR="$st" TERM_MARK="$st/mark" \
    AW_DONE_GATE_BUDGET_MS=4000 AW_PROMPT_SORT_BUDGET_MS=4000 AW_SINDRI_TASKS_BUDGET_MS=4000 bash "$cur/$1.sh" < "$st/in" > "$st/out" 2> "$st/err" &
  p=$!
  # The watchdog is the wrapper's child whose own child is the sleep of its budget.
  while [ -z "$wd" ] && [ "$i" -lt 400 ] && kill -0 "$p" 2>/dev/null; do
    sleep 0.05; i=$((i + 1))
    wd="$(ps -A -o pid= -o ppid= -o args= | awk -v w="$p" '$2 == w { c[$1] = 1 } $3 == "sleep" && $4 == "4.000" { s[$1] = $2 } END { for (q in s) if (s[q] in c) print s[q], q }')"
  done
  # shellcheck disable=SC2086
  [ -z "$wd" ] || kill -TERM $wd 2>/dev/null
  i=0; while kill -0 "$p" 2>/dev/null && [ "$i" -lt 400 ]; do sleep 0.05; i=$((i + 1)); done
  for i in $(ps -A -o pgid= -o pid= | awk -v g="$p" '$1 == g { print $2 }'); do kill -9 "$i" 2>/dev/null; done
  { wait "$p"; } 2>/dev/null; rc=$?
  got="rc=$rc out=$(cat "$st/out") err=$(cat "$st/err") log=$(jq -r .cause "$st/logs/failopen.log" 2>/dev/null) watchdog=$([ -n "$wd" ] && echo seen)"
  if [ "$got" = "rc=0 out= err= log=timeout watchdog=seen" ]; then echo "PASS: $1: a TERM does not end the watchdog, so the budget still ends the script"; else
    echo "FAIL: $1: a TERM to the watchdog — want rc=0 out= err= log=timeout watchdog=seen, got $got"; fail=1
  fi
}
term_watchdog done-gate '{"session_id":"s1","last_assistant_message":"Still working on the parser."}'
term_watchdog prompt-sort '{"session_id":"s1","prompt":"hi"}'
term_watchdog sindri-tasks '{"session_id":"s1"}'
# A TERM while the watchdog is inside its kill pass (#5432). The budget is spent: the watchdog has killed the script and sent STOP to
# the script's child, and has not yet sent that child its KILL. A wrapper that ends the watchdog there leaves the child stopped for
# good, because a stopped process acts on no signal but KILL and CONT. The row holds that gap open instead of hoping to hit it: the
# stub pgrep lets the watchdog's 1st call through (the script) and holds its 2nd (the script's child, whose pid it records) until
# $KP.go; the stub rm holds the wrapper 0.5 s at the removal of its temp dir, so the wrapper is still there to get the TERM. bash
# runs a trap only after its foreground command ends, and the stub rm ignores TERM, so for the group and the pid alike the trap runs
# after the rm: the temp dir and its .wd-fired are gone, and the wrapper knows from _aw_fired that the watchdog fired. These rows
# guard that variable; term_after_wait below guards the trap's own read of .wd-fired. Both stubs ignore TERM, as a stopped process
# does. The hook runs in its own session, for the reason given at term_in_gap.
KP_BIN="$(mktemp -d)"
cat > "$KP_BIN/pgrep" <<EOF2
#!/usr/bin/env bash
trap '' TERM
if mkdir "\$KP.1" 2> /dev/null; then :; elif mkdir "\$KP.2" 2> /dev/null; then
  echo "\$2" > "\$KP.held"
  i=0; while [ ! -e "\$KP.go" ] && [ "\$i" -lt 400 ]; do sleep 0.05; i=\$((i + 1)); done
fi
PATH="$BASE_PATH" exec pgrep "\$@"
EOF2
cat > "$KP_BIN/rm" <<EOF2
#!/usr/bin/env bash
trap '' TERM
case "\$1:\$2" in -rf:*/aw-hook.*) if mkdir "\$KP.rm" 2> /dev/null; then sleep 0.5; fi ;; esac
PATH="$BASE_PATH" exec rm "\$@"
EOF2
chmod +x "$KP_BIN/pgrep" "$KP_BIN/rm"
term_in_kill_pass() { # <hook> <stdin> <group|pid> <expected log>
  local cur st p got held="" left=none set_up=no i=0 q
  cur="$(stage_current 1)"; st="$(mktemp -d)"; mkdir "$st/tmp"; printf '%s' "$2" > "$st/in"
  perl -MPOSIX=setsid -e 'setsid(); exec @ARGV' env PATH="$KP_BIN:$HANG_BIN:$BASE_PATH" AW_STATE_DIR="$st" TMPDIR="$st/tmp" TERM_MARK="$st/mark" KP="$st/kp" \
    AW_DONE_GATE_BUDGET_MS=1500 AW_PROMPT_SORT_BUDGET_MS=1500 AW_SINDRI_TASKS_BUDGET_MS=1500 bash "$cur/$1.sh" < "$st/in" > "$st/out" 2> "$st/err" &
  p=$!
  while { [ ! -s "$st/kp.held" ] || [ ! -e "$st/kp.rm" ]; } && [ "$i" -lt 400 ] && kill -0 "$p" 2> /dev/null; do sleep 0.05; i=$((i + 1)); done
  held="$(cat "$st/kp.held" 2> /dev/null)"
  if [ -n "$held" ] && [ -e "$st/kp.rm" ] && [ "$(ps -o stat= -p "$held" 2> /dev/null | cut -c1)" = T ]; then set_up=yes; fi
  if [ "$3" = group ]; then kill -TERM -- "-$p" 2> /dev/null; else kill -TERM "$p" 2> /dev/null; fi
  i=0; while kill -0 "$p" 2> /dev/null && [ "$i" -lt 200 ]; do sleep 0.05; i=$((i + 1)); done
  kill -9 "$p" 2> /dev/null; { wait "$p"; } 2> /dev/null; got="rc=$?"
  # The hook is gone. Now the held pgrep answers, and a watchdog that is still there sends the KILL.
  : > "$st/kp.go"
  if [ -n "$held" ]; then
    for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20; do
      case "$(ps -o stat= -p "$held" 2> /dev/null | tr -d ' ')" in '' | Z*) break ;; esac; sleep 0.1
    done
    case "$(ps -o stat= -p "$held" 2> /dev/null | tr -d ' ')" in '' | Z*) ;; T*) left=stopped ;; *) left=running ;; esac
  fi
  for q in $(ps -A -o pgid= -o pid= | awk -v s="$p" '$1 == s { print $2 }'); do kill -9 "$q" 2> /dev/null; done
  got="$got set-up=$set_up out=$(cat "$st/out") err=$(cat "$st/err") left=$left log=$(jq -r '.hook + " " + .cause' "$st/logs/failopen.log" 2> /dev/null | paste -sd';' -)"
  if [ "$got" = "rc=0 set-up=yes out= err= left=none log=$4" ]; then echo "PASS: $1: TERM to the $3 while the watchdog is inside its kill pass leaves no stopped process"; else
    echo "FAIL: $1: TERM to the $3 while the watchdog is inside its kill pass — expected exit 0, no output, no process left and the log '$4'"; echo "  got: $got"; fail=1
  fi
}
for to in group pid; do
  term_in_kill_pass done-gate '{"session_id":"s1","last_assistant_message":"Still working on the parser."}' "$to" "done-gate timeout;done-gate host-term"
  term_in_kill_pass prompt-sort '{"session_id":"s1","prompt":"hi"}' "$to" "prompt-sort timeout"
  term_in_kill_pass sindri-tasks '{"session_id":"s1"}' "$to" "sindri-tasks timeout"
done
# The same gap, with the TERM one step earlier: the wrapper's wait has returned (the watchdog killed the script) and the wrapper has
# not yet read .wd-fired, so only the trap can learn that the watchdog fired. It sends the watchdog STOP, reads .wd-fired and, with
# the mark there, sends CONT and leaves the watchdog. The copy under test pauses right after the wait until $KP.pausego, and the
# TERM comes in that pause (the braces hold bash's "Terminated" notice for the pause's own sleep); `none` sends no TERM and lets the wrapper go on to its normal end. `notmp` gives the hook a TMPDIR that
# does not exist: the wrapper has no temp dir and no .wd-fired, and must leave the watchdog all the same.
KW_BIN="$(mktemp -d)"; cp "$KP_BIN/pgrep" "$KW_BIN/pgrep"
term_after_wait() { # <hook> <stdin> <group|pid|none> <tmp|notmp> <expected log>
  local cur st p got held="" left=none set_up=no i=0 q tmp
  cur="$(stage_current 1)"; st="$(mktemp -d)"; mkdir "$st/tmp"; printf '%s' "$2" > "$st/in"
  tmp="$st/tmp"; [ "$4" = tmp ] || tmp="$st/gone/x"
  sed -i.bak '/^  { wait "\$_aw_child"; } 2> \/dev\/null || _aw_rc=\$?$/a\
while [ ! -e "$KP.pausego" ]; do : > "$KP.paused"; { sleep 0.05; } 2> /dev/null; done
' "$cur/$1.sh"
  if [ "$(grep -c '^while \[ ! -e "$KP.pausego" \]' "$cur/$1.sh")" != 1 ]; then echo "FAIL: $1: no place for the pause after the wait for the script"; fail=1; return; fi
  perl -MPOSIX=setsid -e 'setsid(); exec @ARGV' env PATH="$KW_BIN:$HANG_BIN:$BASE_PATH" AW_STATE_DIR="$st" TMPDIR="$tmp" TERM_MARK="$st/mark" KP="$st/kp" \
    AW_DONE_GATE_BUDGET_MS=1500 AW_PROMPT_SORT_BUDGET_MS=1500 AW_SINDRI_TASKS_BUDGET_MS=1500 bash "$cur/$1.sh" < "$st/in" > "$st/out" 2> "$st/err" &
  p=$!
  while { [ ! -s "$st/kp.held" ] || [ ! -e "$st/kp.paused" ]; } && [ "$i" -lt 400 ] && kill -0 "$p" 2> /dev/null; do sleep 0.05; i=$((i + 1)); done
  held="$(cat "$st/kp.held" 2> /dev/null)"
  if [ -n "$held" ] && [ -e "$st/kp.paused" ] && [ "$(ps -o stat= -p "$held" 2> /dev/null | cut -c1)" = T ]; then set_up=yes; fi
  case "$3" in group) kill -TERM -- "-$p" 2> /dev/null ;; pid) kill -TERM "$p" 2> /dev/null ;; *) : > "$st/kp.pausego" ;; esac
  i=0; while kill -0 "$p" 2> /dev/null && [ "$i" -lt 200 ]; do sleep 0.05; i=$((i + 1)); done
  kill -9 "$p" 2> /dev/null; { wait "$p"; } 2> /dev/null; got="rc=$?"
  # The hook is gone. Now the held pgrep answers, and a watchdog that is still there sends the KILL.
  : > "$st/kp.go"; : > "$st/kp.pausego"
  if [ -n "$held" ]; then
    for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20; do
      case "$(ps -o stat= -p "$held" 2> /dev/null | tr -d ' ')" in '' | Z*) break ;; esac; sleep 0.1
    done
    case "$(ps -o stat= -p "$held" 2> /dev/null | tr -d ' ')" in '' | Z*) ;; T*) left=stopped ;; *) left=running ;; esac
  fi
  for q in $(ps -A -o pgid= -o pid= | awk -v s="$p" '$1 == s { print $2 }'); do kill -9 "$q" 2> /dev/null; done
  got="$got set-up=$set_up out=$(cat "$st/out") err=$(cat "$st/err") left=$left tmp=$(find "$st/tmp" -mindepth 1 | wc -l | tr -d ' ') log=$(jq -r '.hook + " " + .cause' "$st/logs/failopen.log" 2> /dev/null | paste -sd';' -)"
  if [ "$got" = "rc=0 set-up=yes out= err= left=none tmp=0 log=$5" ]; then echo "PASS: $1: $3 TERM after the wait and before the wrapper read .wd-fired ($4) leaves no stopped process"; else
    echo "FAIL: $1: $3 TERM after the wait and before the wrapper read .wd-fired ($4) — expected exit 0, no output, no process left and the log '$5'"; echo "  got: $got"; fail=1
  fi
}
for to in group:tmp pid:tmp group:notmp none:notmp; do
  ht=";done-gate host-term"; [ "${to%%:*}" != none ] || ht=""
  term_after_wait done-gate '{"session_id":"s1","last_assistant_message":"Still working on the parser."}' "${to%%:*}" "${to#*:}" "done-gate timeout$ht"
  term_after_wait prompt-sort '{"session_id":"s1","prompt":"hi"}' "${to%%:*}" "${to#*:}" "prompt-sort timeout"
  term_after_wait sindri-tasks '{"session_id":"s1"}' "${to%%:*}" "${to#*:}" "sindri-tasks timeout"
done
# With no temp dir the trap leaves a watchdog that has not fired too. That watchdog must end at its budget without a `timeout` row
# and without a kill: the script it watched is gone. The TERM comes while the script runs, long before the budget.
term_no_tmp_unfired() { # <hook> <stdin> <expected log>
  local cur st p i=0 got n
  cur="$(stage_current 1)"; st="$(mktemp -d)"; printf '%s' "$2" > "$st/in"
  perl -MPOSIX=setsid -e 'setsid(); exec @ARGV' env PATH="$HANG_BIN:$BASE_PATH" AW_STATE_DIR="$st" TMPDIR="$st/gone/x" TERM_MARK="$st/mark" \
    AW_DONE_GATE_BUDGET_MS=1500 AW_PROMPT_SORT_BUDGET_MS=1500 AW_SINDRI_TASKS_BUDGET_MS=1500 bash "$cur/$1.sh" < "$st/in" > "$st/out" 2> "$st/err" &
  p=$!
  while [ ! -e "$st/mark" ] && [ "$i" -lt 400 ] && kill -0 "$p" 2> /dev/null; do sleep 0.05; i=$((i + 1)); done
  kill -TERM -- "-$p" 2> /dev/null
  i=0; while kill -0 "$p" 2> /dev/null && [ "$i" -lt 200 ]; do sleep 0.05; i=$((i + 1)); done
  kill -9 "$p" 2> /dev/null; { wait "$p"; } 2> /dev/null; got="rc=$?"
  # Past the 1.5 s budget: the watchdog is gone, with its sleep.
  i=0; while n="$(ps -A -o pgid= -o stat= | awk -v g="$p" '$1 == g && $2 !~ /^Z/ { n++ } END { print n + 0 }')"; [ "$n" != 0 ] && [ "$i" -lt 40 ]; do sleep 0.1; i=$((i + 1)); done
  for i in $(ps -A -o pgid= -o pid= | awk -v g="$p" '$1 == g { print $2 }'); do kill -9 "$i" 2> /dev/null; done
  got="$got mark=$([ -e "$st/mark" ] && echo yes || echo no) out=$(cat "$st/out") err=$(cat "$st/err") left=$n log=$(jq -r '.hook + " " + .cause' "$st/logs/failopen.log" 2> /dev/null | paste -sd';' -)"
  if [ "$got" = "rc=0 mark=yes out= err= left=0 log=$3" ]; then echo "PASS: $1: with no temp dir a TERM before the budget leaves a watchdog that ends without a timeout row"; else
    echo "FAIL: $1: with no temp dir a TERM before the budget — expected exit 0, no output, no process left and the log '$3'"; echo "  got: $got"; fail=1
  fi
}
term_no_tmp_unfired done-gate '{"session_id":"s1","last_assistant_message":"Still working on the parser."}' "done-gate host-term"
term_no_tmp_unfired prompt-sort '{"session_id":"s1","prompt":"hi"}' ""
term_no_tmp_unfired sindri-tasks '{"session_id":"s1"}' ""
# The wrapper makes its temp dir after its trap is set. A group TERM that ends that mkdir must not put bash's "Terminated" notice on
# stderr. The stub hangs on the wrapper's mkdir only (it has -m); failopen's own mkdir runs.
MKDIR_BIN="$(mktemp -d)"
printf '#!/usr/bin/env bash\n[ "$1" != -m ] || { : > "$TERM_MARK"; exec sleep 60; }\nPATH="%s" exec mkdir "$@"\n' "$BASE_PATH" > "$MKDIR_BIN/mkdir"; chmod +x "$MKDIR_BIN/mkdir"
term_mkdir() { # <hook> <host-term rows>
  local cur st p i=0 rc got mark=no
  cur="$(stage_current 1)"; st="$(mktemp -d)"
  perl -e 'setpgrp(0,0); exec @ARGV' env PATH="$MKDIR_BIN:$BASE_PATH" AW_STATE_DIR="$st" TERM_MARK="$st/mark" bash "$cur/$1.sh" < /dev/null > "$st/out" 2> "$st/err" &
  p=$!
  while [ ! -e "$st/mark" ] && [ "$i" -lt 400 ] && kill -0 "$p" 2>/dev/null; do sleep 0.05; i=$((i + 1)); done
  [ ! -e "$st/mark" ] || mark=yes
  kill -TERM -- "-$p" 2>/dev/null
  i=0; while kill -0 "$p" 2>/dev/null && [ "$i" -lt 200 ]; do sleep 0.05; i=$((i + 1)); done
  kill -9 "$p" 2>/dev/null; { wait "$p"; } 2>/dev/null; rc=$?
  got="rc=$rc out=$(cat "$st/out") err=$(cat "$st/err") rows=$(cat "$st/logs/failopen.log" 2>/dev/null | grep -c host-term) mark=$mark"
  if [ "$got" = "rc=0 out= err= rows=$2 mark=yes" ]; then echo "PASS: $1: a group TERM during the wrapper's mkdir prints nothing"; else
    echo "FAIL: $1: a group TERM during the wrapper's mkdir — want rc=0 out= err= rows=$2 mark=yes, got $got"; fail=1
  fi
}
term_mkdir done-gate 1; term_mkdir prompt-sort 0; term_mkdir sindri-tasks 0
# bash 5.2 runs a trap inside its parser when the signal lands as it reads a $(...) to expand it: the trap's text then ends in
# "unexpected EOF" and the TERM is lost. A signal can't be aimed at that moment without a debugger, so this row reads the wrapper
# from its trap to its closing fi (scripts/worktree-kept.sh has the same rule).
for h in done-gate prompt-sort sindri-tasks; do
  got="$(awk '/^  trap / { on = 1; seen = 1 } /^fi$/ { on = 0 } on && !/^ *#/ && (/\$\([^(]/ || /[<>]\(/ || /`/) { printf "line %d ", NR } END { if (!seen) print "no trap" }' "${AW_NATIVE_SOURCE_HOOKS:-$HOOKS}/$h.sh")"
  if [ -z "$got" ]; then echo "PASS: $h: no command substitution in the wrapper once its TERM trap is set"; else
    echo "FAIL: $h: a command substitution in the wrapper after its TERM trap, where bash 5.2 can lose the TERM: $got"; fail=1
  fi
done
SHELL_FIXTURE=0
run_case "block-destructive: deny logs nothing" block-destructive.sh '{"tool_input":{"command":"rm -rf /tmp/x"}}' "-"

# --- The logger can never change a decision, even when it can't run ---
# Every fail-open hook and both adapters, on an unreadable payload and on a
# payload that reaches its judge/state failure path, with HOME unset, with
# date missing, and with logs/failopen.log replaced by a FIFO.
NO_DATE="$(path_without date judge)"
OUTBOX2="$(mktemp -d)"; printf 'not json\n' > "$OUTBOX2/s1.jsonl"
CLAIM2="$(mktemp)"; echo '{"type":"assistant","message":{"content":[{"type":"text","text":"All done."}]}}' > "$CLAIM2"
hostile() {
  local label="$1" hook="$2" input="$3"; shift 3
  # NO_HOME_RC: the exit code the HOME-unset row must have (unset = only the comparison with the baseline copy).
  NO_HOME=1 WANT_RC="${NO_HOME_RC:-}" run_case "$label, HOME unset" "$hook" "$input" "?" "$@"
  CASE_PATH="$FAKE_BIN:$NO_DATE" run_case "$label, date missing" "$hook" "$input" "?" "$@"
  FIFO_LOG=1 run_case "$label, log is a FIFO" "$hook" "$input" "?" "$@"
}
for h in send-gate scope-gate external-write-guard done-gate outbox-flush block-destructive block-push-main detect-secrets; do
  hostile "$h: unreadable payload" "$h.sh" "$SECRET"
done
hostile "send-gate: judge fails" send-gate.sh "$SEND" JUDGE_MODE=exit1
hostile "scope-gate: judge fails" scope-gate.sh "$AGENT" JUDGE_MODE=exit1
hostile "external-write-guard: matched write, no session" external-write-guard.sh '{"tool_name":"Bash","tool_input":{"command":"gh pr merge 1"}}'
hostile "done-gate: brief judge fails, then RF-2 denies" done-gate.sh "{\"session_id\":\"s1\",\"transcript_path\":\"$CLAIM2\"}" JUDGE_MODE=exit1
hostile "meta-stop-gate: unreadable payload" meta-stop-gate.sh "$SECRET" AW_META_BIN="$FAKE_BIN/aw-meta"
hostile "meta-stop-gate: aw-meta errors" meta-stop-gate.sh "$META_STOP" AW_META_BIN="$FAKE_BIN/aw-meta" META_MODE=2
hostile "meta-outbox: aw-meta errors" meta-outbox.sh "$META_SEND" AW_META_BIN="$FAKE_BIN/aw-meta" META_MODE=2
# shellcheck disable=SC2086
hostile "meta-board-line: aw-meta errors" meta-board-line.sh "$META_LANE_PROMPT" $LANE AW_META_BIN="$FAKE_BIN/aw-meta" META_MODE=2
# meta-lane-gate and session-id-report with HOME and AW_STATE_DIR unset (#4627): no state directory, so they exit 0.
# shellcheck disable=SC2086
NO_HOME_RC=0 hostile "meta-lane-gate: aw-meta errors at stop" meta-lane-gate.sh "$META_LANE_STOP" $LANE AW_META_BIN="$FAKE_BIN/aw-meta" META_MODE=2
# shellcheck disable=SC2086
NO_HOME_RC=0 hostile "meta-lane-gate: unreadable payload" meta-lane-gate.sh "$SECRET" $LANE AW_META_BIN="$FAKE_BIN/aw-meta"
# shellcheck disable=SC2086
NO_HOME_RC=0 hostile "session-id-report: unreadable payload" session-id-report.sh "$SECRET" $LANE
# shellcheck disable=SC2086
NO_HOME_RC=0 hostile "session-id-report: a reported id" session-id-report.sh '{"session_id":"abc-123"}' $LANE
hostile "outbox-flush: outbox unreadable" outbox-flush.sh '{"session_id":"s1","teammate_name":"t"}' AW_OUTBOX_DIR="$OUTBOX2"
for h in block-destructive block-push-main detect-secrets; do
  hostile "$h: Bash call without a command" "$h.sh" '{"tool_name":"Bash","tool_input":{"cmd":"x"}}'
done
for p in codex cursor; do
  HOOK_ARGS="block-destructive.sh" hostile "$p adapter: garbage host payload" "adapters/$p.sh" "$SECRET {"
  HOOK_ARGS="/nonexistent/hook.sh" hostile "$p adapter: hook script missing" "adapters/$p.sh" '{"hook_event_name":"PreToolUse","tool_name":"Bash","tool_input":{"command":"ls"}}'
done

# --- Provider adapters ---
EXIT3="$(mktemp -d)/exit3.sh"; printf '#!/usr/bin/env bash\nexit 3\n' > "$EXIT3"
PRE='{"hook_event_name":"PreToolUse","tool_name":"Bash","tool_input":{"command":"ls"}}'
PRE_DENY='{"hook_event_name":"PreToolUse","session_id":"sess-fo1","tool_name":"Bash","tool_input":{"command":"git reset --hard '"$SECRET"'"}}'
for p in codex cursor; do
  HOOK_ARGS="/nonexistent/hook.sh" run_case "$p adapter: hook script missing" "adapters/$p.sh" "$PRE" "$p-adapter hook-script-missing"
  HOOK_ARGS="$EXIT3" run_case "$p adapter: hook exits 3" "adapters/$p.sh" "$PRE" "$p-adapter hook-exit-3"
  run_case "$p adapter: no hook script argument" "adapters/$p.sh" "$PRE" "$p-adapter args-invalid"
  HOOK_ARGS="block-destructive.sh" run_case "$p adapter: unparsable host payload" "adapters/$p.sh" "$SECRET {" "$p-adapter input-unparsable"
  HOOK_ARGS="block-destructive.sh" run_case "$p adapter: empty host payload" "adapters/$p.sh" "" "$p-adapter empty-input"
  HOOK_ARGS="block-destructive.sh" run_case "$p adapter: allowing hook logs nothing" "adapters/$p.sh" "$PRE" "-"
  # With the hook cost writer installed (issue 4256) the adapters stay identical to the baseline and add one record per call.
  COSTLIB=1 WANT_COSTS=1 HOOK_ARGS="block-destructive.sh" run_case "$p adapter + cost record: allow unchanged" "adapters/$p.sh" "$PRE" "-"
  COSTLIB=1 WANT_COSTS=1 HOOK_ARGS="block-destructive.sh" run_case "$p adapter + cost record: deny unchanged" "adapters/$p.sh" "$PRE_DENY" "-"
  COSTLIB=1 WANT_COSTS=1 HOOK_ARGS="$EXIT3" run_case "$p adapter + cost record: hook exits 3 unchanged" "adapters/$p.sh" "$PRE" "$p-adapter hook-exit-3"
  COSTLIB=1 WANT_COSTS=0 HOOK_ARGS="/nonexistent/hook.sh" run_case "$p adapter + cost record: missing script records nothing" "adapters/$p.sh" "$PRE" "$p-adapter hook-script-missing"
  COSTLIB=1 WANT_COSTS=0 NO_HOME=1 HOOK_ARGS="block-destructive.sh" run_case "$p adapter + cost record: HOME unset records nothing" "adapters/$p.sh" "$PRE" "-"
done
# One bad host payload is one event: the hook behind the adapter doesn't add field-missing.
HOOK_ARGS="--event beforeShellExecution block-destructive.sh" run_case "cursor adapter: garbage shell payload counts once" adapters/cursor.sh "$SECRET" "cursor-adapter input-unparsable"
HOOK_ARGS="--event beforeShellExecution block-destructive.sh" run_case "cursor adapter: empty shell payload counts once" adapters/cursor.sh "" "cursor-adapter empty-input"
HOOK_ARGS="block-destructive.sh" CASE_PATH="$JQ_FAIL_BIN:$FAKE_BIN:$BASE_PATH" run_case "codex adapter: payload normalization fails" \
  adapters/codex.sh "$PRE" "codex-adapter payload-unparsable" FAIL_JQ_ON='.prompt_id = (.prompt_id'
HOOK_ARGS="block-destructive.sh" CASE_PATH="$JQ_FAIL_BIN:$FAKE_BIN:$BASE_PATH" run_case "cursor adapter: payload normalization fails" \
  adapters/cursor.sh '{"hook_event_name":"preToolUse","tool_name":"Shell","tool_input":{"command":"ls"}}' "cursor-adapter payload-unparsable" FAIL_JQ_ON='def jsonish'
HOOK_ARGS="block-destructive.sh" CASE_PATH="$JQ_FAIL_BIN:$FAKE_BIN:$BASE_PATH" run_case "cursor adapter: result rendering fails" \
  adapters/cursor.sh '{"hook_event_name":"preToolUse","tool_name":"Shell","tool_input":{"command":"ls"}}' "cursor-adapter result-unparsable" FAIL_JQ_ON='--argjson rc'

exit $fail
