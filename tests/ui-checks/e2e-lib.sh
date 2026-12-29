# tests/ui-checks/e2e-lib.sh — sourced by the end-to-end regression checks (tests/ui-checks/board-e2e.sh). It adds to context-lib.sh (the
# guarded fixture home, the driver dir, $OUT, fail and setup_fail) and xvfb-lib.sh (an Xvfb whose pid the check holds) what a run over the REAL
# binaries needs: `sindri serve` with its Temporal dev server, `sindri-ui` with the UI driver on, and `aw-ui-driver`.
#
#   e2e_init <name>            ctx_init, the pid ledger ($OUT/pids.txt), the results file ($OUT/results.txt), cleanup on EXIT, and INT, TERM and HUP
#                              turned into an exit (130, 143, 129) so the EXIT trap runs for them too
#   e2e_record <pid> <what>    add one process to the pid ledger: "<pid> <start ticks> <what>". The start ticks (/proc/<pid>/stat field 22) tell
#                              the same process from a later one that got its pid
#   e2e_record_serve           record `sindri serve` and its Temporal server from <home>/control.json (call it after every start or restart)
#   e2e_snapshot               record every process of this user that carries this run's tag in its environment: AW_RUN_GUARD=<token> under
#                              scripts/run-test-guard.sh, else this run's AW_SINDRI_HOME. It finds children nobody named (a probe serve started)
#   e2e_app_start [<w> <h>]    Xvfb (xvfb-lib.sh, never xvfb-run), this checkout's sindri-ui in its own process group, the driver ready, the window sized
#   e2e_no_outside_calls       drop the caller's keys and tokens and point Jev at a dead loopback port (e2e_init calls it first)
#   e2e_stub_clis              stubs for codex, cursor-agent, agy, claude and gh first on PATH (in $OUT/stub-bin): each adds its name and arguments, as
#                              one line, to $OUT/cli-calls.txt and exits 1, so no real CLI runs under the owner's sign-in (e2e_init calls it before anything starts)
#   e2e_cli_calls_ok           0 when the stubs got only the calls the check knows (E2E_KNOWN_CLI_CALLS) and got each of them; else the difference is
#                              printed and it returns 1. A new probe somebody adds to serve shows up here
#   e2e_cleanup                the EXIT trap: snapshot, stop the app's group, `fixture down`, reap by AW_SINDRI_HOME (ctx_reap), stop the Xvfb,
#                              remove the run's home and driver dir (BOARD_E2E_KEEP_HOME=1 keeps them)
#   e2e_pids_left [<file>]     print "<pid> <what>" for each ledger process that is still alive; exit 1 when there is one
#   wait_until <secs> <cmd...> run the command every 0.2 s until it succeeds; 1 when the deadline passes. Every wait of a check goes through it or
#                              through the driver's wait-for: a check never sleeps a fixed time
#   d <driver args>            aw-ui-driver, at most 120 s a call; a timeout is a setup failure
#   prove_get <path>           GET as the owner (sindri-prove.sh curl), the body on stdout
#   prove_post <path> <json>   POST as the owner, the body on stdout
#   human <sindri args>        the CLI as the owner (sindri-prove.sh human), the last line of its output on stdout
#   check <id> <title> <fn>    run one check function: "PASS <id> <title>" or "FAIL <id> <title>: <reason>" on stdout and in $OUT/results.txt.
#                              A check function reports a failure with `miss <reason>` and returns 1; it never exits, so the checks after it still run
#   e2e_skip <id> <title> <why>   "SKIP <id> <title>: <why>", for a step this box can't do; it counts as skipped, never as passed
#   e2e_finish                 print the tally "N passed, K skipped, M failed"; exit 0 when none failed, else 1
#   private_tmux_start, private_tmux <args>, private_tmux_stop   a tmux server of the run's own, always by its full socket path (tmux-lib.sh);
#                              e2e_cleanup stops it. Never `tmux -L <name>` and never a TMUX_TMPDIR of your own in a check (#7062)
# Env: BOARD_E2E_FAIL_AT=<check id> fails that check on purpose after its steps (the cleanup proof's failed run).
# Linux only: it reads /proc.
# shellcheck source=context-lib.sh
source "$(dirname "${BASH_SOURCE[0]}")/context-lib.sh"
# shellcheck source=xvfb-lib.sh
source "$(dirname "${BASH_SOURCE[0]}")/xvfb-lib.sh"
# shellcheck source=tmux-lib.sh
source "$(dirname "${BASH_SOURCE[0]}")/tmux-lib.sh"

E2E_PIDS=""
E2E_RESULTS=""
E2E_PASSED=0
E2E_FAILED=0
E2E_SKIPPED=0
E2E_MISS=""

# Nothing the run starts may reach a model, GitHub or Linear. The serve it starts inherits this shell's environment, and with a Jev key in it the
# review page asks the real Jev for its guide (JevReviewGuideClassifier). So: every key and token of the caller's is dropped, and Jev's address is
# a loopback port where nothing listens (AW_JUDGE_JEV_URL takes loopback only), which makes each classifier fall back to its rules.
E2E_DEAD_URL="http://127.0.0.1:9"
e2e_no_outside_calls() {
  unset TYPESAFE_API_KEY ANTHROPIC_API_KEY OPENAI_API_KEY GEMINI_API_KEY GOOGLE_API_KEY LINEAR_API_KEY GH_TOKEN GITHUB_TOKEN \
    AW_FORGE_TOKEN AW_REVIEW_GITHUB_TOKEN
  export AW_JUDGE_JEV_URL="$E2E_DEAD_URL"
}

# What serve asks the agent CLIs for at each start: their model lists (ProbedModelCatalog.cs). Nothing else may run one.
E2E_KNOWN_CLI_CALLS="agy models
codex debug models
cursor-agent --list-models"
e2e_stub_clis() {
  local dir="$OUT/stub-bin" name
  mkdir -p "$dir" && : > "$OUT/cli-calls.txt" || return 1
  for name in codex cursor-agent agy claude gh; do
    # The record's path is quoted into the stub, so it needs nothing from the environment it is started with. A prompt has line ends: they become spaces.
    printf '#!/bin/sh\nline="$(printf "%%s" "%s $*" | tr "\\r\\n" "  ")"\nprintf "%%s\\n" "$line" >> %s\nexit 1\n' "$name" "$(printf '%q' "$OUT/cli-calls.txt")" > "$dir/$name" || return 1
    chmod +x "$dir/$name" || return 1
  done
  export PATH="$dir:$PATH"
  for name in codex cursor-agent agy claude gh; do
    [ "$(command -v "$name")" = "$dir/$name" ] || return 1
  done
}
e2e_cli_calls_ok() {
  local got
  # The fixture puts its own stubs ahead of these for serve (#5650), so what serve asked is in the fixture's record.
  got="$(cat "$OUT/cli-calls.txt" "${AW_SINDRI_HOME:-$OUT}/ui-fixture-agents/calls.txt" 2> /dev/null | sed 's/ *$//' | LC_ALL=C sort -u)"
  [ "$got" != "$E2E_KNOWN_CLI_CALLS" ] || return 0
  LC_ALL=C comm -13 <(printf '%s\n' "$E2E_KNOWN_CLI_CALLS") <(printf '%s\n' "$got") | sed '/^$/d; s/^/unexpected: /'
  LC_ALL=C comm -23 <(printf '%s\n' "$E2E_KNOWN_CLI_CALLS") <(printf '%s\n' "$got") | sed 's/^/never reached the stub: /'
  return 1
}

e2e_init() {
  e2e_no_outside_calls
  # The evidence folder first: it stays, so it is not inside the scratch folder.
  CTXUX_OUT="${CTXUX_OUT:-$(mktemp -d "${TMPDIR:-/tmp}/$1-out-XXXXXX")}" || exit 2
  # run-e2e.sh makes the scratch folder itself and removes it, also after a check that was killed before its EXIT trap ran. Without it the check makes and
  # removes its own.
  if [ -n "${BOARD_E2E_SCRATCH:-}" ]; then
    E2E_SCRATCH="$BOARD_E2E_SCRATCH" E2E_SCRATCH_TOKEN=""
    [ -d "$E2E_SCRATCH" ] || { echo "$1: setup failed: no scratch folder at $E2E_SCRATCH" >&2; exit 2; }
  else
    e2e_scratch_new || { echo "$1: setup failed: no scratch folder" >&2; exit 2; }
  fi
  export TMPDIR="$E2E_SCRATCH"
  ctx_init "$1"
  e2e_stub_clis || setup_fail "could not put the stub CLIs first on PATH ($OUT/stub-bin)"
  E2E_PIDS="$OUT/pids.txt"
  E2E_RESULTS="$OUT/results.txt"
  : > "$E2E_PIDS"
  : > "$E2E_RESULTS"
  trap e2e_cleanup EXIT
  trap 'exit 130' INT
  trap 'exit 143' TERM
  trap 'exit 129' HUP
  [ -r /proc/self/stat ] || setup_fail "the pid ledger needs /proc (Linux only)"
}

# The start time of a pid in clock ticks since boot; empty when it is gone. The command name (field 2) may hold spaces and brackets, so the fields are counted after its last ')'.
e2e_start_ticks() {
  local stat
  stat="$(cat "/proc/$1/stat" 2>/dev/null)" || return 0
  stat="${stat##*) }"
  # shellcheck disable=SC2086 # split into fields on purpose
  set -- $stat
  printf '%s\n' "${20:-}"
}

e2e_record() {
  local pid="$1" what="$2" ticks
  case "$pid" in '' | *[!0-9]*) return 0 ;; esac
  ticks="$(e2e_start_ticks "$pid")"
  [ -n "$ticks" ] || return 0
  grep -q "^$pid $ticks " "$E2E_PIDS" 2>/dev/null || printf '%s %s %s\n' "$pid" "$ticks" "$what" >> "$E2E_PIDS"
}

e2e_record_serve() {
  local control="$AW_SINDRI_HOME/control.json"
  [ -f "$control" ] || return 0
  e2e_record "$(jq -r '.pid // empty' "$control" 2>/dev/null)" "sindri serve"
  e2e_record "$(jq -r '.temporal.pid // empty' "$control" 2>/dev/null)" "temporal server start-dev"
}

e2e_snapshot() {
  local tag dir pid skip=" $$ $BASHPID " p="$$"
  if [ -n "${AW_RUN_GUARD:-}" ]; then tag="AW_RUN_GUARD=$AW_RUN_GUARD"; else tag="AW_SINDRI_HOME=$AW_SINDRI_HOME"; fi
  # The check's own shell and its ancestors are not what the check started.
  while [ -n "$p" ] && [ "$p" -gt 1 ] 2>/dev/null; do
    skip="$skip$p "
    p="$(awk '{ print $4 }' "/proc/$p/stat" 2>/dev/null)"
  done
  for dir in /proc/[0-9]*; do
    pid="${dir#/proc/}"
    case "$skip" in *" $pid "*) continue ;; esac
    [ -O "$dir" ] || continue
    if tr '\0' '\n' 2>/dev/null < "$dir/environ" | grep -qxF "$tag"; then
      e2e_record "$pid" "$(tr '\0' ' ' 2>/dev/null < "$dir/cmdline" | cut -c1-120)"
    fi
  done
  e2e_record_serve
}

e2e_pids_left() {
  local file="${1:-$E2E_PIDS}" pid ticks what left=0
  [ -f "$file" ] || return 0
  while read -r pid ticks what; do
    [ -n "$pid" ] || continue
    if [ "$(e2e_start_ticks "$pid")" = "$ticks" ]; then
      printf '%s %s\n' "$pid" "$what"
      left=1
    fi
  done < "$file"
  return "$left"
}

e2e_app_start() {
  local w="${1:-1680}" h="${2:-1000}"
  [ -n "${AW_SINDRI_UI:-}" ] || setup_fail "AW_SINDRI_UI is not set: build src/Sindri/Aw.Sindri.Ui.Desktop and name its sindri-ui (tests/ui-checks/run-e2e.sh does)"
  [ -x "$AW_SINDRI_UI" ] || setup_fail "no sindri-ui at $AW_SINDRI_UI"
  # A screen larger than the window, whatever DISPLAY the caller has: sizes must be the same everywhere.
  unset DISPLAY
  xvfb_start 2200x1400x24 || setup_fail "no Xvfb display came up"
  trap e2e_cleanup EXIT   # xvfb_start chained its own stop first; e2e_cleanup stops the app before the Xvfb
  e2e_record "$XVFB_PID" "Xvfb $DISPLAY"
  setsid bash "$CTX_ROOT/scripts/sindri-ui-app.sh" > "$OUT/app.log" 2>&1 &
  APP_WRAPPER_PID=$!
  e2e_record "$APP_WRAPPER_PID" "sindri-ui"
  "$DRIVER" ready --wait-ms 120000 > /dev/null 2>&1 || setup_fail "the app's driver never answered (see $OUT/app.log)"
  e2e_record "$(sed -n 's/.*"pid":\([0-9][0-9]*\).*/\1/p' "$AW_UI_DRIVER_DIR/driver.json" 2>/dev/null)" "sindri-ui (driver.json)"
  "$DRIVER" window --width "$w" --height "$h" > /dev/null 2>&1 || setup_fail "could not size the window"
  e2e_snapshot
}

e2e_cleanup() {
  local code=$?
  trap - EXIT INT TERM HUP
  e2e_snapshot
  ( ctx_cleanup ) || [ "$code" -ne 0 ] || code=1   # it exits after an agent call (#5650); the server and the Xvfb below still stop
  private_tmux_stop || true
  xvfb_stop
  if [ -n "$E2E_SCRATCH_TOKEN" ]; then e2e_scratch_remove "$E2E_SCRATCH" "$E2E_SCRATCH_TOKEN" || true; fi
  exit "$code"
}

# The run's scratch folder: the home, the fixture's sessions copy beside it, the driver dir and every other temp file of the run are inside it, so one
# folder is all there is to remove. Its path and its token stay in the variables of the script that made it and are written to no list: a list outlives its
# run, and the next run would remove a home that a person kept. The marker file inside holds the token, so a folder that another run made is refused too.
E2E_SCRATCH_MARKER=".board-e2e-run"
e2e_scratch_new() { # sets E2E_SCRATCH and E2E_SCRATCH_TOKEN
  E2E_SCRATCH="" E2E_SCRATCH_TOKEN="$(cat /proc/sys/kernel/random/uuid)" || return 1
  [ -n "$E2E_SCRATCH_TOKEN" ] || return 1
  E2E_SCRATCH="$(mktemp -d "${TMPDIR:-/tmp}/board-e2e-scratch-XXXXXX")" || return 1
  printf '%s\n' "$E2E_SCRATCH_TOKEN" > "$E2E_SCRATCH/$E2E_SCRATCH_MARKER"
}

# Removes the folder $1 when its marker holds the token $2. Everything else is refused (exit 1) and stays. BOARD_E2E_KEEP_HOME=1 keeps the folder too.
e2e_scratch_remove() {
  local dir="${1:-}" token="${2:-}"
  if [ "${BOARD_E2E_KEEP_HOME:-}" = 1 ]; then echo "kept the scratch folder $dir" >&2; return 0; fi
  if [ -z "$dir" ] || [ -z "$token" ] || [ -L "$dir" ] || [ ! -d "$dir" ] || [ ! -O "$dir" ] || [ -L "$dir/$E2E_SCRATCH_MARKER" ] \
    || [ "$(cat "$dir/$E2E_SCRATCH_MARKER" 2> /dev/null)" != "$token" ]; then
    echo "not removed: '$dir' is not a scratch folder that this run made" >&2
    return 1
  fi
  rm -rf -- "$dir"
}

wait_until() {
  local secs="$1" end
  shift
  end=$(($(date +%s) + secs))
  while :; do
    if "$@"; then return 0; fi
    [ "$(date +%s)" -lt "$end" ] || return 1
    sleep 0.2
  done
}

d() {
  timeout 120 "$DRIVER" "$@"
  local rc=$?
  [ "$rc" -ne 124 ] || setup_fail "the driver timed out: $*"
  return "$rc"
}

prove_get() { bash "$PROVE" curl GET "$1" 2> /dev/null; }
prove_post() { bash "$PROVE" curl POST "$1" "$2" 2> /dev/null; }
human() { bash "$PROVE" human "$@" 2>&1 | tail -n 1; }

miss() {
  E2E_MISS="$*"
  return 1
}

check() {
  local id="$1" title="$2" fn="$3" line
  E2E_MISS=""
  if "$fn" && { [ "${BOARD_E2E_FAIL_AT:-}" != "$id" ] || miss "failed on purpose (BOARD_E2E_FAIL_AT=$id)"; }; then
    line="PASS $id $title"
    E2E_PASSED=$((E2E_PASSED + 1))
  else
    shot "failed-$id"
    line="FAIL $id $title: ${E2E_MISS:-no reason given} (screenshot $OUT/failed-$id.png)"
    E2E_FAILED=$((E2E_FAILED + 1))
  fi
  printf '%s\n' "$line" | tee -a "$E2E_RESULTS"
}

e2e_skip() {
  E2E_SKIPPED=$((E2E_SKIPPED + 1))
  printf 'SKIP %s %s: %s\n' "$1" "$2" "$3" | tee -a "$E2E_RESULTS"
}

e2e_finish() {
  printf '%s passed, %s skipped, %s failed\n' "$E2E_PASSED" "$E2E_SKIPPED" "$E2E_FAILED" | tee -a "$E2E_RESULTS"
  [ "$E2E_FAILED" -eq 0 ]
}
