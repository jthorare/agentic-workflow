#!/usr/bin/env bash
# tests/ui-checks/run-e2e.sh — runs the end-to-end regression check (tests/ui-checks/board-e2e.sh) the only way it may run: under
# scripts/run-test-guard.sh, with this checkout's own binaries, and then proves that nothing the run started is still alive.
# Run it as `heavy tests/ui-checks/run-e2e.sh` where the heavy wrapper is installed, so it holds a slot of the heavy-job lock.
# Heavy lane: by hand only, by a lane or the owner on their own box, never on CI (.agents/rules/csharp-testing.md "Lanes"). It starts the real
# `sindri serve` with Temporal, `sindri-ui` under its own Xvfb and `aw-ui-driver`; the forge is the file-backed fake and no model is called.
#
#   tests/ui-checks/run-e2e.sh [--build] [--runs N] [--timeout SECS] [--out DIR] [-- <command...>]
#     --build          build the four projects first (Aw.Sindri.Host, Aw.Sindri.Ui.Desktop, Aw.UiDriver.Cli, Aw.Forge.Host; debug), each through
#                      `heavy --light` when the heavy wrapper is installed ($AW_HEAVY, else $AW_STATE_DIR/bin-r1b/heavy), else plain dotnet
#     --runs N         run the whole check N times in a row (default 1); each run has its own home, display and output folder
#     --timeout SECS   the guard's wall-clock limit for one run (default 900): at the limit the guard stops the run, exit 124
#     --out DIR        where each run's folder goes (run-1, run-2, ...: screenshots, logs, pids.txt, results.txt); default a new temp dir
#     -- <command...>  run this instead of the check (phone-e2e.sh and the cleanup proofs use it); it gets the same environment and the same pid report
# After each run it prints one line per process the run recorded, "gone <pid> <what>" or "ALIVE <pid> <what>", and the run's result line.
# Exit: 0 every run passed and left nothing; 1 a check failed; 2 the setup broke or usage; 3 a recorded process outlived its run; 124 a timeout; 137 the check was killed;
# 130, 143 or 129 when INT, TERM or HUP stopped it (the run is stopped, its pids are still listed, and no further run starts).
# Env: SINDRI, AW_SINDRI_UI, AW_UI_DRIVER_BIN, AW_FORGE_FAKE name other binaries; BOARD_E2E_FAIL_AT=<check id> fails that check on purpose.
set -uo pipefail
unset TMUX

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
runs=1; limit=900; out=""; build=0
usage="usage: run-e2e.sh [--build] [--runs N] [--timeout SECS] [--out DIR] [-- <command...>]"
while [ $# -gt 0 ]; do
  case "$1" in
    --build) build=1; shift ;;
    --runs) [ $# -ge 2 ] || { echo "run-e2e: --runs needs a number ($usage)" >&2; exit 2; }; runs=$2; shift 2 ;;
    --timeout) [ $# -ge 2 ] || { echo "run-e2e: --timeout needs seconds ($usage)" >&2; exit 2; }; limit=$2; shift 2 ;;
    --out) [ $# -ge 2 ] || { echo "run-e2e: --out needs a folder ($usage)" >&2; exit 2; }; out=$2; shift 2 ;;
    --) shift; break ;;
    -h | --help) sed -n '2,19p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "run-e2e: unknown option $1 ($usage)" >&2; exit 2 ;;
  esac
done
case "$runs$limit" in *[!0-9]* | "") echo "run-e2e: --runs and --timeout are whole numbers ($usage)" >&2; exit 2 ;; esac
[ "$runs" -ge 1 ] || { echo "run-e2e: --runs is at least 1" >&2; exit 2; }
own_command=0
if [ $# -gt 0 ]; then command=("$@"); own_command=1; else command=(bash "$ROOT/tests/ui-checks/board-e2e.sh"); fi

if [ "$build" = 1 ]; then
  heavy="${AW_HEAVY:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/bin-r1b/heavy}"
  for project in src/Sindri/Aw.Sindri.Host src/Sindri/Aw.Sindri.Ui.Desktop src/UiDriver/Aw.UiDriver.Cli src/Forge/Aw.Forge.Host; do
    echo "run-e2e: building $project" >&2
    if [ -x "$heavy" ]; then "$heavy" --light dotnet build "$ROOT/$project" -nologo -v q >&2; else dotnet build "$ROOT/$project" -nologo -v q >&2; fi \
      || { echo "run-e2e: the build of $project failed" >&2; exit 2; }
  done
fi

bin="$ROOT/artifacts/bin"
export SINDRI="${SINDRI:-$bin/Aw.Sindri.Host/debug/sindri}"
export AW_SINDRI_UI="${AW_SINDRI_UI:-$bin/Aw.Sindri.Ui.Desktop/debug/sindri-ui}"
export AW_UI_DRIVER_BIN="${AW_UI_DRIVER_BIN:-$bin/Aw.UiDriver.Cli/debug/aw-ui-driver}"
export AW_FORGE_FAKE="${AW_FORGE_FAKE:-$bin/Aw.Forge.Host/debug/aw-forge-fake}"
if [ "$own_command" = 0 ]; then   # a command of the caller's own needs none of them
  for built in "$SINDRI" "$AW_SINDRI_UI" "$AW_UI_DRIVER_BIN" "$AW_FORGE_FAKE"; do
    [ -x "${built%% *}" ] || { echo "run-e2e: no binary at ${built%% *} (run with --build, or build it through heavy)" >&2; exit 2; }
  done
fi

[ -n "$out" ] || out="$(mktemp -d "${TMPDIR:-/tmp}/board-e2e-XXXXXX")" || exit 2
mkdir -p "$out" || exit 2
# shellcheck source=e2e-lib.sh
source "$ROOT/tests/ui-checks/e2e-lib.sh"   # for e2e_pids_left and e2e_scratch_* only: it starts nothing

worst=0
stopped=0
for n in $(seq 1 "$runs"); do
  dir="$out/run-$n"
  mkdir -p "$dir" || exit 2
  # The path and its token live in this script only, never in a file, so this run can remove only the folder it makes here.
  e2e_scratch_new || { echo "run-e2e: no scratch folder" >&2; exit 2; }
  started=$(date +%s)
  # The guard runs in the background so this script can pass a signal on: INT, TERM or HUP here becomes a TERM to the guard (a background job of
  # a script ignores INT), which stops the run's process group and sweeps what is left; the pid report below still prints.
  CTXUX_OUT="$dir" BOARD_E2E_SCRATCH="$E2E_SCRATCH" "$ROOT/scripts/run-test-guard.sh" --timeout "$limit" -- "${command[@]}" &
  guard=$!
  trap 'stopped=130; kill -TERM "$guard" 2> /dev/null' INT
  trap 'stopped=143; kill -TERM "$guard" 2> /dev/null' TERM
  trap 'stopped=129; kill -TERM "$guard" 2> /dev/null' HUP
  while :; do
    wait "$guard"
    code=$?
    kill -0 "$guard" 2> /dev/null || break
  done
  trap - INT TERM HUP
  [ "$stopped" = 0 ] || code=$stopped
  took=$(($(date +%s) - started))
  left=0
  if [ -f "$dir/pids.txt" ]; then
    alive="$(e2e_pids_left "$dir/pids.txt")" || left=1
    while read -r pid ticks what; do
      [ -n "$pid" ] || continue
      if printf '%s\n' "$alive" | grep -q "^$pid "; then echo "ALIVE $pid $what"; else echo "gone $pid $what"; fi
    done < "$dir/pids.txt"
  else
    echo "run-e2e: run $n recorded no pid ($dir/pids.txt is missing)" >&2
  fi
  [ "$left" = 1 ] || e2e_scratch_remove "$E2E_SCRATCH" "$E2E_SCRATCH_TOKEN"
  echo "run $n: exit $code in ${took}s, $(grep -c . "$dir/pids.txt" 2> /dev/null || echo 0) process(es) recorded, $([ "$left" = 0 ] && echo "none left" || echo "SOME LEFT") (output in $dir)"
  [ "$left" = 0 ] || code=3
  [ "$code" -le "$worst" ] || worst=$code
  [ "$stopped" = 0 ] || break
done
exit "$worst"
