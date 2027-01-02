#!/usr/bin/env bash
# Tests for config/hooks/meta-stop-gate.sh and meta-outbox.sh (Claude Code), and for the non-Claude lane hooks
# meta-lane-gate.sh and session-id-report.sh (directly and through the Codex and Cursor adapters), against a stub aw-meta.
# Run: bash config/hooks/tests/meta-hooks.test.sh
# Needs jq, git and a ps with -p (procps). Without `ps -p` (busybox, so the plain bash:3.2 image) the rows that need it are skipped
# and counted. To run every row there: apk add jq git procps.
set -uo pipefail
# BSD paste (macOS) needs a file operand: with none it prints "usage: paste ..." and exits 1. This function makes the Linux run
# behave the same, so a bare `paste -sd' '` goes red here too (#5193; the same function as config/lib/tests/problem-feed.test.sh).
# Options: -s, -d X (two words), -dX, combined -sd X, and -- ends them. A lone - is a file operand (stdin).
paste() {
  local a rest
  local args=("$@") i=0 n=$#
  while [ "$i" -lt "$n" ]; do
    a="${args[$i]}"
    case "$a" in
      --) i=$((i + 1)); break ;;
      -) break ;;
      -*)
        # A cluster like -sd: a "d" ends the cluster's flags; text after it is the delimiter, none means the next word is.
        rest="${a#-}"; rest="${rest%%d*}"
        if [ "$rest" != "${a#-}" ] && [ "${a#-"$rest"d}" = "" ]; then i=$((i + 1)); fi ;;
      *) break ;;
    esac
    i=$((i + 1))
  done
  if [ "$i" -lt "$n" ]; then command paste "$@"; return; fi
  echo "usage: paste [-s] [-d delimiters] file ..." >&2; return 1
}
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOKS="$(cd "$DIR/.." && pwd)"
fail=0 passed=0 skipped=0 failed=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; passed=$((passed + 1)); else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; failed=$((failed + 1))
  fi
}
skip() { echo "skip - $1"; skipped=$((skipped + 1)); }
# check_ps: a row that passes only when the hook can walk its ancestors with `ps -p`. Asked once, here, of the ps the hooks will use:
# where it works every such row runs, so a skip can't hide a failure there (#5337).
PS_P=1; ps -p $$ > /dev/null 2>&1 || PS_P=0
[ "$PS_P" = 1 ] || echo "# needs procps: this box's ps has no -p, so the hooks can't find their parent process; the rows that need it are skipped"
check_ps() { if [ "$PS_P" = 1 ]; then check "$@"; else skip "$1 (needs procps)"; fi; }
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
for v in $(compgen -e | grep '^AW_META_'); do unset "$v"; done   # the caller may be a meta session: its team config, bin and claude must not reach the stubs
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$WORK/state"
unset AW_JUDGE_CHILD AW_SINDRI_HOME CLAUDE_LOCAL_BIN   # a caller's Sindri home must not receive the session-id-report cases' launch files
export BOARDCALLS="$WORK/boardcalls" CALLS="$WORK/calls" STDIN_SEEN="$WORK/stdin" HOOKLOG="$WORK/hooklog"
STUB="$WORK/aw-meta"
cat > "$STUB" <<'EOF'
#!/usr/bin/env bash
# board-line has its own log and output (STUB_BOARD), so the lane-inbox rows below stay about lane-inbox
if [ "$1" = board-line ]; then
  echo "board-line|${AW_META_HOOK:-}" >> "$BOARDCALLS"
  [ -n "${STUB_BOARD:-}" ] && echo "$STUB_BOARD"
  [ -n "${STUB_BOARD_FILE:-}" ] && cat "$STUB_BOARD_FILE"
  exit "${STUB_BOARD_RC:-0}"
fi
echo "$*" >> "$CALLS"
echo "$1|${AW_META_HOOK:-}" >> "$HOOKLOG"   # the command and the hook event the caller named (none: a hand-typed run)
if [ "$1" = outbox-record ] || [ "$1" = lane-reply ]; then cat > "$STDIN_SEEN"; fi
# problem-sync as the real one behaves: with --json it prints one object when it ran. STUB_SYNC_SILENT=1 = the team gate let it
# through without a sync (exit 0, nothing printed); STUB_SYNC_RC = its own exit code; STUB_SYNC_SLEEP = it hangs that many seconds.
SYNC_JSON='{"opened":0,"changed":0,"escalated":0,"resolved":0,"overridden":0}'
if [ "$1" = problem-sync ]; then
  # Native teardown walks the process tree without pgrep. Hold the sync
  # stopped so group TERM must still kill it and return promptly.
  if [ -n "${STUB_STOP_FILE:-}" ]; then
    echo "$$" > "$STUB_STOP_FILE"
    kill -STOP "$$"
    exit 3
  fi
  # STUB_SYNC_CHILD=<file>: it hangs waiting on a child of its own, whose pid goes into the file.
  if [ -n "${STUB_SYNC_CHILD:-}" ]; then sleep 30 & echo "$!" > "$STUB_SYNC_CHILD"; wait; fi
  [ -z "${STUB_SYNC_SLEEP:-}" ] || exec sleep "$STUB_SYNC_SLEEP"
  case " $* " in *" --json "*) [ -n "${STUB_SYNC_SILENT:-}" ] || echo "${STUB_SYNC_OUT:-$SYNC_JSON}" ;; esac
  exit "${STUB_SYNC_RC:-${STUB_RC:-0}}"
fi
# inbox as the real one behaves (#2498): STUB_INBOX_EMPTY=1 = nothing open, STUB_INBOX_BODY = one open message. Plain `inbox` always
# prints (the empty line "nothing in the inbox", or the body); `inbox --once` prints a body only the first time (STUB_ONCE_FILE) and
# nothing when the inbox is empty.
if [ "$1" = inbox ] && { [ -n "${STUB_INBOX_EMPTY:-}" ] || [ -n "${STUB_INBOX_BODY:-}" ]; }; then
  if [ "$2" = --once ]; then
    if [ -n "${STUB_INBOX_BODY:-}" ] && ! grep -qxF "$STUB_INBOX_BODY" "$STUB_ONCE_FILE" 2> /dev/null; then
      echo "$STUB_INBOX_BODY" | tee -a "$STUB_ONCE_FILE"
    fi
  elif [ -n "${STUB_INBOX_BODY:-}" ]; then echo "$STUB_INBOX_BODY"; else echo "nothing in the inbox"; fi
  exit 0
fi
[ -n "${STUB_OUT:-}" ] && echo "$STUB_OUT"
# STUB_OUT_FILE: output too big for an env var (one env string past 128 KiB fails exec, #4308)
[ -n "${STUB_OUT_FILE:-}" ] && cat "$STUB_OUT_FILE"
# lane-reply answers STUB_REPLY_RC when set (a lane that records its reply and is still blocked), else STUB_RC like every command
if [ "$1" = lane-reply ]; then exit "${STUB_REPLY_RC:-${STUB_RC:-0}}"; fi
exit "${STUB_RC:-0}"
EOF
chmod +x "$STUB"
export AW_META_BIN="$STUB"
# The payload comes from a file, not a pipe: a hook that exits before reading stdin (aw-meta not installed, a judge child) would
# otherwise make printf die of SIGPIPE and the pipeline report 141 whenever the hook is faster than printf.
stop() { printf '%s' "$1" > "$WORK/in"; bash "$HOOKS/meta-stop-gate.sh" 2> "$WORK/err" < "$WORK/in"; }
P='{"session_id":"s-1","transcript_path":"/t/s-1.jsonl","stop_hook_active":false}'

: > "$CALLS"
stop "$P"; RC=$?
check "nothing owed: exit 0" "$RC" "0"
check "nothing owed: calls stop-check with session and transcript" "$(cat "$CALLS")" "stop-check --session s-1 --transcript /t/s-1.jsonl"

: > "$CALLS"
STUB_RC=1 STUB_OUT="OWED reply to sindri-api: docs check" stop "$P"; RC=$?
check "obligation open: blocks with exit 2" "$RC" "2"
check "obligation open: the list goes to stderr" "$(cat "$WORK/err")" "OWED reply to sindri-api: docs check"

: > "$CALLS"
STUB_RC=1 stop '{"session_id":"s-1","transcript_path":"/t/x","stop_hook_active":true}'; RC=$?
check "hook active: still asks, with --hook-active" "$(cat "$CALLS")" "stop-check --session s-1 --transcript /t/x --hook-active"
check "hook active: aw-meta decides (blocks)" "$RC" "2"

OUT="$(STUB_OUT="aw-meta: stop allowed after 3 identical blocks; still open: reply" stop "$P")"; RC=$?
check "loop guard let it through: exit 0, the warning shown as a systemMessage" "$RC:$(jq -r .systemMessage <<< "$OUT")" "0:aw-meta: stop allowed after 3 identical blocks; still open: reply"
OUT="$(stop "$P")"
check "nothing owed: prints nothing" "$OUT" ""

# Retry guard: problem-sync runs only for a session that has a state file, before stop-check, and never changes the stop's outcome.
RG="$AW_STATE_DIR/retry-guard"; mkdir -p "$RG"
printf '{"version":1}' > "$RG/s-1.json"
: > "$CALLS"
stop "$P"; RC=$?
check "retry guard file: problem-sync runs with the session, then stop-check" "$RC:$(paste -sd'|' "$CALLS")" "0:problem-sync --session s-1|stop-check --session s-1 --transcript /t/s-1.jsonl"
: > "$CALLS"
STUB_RC=1 STUB_OUT="OWED reply to sindri-api: docs check" stop "$P"; RC=$?
check "retry guard file, problem-sync failing: the stop is still decided by stop-check alone" "$RC:$(cat "$WORK/err")" "2:OWED reply to sindri-api: docs check"
# A guard file that went away (the guard removed it, or the 24 h sweep did): the marker the last sync left makes the next Stop sync once
# more, so aw-meta resolves what it remembered. A failed sync keeps the marker for the Stop after it.
check "retry guard file synced: the marker is left beside it" "$([ -f "$RG/s-1.synced" ] && echo yes || echo no)" "yes"
rm -f "$RG/s-1.json"
: > "$CALLS"
STUB_RC=1 stop "$P"
check "guard file gone, problem-sync failing: it was called and the marker stays" "$(sed -n 1p "$CALLS"):$([ -f "$RG/s-1.synced" ] && echo kept || echo gone)" "problem-sync --session s-1 --json:kept"
: > "$CALLS"
stop "$P"; RC=$?
check "guard file gone: problem-sync runs once more (with --json, so the hook sees that it ran), then stop-check" "$RC:$(paste -sd'|' "$CALLS")" "0:problem-sync --session s-1 --json|stop-check --session s-1 --transcript /t/s-1.jsonl"
check "guard file gone: the marker is removed after the sync" "$([ -e "$RG/s-1.synced" ] && echo kept || echo gone)" "gone"
: > "$CALLS"
stop "$P"
check "no retry guard file and no marker: problem-sync is not called" "$(cat "$CALLS")" "stop-check --session s-1 --transcript /t/s-1.jsonl"
printf '{"version":1}' > "$RG/.hid.json"
: > "$CALLS"
stop '{"session_id":".hid","transcript_path":"/t/h.jsonl","stop_hook_active":false}'
check "a session id that is not a plain id: problem-sync is not called" "$(cat "$CALLS")" "stop-check --session .hid --transcript /t/h.jsonl"
check "a session id that is not a plain id: no marker is left" "$([ -e "$RG/.hid.synced" ] && echo left || echo none)" "none"
# The marker cannot be written (the folder is read-only): the sync still runs and the stop is still decided by stop-check.
printf '{"version":1}' > "$RG/s-1.json"
chmod 500 "$RG"
: > "$CALLS"
stop "$P"; RC=$?
chmod 700 "$RG"
check "marker not writable: problem-sync and stop-check still run, exit 0" "$RC:$(paste -sd'|' "$CALLS")" "0:problem-sync --session s-1|stop-check --session s-1 --transcript /t/s-1.jsonl"
rm -f "$RG/s-1.json" "$RG/s-1.synced"
# Issue 4664: a session with only a problem feed file (no retry-guard file) syncs too; the marker works the same.
PF="$AW_STATE_DIR/problem-feed/context-guard"; mkdir -p "$PF"
printf '{"version":1}' > "$PF/s-1.json"
: > "$CALLS"
stop "$P"; RC=$?
check "feed file only: problem-sync runs with the session, then stop-check" "$RC:$(paste -sd'|' "$CALLS")" "0:problem-sync --session s-1|stop-check --session s-1 --transcript /t/s-1.jsonl"
check "feed file only: the marker is left" "$([ -f "$RG/s-1.synced" ] && echo yes || echo no)" "yes"
rm -f "$PF/s-1.json"
: > "$CALLS"
stop "$P"
check "feed file gone: problem-sync runs once more with --json, then stop-check" "$(paste -sd'|' "$CALLS")" "problem-sync --session s-1 --json|stop-check --session s-1 --transcript /t/s-1.jsonl"
check "feed file gone: the marker is removed after the sync" "$([ -e "$RG/s-1.synced" ] && echo kept || echo gone)" "gone"
printf '{"version":1}' > "$PF/.hid.json"
: > "$CALLS"
stop '{"session_id":".hid","transcript_path":"/t/h.jsonl","stop_hook_active":false}'
check "feed file under a session id that is not a plain id: problem-sync is not called" "$(cat "$CALLS")" "stop-check --session .hid --transcript /t/h.jsonl"
rm -f "$PF/.hid.json"
# Issue 4664. The marker goes only after a sync that ran and passed; a resolving sync that keeps failing is tried
# PROBLEM_SYNC_MAX_TRIES (5) times, the count kept in the marker; every sync runs under a time budget, with or without `timeout`.
FLOG="$AW_STATE_DIR/logs/failopen.log"
SC="stop-check --session s-1 --transcript /t/s-1.jsonl"
causes() { sed -n 's/.*"hook":"meta-stop-gate","cause":"\([^"]*\)".*/\1/p' "$FLOG" 2> /dev/null | paste -sd' ' -; }
syncs() { grep -c '^problem-sync' "$CALLS"; }
marker() { if [ -e "$RG/s-1.synced" ]; then echo "kept:$(cat "$RG/s-1.synced")"; else echo gone; fi; }
: > "$RG/s-1.synced"; : > "$CALLS"; rm -f "$FLOG"
STUB_SYNC_SILENT=1 stop "$P"; RC=$?
check "guard file gone, aw-meta exits 0 without a sync (the team can't be told): the marker stays, one fail-open line" "$RC:$(marker):$(causes)" "0:kept:1:problem-sync-not-run"
: > "$RG/s-1.synced"; : > "$CALLS"; rm -f "$FLOG"
for _ in 1 2 3 4 5 6 7; do STUB_SYNC_RC=1 stop "$P"; done
check "a resolving sync that keeps failing: tried 5 times, then never again for that session; stop-check runs at every Stop" "$(syncs):$(grep -c '^stop-check' "$CALLS")" "5:7"
check "a resolving sync that keeps failing: one fail-open line per try, the fifth says it gave up, none after it" "$(causes)" \
  "problem-sync-exit-1 problem-sync-exit-1 problem-sync-exit-1 problem-sync-exit-1 problem-sync-gave-up-exit-1"
check "a resolving sync that keeps failing: the marker holds the count and stays for the 7 day sweep" "$(marker)" "kept:5"
printf '4\n' > "$RG/s-1.synced"; : > "$CALLS"
stop "$P"
check "a try below the cap that passes removes the marker" "$(syncs):$(marker)" "1:gone"
printf 'junk 9\n' > "$RG/s-1.synced"; : > "$CALLS"
stop "$P"
check "a marker that holds no plain count reads as no try yet" "$(syncs):$(marker)" "1:gone"
printf '5\n' > "$RG/s-1.synced"; printf '{"version":1}' > "$RG/s-1.json"
stop "$P"
rm -f "$RG/s-1.json"; : > "$CALLS"
stop "$P"
check "a guard file that comes back clears the count: the next resolving sync runs" "$(syncs):$(marker)" "1:gone"
if [ "$(id -u)" != 0 ]; then   # root writes into a read-only folder
  : > "$RG/s-1.synced"; : > "$CALLS"; rm -f "$FLOG"
  chmod 500 "$RG"
  stop "$P"; stop "$P"
  STUB_SYNC_RC=1 stop "$P"
  chmod 700 "$RG"
  check "read-only folder that holds a marker: one sync and one fail-open line per Stop (the marker can't go, the count can't be kept)" \
    "$(syncs):$(causes):$(marker)" "3:problem-sync-marker-stuck problem-sync-marker-stuck problem-sync-exit-1:kept:"
  rm -f "$RG/s-1.synced"
fi
# A sync that hangs is ended at the budget (AW_META_PROBLEM_SYNC_BUDGET_MS, default 10000), on a box with `timeout` and on one without
# (stock macOS): NOBIN holds what the hook and the stub need and no timeout.
# On macOS its bash is /bin/bash (3.2), also when Homebrew's bash 5 is first on PATH: the rows for bash 3.2 below need it (#5314).
NOBIN="$WORK/nobin"; mkdir -p "$NOBIN"
[ "$(uname -s)" != Darwin ] || ln -s /bin/bash "$NOBIN/bash"
for t in bash cat jq dirname sleep pgrep pkill rm date mkdir mktemp wc mv find paste sed grep head; do
  [ -e "$NOBIN/$t" ] || { tp="$(type -P "$t")" && ln -s "$tp" "$NOBIN/$t"; }
done
printf '{"version":1}' > "$RG/s-1.json"; : > "$CALLS"; rm -f "$FLOG"; SECONDS=0
PATH="$NOBIN" AW_META_PROBLEM_SYNC_BUDGET_MS=300 STUB_SYNC_SLEEP=30 stop "$P"; RC=$?
check "no timeout on PATH, the sync hangs (guard file there): ended at the budget, stop-check still decides" \
  "$RC:$([ "$SECONDS" -lt 10 ] && echo in-time || echo "slow ${SECONDS}s"):$(paste -sd'|' "$CALLS"):$(causes)" "0:in-time:problem-sync --session s-1|$SC:problem-sync-exit-137"
rm -f "$RG/s-1.json"; : > "$CALLS"; rm -f "$FLOG"; SECONDS=0
PATH="$NOBIN" AW_META_PROBLEM_SYNC_BUDGET_MS=300 STUB_SYNC_SLEEP=30 stop "$P"; RC=$?
check "no timeout on PATH, the resolving sync hangs: ended at the budget, counted as a try, stop-check still decides" \
  "$RC:$([ "$SECONDS" -lt 10 ] && echo in-time || echo "slow ${SECONDS}s"):$(paste -sd'|' "$CALLS"):$(causes):$(marker)" "0:in-time:problem-sync --session s-1 --json|$SC:problem-sync-exit-137:kept:1"
: > "$CALLS"
PATH="$NOBIN" stop "$P"
check "no timeout on PATH, a sync that passes: the marker goes" "$(paste -sd'|' "$CALLS"):$(marker)" "problem-sync --session s-1 --json|$SC:gone"
# #5356: the budget ends a sync that started a child of its own. The watchdog kills aw-meta first and its child after, so the hook must
# not end the watchdog in between. The stub pgrep takes 0.3 s (a loaded box), which holds that gap open.
SLOWPG="$WORK/slowpg"; mkdir -p "$SLOWPG"
printf '#!/usr/bin/env bash\nsleep 0.3\nexec "%s" "$@"\n' "$(type -P pgrep)" > "$SLOWPG/pgrep"; chmod +x "$SLOWPG/pgrep"
for pg in plain slow; do
  if [ "$pg" = slow ]; then pgpath="$SLOWPG:$NOBIN"; else pgpath="$NOBIN"; fi
  printf '{"version":1}' > "$RG/s-1.json"; : > "$CALLS"; rm -f "$FLOG" "$WORK/sync-child"
  PATH="$pgpath" AW_META_PROBLEM_SYNC_BUDGET_MS=1000 STUB_SYNC_CHILD="$WORK/sync-child" stop "$P"; RC=$?
  kid="$(cat "$WORK/sync-child" 2> /dev/null)"
  for _ in 1 2 3 4 5 6 7 8 9 10; do kill -0 "$kid" 2> /dev/null || break; sleep 0.1; done
  check "no timeout on PATH, the sync hangs on a child of its own ($pg pgrep): the child is gone after the budget" \
    "$RC:$([ -n "$kid" ] && echo started):$(kill -0 "$kid" 2> /dev/null && echo left || echo none):$(causes)" "0:started:none:problem-sync-exit-137"
  [ -z "$kid" ] || kill -9 "$kid" 2> /dev/null
done
# The same with no output file (mktemp fails in a TMPDIR that is not there): the watchdog has no place for its .fired mark, so the hook
# takes an aw-meta that died of a KILL as killed by the watchdog and waits for it (#5432).
printf '{"version":1}' > "$RG/s-1.json"; : > "$CALLS"; rm -f "$FLOG" "$WORK/sync-child"
TMPDIR="$WORK/gone/x" PATH="$SLOWPG:$NOBIN" AW_META_PROBLEM_SYNC_BUDGET_MS=1000 STUB_SYNC_CHILD="$WORK/sync-child" stop "$P"; RC=$?
kid="$(cat "$WORK/sync-child" 2> /dev/null)"
for _ in 1 2 3 4 5 6 7 8 9 10; do kill -0 "$kid" 2> /dev/null || break; sleep 0.1; done
check "no timeout on PATH, the sync hangs on a child of its own (slow pgrep, no output file): the child is gone after the budget" \
  "$RC:$([ -n "$kid" ] && echo started):$(kill -0 "$kid" 2> /dev/null && echo left || echo none):$(causes)" "0:started:none:problem-sync-exit-137"
[ -z "$kid" ] || kill -9 "$kid" 2> /dev/null
rm -f "$RG/s-1.json" "$RG/s-1.synced"
# #5432: the host's TERM goes to the whole process group, so it reaches the watchdog too. A watchdog that dies of it between its STOP
# and its KILL leaves aw-meta stopped for good: a stopped process acts on no signal but KILL and CONT. The row holds that gap open: the
# stub pgrep records the pid it is asked about and waits for $HOLD.go, and it ignores TERM, as the stopped aw-meta does. The hook runs
# in its own session: in a group of this session the kernel would end the stopped process itself (HUP and CONT to a group that loses
# its last parent here) and hide the leak.
if [ "${AW_NATIVE_CONTRACT:-}" = 1 ] && [ "$(uname -s)" = Darwin ]; then
  # waitid on macOS also returns for a stopped child, so aw-hook ends it at once and there is no gap to hold open.
  skip "a group TERM while aw-meta is stopped (macOS: aw-hook ends a stopped aw-meta at once)"
elif PERL="$(type -P perl)"; then
  HOLDPG="$WORK/holdpg"; mkdir -p "$HOLDPG"; HOLD="$WORK/hold"
  printf '#!/usr/bin/env bash\ntrap "" TERM\necho "$2" > "%s.held"\ni=0; while [ ! -e "%s.go" ] && [ "$i" -lt 400 ]; do sleep 0.05; i=$((i + 1)); done\nexec "%s" "$@"\n' \
    "$HOLD" "$HOLD" "$(type -P pgrep)" > "$HOLDPG/pgrep"; chmod +x "$HOLDPG/pgrep"
  printf '{"version":1}' > "$RG/s-1.json"; : > "$CALLS"; rm -f "$FLOG" "$HOLD.held" "$HOLD.go"; printf '%s' "$P" > "$WORK/in"
  # Its own TMPDIR: a hook that TERM ends leaves its output file and the watchdog's .fired mark behind, as before this row.
  mkdir -p "$WORK/hold-tmp"
  stop_file=; hold_budget=300
  if [ "${AW_NATIVE_CONTRACT:-}" = 1 ]; then stop_file="$HOLD.held"; hold_budget=20000; fi
  STUB_STOP_FILE="$stop_file" TMPDIR="$WORK/hold-tmp" PATH="$HOLDPG:$NOBIN" AW_META_PROBLEM_SYNC_BUDGET_MS="$hold_budget" STUB_SYNC_SLEEP=30 "$PERL" -MPOSIX=setsid -e 'setsid(); exec @ARGV' \
    bash "$HOOKS/meta-stop-gate.sh" < "$WORK/in" > /dev/null 2> "$WORK/err" &
  hp=$!
  i=0; while [ ! -s "$HOLD.held" ] && [ "$i" -lt 200 ] && kill -0 "$hp" 2> /dev/null; do sleep 0.05; i=$((i + 1)); done
  held="$(cat "$HOLD.held" 2> /dev/null)"; setup=no
  if [ -n "$held" ] && [ "$(ps -o stat= -p "$held" 2> /dev/null | cut -c1)" = T ]; then setup=yes; fi
  kill -TERM -- "-$hp" 2> /dev/null
  i=0; while kill -0 "$hp" 2> /dev/null && [ "$i" -lt 100 ]; do sleep 0.05; i=$((i + 1)); done
  kill -0 "$hp" 2> /dev/null && hook=hangs || hook=ended
  : > "$HOLD.go"   # the hook is gone; now the held pgrep answers, and a watchdog that is still there sends the KILL
  left=none
  if [ -n "$held" ]; then
    for _ in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20; do
      case "$(ps -o stat= -p "$held" 2> /dev/null | tr -d ' ')" in '' | Z*) break ;; esac; sleep 0.1
    done
    case "$(ps -o stat= -p "$held" 2> /dev/null | tr -d ' ')" in '' | Z*) ;; T*) left=stopped ;; *) left=running ;; esac
  fi
  for q in $(ps -A -o pgid= -o pid= | awk -v s="$hp" '$1 == s { print $2 }'); do kill -9 "$q" 2> /dev/null; done
  { wait "$hp"; } 2> /dev/null
  check "no timeout on PATH, a group TERM while the watchdog is between its STOP and its KILL: the hook ends and aw-meta is not left stopped" \
    "set-up=$setup:hook=$hook:left=$left" "set-up=yes:hook=ended:left=none"
  rm -f "$RG/s-1.json" "$RG/s-1.synced" "$HOLD.held" "$HOLD.go"
else
  skip "no timeout on PATH, a group TERM while the watchdog is between its STOP and its KILL (needs perl for setsid)"
fi
# A host that starts the hook with TERM ignored: the watchdog and its sleep ignore TERM too, so a TERM would leave `wait` there for the
# whole budget. The stub sleep records its pid by duration; the sync takes 1 s, so the watchdog's sleep runs before the hook ends it.
SLEEPBIN="$WORK/sleepbin"; mkdir -p "$SLEEPBIN"
printf '#!/usr/bin/env bash\necho "$$" > "%s/pid.$1"\nexec "%s" "$@"\n' "$SLEEPBIN" "$(type -P sleep)" > "$SLEEPBIN/sleep"; chmod +x "$SLEEPBIN/sleep"
printf '{"version":1}' > "$RG/s-1.json"; : > "$CALLS"; rm -f "$FLOG"; SECONDS=0
( trap '' TERM; PATH="$SLEEPBIN:$NOBIN" AW_META_PROBLEM_SYNC_BUDGET_MS=20000 STUB_SYNC_SLEEP=1 stop "$P" ); RC=$?
took=$SECONDS; wd_sleep="$(cat "$SLEEPBIN/pid.20.000" 2> /dev/null)"
for _ in 1 2 3 4 5 6 7 8 9 10; do kill -0 "$wd_sleep" 2> /dev/null || break; sleep 0.1; done   # ended, not yet reaped by init
if [ "${AW_NATIVE_CONTRACT:-}" = 1 ]; then
  check "native: TERM ignored, sync completes without starting a watchdog sleep" \
    "$RC:$([ "$took" -lt 10 ] && echo in-time):$(syncs):$wd_sleep:$(causes)" "0:in-time:1::"
else
check "no timeout on PATH, TERM ignored by the host, a sync that passes: the hook does not wait for the budget and leaves no sleep behind" \
  "$RC:$([ "$took" -lt 10 ] && echo in-time || echo "slow ${took}s"):$([ -n "$wd_sleep" ] && echo started):$(kill -0 "$wd_sleep" 2> /dev/null && echo left || echo none):$(causes)" "0:in-time:started:none:"
fi
rm -f "$RG/s-1.json" "$RG/s-1.synced"
# Issue 5193: the hook goes on after the sync, so bash 3.2 (macOS /bin/bash) reaps the ended watchdog later and prints its job notice
# ("line 9: <pid> Terminated: 15 ( sleep ... )") on the hook's stderr, which is the text the model reads on a blocked stop. bash 4 and
# later print no notice for TERM, so the first row is red only where bash is 3.2; the second runs the hook on bash 3.2 in Docker
# (the bash:3.2 image, jq through apk) so a Linux box shows it too. Skipped on macOS (the row above is the real 3.2 there), without
# docker, without the image or when apk can't fetch jq.
printf '{"version":1}' > "$RG/s-1.json"; : > "$CALLS"
PATH="$NOBIN" STUB_RC=1 STUB_OUT="OWED reply to sindri-api: docs check" stop "$P"; RC=$?
check "no timeout on PATH, problem-sync failing: stderr holds the stop-check list and nothing of the hook's own" "$RC:$(cat "$WORK/err")" "2:OWED reply to sindri-api: docs check"
rm -f "$RG/s-1.json" "$RG/s-1.synced"
if [ "$(uname -s)" = Darwin ]; then
  skip "bash 3.2 in Docker: the watchdog's end prints nothing (macOS runs the row above on its own bash 3.2)"
elif command -v docker > /dev/null 2>&1 && docker image inspect bash:3.2 > /dev/null 2>&1; then
  cat > "$WORK/bash32.sh" <<'EOF'
apk add --no-cache jq > /dev/null 2>&1 || { echo NOAPK; exit 3; }
W=/tmp/w; mkdir -p "$W/nobin" "$W/home" "$W/state/retry-guard"
for t in bash cat jq dirname sleep pgrep pkill rm date mkdir mktemp wc mv find paste sed grep head; do
  tp="$(command -v "$t")" && ln -s "$tp" "$W/nobin/$t"
done
printf '#!/usr/bin/env bash\n[ "$1" = problem-sync ] && exit 1\necho "OWED reply to sindri-api: docs check"\nexit 1\n' > "$W/aw-meta"
chmod +x "$W/aw-meta"
printf '{"session_id":"s-1","transcript_path":"/t/s-1.jsonl","stop_hook_active":false}' > "$W/in"
for _ in 1 2 3; do
  printf '{"version":1}' > "$W/state/retry-guard/s-1.json"
  PATH="$W/nobin" HOME="$W/home" AW_STATE_DIR="$W/state" AW_META_BIN="$W/aw-meta" bash /w/hooks/meta-stop-gate.sh < "$W/in" 2> "$W/err"
  echo "$?:$(cat "$W/err")"
done
EOF
  B32="$(docker run --rm -v "$HOOKS/..:/w:ro" -v "$WORK/bash32.sh:/bash32.sh:ro" bash:3.2 sh /bash32.sh 2> "$WORK/docker-err")"   # docker's own warnings stay out of the compare
  if [ "$B32" = NOAPK ]; then
    skip "bash 3.2 in Docker: the watchdog's end prints nothing (apk could not fetch jq)"
  else
    [ -n "$B32" ] || sed 's/^/# docker: /' "$WORK/docker-err"
    check "bash 3.2 in Docker, no timeout on PATH, problem-sync failing: stderr holds the stop-check list and nothing of the hook's own (3 stops)" \
      "$(printf '%s\n' "$B32" | paste -sd'|' -)" "2:OWED reply to sindri-api: docs check|2:OWED reply to sindri-api: docs check|2:OWED reply to sindri-api: docs check"
  fi
else
  echo "# NOT COVERED on this box: nothing here goes red when the hook leaves bash 3.2's job notice on stderr (#5193). With docker, run: docker pull bash:3.2"
  skip "bash 3.2 in Docker: the watchdog's end prints nothing (no docker or no bash:3.2 image)"
fi
if command -v timeout > /dev/null 2>&1; then
  : > "$RG/s-1.synced"; : > "$CALLS"; rm -f "$FLOG"; SECONDS=0
  trc=124; timeout --help 2>&1 | grep -i busybox > /dev/null && trc=143   # busybox timeout reports the TERM it sent (#5337)
  AW_META_PROBLEM_SYNC_BUDGET_MS=300 STUB_SYNC_SLEEP=30 stop "$P"; RC=$?
  check "with timeout on PATH, the resolving sync hangs: ended at the budget (exit $trc), counted as a try" \
    "$RC:$([ "$SECONDS" -lt 10 ] && echo in-time || echo "slow ${SECONDS}s"):$(causes):$(marker)" "0:in-time:problem-sync-exit-$trc:kept:1"
fi
# Issue 4724: budget parsing, the budget 0 default, a mktemp that needs a template, and a sync that printed no JSON object.
# STUB_SYNC_OUT replaces the stub's JSON line (the stub reads it below).
export BUDGETLOG="$WORK/budget"; FAKEBIN="$WORK/fakebin"; mkdir -p "$FAKEBIN"
printf '#!/usr/bin/env bash\nprintf "%%s\\n" "$1" > "$BUDGETLOG"\nshift\nexec "$@"\n' > "$FAKEBIN/timeout"
printf '#!/usr/bin/env bash\n[ "$#" -gt 0 ] || exit 1\nexec "%s" "$@"\n' "$(type -P mktemp)" > "$FAKEBIN/mktemp"
chmod +x "$FAKEBIN/timeout" "$FAKEBIN/mktemp"
# The stub timeout records the budget, so a short one can't fire under a loaded gate (issue 4800) and the row proves the decimal read.
for row in 08=0.008 0800=0.800; do
  b=${row%%=*}; : > "$RG/s-1.synced"; : > "$CALLS"; rm -f "$FLOG" "$BUDGETLOG"
  if [ "${AW_NATIVE_CONTRACT:-}" = 1 ]; then
    # Exercise the real deadline. A parsed-as-octal or invalid 08 would fall
    # back to ten seconds and let this two-second sync finish.
    if [ "$b" = 08 ]; then
      PATH="$FAKEBIN:$PATH" AW_META_PROBLEM_SYNC_BUDGET_MS=$b STUB_SYNC_SLEEP=2 stop "$P"
      check "native: 08 expires, retains the marker and still checks Stop" \
        "$(marker):$(causes):$(tail -1 "$CALLS"):$(test -f "$BUDGETLOG" && echo exec)" "kept:1:problem-sync-exit-124:$SC:"
    else
      PATH="$FAKEBIN:$PATH" AW_META_PROBLEM_SYNC_BUDGET_MS=$b stop "$P"
      check "native: 0800 lets a fast sync finish without external timeout" \
        "$(syncs):$(marker):$(causes):$(test -f "$BUDGETLOG" && echo exec)" "1:gone::"
    fi
    continue
  fi
  PATH="$FAKEBIN:$PATH" AW_META_PROBLEM_SYNC_BUDGET_MS=$b stop "$P"
  check "budget $b (leading zero, not octal): read as ${row#*=}s, the sync runs and passes, the marker goes" "$(cat "$BUDGETLOG" 2> /dev/null):$(syncs):$(marker):$(causes)" "${row#*=}:1:gone:"
done
: > "$RG/s-1.synced"; : > "$CALLS"; rm -f "$BUDGETLOG"
PATH="$FAKEBIN:$PATH" AW_META_PROBLEM_SYNC_BUDGET_MS=0 stop "$P"
if [ "${AW_NATIVE_CONTRACT:-}" = 1 ]; then
  check "native: zero uses the default deadline without spawning timeout" \
    "$(syncs):$(marker):$(causes):$(test -f "$BUDGETLOG" && echo exec)" "1:gone::"
else
check "budget 0 with timeout on PATH: the default budget (10.000) is passed to timeout" "$(cat "$BUDGETLOG" 2> /dev/null)" "10.000"
fi
: > "$RG/s-1.synced"; : > "$CALLS"; rm -f "$FLOG"
PATH="$NOBIN" AW_META_PROBLEM_SYNC_BUDGET_MS=0 STUB_SYNC_SLEEP=1 stop "$P"
check "budget 0 with no timeout on PATH: the default budget, not an instant kill (a 1 s sync ends by itself)" "$(causes)" "problem-sync-not-run"
: > "$RG/s-1.synced"; : > "$CALLS"; rm -f "$FLOG"
PATH="$FAKEBIN:$PATH" stop "$P"
check "mktemp that fails without a template: the hook gives it one, the sync output counts and the marker goes" "$(marker):$(causes)" "gone:"
: > "$RG/s-1.synced"; : > "$CALLS"; rm -f "$FLOG"
STUB_SYNC_OUT='warning: no team' stop "$P"
check "sync exit 0 with output that is not a JSON object: not counted as run, the marker stays with count 1" "$(marker):$(causes)" "kept:1:problem-sync-not-run"
rm -f "$RG/s-1.json" "$RG/s-1.synced"
# HOME and AW_STATE_DIR unset, aw-meta still found through AW_META_BIN: the retry-guard path has no home to stand on, and the hook
# must not die on the unset variable (set -u).
: > "$CALLS"
printf '%s' "$P" > "$WORK/in"
env -u HOME -u AW_STATE_DIR bash "$HOOKS/meta-stop-gate.sh" 2> "$WORK/err" < "$WORK/in"; RC=$?
check "HOME and AW_STATE_DIR unset: exit 0, stop-check alone, nothing on stderr" "$RC:$(cat "$CALLS"):$(cat "$WORK/err")" "0:stop-check --session s-1 --transcript /t/s-1.jsonl:"
# turn-origin's sweep: a marker outlives its guard file (24 h), so a Stop after the sweep still resolves; it goes after 7 days.
# touch_ago is sourced in a subshell: the lib also defines a timeout function where the box has none, and rows here check for a real one.
ago() { ( . "$HOOKS/../../scripts/lib/test-portable.sh"; touch_ago "$2" "$1 days ago" ); }
: > "$RG/s-old.json"; : > "$RG/s-old.synced"; : > "$RG/s-ancient.synced"; : > "$RG/s-new.synced"
ago 2 "$RG/s-old.json"; ago 2 "$RG/s-old.synced"; ago 8 "$RG/s-ancient.synced"
printf '{"session_id":"s-x","prompt":"hi"}' > "$WORK/in"
bash "$HOOKS/turn-origin.sh" < "$WORK/in" > /dev/null 2>&1
check "turn-origin sweep: a 2-day-old guard file goes, its marker stays, an 8-day-old marker goes, a fresh one stays" \
  "$(cd "$RG" && ls s-old.json s-old.synced s-ancient.synced s-new.synced 2> /dev/null | paste -sd' ' -)" "s-new.synced s-old.synced"
rm -f "$RG"/s-*.synced

STUB_RC=2 stop "$P"; RC=$?
check "tool error: fails open" "$RC" "0"
grep -q '"hook":"meta-stop-gate","cause":"meta-exit-2"' "$AW_STATE_DIR/logs/failopen.log" 2> /dev/null
check "tool error: logged as HOOK-FAILOPEN meta-exit-2" "$?" "0"

stop ""; RC=$?
check "empty input: fails open" "$RC" "0"
stop '{"session_id":"s-1"}'; RC=$?
check "no transcript_path: fails open" "$RC" "0"
grep -q '"cause":"field-missing"' "$AW_STATE_DIR/logs/failopen.log"
check "no transcript_path: logged field-missing" "$?" "0"

: > "$CALLS"
AW_META_BIN="$WORK/missing" stop "$P"; RC=$?
check "aw-meta not installed: exit 0, nothing called" "$RC:$(cat "$CALLS")" "0:"

: > "$CALLS"
AW_JUDGE_CHILD=1 stop "$P"; RC=$?
check "judge child: exit 0, nothing called" "$RC:$(cat "$CALLS")" "0:"

# meta-outbox.sh
: > "$CALLS"
SEND='{"session_id":"s-1","tool_name":"SendMessage","tool_input":{"to":"sindri-api","message":"done"},"tool_response":{"msg_id":"m-9"}}'
OUT="$(printf '%s' "$SEND" | bash "$HOOKS/meta-outbox.sh")"; RC=$?
check "outbox: exit 0, silent" "$RC:$OUT" "0:"
check "outbox: calls outbox-record" "$(cat "$CALLS")" "outbox-record"
check "outbox: passes the hook payload on stdin" "$(cat "$STDIN_SEEN")" "$SEND"
OUT="$(printf '%s' "$SEND" | STUB_RC=2 bash "$HOOKS/meta-outbox.sh")"; RC=$?
check "outbox: aw-meta failure never blocks" "$RC:$OUT" "0:"
grep -q '"hook":"meta-outbox","cause":"meta-exit-2"' "$AW_STATE_DIR/logs/failopen.log"
check "outbox: failure logged" "$?" "0"
OUT="$(printf '%s' "$SEND" | STUB_RC=2 STUB_OUT="aw-meta: warning: x" bash "$HOOKS/meta-outbox.sh")"; RC=$?
check "outbox: a failed run's warning line never reaches the sender" "$RC:$OUT" "0:"
OUT="$(printf '%s' "$SEND" | STUB_OUT="aw-meta: warning: x" bash "$HOOKS/meta-outbox.sh")"; RC=$?
check "outbox: a warning line goes back to the sender" "$RC:$(printf '%s' "$OUT" | jq -r .hookSpecificOutput.additionalContext)" "0:aw-meta: warning: x"
OUT="$(printf '%s' "$SEND" | STUB_OUT="recorded the send; no obligation closed" bash "$HOOKS/meta-outbox.sh")"; RC=$?
check "outbox: a plain recorded line prints nothing" "$RC:$OUT" "0:"

# meta-board-line.sh (Claude lanes: UserPromptSubmit and PostToolUse print the board line as additionalContext)
BL='Board: main moved to abc1234 (#12); lane map v5'
board() { printf '%s' "$1" > "$WORK/in"; AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/meta-board-line.sh" 2> "$WORK/err" < "$WORK/in"; }
: > "$BOARDCALLS"
OUT="$(printf '%s' '{"hook_event_name":"UserPromptSubmit"}' | bash "$HOOKS/meta-board-line.sh")"; RC=$?
check "board-line hook outside a lane: exit 0, silent, aw-meta not called" "$RC:$OUT:$(cat "$BOARDCALLS")" "0::"
OUT="$(STUB_BOARD="$BL" board '{"hook_event_name":"UserPromptSubmit","session_id":"s-1","prompt":"hi"}')"; RC=$?
check "board-line hook UserPromptSubmit: additionalContext JSON with the line" "$RC:$(jq -c . <<< "$OUT")" "0:{\"hookSpecificOutput\":{\"hookEventName\":\"UserPromptSubmit\",\"additionalContext\":\"$BL\"}}"
OUT="$(STUB_BOARD="$BL" board '{"hook_event_name":"PostToolUse","session_id":"s-1","tool_name":"Bash"}')"
check "board-line hook PostToolUse (any tool): additionalContext JSON with the line" "$(jq -r '.hookSpecificOutput | .hookEventName + "|" + .additionalContext' <<< "$OUT")" "PostToolUse|$BL"
check "board-line hook: each call carries AW_META_HOOK=<event>" "$(paste -sd, "$BOARDCALLS")" "board-line|UserPromptSubmit,board-line|PostToolUse"
OUT="$(board '{"hook_event_name":"UserPromptSubmit","session_id":"s-1"}')"; RC=$?
check "board-line hook with an unchanged board (no output): exit 0, silent" "$RC:$OUT" "0:"
OUT="$(STUB_BOARD="$BL" STUB_BOARD_RC=2 board '{"hook_event_name":"UserPromptSubmit","session_id":"s-1"}')"; RC=$?
check "board-line hook when aw-meta fails: exit 0, silent" "$RC:$OUT" "0:"
grep -q '"hook":"meta-board-line","cause":"board-line-exit-2"' "$AW_STATE_DIR/logs/failopen.log"
check "board-line hook failure logged" "$?" "0"
: > "$BOARDCALLS"
OUT="$(STUB_BOARD="$BL" board '{"hook_event_name":"Stop","session_id":"s-1"}')"; RC=$?
check "board-line hook on an event it does not handle: silent, aw-meta not called" "$RC:$OUT:$(cat "$BOARDCALLS")" "0::"
OUT="$(STUB_BOARD="$BL" AW_META_BIN="$WORK/missing" board '{"hook_event_name":"UserPromptSubmit"}')"; RC=$?
check "board-line hook with aw-meta not installed: exit 0, silent" "$RC:$OUT" "0:"
OUT="$(STUB_BOARD="$BL" AW_JUDGE_CHILD=1 board '{"hook_event_name":"UserPromptSubmit"}')"; RC=$?
check "board-line hook in a judge child: exit 0, silent" "$RC:$OUT" "0:"

# --- meta-lane-gate.sh: the lane hook for a Codex or Cursor lane ---
# The hooks act only in a lane started by scripts/meta-lane.sh, which exports its own pid as AW_META_LANE_PID: this shell plays it.
export AW_META_LANE_PID=$$ AW_META_LANE_AGENT=codex AW_META_LANE_PROC=codex
# The payload comes from a file, as for stop(): a hook that exits early must not turn into a SIGPIPE in printf.
lane() { printf '%s' "$1" > "$WORK/in"; AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/meta-lane-gate.sh" 2> "$WORK/err" < "$WORK/in"; }
UPS='{"hook_event_name":"UserPromptSubmit","session_id":"s-2","prompt":"hi"}'

: > "$CALLS"
OUT="$(printf '%s' "$UPS" | bash "$HOOKS/meta-lane-gate.sh")"; RC=$?
check "outside a lane: exit 0, silent, aw-meta not called" "$RC:$OUT:$(cat "$CALLS")" "0::"
: > "$CALLS"
OUT="$(printf '%s' "$UPS" | AW_META_LANE=api bash "$HOOKS/meta-lane-gate.sh")"; RC=$?
check "only AW_META_LANE set (no team): still a pass-through" "$RC:$OUT:$(cat "$CALLS")" "0::"

: > "$CALLS"
OUT="$(STUB_OUT=$'MESSAGE FROM THE META to lane api:\n- rebase' lane "$UPS")"; RC=$?
check "UserPromptSubmit: the inbox is printed as plain text (Codex developer context)" "$RC:$OUT" "0:MESSAGE FROM THE META to lane api:
- rebase"
check "UserPromptSubmit: calls lane-inbox, nothing else" "$(cat "$CALLS")" "lane-inbox"
OUT="$(lane "$UPS")"
check "UserPromptSubmit with an empty inbox: prints nothing" "$OUT" ""
OUT="$(STUB_OUT="a message" lane '{"hook_event_name":"PostToolUse","session_id":"s-2","tool_name":"Shell"}')"
check "PostToolUse (Cursor): additionalContext JSON" "$(jq -c . <<< "$OUT")" '{"hookSpecificOutput":{"hookEventName":"PostToolUse","additionalContext":"a message"}}'
OUT="$(STUB_OUT="a message" lane '{"hook_event_name":"SessionStart","session_id":"s-2"}')"
check "SessionStart (Cursor): additionalContext JSON" "$(jq -r .hookSpecificOutput.additionalContext <<< "$OUT")" "a message"
STUB_RC=2 lane "$UPS" > /dev/null; RC=$?
check "lane-inbox tool error (no lane variables, no team config): fails open" "$RC" "0"
OUT="$(lane '{"hook_event_name":"PreToolUse","session_id":"s-2"}')"; RC=$?
check "an event the hook does not handle: exit 0, silent" "$RC:$OUT" "0:"
AW_JUDGE_CHILD=1 lane "$UPS" > /dev/null; RC=$?
check "judge child: exit 0" "$RC" "0"

# the board line (`aw-meta board-line`) rides next to the inbox
: > "$BOARDCALLS"
OUT="$(STUB_OUT="inbox text" STUB_BOARD="$BL" lane "$UPS")"; RC=$?
check "UserPromptSubmit: inbox then the board line, both plain text" "$RC:$OUT" "0:inbox text
$BL"
check "UserPromptSubmit: board-line carries AW_META_HOOK=UserPromptSubmit" "$(cat "$BOARDCALLS")" "board-line|UserPromptSubmit"
OUT="$(STUB_BOARD="$BL" lane "$UPS")"
check "UserPromptSubmit: an empty inbox still prints a changed board line" "$OUT" "$BL"
OUT="$(STUB_OUT="inbox text" STUB_BOARD="$BL" lane '{"hook_event_name":"PostToolUse","session_id":"s-2","tool_name":"Shell"}')"
check "PostToolUse (Cursor): one additionalContext holding the inbox and the board line" "$(jq -r .hookSpecificOutput.additionalContext <<< "$OUT")" "inbox text
$BL"
OUT="$(STUB_OUT="inbox text" STUB_BOARD="$BL" STUB_BOARD_RC=2 lane "$UPS")"; RC=$?
check "a failing board-line leaves the inbox alone" "$RC:$OUT" "0:inbox text"
: > "$BOARDCALLS"; STUB_BOARD="$BL" lane '{"hook_event_name":"Stop","session_id":"s-2","last_assistant_message":"done"}' > /dev/null
check "Stop never asks for the board line" "$(cat "$BOARDCALLS")" ""

# --- #4308: aw-meta output over 128 KiB still reaches the agent. As one jq argv string it failed exec and the hook printed nothing.
head -c 204800 /dev/zero | tr '\0' x > "$WORK/big.txt"
{ printf 'aw-meta: warning: '; cat "$WORK/big.txt"; } > "$WORK/big-warning.txt"
OUT="$(STUB_OUT_FILE="$WORK/big.txt" stop "$P")"; RC=$?
check "200 KB stop-check warning: exit 0, the whole warning as a systemMessage" "$RC:$(jq -r '.systemMessage | length' <<< "$OUT" 2>/dev/null)" "0:204800"
OUT="$(printf '%s' "$SEND" | STUB_OUT_FILE="$WORK/big-warning.txt" bash "$HOOKS/meta-outbox.sh")"
check "200 KB outbox-record warning: the whole line as additionalContext" "$(jq -r '.hookSpecificOutput.additionalContext | length' <<< "$OUT" 2>/dev/null)" "204818"
OUT="$(STUB_BOARD_FILE="$WORK/big.txt" board '{"hook_event_name":"UserPromptSubmit","session_id":"s-1"}')"
check "200 KB board line: the whole line as additionalContext" "$(jq -r '.hookSpecificOutput.additionalContext | length' <<< "$OUT" 2>/dev/null)" "204800"
OUT="$(STUB_OUT_FILE="$WORK/big.txt" lane '{"hook_event_name":"PostToolUse","session_id":"s-2","tool_name":"Shell"}')"
check "200 KB lane inbox on PostToolUse: the whole inbox as additionalContext" "$(jq -r '.hookSpecificOutput.additionalContext | length' <<< "$OUT" 2>/dev/null)" "204800"
OUT="$(STUB_OUT_FILE="$WORK/big.txt" lane '{"hook_event_name":"Stop","session_id":"s-2","stop_hook_active":false,"last_assistant_message":"done"}')"; RC=$?
check "200 KB lane-stop-check warning: exit 0, the whole warning as a systemMessage" "$RC:$(jq -r '.systemMessage | length' <<< "$OUT" 2>/dev/null)" "0:204800"
printf '{"metaLane":"api"}\n' > "$WORK/team-big.json"
OUT="$(STUB_OUT_FILE="$WORK/big.txt" AW_META_CONFIG="$WORK/team-big.json" lane '{"hook_event_name":"PostToolUse","session_id":"s-2","tool_name":"Shell"}')"
check "200 KB meta-lane inbox on PostToolUse: the whole inbox as additionalContext" "$(jq -r '.hookSpecificOutput.additionalContext | length' <<< "$OUT" 2>/dev/null)" "204800"

STOP='{"hook_event_name":"Stop","session_id":"s-2","stop_hook_active":false,"last_assistant_message":"Rebased.\nREPLY TO META: rebased and pushed\nsecond line"}'
: > "$CALLS"; : > "$STDIN_SEEN"
lane "$STOP"; RC=$?
check "Stop with a REPLY TO META: line: the reply is recorded, then the stop is checked" "$RC:$(paste -sd'|' "$CALLS")" "0:lane-reply --stdin|lane-stop-check"
check "Stop: the reply text (marker removed, later lines kept) goes to lane-reply on stdin" "$(cat "$STDIN_SEEN")" "rebased and pushed
second line"
: > "$CALLS"
lane '{"hook_event_name":"Stop","session_id":"s-2","last_assistant_message":"All done, nothing to answer."}'; RC=$?
check "Stop without the marker: only lane-stop-check runs" "$RC:$(cat "$CALLS")" "0:lane-stop-check"
: > "$CALLS"
lane '{"hook_event_name":"Stop","session_id":"s-2","last_assistant_message":"I will end with REPLY TO META: later"}'
check "Stop: the marker mid-line is not a reply" "$(cat "$CALLS")" "lane-stop-check"
: > "$CALLS"
lane '{"hook_event_name":"Stop","session_id":"s-2","last_assistant_message":"REPLY TO META:   "}'
check "Stop: an empty reply is not recorded" "$(cat "$CALLS")" "lane-stop-check"
: > "$CALLS"
lane '{"hook_event_name":"Stop","session_id":"s-2","last_assistant_message":"REPLY TO META: first\nmore\nREPLY TO META: second"}'
check "Stop: the last marker wins" "$(cat "$STDIN_SEEN")" "second"
: > "$CALLS"
lane '{"hook_event_name":"Stop","session_id":"s-2","stop_hook_active":true}'
check "Stop on a continuation: --stop-hook-active" "$(cat "$CALLS")" "lane-stop-check --stop-hook-active"
: > "$CALLS"
STUB_RC=1 STUB_OUT="aw-meta: lane api owes the meta a reply (1 message(s)):" lane "$STOP"; RC=$?
check "lane-stop-check exit 1 (a reply is owed): blocks with exit 2, the reason on stderr" "$RC:$(cat "$WORK/err")" "2:aw-meta: lane api owes the meta a reply (1 message(s)):"
STUB_RC=2 lane "$STOP"; RC=$?
check "lane-stop-check exit 2 (tool error, team config removed): the stop is not blocked" "$RC" "0"
grep -q '"hook":"meta-lane-gate","cause":"lane-stop-check-exit-2"' "$AW_STATE_DIR/logs/failopen.log"
check "lane-stop-check exit 2: logged as HOOK-FAILOPEN" "$?" "0"
OUT="$(STUB_OUT="aw-meta: stop allowed after 3 identical blocks; lane api still owes: x" lane "$STOP")"; RC=$?
check "loop guard let it through: exit 0, the warning shown as a systemMessage" "$RC:$(jq -r .systemMessage <<< "$OUT")" "0:aw-meta: stop allowed after 3 identical blocks; lane api still owes: x"
AW_META_BIN="$WORK/missing" lane "$STOP"; RC=$?
check "aw-meta not installed: exit 0" "$RC" "0"
lane ""; RC=$?
check "empty input: fails open" "$RC" "0"


# --- a reply is recorded once; mail delivered since clears the marker ---
LS="$AW_STATE_DIR/meta/lane-sessions"
REPLIED="$LS/api.replied"
DUP='{"hook_event_name":"Stop","session_id":"s-2","last_assistant_message":"REPLY TO META: same answer"}'
unlink "$REPLIED" 2> /dev/null; : > "$CALLS"
printf '%s' "$DUP" > "$WORK/in"; AW_META_TEAM=t1 AW_META_LANE=api AW_META_DIR="$WORK/teamdir2" bash "$HOOKS/meta-lane-gate.sh" 2> /dev/null < "$WORK/in"
check "AW_META_DIR: the reply marker lands in the team's directory, not the flat one" "$([ -f "$WORK/teamdir2/lane-sessions/api.replied" ] && echo team):$([ -f "$REPLIED" ] && echo flat)" "team:"
unlink "$REPLIED" 2> /dev/null; : > "$CALLS"
lane "$DUP"; lane "$DUP"
check "the same reply at two Stops (a continuation, a stale transcript tail) is recorded once" "$(grep -c '^lane-reply' "$CALLS"):$(grep -c '^lane-stop-check' "$CALLS")" "1:2"
STUB_OUT="new mail" lane "$UPS" > /dev/null
lane "$DUP"
check "mail delivered since clears the marker: the same text is a new reply" "$(grep -c '^lane-reply' "$CALLS")" "2"
lane '{"hook_event_name":"Stop","session_id":"s-2","last_assistant_message":"REPLY TO META: another answer"}'
check "a different reply is recorded" "$(grep -c '^lane-reply' "$CALLS")" "3"
unlink "$REPLIED" 2> /dev/null; : > "$CALLS"
STUB_RC=2 lane "$DUP"
STUB_RC=0 lane "$DUP"
check "a reply aw-meta refused is not marked: the next Stop retries it" "$(grep -c '^lane-reply' "$CALLS")" "2"
grep -q '"hook":"meta-lane-gate","cause":"lane-reply-exit-2"' "$AW_STATE_DIR/logs/failopen.log"
check "the refused reply is logged" "$?" "0"
STUB_RC=2 STUB_OUT="AW-META-014: the lane variables are unset" lane "$DUP"
grep -q '"cause":"lane-stop-check-exit-2-AW-META-014"' "$AW_STATE_DIR/logs/failopen.log"
check "aw-meta's error code is part of the logged cause (never its text)" "$?" "0"

# --- only the lane's own agent acts ---
# Process trees as the real CLIs make them, under a stand-in lane script that exports AW_META_LANE_PID as meta-lane.sh does:
#   standalone: lane script -> codex (argv0 codex) -> hook                       (a native binary)
#   npm:        lane script -> node -> codex (argv0 codex) -> hook               (the npm install: a node wrapper spawns the binary)
#   nested:     the same, with a tool shell below the agent starting a second instance (codex exec) whose hook runs
cat > "$WORK/wrapper.js" <<'EOF'
const { spawnSync } = require('child_process');
const r = spawnSync('bash', process.argv.slice(2), { argv0: 'codex', stdio: 'inherit' });
process.exit(r.status === null ? 1 : r.status);
EOF
cat > "$WORK/agent.sh" <<'EOF'
#!/usr/bin/env bash
if [ "${SHAPE:-standalone}" = npm ]; then exec node "${0%/*}/wrapper.js" "${0%/*}/agent-body.sh" "$1" "$2"; fi
exec -a codex bash "${0%/*}/agent-body.sh" "$@"
EOF
cat > "$WORK/agent-body.sh" <<'EOF'
#!/usr/bin/env bash
if [ -n "${NESTED:-}" ]; then bash -c 'NESTED= bash "$0" "$1" "$2"; true' "${0%/*}/agent.sh" "$1" "$2"; true; else bash "$1" < "$2"; true; fi
EOF
cat > "$WORK/lane-script.sh" <<'EOF'
#!/usr/bin/env bash
export AW_META_LANE_PID=$$ AW_META_LANE_AGENT="${LANE_AGENT:-codex}" AW_META_LANE_PROC="${LANE_PROC:-codex}" AW_META_TEAM=t1 AW_META_LANE="${LANE_NAME:-api}"
bash "${0%/*}/agent.sh" "$1" "$2"
EOF
printf '%s' "$UPS" > "$WORK/ups.json"
printf '%s' '{"hook_event_name":"SessionStart","session_id":"agent-own-1"}' > "$WORK/start-own.json"
printf '%s' '{"hook_event_name":"SessionStart","session_id":"agent-nested-1"}' > "$WORK/start-nested.json"
shapes="standalone"; command -v node > /dev/null 2>&1 && shapes="standalone npm" || skip "the npm-shaped cases (node is not installed)"
for shape in $shapes; do
  : > "$CALLS"
  OUT="$(SHAPE=$shape STUB_OUT="a message" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/ups.json")"
  check "$shape: meta-lane-gate: the lane's own agent gets its inbox" "$OUT:$(cat "$CALLS")" "a message:lane-inbox"
  : > "$CALLS"
  OUT="$(SHAPE=$shape NESTED=1 STUB_OUT="a message" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/ups.json")"
  check_ps "$shape: meta-lane-gate: an instance the lane's agent started passes straight through" "$OUT:$(cat "$CALLS")" ":"
  unlink "$LS/api" 2> /dev/null
  SHAPE=$shape bash "$WORK/lane-script.sh" "$HOOKS/session-id-report.sh" "$WORK/start-own.json"
  check "$shape: session-id-report: the lane's own agent records its id" "$(cat "$LS/api" 2>/dev/null)" "agent-own-1"
  SHAPE=$shape NESTED=1 bash "$WORK/lane-script.sh" "$HOOKS/session-id-report.sh" "$WORK/start-nested.json"
  check_ps "$shape: session-id-report: a nested instance does not overwrite the lane's id" "$(cat "$LS/api")" "agent-own-1"
  SHAPE=$shape NESTED=1 LANE_NAME=nested-only bash "$WORK/lane-script.sh" "$HOOKS/session-id-report.sh" "$WORK/start-nested.json"
  check_ps "$shape: session-id-report: a nested instance writes no file of its own either" "$(test -e "$LS/nested-only" && echo written || echo no)" "no"
done
# a Claude lane: a codex exec inside it is nobody's hook
printf 'claude-session-id\n' > "$LS/claude-lane"
SHAPE=standalone LANE_AGENT=claude-code LANE_PROC=claude LANE_NAME=claude-lane bash "$WORK/lane-script.sh" "$HOOKS/session-id-report.sh" "$WORK/start-nested.json"
check "a codex exec inside a Claude lane leaves lane-sessions/<lane> unchanged" "$(cat "$LS/claude-lane")" "claude-session-id"
: > "$CALLS"
OUT="$(SHAPE=standalone LANE_AGENT=claude-code LANE_PROC=claude STUB_OUT="a message" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/ups.json")"
check "a codex exec inside a Claude lane gets no inbox and no stop gate" "$OUT:$(cat "$CALLS")" ":"
: > "$CALLS"
OUT="$(env -u AW_META_LANE_PID STUB_OUT="a message" AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/meta-lane-gate.sh" < "$WORK/ups.json")"
check "no AW_META_LANE_PID (not started by a lane script): passes straight through" "$OUT:$(cat "$CALLS")" ":"
unlink "$LS/nopid" 2> /dev/null
env -u AW_META_LANE_PID AW_META_TEAM=t1 AW_META_LANE=nopid bash "$HOOKS/session-id-report.sh" < "$WORK/start-own.json"
check "no AW_META_LANE_PID: session-id-report writes nothing" "$(test -e "$LS/nopid" && echo written || echo no)" "no"
: > "$CALLS"
OUT="$(AW_META_LANE_PID=999999 STUB_OUT="a message" AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/meta-lane-gate.sh" < "$WORK/ups.json")"
check_ps "a session with no lane script among its ancestors passes through" "$OUT:$(cat "$CALLS")" ":"

# --- a busy lane: mail reaches it through the block; both replies "on it" are recorded ---
unlink "$REPLIED" 2> /dev/null; unlink "$LS/api.owed" 2> /dev/null; : > "$CALLS"
ON='{"hook_event_name":"Stop","session_id":"s-2","last_assistant_message":"Done.\nREPLY TO META: on it"}'
lane "$ON"
STUB_REPLY_RC=0 STUB_RC=1 STUB_OUT="aw-meta: lane api owes the meta a reply (1 message(s)): - second message" lane "$ON"
lane "$ON"
check "a busy lane that answers 'on it' to two messages (the second arrived through the block) has both replies recorded" "$(grep -c '^lane-reply' "$CALLS")" "2"
for _ in 1 2 3; do STUB_REPLY_RC=0 STUB_RC=1 STUB_OUT="aw-meta: lane api owes the meta a reply (1 message(s)): - third message" lane "$ON"; done
check "a new owed list is answered once; the same list blocked again (the stop-cap loop) does not record the reply again" "$(grep -c '^lane-reply' "$CALLS")" "3"
OUT="$(printf '%s' '{"hook_event_name":"SessionStart","session_id":"new-session"}' | AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/session-id-report.sh")"
check "a new session clears the reply marker and the owed checksum" "$(test -e "$REPLIED" -o -e "$LS/api.owed" && echo kept || echo cleared)" "cleared"

# through the real adapters (a stub aw-meta behind them)
CODEX="$HOOKS/adapters/codex.sh"; CURSOR="$HOOKS/adapters/cursor.sh"
unlink "$AW_STATE_DIR/meta/lane-sessions/api.replied" 2> /dev/null
CSTOP='{"hook_event_name":"Stop","session_id":"s-3","transcript_path":"/t/rollout.jsonl","stop_hook_active":false,"last_assistant_message":"REPLY TO META: ok"}'
: > "$CALLS"
OUT="$(printf '%s' "$CSTOP" | bash "$CODEX" "$HOOKS/meta-lane-gate.sh" 2> "$WORK/err")"; RC=$?
check "codex Stop outside any lane: passes straight through (exit 0, silent, aw-meta not called)" "$RC:$OUT:$(cat "$CALLS")" "0::"
OUT="$(printf '%s' "$UPS" | bash "$CODEX" "$HOOKS/meta-lane-gate.sh" 2> "$WORK/err")"; RC=$?
check "codex UserPromptSubmit outside any lane: passes straight through" "$RC:$OUT:$(cat "$CALLS")" "0::"
find "$LS" -mindepth 1 -delete 2> /dev/null   # the earlier cases left their marker and ids
OUT="$(printf '%s' '{"hook_event_name":"SessionStart","session_id":"abc-1"}' | bash "$CODEX" "$HOOKS/session-id-report.sh" 2> "$WORK/err")"; RC=$?
check "codex SessionStart outside any lane: passes straight through, writes nothing" "$RC:$OUT:$(ls "$AW_STATE_DIR/meta/lane-sessions" 2>/dev/null | wc -l | tr -d ' ')" "0::0"
OUT="$(printf '%s' "$UPS" | STUB_OUT="a message" AW_META_TEAM=t1 AW_META_LANE=api bash "$CODEX" "$HOOKS/meta-lane-gate.sh" 2> "$WORK/err")"; RC=$?
check "codex UserPromptSubmit in a lane: the inbox is plain stdout (developer context)" "$RC:$OUT" "0:a message"
OUT="$(printf '%s' "$CSTOP" | STUB_RC=1 STUB_OUT="owes the meta a reply" AW_META_TEAM=t1 AW_META_LANE=api bash "$CODEX" "$HOOKS/meta-lane-gate.sh" 2> "$WORK/err")"; RC=$?
check "codex Stop in a lane that owes a reply: blocked (exit 2), reason on stderr" "$RC:$OUT:$(cat "$WORK/err")" "2::owes the meta a reply"
OUT="$(printf '%s' "$CSTOP" | AW_META_TEAM=t1 AW_META_LANE=api bash "$CODEX" "$HOOKS/meta-lane-gate.sh" 2> "$WORK/err")"; RC=$?
check "codex Stop, nothing owed: allowed" "$RC:$OUT" "0:"
# #2272: a Codex lane's reply reaches aw-meta through the real adapter, which blanks transcript_path for Stop (the reply comes from
# last_assistant_message alone)
unlink "$REPLIED" 2> /dev/null
: > "$CALLS"; : > "$STDIN_SEEN"
CREPLY='{"hook_event_name":"Stop","session_id":"s-3","turn_id":"t-1","transcript_path":"/t/rollout.jsonl","stop_hook_active":false,"last_assistant_message":"Done.\nREPLY TO META: codex reply\nmore"}'
OUT="$(printf '%s' "$CREPLY" | AW_META_TEAM=t1 AW_META_LANE=api bash "$CODEX" "$HOOKS/meta-lane-gate.sh" 2> "$WORK/err")"; RC=$?
check "codex Stop with a REPLY TO META: line, through the adapter: recorded, then the stop is checked" "$RC:$OUT:$(paste -sd'|' "$CALLS")" "0::lane-reply --stdin|lane-stop-check"
check "codex Stop through the adapter: the reply text goes to lane-reply on stdin" "$(cat "$STDIN_SEEN")" "codex reply
more"

TR="$WORK/cursor-transcript.jsonl"
echo '{"role":"assistant","message":{"content":[{"type":"text","text":"Done.\nREPLY TO META: cursor reply"}]}}' > "$TR"
CUSTOP="{\"hook_event_name\":\"stop\",\"conversation_id\":\"c-1\",\"loop_count\":0,\"transcript_path\":\"$TR\"}"
: > "$CALLS"; : > "$STDIN_SEEN"
OUT="$(printf '%s' "$CUSTOP" | STUB_RC=1 STUB_OUT="owes the meta a reply" AW_META_TEAM=t1 AW_META_LANE=api bash "$CURSOR" "$HOOKS/meta-lane-gate.sh" 2> "$WORK/err")"; RC=$?
check "cursor stop in a lane that owes a reply: followup_message" "$RC:$(jq -r .followup_message <<< "$OUT")" "0:owes the meta a reply"
check "cursor stop: the reply is taken from the transcript's last assistant text" "$(cat "$STDIN_SEEN")" "cursor reply"
OUT="$(printf '%s' "$CUSTOP" | bash "$CURSOR" "$HOOKS/meta-lane-gate.sh" 2> "$WORK/err")"; RC=$?
check "cursor stop outside any lane: {} and aw-meta not called" "$RC:$OUT" "0:{}"
OUT="$(printf '%s' '{"hook_event_name":"postToolUse","conversation_id":"c-1","tool_name":"Shell","tool_input":{},"tool_output":"{}"}' | STUB_OUT="a message" AW_META_TEAM=t1 AW_META_LANE=api bash "$CURSOR" "$HOOKS/meta-lane-gate.sh")"; RC=$?
check "cursor postToolUse in a lane: additional_context" "$RC:$(jq -r .additional_context <<< "$OUT")" "0:a message"
OUT="$(printf '%s' '{"hook_event_name":"sessionStart","conversation_id":"c-1"}' | STUB_OUT="a message" AW_META_TEAM=t1 AW_META_LANE=api bash "$CURSOR" "$HOOKS/meta-lane-gate.sh")"; RC=$?
check "cursor sessionStart in a lane: additional_context" "$RC:$(jq -r .additional_context <<< "$OUT")" "0:a message"

# --- session-id-report.sh ---
LS="$AW_STATE_DIR/meta/lane-sessions"
report() { printf '%s' "$1" > "$WORK/in"; bash "$HOOKS/session-id-report.sh" 2> "$WORK/err" < "$WORK/in"; }
find "$LS" -mindepth 1 -delete 2> /dev/null
OUT="$(report '{"hook_event_name":"SessionStart","session_id":"abc-123"}')"; RC=$?
check "outside a lane or a Sindri launch: exit 0, nothing written" "$RC:$OUT:$(ls "$LS" 2>/dev/null | wc -l | tr -d ' ')" "0::0"
OUT="$(printf '%s' '{"hook_event_name":"SessionStart","session_id":"0199aaaa-bbbb-4ccc-8ddd-eeeeffff0001"}' | AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/session-id-report.sh")"; RC=$?
check "in a lane: exit 0, silent, the id is lane-sessions/<lane>" "$RC:$OUT:$(cat "$LS/api")" "0::0199aaaa-bbbb-4ccc-8ddd-eeeeffff0001"
check "the lane file is 0600 and no temp file is left (only the id and the hook trace)" "$(stat -c %a "$LS/api" 2>/dev/null || stat -f %Lp "$LS/api"):$(ls -A "$LS" | tr '\n' ' ')" "600:api api.hook "
printf '%s' '{"session_id":"0199aaaa-bbbb-4ccc-8ddd-eeeeffff0002"}' | AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/session-id-report.sh"
check "a new session in the lane replaces the id" "$(cat "$LS/api")" "0199aaaa-bbbb-4ccc-8ddd-eeeeffff0002"
printf '%s' '{"session_id":"id-ui"}' | AW_META_TEAM=t1 AW_META_LANE=ui bash "$HOOKS/session-id-report.sh"
check "two lanes keep their own ids" "$(cat "$LS/api"):$(cat "$LS/ui")" "0199aaaa-bbbb-4ccc-8ddd-eeeeffff0002:id-ui"
touch -t 200101010000 "$LS/ui"; touch -t 200101010001 "$WORK/mtime-ref"
printf '%s' '{"session_id":"id-ui"}' | AW_META_TEAM=t1 AW_META_LANE=ui bash "$HOOKS/session-id-report.sh"
check "the same session id again leaves the lane file's mtime unchanged (#2691)" "$([ "$LS/ui" -nt "$WORK/mtime-ref" ] && echo rewritten || echo kept)" "kept"
printf '%s' '{"session_id":"id-team"}' | AW_META_TEAM=t1 AW_META_LANE=api AW_META_DIR="$WORK/teamdir" bash "$HOOKS/session-id-report.sh"
check "AW_META_DIR: the id is recorded under the team's directory, the flat one is untouched" "$(cat "$WORK/teamdir/lane-sessions/api"):$(cat "$LS/api")" "id-team:0199aaaa-bbbb-4ccc-8ddd-eeeeffff0002"
printf '%s' '{"session_id":"abc-1"}' | AW_SINDRI_LAUNCH=launch-7 AW_SINDRI_HOME="$WORK/sindri" bash "$HOOKS/session-id-report.sh"
check "a Sindri launch: \$AW_SINDRI_HOME/launches/<id>.session-id" "$(cat "$WORK/sindri/launches/launch-7.session-id" 2>/dev/null)" "abc-1"
printf '%s' '{"session_id":"abc-2"}' | AW_SINDRI_LAUNCH=launch-8 bash "$HOOKS/session-id-report.sh"
check "a Sindri launch without AW_SINDRI_HOME: under the state directory's sindri-app" "$(cat "$AW_STATE_DIR/sindri-app/launches/launch-8.session-id" 2>/dev/null)" "abc-2"
printf '%s' '{"session_id":"x; touch /tmp/pwn"}' | AW_META_TEAM=t1 AW_META_LANE=bad bash "$HOOKS/session-id-report.sh"
check "an id that is not an id is never written" "$(test -e "$LS/bad" && echo written || echo no)" "no"
printf '%s' '{"session_id":"abc-9"}' | AW_META_TEAM=t1 AW_META_LANE=../../escape bash "$HOOKS/session-id-report.sh"
check "a lane name with a path in it is never written" "$(find "$WORK" -name escape | wc -l | tr -d ' ')" "0"
printf '%s' '{"session_id":"abc-9"}' | AW_JUDGE_CHILD=1 AW_META_TEAM=t1 AW_META_LANE=judge bash "$HOOKS/session-id-report.sh"
check "judge child: nothing written" "$(test -e "$LS/judge" && echo written || echo no)" "no"
OUT="$(printf '%s' '{"hook_event_name":"sessionStart","conversation_id":"cur-1"}' | AW_META_TEAM=t1 AW_META_LANE=cur bash "$CURSOR" "$HOOKS/session-id-report.sh")"; RC=$?
check "through the cursor adapter: conversation_id is the id, the output is {}" "$RC:$OUT:$(cat "$LS/cur")" "0:{}:cur-1"

# --- a Codex meta lane (the team's metaLane): its role is registered once its id is reported; the lane commands do not run ---
# The lane's agent gets AW_META_CONFIG from scripts/meta-lane.sh; the hooks read metaLane from it.
printf '%s' '{"team":"t1","metaLane":"meta","lanes":["api"]}' > "$WORK/team.json"
unlink "$LS/meta" 2> /dev/null; : > "$CALLS"
AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta bash "$WORK/lane-script.sh" "$HOOKS/session-id-report.sh" "$WORK/start-own.json"
check "meta lane: session-id-report records the id and registers the role under the team-lane name" "$(cat "$LS/meta" 2>/dev/null):$(cat "$CALLS")" "agent-own-1:role-set --session agent-own-1 --name t1-meta"
: > "$CALLS"
AW_META_CONFIG="$WORK/team.json" LANE_NAME=api bash "$WORK/lane-script.sh" "$HOOKS/session-id-report.sh" "$WORK/start-own.json"
check "another lane of the same team registers no role" "$(cat "$CALLS")" ""
: > "$CALLS"
AW_META_CONFIG="$WORK/team.json" NESTED=1 LANE_NAME=meta bash "$WORK/lane-script.sh" "$HOOKS/session-id-report.sh" "$WORK/start-nested.json"
check_ps "an instance the meta's agent started registers no role" "$(cat "$CALLS")" ""
: > "$CALLS"
LANE_NAME=meta bash "$WORK/lane-script.sh" "$HOOKS/session-id-report.sh" "$WORK/start-own.json"
check "no team config (AW_META_CONFIG unset): the id is recorded and no role is registered" "$(cat "$LS/meta"):$(cat "$CALLS")" "agent-own-1:"
printf '%s' '{"team":"t1","lanes":["api"]}' > "$WORK/team-default.json"
: > "$CALLS"
AW_META_CONFIG="$WORK/team-default.json" LANE_NAME=meta bash "$WORK/lane-script.sh" "$HOOKS/session-id-report.sh" "$WORK/start-own.json"
check "a team config without metaLane: the meta lane is named meta" "$(cat "$CALLS")" "role-set --session agent-own-1 --name t1-meta"
: > "$CALLS"; unlink "$AW_STATE_DIR/logs/failopen.log" 2> /dev/null
STUB_RC=1 AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta bash "$WORK/lane-script.sh" "$HOOKS/session-id-report.sh" "$WORK/start-own.json"; RC=$?
check "role-set failing: the hook still exits 0 and the id stays recorded" "$RC:$(cat "$LS/meta")" "0:agent-own-1"
grep -q '"hook":"session-id-report","cause":"role-set-exit-1"' "$AW_STATE_DIR/logs/failopen.log" 2> /dev/null
check "role-set failing: the cause is logged" "$?" "0"

: > "$CALLS"
OUT="$(AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta STUB_OUT="a message" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/ups.json")"
check "meta lane: UserPromptSubmit prints the meta inbox (aw-meta inbox --once) and runs no lane command" "$OUT:$(cat "$CALLS")" "a message:inbox --once"
printf '%s' '{"hook_event_name":"Stop","session_id":"s-9","stop_hook_active":false,"last_assistant_message":"REPLY TO META: ok"}' > "$WORK/stop-meta.json"
: > "$CALLS"
AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta STUB_RC=1 STUB_OUT="owes" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/stop-meta.json" 2> "$WORK/err"; RC=$?
check "meta lane: Stop runs no lane-reply or lane-stop-check and never blocks" "$RC:$(cat "$CALLS"):$(cat "$WORK/err")" "0::"
: > "$CALLS"
OUT="$(AW_META_CONFIG="$WORK/team.json" LANE_NAME=api STUB_OUT="a message" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/ups.json")"
check "another lane of the same team keeps its inbox" "$OUT:$(cat "$CALLS")" "a message:lane-inbox"

# --- #2122: every aw-meta call a hook makes names its event; the hook trace file says what the hook did ---
# trace [lane]: "<hook> <event> <outcome>" of lane-sessions/<lane>.hook when its first field is a UTC ISO time, else why not
trace() {
  local f="$LS/${1:-api}.hook" t h e o
  [ -f "$f" ] || { echo "no trace file"; return; }
  read -r t h e o < "$f"
  [[ "$t" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]+)?Z$ ]] || { echo "bad time: $t"; return; }
  echo "$h $e $o"
}
clear_lane() { find "$LS" -mindepth 1 -delete 2> /dev/null; : > "$CALLS"; : > "$HOOKLOG"; : > "$STDIN_SEEN"; }
STOPR='{"hook_event_name":"Stop","session_id":"s-5","last_assistant_message":"REPLY TO META: c1 reply"}'
AAR='{"hook_event_name":"AfterAgentResponse","session_id":"s-5","last_assistant_message":"Done.\nREPLY TO META: aar reply"}'

# C1: AW_META_HOOK on every aw-meta call
clear_lane; lane "$UPS" > /dev/null
check "C1 UserPromptSubmit: lane-inbox carries AW_META_HOOK=UserPromptSubmit" "$(cat "$HOOKLOG")" "lane-inbox|UserPromptSubmit"
clear_lane; lane '{"hook_event_name":"SessionStart","session_id":"s-5"}' > /dev/null
check "C1 SessionStart: lane-inbox carries AW_META_HOOK=SessionStart" "$(cat "$HOOKLOG")" "lane-inbox|SessionStart"
clear_lane; lane '{"hook_event_name":"PostToolUse","session_id":"s-5","tool_name":"Shell"}' > /dev/null
check "C1 PostToolUse: lane-inbox carries AW_META_HOOK=PostToolUse" "$(cat "$HOOKLOG")" "lane-inbox|PostToolUse"
clear_lane; lane "$STOPR"
check "C1 Stop: lane-reply and lane-stop-check carry AW_META_HOOK=Stop" "$(paste -sd' ' "$HOOKLOG")" "lane-reply|Stop lane-stop-check|Stop"
clear_lane; lane "$AAR"
check "C1 AfterAgentResponse: lane-reply carries AW_META_HOOK=AfterAgentResponse" "$(cat "$HOOKLOG")" "lane-reply|AfterAgentResponse"

# C2: the trace file, one line, "<UTC time> <hook> <event> <outcome>"
clear_lane; lane "$UPS" > /dev/null
check "C2 trace after a lane-inbox run: ran" "$(trace)" "meta-lane-gate UserPromptSubmit ran"
check "C2 trace is a single line" "$(wc -l < "$LS/api.hook" | tr -d ' ')" "1"
clear_lane; lane "$STOPR"
check "C2 trace after a Stop: ran" "$(trace)" "meta-lane-gate Stop ran"
clear_lane; printf '%s' "$UPS" > "$WORK/in"
AW_META_LANE_PID=999999 AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/meta-lane-gate.sh" 2> /dev/null < "$WORK/in"
check_ps "C2 trace when the hook is not under the lane's agent: not-own-agent" "$(trace)" "meta-lane-gate UserPromptSubmit not-own-agent"
clear_lane; printf '%s' "$UPS" > "$WORK/in"
AW_META_BIN="$WORK/missing" AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/meta-lane-gate.sh" 2> /dev/null < "$WORK/in"
check "C2 trace when aw-meta is not installed: aw-meta-missing" "$(trace)" "meta-lane-gate UserPromptSubmit aw-meta-missing"
clear_lane; STUB_RC=2 lane "$UPS" > /dev/null
check "C2 trace when lane-inbox fails: lane-inbox-failed" "$(trace)" "meta-lane-gate UserPromptSubmit lane-inbox-failed"
clear_lane; STUB_REPLY_RC=2 STUB_RC=0 lane "$STOPR"
check "C2 trace when lane-reply fails: lane-reply-failed (the later lane-stop-check passing does not overwrite it)" "$(trace)" "meta-lane-gate Stop lane-reply-failed"
clear_lane; STUB_RC=2 lane '{"hook_event_name":"Stop","session_id":"s-5","last_assistant_message":"no marker"}'
check "C2 trace when lane-stop-check fails: lane-stop-check-failed" "$(trace)" "meta-lane-gate Stop lane-stop-check-failed"
clear_lane; lane "$UPS" > /dev/null; lane '{"hook_event_name":"Stop","session_id":"s-5","last_assistant_message":"no marker"}'
check "C2 trace is overwritten by the next hook run" "$(trace)" "meta-lane-gate Stop ran"
clear_lane; printf '%s' '{"hook_event_name":"SessionStart","session_id":"s-6"}' > "$WORK/in"
AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/session-id-report.sh" 2> /dev/null < "$WORK/in"
check "C2 session-id-report writes its trace: ran" "$(trace)" "session-id-report SessionStart ran"
clear_lane; AW_META_LANE_PID=999999 AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/session-id-report.sh" 2> /dev/null < "$WORK/in"
check_ps "C2 session-id-report outside the lane's agent: not-own-agent" "$(trace)" "session-id-report SessionStart not-own-agent"
clear_lane; printf '%s' "$UPS" > "$WORK/in"; AW_JUDGE_CHILD=1 bash "$HOOKS/meta-lane-gate.sh" 2> /dev/null < "$WORK/in"
check "C2 outside a lane no trace is written" "$(ls -A "$LS" | wc -l | tr -d ' ')" "0"

# C5: the team's meta lane gets `aw-meta inbox` as context, never a lane command
printf '%s' '{"hook_event_name":"SessionStart","session_id":"s-7"}' > "$WORK/start-meta.json"
clear_lane
OUT="$(AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta STUB_OUT="mail for the meta" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/ups.json")"
check "C5 meta lane UserPromptSubmit: the stub's inbox output is printed as plain text" "$OUT" "mail for the meta"
check "C5 meta lane UserPromptSubmit: calls inbox and never a lane-* command" "$(awk '{print $1}' "$CALLS" | paste -sd, -)" "inbox"
check "C5 meta lane trace: meta-lane" "$(trace meta)" "meta-lane-gate UserPromptSubmit meta-lane"
clear_lane
OUT="$(AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta STUB_OUT="mail for the meta" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/start-meta.json")"
check "C5 meta lane SessionStart: additionalContext JSON with the inbox" "$(jq -r .hookSpecificOutput.additionalContext <<< "$OUT" 2> /dev/null)" "mail for the meta"
check "C5 meta lane SessionStart: calls inbox only" "$(awk '{print $1}' "$CALLS" | paste -sd, -)" "inbox"
clear_lane
AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta STUB_RC=1 STUB_OUT="owes" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/stop-meta.json" 2> /dev/null; RC=$?
check "C5 meta lane Stop: passes, nothing called, trace meta-lane" "$RC:$(cat "$CALLS"):$(trace meta)" "0::meta-lane-gate Stop meta-lane"
clear_lane
OUT="$(AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/ups.json")"
check "C5 meta lane with an empty inbox prints nothing" "$OUT" ""

# #2498: an empty meta inbox injects no text (the real `aw-meta inbox` prints "nothing in the inbox"), and an open body is shown once
export STUB_ONCE_FILE="$WORK/inbox-once"
clear_lane; unlink "$STUB_ONCE_FILE" 2> /dev/null
OUT="$(AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta STUB_INBOX_EMPTY=1 bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/ups.json")"
check "C5 meta lane, nothing open in the inbox: UserPromptSubmit prints nothing" "$OUT" ""
clear_lane
OUT="$(AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta STUB_INBOX_EMPTY=1 bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/start-meta.json")"
check "C5 meta lane, nothing open in the inbox: SessionStart prints nothing" "$OUT" ""
clear_lane; unlink "$STUB_ONCE_FILE" 2> /dev/null
OUT="$(AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta STUB_INBOX_BODY="m1 api reply open do the thing" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/ups.json")"
check "C5 meta lane, open message: the first run prints its body" "$OUT" "m1 api reply open do the thing"
clear_lane
OUT="$(AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta STUB_INBOX_BODY="m1 api reply open do the thing" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/ups.json")"
check "C5 meta lane, same open message: the second run prints nothing" "$OUT" ""
clear_lane
OUT="$(AW_META_CONFIG="$WORK/team.json" LANE_NAME=meta STUB_INBOX_BODY="m1 api reply open do the thing" bash "$WORK/lane-script.sh" "$HOOKS/meta-lane-gate.sh" "$WORK/start-meta.json")"
check "C5 meta lane, same open message: SessionStart prints nothing too" "$OUT" ""
unset STUB_ONCE_FILE

# C6: AfterAgentResponse records the reply, never runs lane-stop-check; Stop does not record it again
clear_lane
lane "$AAR"; RC=$?
check "C6 AfterAgentResponse: exit 0, the reply is recorded, lane-stop-check is not called" "$RC:$(cat "$CALLS")" "0:lane-reply --stdin"
check "C6 AfterAgentResponse: the reply text (marker removed) goes to lane-reply on stdin" "$(cat "$STDIN_SEEN")" "aar reply"
lane '{"hook_event_name":"Stop","session_id":"s-5","last_assistant_message":"Done.\nREPLY TO META: aar reply"}'
check "C6 a reply recorded at AfterAgentResponse is not recorded again at the next Stop with the same text" "$(grep -c '^lane-reply' "$CALLS"):$(grep -c '^lane-stop-check' "$CALLS")" "1:1"
clear_lane
STUB_RC=1 STUB_OUT="owes" lane "$AAR"; RC=$?
check "C6 AfterAgentResponse never blocks, even when the lane owes a reply" "$RC:$(cat "$WORK/err")" "0:"
clear_lane
lane '{"hook_event_name":"AfterAgentResponse","session_id":"s-5","last_assistant_message":"nothing to answer"}'
check "C6 AfterAgentResponse without the marker: aw-meta is not called" "$(cat "$CALLS")" ""

# C6: marker tolerance (Stop and AfterAgentResponse)
# row <text> <expected captured reply, "" = not captured>
for ev in AfterAgentResponse Stop; do
  while IFS='|' read -r label text want; do
    clear_lane
    lane "$(jq -nc --arg e "$ev" --arg m "$text" '{hook_event_name: $e, session_id: "s-5", last_assistant_message: $m}')"
    got="$(grep -c '^lane-reply' "$CALLS"):$(cat "$STDIN_SEEN")"
    if [ -n "$want" ]; then exp="1:$want"; else exp="0:"; fi
    check "C6 $ev marker: $label" "$got" "$exp"
  done <<'ROWS'
plain|REPLY TO META: x|x
bold marker|**REPLY TO META:** x|x
quoted|> REPLY TO META: x|x
list item|- REPLY TO META: x|x
star list item|* REPLY TO META: x|x
heading|## REPLY TO META: x|x
indented bold|  **REPLY TO META:** x|x
mid-line text is not a reply|see REPLY TO META: x|
mid-line after a quote mark is not a reply|> see REPLY TO META: x|
ROWS
done

# An answer that owes a reply but has no REPLY TO META: line is visible: trace reply-unmarked and a line in front of the block text
UNMARKED_LINE='Your last answer has no line starting REPLY TO META:, so meta did not get it. End the turn with REPLY TO META: <reply>.'
UNM='{"hook_event_name":"Stop","session_id":"s-5","last_assistant_message":"Rebased, all green."}'
clear_lane; STUB_RC=1 STUB_OUT="owes the meta a reply" lane "$UNM"; RC=$?
check "unmarked answer, lane owes a reply: exit 2, the line then the block text on stderr" "$RC:$(cat "$WORK/err")" "2:$UNMARKED_LINE
owes the meta a reply"
check "unmarked answer, lane owes a reply: trace reply-unmarked" "$(trace)" "meta-lane-gate Stop reply-unmarked"
printf '%s\n' '{"role":"assistant","message":{"content":[{"type":"text","text":"Rebased, all green."}]}}' > "$WORK/tr-unm.jsonl"
clear_lane
OUT="$(jq -nc --arg tp "$WORK/tr-unm.jsonl" '{hook_event_name:"stop",conversation_id:"c-1",loop_count:0,transcript_path:$tp}' | STUB_RC=1 STUB_OUT="owes the meta a reply" AW_META_TEAM=t1 AW_META_LANE=api bash "$CURSOR" "$HOOKS/meta-lane-gate.sh" 2> /dev/null)"
check "unmarked answer through the Cursor adapter: followup_message starts with the line" "$(jq -r .followup_message <<< "$OUT")" "$UNMARKED_LINE
owes the meta a reply"
clear_lane; lane "$UNM"; RC=$?
check "unmarked answer, nothing owed: allowed, no extra line, trace ran" "$RC:$(cat "$WORK/err"):$(trace)" "0::meta-lane-gate Stop ran"
clear_lane; STUB_REPLY_RC=0 STUB_RC=1 STUB_OUT="owes the meta a reply" lane "$STOPR"; RC=$?
check "marked reply, lane still owes (mail arrived mid-turn): no unmarked line, trace ran" "$RC:$(cat "$WORK/err"):$(trace)" "2:owes the meta a reply:meta-lane-gate Stop ran"

# A nested agent's not-own-agent trace does not replace the lane's own trace from this session
nested() { printf '%s' "$2" > "$WORK/in"; AW_META_LANE_PID=999999 AW_META_TEAM=t1 AW_META_LANE=api bash "$HOOKS/$1" 2> /dev/null < "$WORK/in"; }
clear_lane; STUB_RC=1 STUB_OUT="owes the meta a reply" lane "$UNM"
printf 'id-1\n' > "$LS/api"; touch -t 202001010000 "$LS/api"   # it only has to be older than the trace (#5291)
nested meta-lane-gate.sh "$UPS"
check_ps "a nested agent's gate run keeps the lane's reply-unmarked trace (newer than the session id)" "$(trace)" "meta-lane-gate Stop reply-unmarked"
nested session-id-report.sh '{"hook_event_name":"SessionStart","session_id":"s-6"}'
check_ps "a nested agent's session-id-report run keeps it too" "$(trace)" "meta-lane-gate Stop reply-unmarked"
touch "$LS/api"   # a new session id: the old trace is from an earlier session
nested meta-lane-gate.sh "$UPS"
check_ps "a trace older than the session id is replaced by not-own-agent" "$(trace)" "meta-lane-gate UserPromptSubmit not-own-agent"

echo "meta-hooks: $passed passed, $skipped skipped, $failed failed"
exit $fail
