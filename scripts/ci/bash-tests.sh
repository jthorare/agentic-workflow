#!/usr/bin/env bash
# scripts/ci/bash-tests.sh — run every tracked bash test suite (`git ls-files '*.test.sh'`),
# each in its own process, and fail if any of them fails. The list comes from git, so a
# new suite can't be missed by a glob; a suite is skipped only through EXCLUDED below,
# with its reason.
#
# Every suite runs with a fresh temp HOME and AW_STATE_DIR (see --run-one), never the caller's, and without the lane environment.
#
# Two phases:
#   1. the pool: every suite not in SERIAL, BASH_TESTS_JOBS at a time (default: the CPU
#      count), each with its own log;
#   2. the serial phase: the SERIAL suites, one at a time, after the pool has drained, so
#      a suite that measures time or races signals runs on a quiet machine.
# One line per suite as it starts (`START  par|ser  <path>  <UTC time>`) and one as it finishes
# (`PASS|FAIL  par|ser  <path>  <n>s`), then each failed suite's failing assertions and log tail,
# the slowest suites, and a summary. A suite whose sandbox is back after the runner deleted it
# fails by name: it left a process that still writes there (#5600). One the runner could not delete fails with the delete's own error.
#
# CI runs the list in two jobs: `--platform macos` runs the MACOS suites below, `--platform linux` every other one. Without
# --platform it runs them all, on any computer.
#
# Usage: scripts/ci/bash-tests.sh [--platform linux|macos]              run the suites
#        scripts/ci/bash-tests.sh --only S...  run only these suites (an excluded one is left out with a line)
#        scripts/ci/bash-tests.sh [--platform linux|macos] --list       print the suites it would run
#        scripts/ci/bash-tests.sh [--platform linux|macos] --serial     print "path<TAB>reason" per serial suite
#        scripts/ci/bash-tests.sh --excluded   print "path<TAB>reason" per exclusion
#        scripts/ci/bash-tests.sh --macos      print "pattern<TAB>reason" per macOS entry
# Exit: 0 every suite passed, 1 a suite failed, 2 a usage or configuration error.
#
# Test hooks (scripts/tests/ci-bash-tests.test.sh, never CI): BASH_TESTS_ROOT runs against
# another git checkout, and BASH_TESTS_EXCLUDED / BASH_TESTS_SERIAL / BASH_TESTS_MACOS (path<TAB>reason
# lines) replace the three lists below.
# Bash 3.2 compatible (macOS /bin/bash): xargs -P is the pool, no wait -n or mapfile.
set -uo pipefail

SELF="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/$(basename "${BASH_SOURCE[0]}")"

# Folders of HOME that a tool fills on its own, whatever the suite does. Each is one line here with its reason; the rest of HOME
# is the suite's. A new line needs the path that was seen and the tool that wrote it.
#   .dotnet/            dotnet's first-run sentinels and certificates
#   .nuget/NuGet/       NuGet's user config, made on the first restore (packages stay at the shared cache, checked below)
#   .local/share/NuGet/ NuGet's http cache and migration markers
#   .templateengine/    dotnet's template store, made on first use
#   .aspnet/            ASP.NET's data protection keys, made on first use
#   .npm/               npm's cache and logs, for a suite that unsets npm_config_cache
#   .cache/             the Linux cache folder (XDG): playwright and others
#   Library/Caches/     the macOS cache folder
HOME_ALLOWED=".dotnet/ .nuget/NuGet/ .local/share/NuGet/ .templateengine/ .aspnet/ .npm/ .cache/ Library/Caches/"

# --run-one <mode> <suite> <outdir> <index>: the pool's (and the serial phase's) worker.
# Runs one suite with its own log and writes <index>.rc and <index>.secs next to it.
if [ "${1:-}" = "--run-one" ]; then
  mode="$2" suite="$3" out="$4" idx="$5"
  start=$SECONDS began="$(date +%s)"
  printf 'START %s  %s  %s\n' "$mode" "$suite" "$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  # Fail closed on state: every suite gets its own fresh HOME and AW_STATE_DIR (a temp dir, removed afterwards), whatever the caller
  # exported, so no suite can read or write the real ~/.agentic-workflow or a state dir a caller pointed at. What the real HOME
  # holds for tools stays reachable by explicit pointers (git identity and config, the .NET SDK, the NuGet and npm caches).
  sandbox="$(mktemp -d)" && mkdir -p "$sandbox/home" "$sandbox/state" "$sandbox/tmp" || {
    echo "bash-tests: could not make a sandbox for $suite" > "$out/$idx.log"; echo 2 > "$out/$idx.rc"; echo 0 > "$out/$idx.secs"
    printf 'FAIL  %s  %s  0s  exit 2 (no sandbox)\n' "$mode" "$suite"; exit 0
  }
  printf '%s\n' "$sandbox" >"$out/$idx.sandbox"
  real_home="$HOME"
  [ ! -f "$real_home/.gitconfig" ] || export GIT_CONFIG_GLOBAL="${GIT_CONFIG_GLOBAL:-$real_home/.gitconfig}"
  [ ! -d "$real_home/.dotnet" ] || export DOTNET_ROOT="${DOTNET_ROOT:-$real_home/.dotnet}" PATH="$real_home/.dotnet:$PATH"
  export NUGET_PACKAGES="${NUGET_PACKAGES:-$real_home/.nuget/packages}" npm_config_cache="${npm_config_cache:-$real_home/.npm}"
  # One list of what a suite must not inherit, built as `env -u` flags. Two families:
  #  - the hook and provider overrides the install helpers honour: a caller's must not steer a suite at real files;
  #  - the lane environment: every lane and meta pane exports AW_META_LANE*, AW_META_TEAM, AW_META_DIR, AW_SINDRI_CHILD,
  #    AW_SINDRI_LAUNCH, AW_LAUNCHER_CONFIG, TMUX and TMUX_PANE. Hooks (session-id-report, meta-lane-gate) and meta-launch branch on them, so a
  #    suite run from a lane fails on state it never set. Suites that need one set it themselves.
  # GIT_CONFIG_GLOBAL, DOTNET_ROOT, NUGET_PACKAGES, npm_config_cache and PATH are deliberately kept.
  unset_flags=()
  for v in CLAUDE_SETTINGS_FILE CLAUDE_HOOKS_DIR CLAUDE_DIR CODEX_HOOKS_FILE CODEX_HOME CURSOR_HOOKS_FILE AW_HOOKS_DIR AW_HOOK_ADAPTER_FLAGS AW_HOOK_CAPTURE_DIR \
    AW_META_CONFIG AW_SINDRI_HOME CLAUDE_LOCAL_BIN AW_SINDRI_APP_DIR AW_DESKTOP_APP_OS AW_CS_SKIP_DESKTOP_REGISTER XDG_DATA_HOME \
    AW_META_TEAM AW_META_DIR AW_META_LANE AW_META_LANE_PID AW_META_LANE_AGENT AW_META_LANE_PROC AW_SINDRI_CHILD AW_SINDRI_LAUNCH AW_LAUNCHER_CONFIG TMUX TMUX_PANE AW_TMP_LEAK_SUITES; do
    unset_flags+=(-u "$v")
  done
  # TMPDIR is inside the sandbox too: every `mktemp` a suite (or a hook or tool it runs) makes lands under it and goes with it, so a
  # suite that forgets its trap, or is killed, leaves nothing in /tmp (100k+ stray tmp.* dirs and ~3 GB private NuGet caches did).
  env "${unset_flags[@]}" HOME="$sandbox/home" AW_STATE_DIR="$sandbox/state" TMPDIR="$sandbox/tmp" bash "$suite" >"$out/$idx.log" 2>&1 </dev/null
  rc=$?
  # A suite that restores NuGet packages into its sandbox HOME (NUGET_PACKAGES unset or overridden) fills the disk with a private ~2.7 GB cache.
  if [ -d "$sandbox/home/.nuget/packages" ]; then
    echo "bash-tests: $suite populated a private NuGet cache in its sandbox HOME; keep NUGET_PACKAGES at the shared cache" >>"$out/$idx.log"
    [ "$rc" -ne 0 ] || rc=1
  fi
  # Whatever a suite left at the top of its TMPDIR is a leak: its own cleanup should have removed it. The sandbox delete below hides it
  # from the outer tmp-leak-check, so the runner names it here and fails the suite (#3262).
  note=""
  leaked="$(ls -A "$sandbox/tmp" 2>/dev/null | tr '\n' ' ')"
  if [ -n "$leaked" ]; then
    echo "bash-tests: $suite left in TMPDIR: $leaked" >>"$out/$idx.log"
    [ "$rc" -ne 0 ] || rc=1
    note="  (left files in TMPDIR)"
  fi
  # Whatever is a file in the sandbox HOME or state dir is what the suite writes into the real ones when it is run alone, so it
  # fails here (#6143). A suite sets its own HOME inside its temp dir.
  wrote="$(cd "$sandbox" 2>/dev/null && find home state \( -type f -o -type l \) 2>/dev/null)"
  for allowed in $HOME_ALLOWED; do
    wrote="$(printf '%s\n' "$wrote" | awk -v p="home/$allowed" 'index($0, p) != 1')"
  done
  wrote="$(printf '%s\n' "$wrote" | grep . | head -10 | tr '\n' ' ')"
  if [ -n "$wrote" ]; then
    echo "bash-tests: $suite wrote into HOME or the state dir: $wrote" >>"$out/$idx.log"
    [ "$rc" -ne 0 ] || rc=1
    note="$note  (wrote into HOME)"
  fi
  # What the delete could not remove, for the check at the end: a sandbox that stayed is not one that came back.
  find "$sandbox" -delete 2>"$out/$idx.delete"
  [ -e "$sandbox" ] || : >"$out/$idx.delete"
  # For tmp-leak-check.sh: which suites were running when a stray temp entry was made (#5600).
  [ -z "${AW_TMP_LEAK_SUITES:-}" ] || printf '%s\t%s\t%s\n' "$began" "$(date +%s)" "$suite" >>"$AW_TMP_LEAK_SUITES"
  secs=$((SECONDS - start))
  echo "$rc" >"$out/$idx.rc"; echo "$secs" >"$out/$idx.secs"
  if [ "$rc" -eq 0 ]; then
    printf 'PASS  %s  %s  %ss\n' "$mode" "$suite" "$secs"
  else
    printf 'FAIL  %s  %s  %ss  exit %s%s\n' "$mode" "$suite" "$secs" "$rc" "$note"
  fi
  exit 0
fi

ROOT="${BASH_TESTS_ROOT:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
cd "$ROOT" || exit 2

# Never allow another Git event to run code from the tracked hook directory.
# The runner's synthetic test checkouts may have no hooks at all.
hooks="$(git ls-files -- .githooks)" || exit 2
if [ -n "$hooks" ] || [ -z "${BASH_TESTS_ROOT:-}" ]; then
  if [ "$hooks" != .githooks/pre-commit ] || [ -L .githooks/pre-commit ] || [ ! -f .githooks/pre-commit ] || [ ! -x .githooks/pre-commit ]; then
    echo "FAIL: .githooks must contain only the executable pre-commit file. Remove any extra tracked hooks." >&2
    exit 1
  fi
fi

# path<TAB>reason. Keep this short: every entry is a suite CI does not run.
EXCLUDED=(
  "config/lib/tests/judge-cs-hook-surface.test.sh	needs the .NET SDK to build the C# judge; CI runs it in the dotnet job (step: Hook contract), which changed-areas.sh also selects for a hook, statusline or hook-library change; the local gate runs it directly"
  "config/lib/tests/sindri-cs-hook-surface.test.sh	needs the .NET SDK to build the C# sindri; CI runs it in the dotnet job (step: Hook contract, sindri), which changed-areas.sh also selects for a hook change; the local gate runs it directly"
  "scripts/tests/forge-fixture.test.sh	needs the .NET SDK to build src/Forge; CI runs it in the dotnet job (step: Bash suites that build a .NET tool), which changed-areas.sh also selects for the scripts it tests"
  "scripts/tests/cutover-clean-ts.test.sh	needs the .NET SDK to build src/BugFix; CI runs it in the dotnet job (step: Bash suites that build a .NET tool), which changed-areas.sh also selects for the scripts it tests"
  "scripts/tests/lane-cap-sindri.test.sh	runs dotnet test on three heavy Sindri test classes (40 shards and ConnectionRefresh) and checks their per-test lane cap; the dotnet job's lane-cap check covers it on CI; run it by hand under heavy (#2534)"
)

# path<TAB>reason. Suites that measure wall time or race signals, or that watch state outside
# their own sandbox: they run after the pool, one at a time, so CPU contention or another
# suite's writes can't turn a pass into a failure.
# Everything else must be safe to run beside any other suite (its own mktemp dirs, its
# own HOME or AW_STATE_DIR, stubs on PATH, no fixed ports: scripts/ci/test-ports.sh checks it).
SERIAL=(
  "scripts/tests/agent-token.test.sh	starts a fake HTTP server under a 30 s start budget and sends signals mid-request, asserting the script exits before the fake answers and its curl is gone"
  "scripts/tests/formal-verify-tlc.test.sh	SIGHUPs and TERMs tlc.sh while a real TLC java run is going and asserts the signal exit code (129) and that java and the temp dir are gone; a loaded box lets the run finish first or exit 2"
  "scripts/tests/signal-suites-ignored-hup.test.sh	runs agent-token.test.sh, formal-verify-tlc.test.sh and meta-launch.test.sh again with SIGHUP ignored, so it carries all three timing budgets (#2377, #2566)"
  "scripts/tests/meta-launch.test.sh	drives a pty and asserts the agent, the lane script and the id watcher are gone right after the pty closes; under load they are still alive at the check"
  "config/hooks/tests/failopen.test.sh	SIGTERMs hooks 0.5 s into a 4 s fake-judge wait and runs each hook under a 10 s watchdog; a loaded machine shifts both"
  "config/lib/tests/failopen.test.sh	runs hooks against hung and slow fake judges under a short watchdog (rc=hung) and checks the fail-open path within the hook's own timeout"
  "config/lib/tests/statusline.test.sh	asserts the statusline returns within 1 s while a 3 s scorer runs, then polls a 10 s deadline for the cache"
  "config/hooks/tests/fleet-state.test.sh	asserts every aw:fleet hook event runs under 100 ms (best of 5), which CPU contention from a parallel suite can turn into a false failure"
  "config/hooks/tests/dup-script.test.sh	asserts the duplicate-script gate's no-match path has a median under 20 ms over 50 runs, which CPU contention from a parallel suite can turn into a false failure"
  "config/hooks/tests/retry-guard.test.sh	asserts the retry gate's empty path has a median under 20 ms over 50 runs, which CPU contention from a parallel suite can turn into a false failure"
  "config/hooks/tests/sindri-nudge.test.sh	asserts the nudge gives up within a 300 ms budget (AW_SINDRI_NUDGE_BUDGET_MS) against a 5 s sleeping sindri"
  "config/hooks/tests/sindri-tasks.test.sh	asserts one prompt returns within 500 ms with no sindri on PATH, which CPU contention from a parallel suite can turn into a false failure"
  "config/lib/tests/prompt-sort.test.sh	asserts the hook gives up within a 600 ms budget (AW_PROMPT_SORT_BUDGET_MS) against a 5 s sleeping sorter"
  "config/lib/tests/aw-state-dir-isolation.test.sh	snapshots the real HOME's install-target locations around a sandboxed installer run and fails on any change, so another suite writing there at the same time is a false failure"
  "config/lib/tests/installed-hooks-smoke.test.sh	runs scripts/install-judge-hooks.sh for real and fires the installed hooks against a fake judge under their timeouts; it built judge/dist before the cutover and stays serial until the switch PR rechecks it"
  "config/lib/tests/install-wake-gating.test.sh	runs scripts/install-judge-hooks.sh and the wake-gating hooks against a fake judge under their timeouts; it built judge/ before the cutover and stays serial until the switch PR rechecks it"
  "scripts/tests/aw-run.test.sh	times a 2 s timeout and a 1 s grace, waits 5 s for a zombie the KILL can't remove and sends INT mid-run; a loaded machine shifts the windows"
  "scripts/tests/run-test-guard.test.sh	asserts a 2 s timeout plus 3 s grace returns within 20 s and reaps a daemonized sleep by token; a loaded machine shifts the windows"
  "scripts/tests/aot-smoke-cleanup.test.sh	starts fake serve and temporal processes that ignore TERM and polls up to 15 s per scenario for them to be gone; a loaded machine shifts the windows"
  "scripts/tests/heavy-reclaim-race.test.sh	holds wrapper jobs at a step with stub gates that give up after 5 s and bounds an orphaned-slot wait at 20 s; a loaded machine shifts both"
  "scripts/tests/heavy-mixed-reclaim-race.test.sh	holds a wrapper job and a locks.sh holder at a step with stub gates that give up after 5 s; a loaded machine shifts them"
  "scripts/tests/heavy-reclaim-leftovers.test.sh	bounds each take at 6 s and needs the \"kept\" rows to time out; a loaded machine can push a real take past it"
  "scripts/tests/heavy-dead-holder.test.sh	bounds each take at 6 s and needs the \"kept\" rows to time out; a loaded machine can push a real take past it"
  "scripts/tests/heavy-cap-reserve.test.sh	bounds the wrapper row at 5 s and needs it to time out while waiting; a loaded machine can push a real take past it"
  "scripts/tests/heavy-stale-cap.test.sh	bounds each wrapper row at 5 s and times the cap change against a 0.7 s awk shim; a loaded machine shifts the window"
  "scripts/tests/heavy-full-reserve.test.sh	bounds each locks.sh take at 5 s from outside; a loaded machine can push a real take past it"
  "scripts/tests/heavy-pgid-race.test.sh	bounds each case at 10 s against a 1 s slow setsid/perl stub and the watchdog's 5 s group wait; a loaded machine shifts it (#2799)"
  "scripts/tests/heavy-wrappers-sigint.test.sh	spawns background process groups across heavy.sh and four wrapper scripts, polls heavy-wait with a 10 s deadline, sends SIGINT/SIGTERM and bounds stop/exit windows; CPU contention can turn a pass into a timeout"
  "scripts/tests/install-cs-heavy-sigint.test.sh	spawns install-cs.sh in its own process group, polls heavy-wait with a 10 s deadline, sends SIGINT and enforces a 10 s exit deadline; CPU contention can turn a pass into a timeout"
  "scripts/tests/ci-runner-parity.test.sh	runs heavy-cap-reserve.test.sh (timing-bound, see its row) under a stripped PATH and without /proc/meminfo; in the parallel pool its wrapper row timed out once in 6 runs (#2584)"
  "scripts/tests/aw-pr-watch.test.sh	sends INT and TERM to a polling watcher and asserts a 2 s deadline stops it within 6 s; a loaded machine shifts both"
  "scripts/tests/verify-changed.test.sh	runs a real heavy.sh SIGINT test with a 6 s lock poll and 4..24 s wall-clock stop window; CPU contention can shift the window"
)

# pattern<TAB>reason. The suites that CI runs on macOS and not on Linux: they test what runs on the owner's Macs, or code that
# takes another path there. A pattern is a shell pattern for the whole path. A suite that matches none runs on Linux, and a macOS
# minute costs ten Linux ones, so an entry needs a reason that Linux can't cover.
# The iPhone and Mac box suites (ios-*, mac*, phone-key-times) run on Linux: every Mac tool in them is a stub (mac-stubs.sh).
MACOS=(
  "config/*	the hooks, the statusline and their libraries run on every agent turn on the owner's Macs, with bash 3.2 and BSD tools"
  "providers/tests/*	the provider installers write the owner's Mac setup, and the ios pack and some plugins are installed on macOS only"
  "scripts/tests/install-*.test.sh	the installers take a path of their own on macOS: brew, launchd, app bundles, osx builds, no setsid or timeout"
  "scripts/tests/warp-screen-layout.test.sh	the window tiler and its LaunchAgent exist on macOS only; install.sh skips elsewhere"
  "scripts/tests/meta-launch*.test.sh	opens lanes through the macOS terminal and a pty helper that is compiled there"
  "scripts/tests/meta-version.test.sh	reads the installed aw-meta with BSD tools on macOS"
  "scripts/tests/heavy.test.sh	heavy.sh has no setsid, timeout or /proc on macOS and takes its perl path; ci-runner-parity counts on this run"
  "scripts/tests/heavy-pgid-race.test.sh	the perl process group path of heavy.sh, which macOS takes because it has no setsid"
  "scripts/tests/ci-runner-parity.test.sh	skips its reruns on macOS, because the suites it names run there in this same job"
  "scripts/tests/check-skill-blocks.test.sh	ci-runner-parity counts on its run with the BSD tools"
  "scripts/tests/check-skill-requires.test.sh	ci-runner-parity counts on its run with the BSD tools"
  "scripts/tests/eval-av-fakes.test.sh	ci-runner-parity counts on its run with the BSD tools"
  "scripts/tests/skills-py39.test.sh	checks the skills' Python against the python3 that macOS ships"
)

if [ "${BASH_TESTS_EXCLUDED+set}" = set ]; then
  EXCLUDED=()
  while IFS= read -r line; do [ -n "$line" ] && EXCLUDED+=("$line"); done <<<"$BASH_TESTS_EXCLUDED"
fi
if [ "${BASH_TESTS_SERIAL+set}" = set ]; then
  SERIAL=()
  while IFS= read -r line; do [ -n "$line" ] && SERIAL+=("$line"); done <<<"$BASH_TESTS_SERIAL"
fi
if [ "${BASH_TESTS_MACOS+set}" = set ]; then
  MACOS=()
  while IFS= read -r line; do [ -n "$line" ] && MACOS+=("$line"); done <<<"$BASH_TESTS_MACOS"
fi

usage() { echo "usage: $0 [--platform linux|macos] [--list|--serial] | --only <suite>... | --excluded | --macos" >&2; exit 2; }

platform=""
if [ "${1:-}" = --platform ]; then
  platform="${2:-}"
  case "$platform" in linux|macos) shift 2 ;; *) usage ;; esac
fi

# Reads lines that start with a path and prints those of the chosen platform.
of_platform() {
  local line entry where
  while IFS= read -r line; do
    [ -n "$line" ] || continue
    where=linux
    for entry in ${MACOS[@]+"${MACOS[@]}"}; do
      # shellcheck disable=SC2254 # the entry is a pattern
      case "${line%%	*}" in ${entry%%	*}) where=macos; break ;; esac
    done
    if [ -z "$platform" ] || [ "$platform" = "$where" ]; then printf '%s\n' "$line"; fi
  done
}

paths_of() { local entry; for entry in "$@"; do printf '%s\n' "${entry%%	*}"; done; }

suites() {
  # `|| true`: grep exits 1 when every tracked suite is excluded.
  git ls-files '*.test.sh' | { grep -vxF -f <(paths_of ${EXCLUDED[@]+"${EXCLUDED[@]}"}; echo '//none//') || true; } | of_platform
}
serial() { [ "${#SERIAL[@]}" -eq 0 ] || printf '%s\n' "${SERIAL[@]}" | of_platform; }

only=""
case "${1:-}" in
  --only)
    shift
    [ "$#" -gt 0 ] || usage
    only="$(printf '%s\n' "$@")" ;;
  --list) suites; exit 0 ;;
  --excluded) [ "${#EXCLUDED[@]}" -eq 0 ] || printf '%s\n' "${EXCLUDED[@]}"; exit 0 ;;
  --serial) serial; exit 0 ;;
  --macos) [ "${#MACOS[@]}" -eq 0 ] || printf '%s\n' "${MACOS[@]}"; exit 0 ;;
  "") ;;
  *) usage ;;
esac

jobs="${BASH_TESTS_JOBS:-$(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 2)}"
case "$jobs" in
  ''|*[!0-9]*|0) echo "bash-tests: BASH_TESTS_JOBS must be a positive integer, got '$jobs'" >&2; exit 2 ;;
esac

all="$(suites)"
serial_paths="$(serial | cut -f1)"
# A serial entry must name a suite the runner runs, or a rename would silently move a
# timing-sensitive suite into the pool.
while IFS= read -r p; do
  [ -n "$p" ] || continue
  grep -qxF -- "$p" <<<"$all" \
    || { echo "bash-tests: serial suite '$p' is not a tracked, non-excluded *.test.sh" >&2; exit 2; }
done <<<"$serial_paths"
if [ -n "$only" ]; then
  tracked="$(git ls-files '*.test.sh')"
  while IFS= read -r p; do
    grep -qxF -- "$p" <<<"$tracked" || { echo "bash-tests: '$p' is not a tracked *.test.sh" >&2; exit 2; }
    grep -qxF -- "$p" <<<"$all" || echo "bash-tests: $p is excluded here and does not run"
  done <<<"$only"
  all="$(grep -xF -f <(printf '%s\n' "$only") <<<"$all" || true)"
  serial_paths="$(grep -xF -f <(printf '%s\n' "$only") <<<"$serial_paths" || true)"
fi
pool="$(printf '%s\n' "$all" | { grep -vxF -f <(printf '%s\n' "$serial_paths" '//none//') || true; } | sed '/^$/d')"

OUT="$(mktemp -d)"
trap 'rm -rf "$OUT"' EXIT
began=$SECONDS

# Phase 1: the pool. Index i<n> keeps each suite's files apart; xargs -P bounds the jobs.
i=0
while IFS= read -r s; do
  [ -n "$s" ] || continue
  i=$((i + 1)); printf 'par\t%s\tp%03d\n' "$s" "$i"
done <<<"$pool" >"$OUT/plan"
j=0
while IFS= read -r s; do
  [ -n "$s" ] || continue
  j=$((j + 1)); printf 'ser\t%s\ts%03d\n' "$s" "$j"
done <<<"$serial_paths" >>"$OUT/plan"

# NUL-delimited, so a path with a blank or quote stays one argument.
# Only when the pool has a suite: GNU xargs runs the command once on empty input.
if grep -q '^par' "$OUT/plan"; then
  grep '^par' "$OUT/plan" | cut -f2,3 | tr '\t\n' '\0\0' \
    | xargs -0 -n 2 -P "$jobs" sh -c 'exec bash "$0" --run-one par "$2" "$1" "$3"' "$SELF" "$OUT" \
    || true
fi
# Phase 2: the serial suites, one at a time, after the pool has drained.
while IFS=$'\t' read -r mode s idx; do
  [ "$mode" = ser ] || continue
  bash "$SELF" --run-one ser "$s" "$OUT" "$idx"
done <"$OUT/plan"
wall=$((SECONDS - began))

# Collect. A worker that never wrote its .rc (killed) counts as failed.
failed=()
count=0
: >"$OUT/times"
while IFS=$'\t' read -r mode s idx; do
  count=$((count + 1))
  rc="$(cat "$OUT/$idx.rc" 2>/dev/null || echo missing)"
  # Looked at now, after every suite, so a late write counts too. It stays on disk: tmp-leak-check describes it.
  sandbox="$(cat "$OUT/$idx.sandbox" 2>/dev/null)"
  if [ -n "$sandbox" ] && [ -e "$sandbox" ]; then
    inside="$(cd "$sandbox" 2>/dev/null && find . -mindepth 1 2>/dev/null | LC_ALL=C sort | head -10 | sed 's|^\./||' | tr '\n' ' ')"
    if [ -s "$OUT/$idx.delete" ]; then
      printf '\nbash-tests: the sandbox of %s could not be deleted: %s (%s): %s\n' "$s" "$sandbox" "${inside% }" "$(head -1 "$OUT/$idx.delete")"
    else
      printf '\nbash-tests: %s left a process that wrote to its sandbox after it ended: %s (%s)\n' "$s" "$sandbox" "${inside% }"
    fi
    [ "$rc" != 0 ] || rc=sandbox
  fi
  secs="$(cat "$OUT/$idx.secs" 2>/dev/null || echo 0)"
  printf '%s\t%s\t%s\n' "$secs" "$mode" "$s" >>"$OUT/times"
  if [ "$rc" != 0 ]; then
    failed+=("$s")
    echo
    grep -E 'FAIL|not ok|^  (expected|actual|missing|in):' "$OUT/$idx.log" 2>/dev/null | sed 's/^/      ! /' | head -40
    # The failing assertions first (a long suite's tail can hide them), then the end of the log.
    grep -E 'FAIL|not ok' "$OUT/$idx.log" 2>/dev/null | sed 's/^/      ! /' | head -20
    sed 's/^/      | /' "$OUT/$idx.log" 2>/dev/null | tail -25
  fi
done <"$OUT/plan"

echo
echo "slowest suites:"
sort -t$'\t' -k1,1nr "$OUT/times" | head -8 | while IFS=$'\t' read -r secs mode s; do
  printf '  %5ss  %s  %s\n' "$secs" "$mode" "$s"
done
echo
echo "bash suites: $count run, ${#failed[@]} failed, ${#EXCLUDED[@]} excluded ($(printf '%s\n' "$serial_paths" | sed '/^$/d' | wc -l | tr -d ' ') serial, $jobs jobs, ${wall}s wall)"
for entry in ${EXCLUDED[@]+"${EXCLUDED[@]}"}; do printf '  excluded: %s\n' "${entry%%	*}"; done
if [ "${#failed[@]}" -gt 0 ]; then
  printf '  failed: %s\n' "${failed[@]}"
  exit 1
fi
