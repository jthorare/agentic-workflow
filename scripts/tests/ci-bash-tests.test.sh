#!/usr/bin/env bash
# Tests for scripts/ci/bash-tests.sh — the CI bash-suite runner. Its suite list must
# be every tracked *.test.sh, minus excluded ones that each carry a reason, so a new
# suite can't be left out of CI by a glob that didn't match it. Independent suites run
# in a parallel pool; the timing-sensitive ones (SERIAL, each with a reason) run one at
# a time after the pool, alone on the machine.
set -euo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
RUNNER="$ROOT/scripts/ci/bash-tests.sh"

fail() { echo "FAIL: $*"; exit 1; }

test_lists_every_tracked_suite_except_the_excluded() {
  local listed tracked excluded
  listed="$(bash "$RUNNER" --list)"
  excluded="$(bash "$RUNNER" --excluded | cut -f1)"
  tracked="$(git -C "$ROOT" ls-files '*.test.sh')"
  local want
  want="$(comm -23 <(printf '%s\n' "$tracked" | sort) <(printf '%s\n' "$excluded" | sed '/^$/d' | sort))"
  [ "$(printf '%s\n' "$listed" | sort)" = "$want" ] \
    || fail "runner list differs from tracked suites minus exclusions:
$(diff <(printf '%s\n' "$listed" | sort) <(printf '%s\n' "$want") || true)"
  echo "PASS: test_lists_every_tracked_suite_except_the_excluded"
}

test_suites_outside_the_old_globs_are_listed() {
  bash "$RUNNER" --list | has -x 'skills/ui-evidence/scripts/lib/tests/locks.test.sh' \
    || fail "a nested skill suite is not run"
  echo "PASS: test_suites_outside_the_old_globs_are_listed"
}

test_every_exclusion_is_tracked_and_has_a_reason() {
  local path reason
  while IFS=$'\t' read -r path reason; do
    [ -n "$path" ] || continue
    git -C "$ROOT" ls-files --error-unmatch "$path" >/dev/null 2>&1 || fail "excluded suite is not tracked: $path"
    [ "${#reason}" -ge 20 ] || fail "exclusion needs a reason: $path"
  done < <(bash "$RUNNER" --excluded)
  echo "PASS: test_every_exclusion_is_tracked_and_has_a_reason"
}

test_every_serial_suite_is_listed_and_has_a_reason() {
  local path reason listed n=0
  listed="$(bash "$RUNNER" --list)"
  while IFS=$'\t' read -r path reason; do
    [ -n "$path" ] || continue
    n=$((n + 1))
    printf '%s\n' "$listed" | has -xF "$path" || fail "serial suite is not one the runner runs: $path"
    [ "${#reason}" -ge 20 ] || fail "serial suite needs a reason: $path"
  done < <(bash "$RUNNER" --serial)
  [ "$n" -gt 0 ] || fail "no serial suites declared"
  echo "PASS: test_every_serial_suite_is_listed_and_has_a_reason"
}

test_the_timing_sensitive_suites_are_serial() {
  local serial s
  serial="$(bash "$RUNNER" --serial | cut -f1)"
  for s in scripts/tests/agent-token.test.sh \
           config/lib/tests/statusline.test.sh \
           scripts/tests/formal-verify-tlc.test.sh scripts/tests/meta-launch.test.sh; do
    printf '%s\n' "$serial" | has -xF "$s" || fail "timing-sensitive or shared-state suite is not serial: $s"
  done
  echo "PASS: test_the_timing_sensitive_suites_are_serial"
}

# A fixture repo whose suites record when they run. "active-<name>" marker dirs show which
# suites overlap: a parallel suite waits (bounded) until its partner is active too, which
# proves the pool runs them at the same time; a serial suite records any other active
# suite as an overlap.
make_fixture() {
  local d="$1"
  git -C "$d" init -q
  local par='set -u; mkdir "$MARK/active-$1"; i=0
while [ ! -d "$MARK/active-$2" ] && [ ! -e "$MARK/done-$2" ] && [ $i -lt 100 ]; do sleep 0.05; i=$((i + 1)); done
[ -d "$MARK/active-$2" ] && touch "$MARK/saw-$1-$2"
sleep 0.2; touch "$MARK/done-$1"; rmdir "$MARK/active-$1"'
  local ser='set -u; mkdir "$MARK/active-$1"
for a in "$MARK"/active-*; do [ "$a" = "$MARK/active-$1" ] || echo "$1 overlapped ${a##*/active-}" >> "$MARK/overlaps"; done
sleep 0.3
for a in "$MARK"/active-*; do [ "$a" = "$MARK/active-$1" ] || echo "$1 overlapped ${a##*/active-}" >> "$MARK/overlaps"; done
rmdir "$MARK/active-$1"'
  mkdir -p "$d/t"
  printf '%s\n' "set -- p1 p2" "$par" > "$d/t/p1.test.sh"
  printf '%s\n' "set -- p2 p1" "$par" > "$d/t/p2.test.sh"
  printf '%s\n' "set -- s1" "$ser" > "$d/t/s1.test.sh"
  printf '%s\n' "set -- s2" "$ser" > "$d/t/s2.test.sh"
  printf '%s\n' 'echo "should never run"; exit 1' > "$d/t/skipped.test.sh"
  printf '%s\n' 'echo "ok - a path with a space runs"' > "$d/t/with space.test.sh"
  git -C "$d" add t
}

FIXTURE_SERIAL=$'t/s1.test.sh\tfixture: serial because it records overlaps with any other suite\nt/s2.test.sh\tfixture: serial because it records overlaps with any other suite'
FIXTURE_EXCLUDED=$'t/skipped.test.sh\tfixture: excluded, and it fails if it ever runs at all'

run_fixture() { # <fixture dir> <mark dir> [runner args...]
  local d="$1" m="$2"; shift 2
  MARK="$m" BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=4 \
    BASH_TESTS_SERIAL="$FIXTURE_SERIAL" BASH_TESTS_EXCLUDED="$FIXTURE_EXCLUDED" \
    bash "$RUNNER" "$@"
}

# --platform splits the list over the two CI jobs: no suite in both, none in neither.
test_the_two_platforms_split_the_list() {
  local all linux macos
  all="$(bash "$RUNNER" --list | sort)"
  linux="$(bash "$RUNNER" --platform linux --list)" || fail "--platform linux --list exits $?"
  macos="$(bash "$RUNNER" --platform macos --list)" || fail "--platform macos --list exits $?"
  [ -n "$linux" ] && [ -n "$macos" ] || fail "a platform has no suite"
  [ "$(printf '%s\n' "$linux" "$macos" | sort)" = "$all" ] || fail "the two platforms don't add up to the whole list:
$(diff <(printf '%s\n' "$linux" "$macos" | sort) <(printf '%s\n' "$all") || true)"
  [ "$(printf '%s\n' "$(bash "$RUNNER" --platform linux --serial)" "$(bash "$RUNNER" --platform macos --serial)" | sort)" = "$(bash "$RUNNER" --serial | sort)" ] \
    || fail "the two platforms' serial suites don't add up to the serial list"
  # The hook suites need a built aw-hook, so they run in the .NET job through run-native.sh.
  printf '%s\n' "$macos" | has -xF config/lib/tests/statusline.test.sh || fail "the statusline doesn't run on macOS"
  if printf '%s\n' "$all" | has -xF config/hooks/tests/failopen.test.sh; then fail "a hook suite is listed without a built aw-hook"; fi
  if bash "$RUNNER" --platform windows --list >/dev/null 2>&1; then fail "an unknown platform is accepted"; fi
  if bash "$RUNNER" --platform >/dev/null 2>&1; then fail "--platform without a value is accepted"; fi
  echo "PASS: test_the_two_platforms_split_the_list"
}

test_every_macos_entry_matches_a_suite_and_has_a_reason() {
  local pattern reason listed s hit
  listed="$(bash "$RUNNER" --list)"
  while IFS=$'\t' read -r pattern reason; do
    [ "${#reason}" -ge 20 ] || fail "a macOS entry needs a reason: $pattern"
    hit=""
    while IFS= read -r s; do case "$s" in $pattern) hit=1; break ;; esac; done <<<"$listed"
    [ -n "$hit" ] || fail "a macOS entry matches no suite: $pattern"
  done < <(bash "$RUNNER" --macos)
  echo "PASS: test_every_macos_entry_matches_a_suite_and_has_a_reason"
}

# ci-runner-parity skips its reruns on macOS because the pool there runs the same suites, so they stay in one job.
test_the_parity_suite_stays_with_the_suites_it_stands_for() {
  local macos s
  macos="$(bash "$RUNNER" --platform macos --list)"
  for s in scripts/tests/ci-runner-parity.test.sh $(sed -n 's/^SUITES="\(.*\)"$/\1/p' "$ROOT/scripts/tests/ci-runner-parity.test.sh"); do
    printf '%s\n' "$macos" | has -xF "$s" || fail "$s is not on macOS, where ci-runner-parity counts on it"
  done
  echo "PASS: test_the_parity_suite_stays_with_the_suites_it_stands_for"
}

test_a_platform_runs_only_its_own_suites() {
  local d m out rc=0
  d="$(mktemp -d)"; m="$(mktemp -d)"
  make_fixture "$d"
  export BASH_TESTS_MACOS=$'t/s1.test.sh\tfixture: one exact path\nt/with*\tfixture: a pattern'
  out="$(run_fixture "$d" "$m" --platform macos 2>&1)" || rc=$?
  [ "$rc" -eq 0 ] && printf '%s\n' "$out" | has '2 run, 0 failed' || fail "--platform macos: rc $rc: $out"
  printf '%s\n' "$out" | has -E '^PASS +ser +t/s1\.test\.sh' || fail "the macOS serial suite did not run serially: $out"
  printf '%s\n' "$out" | has -E '^PASS +par +t/with space\.test\.sh' || fail "a pattern did not select its suite: $out"
  out="$(run_fixture "$d" "$m" --platform linux 2>&1)" || rc=$?
  [ "$rc" -eq 0 ] && printf '%s\n' "$out" | has '3 run, 0 failed' || fail "--platform linux: rc $rc: $out"
  # A platform with serial suites alone: the pool is empty, and GNU xargs would run its command once on no input.
  BASH_TESTS_MACOS=$'t/s?.test.sh\tfixture: only the serial suites'
  out="$(run_fixture "$d" "$m" --platform macos 2>&1)" || rc=$?
  [ "$rc" -eq 0 ] && printf '%s\n' "$out" | has '2 run, 0 failed' || fail "--platform with an empty pool: rc $rc: $out"
  if printf '%s\n' "$out" | has 'START par'; then fail "an empty pool started something: $out"; fi
  unset BASH_TESTS_MACOS
  rm -rf "$d" "$m"
  echo "PASS: test_a_platform_runs_only_its_own_suites"
}

test_the_two_phases_run_every_suite_once() {
  local d m out rc=0
  d="$(mktemp -d)"; m="$(mktemp -d)"
  make_fixture "$d"
  export BASH_TESTS_MACOS=''
  out="$(run_fixture "$d" "$m" --platform linux --phase pool 2>&1)" || rc=$?
  [ "$rc" -eq 0 ] && printf '%s\n' "$out" | has '3 run, 0 failed' || fail "--phase pool: rc $rc: $out"
  if printf '%s\n' "$out" | has 'START ser'; then fail "the pool phase started a serial suite: $out"; fi
  out="$(run_fixture "$d" "$m" --platform linux --phase serial 2>&1)" || rc=$?
  [ "$rc" -eq 0 ] && printf '%s\n' "$out" | has '2 run, 0 failed' || fail "--phase serial: rc $rc: $out"
  if printf '%s\n' "$out" | has 'START par'; then fail "the serial phase started a pool suite: $out"; fi
  unset BASH_TESTS_MACOS
  out="$(for p in pool serial; do bash "$RUNNER" --platform linux --phase "$p" --list; done | sort)"
  [ "$out" = "$(bash "$RUNNER" --platform linux --list | sort)" ] || fail "the two phases are not the Linux list"
  rc=0; bash "$RUNNER" --phase both >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 2 ] || fail "an unknown phase is a usage error, got $rc"
  rm -rf "$d" "$m"
  echo "PASS: test_the_two_phases_run_every_suite_once"
}

test_ci_runs_both_platforms() {
  local ci="$ROOT/.github/workflows/ci.yml" p job native
  native="$(bash "$ROOT/config/hooks/tests/run-native.sh" --list)"
  has -E 'bash config/hooks/tests/run-native\.sh$' "$ci" || fail "ci.yml doesn't run the hook suites"
  for p in linux macos; do
    job="$(awk -v id="  bash-tests-$p:" '$0 == id {on=1; next} on && /^  [a-z-]+:$/ {exit} on' "$ci")"
    printf '%s\n' "$job" | has -F "scripts/ci/bash-tests.sh --platform $p" || fail "ci.yml has no job that runs the $p suites"
    if [ "$p" = linux ]; then printf '%s\n' "$job" | has -F 'phase: [pool, serial]' || fail "the Linux job does not run both phases"; fi
    if printf '%s\n' "$job" | has -F 'actions/setup-dotnet@'; then fail "bash-tests-$p installs .NET; a suite that builds .NET belongs in the dotnet job"; fi
  done
  while IFS= read -r p; do
    case "$p" in scripts/tests/lane-cap-sindri.test.sh) continue ;; esac   # by hand, under heavy
    # A hook suite runs through run-native.sh: its default list, or named after it.
    if printf '%s\n' "$native" | has -xF "$p"; then continue; fi
    has -E "(^|[[:space:]])bash (config/hooks/tests/run-native\.sh )?$p\$" "$ci" || fail "excluded, and ci.yml runs it nowhere: $p"
  done < <(bash "$RUNNER" --excluded | cut -f1)
  echo "PASS: test_ci_runs_both_platforms"
}

test_pool_runs_in_parallel_and_serial_suites_run_alone() {
  local d m out rc=0
  d="$(mktemp -d)"; m="$(mktemp -d)"
  make_fixture "$d"
  out="$(run_fixture "$d" "$m" 2>&1)" || rc=$?
  [ "$rc" -eq 0 ] || fail "fixture run exited $rc:
$out"
  [ -e "$m/saw-p1-p2" ] && [ -e "$m/saw-p2-p1" ] || fail "parallel suites did not run at the same time:
$out"
  [ ! -e "$m/overlaps" ] || fail "a serial suite overlapped another suite: $(cat "$m/overlaps")"
  printf '%s\n' "$out" | has -E '^PASS +par +t/p1\.test\.sh +[0-9]+s$' || fail "summary lacks a par row with a duration:
$out"
  printf '%s\n' "$out" | has -E '^PASS +ser +t/s2\.test\.sh +[0-9]+s$' || fail "summary lacks a ser row with a duration:
$out"
  if printf '%s\n' "$out" | has 'should never run'; then fail "an excluded suite ran"; fi
  printf '%s\n' "$out" | has -E '^PASS +par +t/with space\.test\.sh +[0-9]+s$' || fail "a suite whose path has a space did not run as one suite:
$out"
  printf '%s\n' "$out" | has '5 run, 0 failed, 1 excluded' || fail "summary counts are wrong:
$out"
  rm -rf "$d" "$m"
  echo "PASS: test_pool_runs_in_parallel_and_serial_suites_run_alone"
}

test_a_failing_suite_fails_the_run_and_shows_its_log() {
  local d m out rc=0
  d="$(mktemp -d)"; m="$(mktemp -d)"
  make_fixture "$d"
  printf '%s\n' 'echo "ok - first"; echo "not ok - boom happened"; exit 3' > "$d/t/p1.test.sh"
  printf '%s\n' 'echo "not ok - serial boom"; exit 4' > "$d/t/s1.test.sh"
  out="$(run_fixture "$d" "$m" 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] || fail "a failing suite must exit 1, got $rc:
$out"
  printf '%s\n' "$out" | has -E '^FAIL +par +t/p1\.test\.sh' || fail "the failing par suite is not reported:
$out"
  printf '%s\n' "$out" | has -E '^FAIL +ser +t/s1\.test\.sh' || fail "the failing ser suite is not reported:
$out"
  printf '%s\n' "$out" | has -F 'not ok - boom happened' || fail "the failing suite's log is not printed"
  printf '%s\n' "$out" | has -F 'exit 3' || fail "the failing suite's exit code is not printed"
  printf '%s\n' "$out" | has '2 failed' || fail "summary does not count the failures:
$out"
  rm -rf "$d" "$m"
  echo "PASS: test_a_failing_suite_fails_the_run_and_shows_its_log"
}

test_every_suite_gets_its_own_fresh_home_and_state_dir_whatever_the_caller_exported() {
  local d m out rc=0 f
  d="$(mktemp -d)"; m="$(mktemp -d)"
  git -C "$d" init -q; mkdir -p "$d/t"
  for f in a b; do
    printf '%s\n' 'echo "$HOME|$AW_STATE_DIR" >> "$MARK/seen"; [ "$HOME" != "$CALLER_HOME" ] && [ "$AW_STATE_DIR" != "$CALLER_STATE" ] && [ -d "$AW_STATE_DIR" ] && [ -d "$HOME" ] && [ -z "$(ls -A "$AW_STATE_DIR")" ]; rc=$?; mkdir -p "$AW_STATE_DIR/dirty"; exit $rc' > "$d/t/$f.test.sh"
  done
  git -C "$d" add t
  out="$(MARK="$m" CALLER_HOME=/caller/home CALLER_STATE=/caller/state HOME=/caller/home AW_STATE_DIR=/caller/state BASH_TESTS_ROOT="$d" \
    BASH_TESTS_JOBS=2 BASH_TESTS_SERIAL="" BASH_TESTS_EXCLUDED="" bash "$RUNNER" 2>&1)" || rc=$?
  [ "$rc" -eq 0 ] || fail "a suite saw the caller's HOME or state dir, or a dirty state dir (exit $rc):
$out"
  [ "$(sort -u "$m/seen" | wc -l | tr -d ' ')" = 2 ] || fail "two suites shared a HOME or state dir: $(cat "$m/seen")"
  rm -rf "$d" "$m"
  echo "PASS: test_every_suite_gets_its_own_fresh_home_and_state_dir_whatever_the_caller_exported"
}

test_a_suites_temp_files_and_nuget_cache_stay_in_its_sandbox() {
  local d m out rc=0 t
  d="$(mktemp -d)"; m="$(mktemp -d)"
  git -C "$d" init -q; mkdir -p "$d/t"
  # An explicit template under $TMPDIR: macOS's bare `mktemp -d` ignores TMPDIR (it uses the per-user /var/folders dir), so it would escape the sandbox on any runner.
  printf '%s\n' 'mkdir "$(mktemp -d "${TMPDIR:-/tmp}/tmp.XXXXXXXX" | tee -a "$MARK/tmpdirs")/leak"; echo "$TMPDIR" >> "$MARK/tmpdir"' > "$d/t/a.test.sh"
  printf '%s\n' 'echo "${NUGET_PACKAGES:-unset}" >> "$MARK/nuget"' > "$d/t/b.test.sh"
  git -C "$d" add t
  out="$(MARK="$m" TMPDIR="$m" NUGET_PACKAGES=/shared/nuget BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=1 BASH_TESTS_SERIAL="" BASH_TESTS_EXCLUDED="" bash "$RUNNER" 2>&1)" || rc=$?
  # a.test.sh leaves its temp dir on purpose, so the run fails as a leak (next test); the sandbox must still be gone afterwards.
  [ "$rc" -eq 1 ] || fail "the run should fail on the left temp dir (exit $rc): $out"
  [ "$(cat "$m/nuget")" = /shared/nuget ] || fail "NUGET_PACKAGES not kept: $(cat "$m/nuget")"
  [ "$(cat "$m/tmpdir")" != "$m" ] || fail "the suite's TMPDIR is the caller's"
  while IFS= read -r t; do [ ! -e "$t" ] || fail "a suite's temp dir outlived it: $t"; done < "$m/tmpdirs"
  [ "$(find "$m" -mindepth 1 -maxdepth 1 -type d | wc -l | tr -d ' ')" = 0 ] || fail "the runner left a directory in the caller's TMPDIR: $(ls "$m")"
  printf '%s\n' 'mkdir -p "$HOME/.nuget/packages/x"' > "$d/t/c.test.sh"; git -C "$d" add t
  rc=0; out="$(MARK="$m" BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=1 BASH_TESTS_SERIAL="" BASH_TESTS_EXCLUDED="" bash "$RUNNER" 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] || fail "a private NuGet cache must fail the suite (exit $rc): $out"
  printf '%s\n' "$out" | has 'private NuGet cache' || fail "the failure does not say why: $out"
  rm -rf "$d" "$m"
  echo "PASS: test_a_suites_temp_files_and_nuget_cache_stay_in_its_sandbox"
}

test_a_suite_that_leaves_a_temp_dir_in_its_tmpdir_fails_with_the_names() {
  local d m out rc=0
  d="$(mktemp -d)"; m="$(mktemp -d)"
  git -C "$d" init -q; mkdir -p "$d/t"
  printf '%s\n' 'mkdir "${TMPDIR:-/tmp}/leaked-by-a"' > "$d/t/a.test.sh"
  printf '%s\n' 'd="$(mktemp -d "${TMPDIR:-/tmp}/tmp.XXXXXXXX")"; rmdir "$d"' > "$d/t/b.test.sh"
  git -C "$d" add t
  out="$(TMPDIR="$m" BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=1 BASH_TESTS_SERIAL="" BASH_TESTS_EXCLUDED="" bash "$RUNNER" 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] || fail "a suite that leaks a TMPDIR entry must fail the run (exit $rc): $out"
  printf '%s\n' "$out" | has 'bash-tests: t/a.test.sh left in TMPDIR: leaked-by-a' || fail "the log line does not name the suite and the entry: $out"
  printf '%s\n' "$out" | has 'FAIL  par  t/a.test.sh .*left files in TMPDIR' || fail "the summary does not mark it as a leak: $out"
  printf '%s\n' "$out" | has 'PASS  par  t/b.test.sh' || fail "a suite that cleans up must still pass: $out"
  rm -rf "$d" "$m"
  echo "PASS: test_a_suite_that_leaves_a_temp_dir_in_its_tmpdir_fails_with_the_names"
}

# #5600: a process that outlives its suite writes into the sandbox after the runner deleted it. The folder comes back in the runner's own
# temp dir, where tmp-leak-check can only say "tmp.XXXXXXXXXX".
# A suite run alone has the real HOME and state dir, so what it leaves in the runner's temp ones is what it writes there (#6143).
test_a_suite_that_writes_into_home_or_the_state_dir_fails_with_the_paths() {
  local d m out rc=0
  d="$(mktemp -d)"; m="$(mktemp -d)"
  git -C "$d" init -q; mkdir -p "$d/t"
  printf '%s\n' 'mkdir -p "$HOME/.claude/hooks" && : > "$HOME/.claude/hooks/x.sh"' > "$d/t/a.test.sh"
  printf '%s\n' 'mkdir -p "$AW_STATE_DIR/s" && : > "$AW_STATE_DIR/s/log"' > "$d/t/b.test.sh"
  printf '%s\n' 'for f in .dotnet/s .nuget/NuGet/NuGet.Config .local/share/NuGet/http-cache/x .templateengine/s .aspnet/s .npm/s .cache/s Library/Caches/s; do mkdir -p "$HOME/$(dirname "$f")" && : > "$HOME/$f"; done; mkdir -p "$HOME/.config/vale"' > "$d/t/c.test.sh"
  printf '%s\n' 'mkdir -p "$HOME/.local/share/other" && : > "$HOME/.local/share/other/f"' > "$d/t/d.test.sh"
  printf '%s\n' 'mkdir -p "$HOME/sub/.cache" && : > "$HOME/sub/.cache/f"' > "$d/t/e.test.sh"
  git -C "$d" add t
  out="$(TMPDIR="$m" BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=1 BASH_TESTS_SERIAL="" BASH_TESTS_EXCLUDED="" bash "$RUNNER" 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] || fail "a suite that writes into HOME must fail the run (exit $rc): $out"
  printf '%s\n' "$out" | has 'bash-tests: t/a.test.sh wrote into HOME or the state dir: home/.claude/hooks/x.sh' || fail "HOME write not named: $out"
  printf '%s\n' "$out" | has 'bash-tests: t/b.test.sh wrote into HOME or the state dir: state/s/log' || fail "state write not named: $out"
  printf '%s\n' "$out" | has 'FAIL  par  t/a.test.sh .*wrote into HOME' || fail "the summary does not mark it: $out"
  printf '%s\n' "$out" | has 'PASS  par  t/c.test.sh' || fail "the listed tool folders and empty dirs are no write: $out"
  printf '%s\n' "$out" | has 'bash-tests: t/d.test.sh wrote into HOME or the state dir: home/.local/share/other/f' || fail "only NuGet is listed under .local/share: $out"
  printf '%s\n' "$out" | has 'FAIL  par  t/e.test.sh' || fail "a listed folder counts only at the top of HOME: $out"
  rm -rf "$d" "$m"
  echo "PASS: test_a_suite_that_writes_into_home_or_the_state_dir_fails_with_the_paths"
}

test_a_sandbox_that_comes_back_after_its_suite_names_that_suite() {
  local d m out back rc=0
  d="$(mktemp -d)"; m="$(mktemp -d)"
  git -C "$d" init -q; mkdir -p "$d/t"
  # a's leftover waits until the sandbox is gone, then writes to its HOME. b keeps the run going until that write is done.
  printf '%s\n' '( i=0; while [ -d "$HOME" ] && [ $i -lt 200 ]; do sleep 0.05; i=$((i + 1)); done; mkdir -p "$HOME/late"; touch "$MARK/wrote" ) >/dev/null 2>&1 &' > "$d/t/a.test.sh"
  printf '%s\n' 'i=0; while [ ! -e "$MARK/wrote" ] && [ $i -lt 200 ]; do sleep 0.05; i=$((i + 1)); done; [ -e "$MARK/wrote" ]' > "$d/t/b.test.sh"
  git -C "$d" add t
  out="$(MARK="$m" TMPDIR="$m" BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=1 BASH_TESTS_SERIAL="" BASH_TESTS_EXCLUDED="" bash "$RUNNER" 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] || fail "a sandbox that came back must fail the run (exit $rc): $out"
  printf '%s\n' "$out" | has -E '^bash-tests: t/a\.test\.sh left a process that wrote to its sandbox after it ended: .*/tmp\.[A-Za-z0-9]+ \(home home/late\)$' || fail "the suite and what is in its sandbox are not named: $out"
  printf '%s\n' "$out" | has -x '  failed: t/a.test.sh' || fail "the suite is not in the failed list: $out"
  if printf '%s\n' "$out" | has 't/b.test.sh left a process'; then fail "a suite that cleaned up was blamed: $out"; fi
  # The runner leaves the sandbox that came back on disk. macOS's mktemp ignores TMPDIR, so there it is not under $m: remove it by its name.
  back="$(sed -n 's/^bash-tests: .* wrote to its sandbox after it ended: \(.*\) (home home\/late)$/\1/p' <<<"$out")"
  case "$back" in */tmp.*) rm -rf "$back/home"; rmdir "$back" ;; *) fail "no sandbox path in: $out" ;; esac
  rm -rf "$d" "$m"
  echo "PASS: test_a_sandbox_that_comes_back_after_its_suite_names_that_suite"
}

# The rows tmp-leak-check reads to name the suites that ran when a leak was made. A suite itself never sees the file.
test_each_suites_start_and_end_go_to_the_leak_checks_file() {
  local d m out rc=0 start end name
  d="$(mktemp -d)"; m="$(mktemp -d)"
  git -C "$d" init -q; mkdir -p "$d/t"
  printf '%s\n' '[ -z "${AW_TMP_LEAK_SUITES+set}" ]' > "$d/t/a.test.sh"
  git -C "$d" add t
  out="$(AW_TMP_LEAK_SUITES="$m/rows" BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=1 BASH_TESTS_SERIAL="" BASH_TESTS_EXCLUDED="" bash "$RUNNER" 2>&1)" || rc=$?
  [ "$rc" -eq 0 ] || fail "the suite saw AW_TMP_LEAK_SUITES (exit $rc): $out"
  IFS=$'\t' read -r start end name < "$m/rows" || fail "no row was written"
  [ "$name" = t/a.test.sh ] && [ "$start" -gt 1700000000 ] && [ "$end" -ge "$start" ] || fail "wrong row: $(cat "$m/rows")"
  rm -rf "$d" "$m"
  echo "PASS: test_each_suites_start_and_end_go_to_the_leak_checks_file"
}

# A sandbox the runner could not delete is a leak too, but no process wrote it back: the line gives the delete's own error.
test_a_sandbox_that_cannot_be_deleted_is_not_blamed_on_a_process() {
  local d m out back rc=0
  if [ "$(id -u)" = 0 ]; then echo "PASS: test_a_sandbox_that_cannot_be_deleted_is_not_blamed_on_a_process (skipped: root deletes anything)"; return; fi
  d="$(mktemp -d)"; m="$(mktemp -d)"
  git -C "$d" init -q; mkdir -p "$d/t"
  printf '%s\n' 'mkdir -p "$HOME/ro/x"; chmod 500 "$HOME/ro"' > "$d/t/a.test.sh"
  git -C "$d" add t
  out="$(TMPDIR="$m" BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=1 BASH_TESTS_SERIAL="" BASH_TESTS_EXCLUDED="" bash "$RUNNER" 2>&1)" || rc=$?
  back="$(sed -n 's/^bash-tests: .*: \([^ ]*\/tmp\.[A-Za-z0-9]*\) (home home\/ro home\/ro\/x).*$/\1/p' <<<"$out")"
  case "$back" in */tmp.*) chmod 700 "$back/home/ro"; rm -rf "$back/home"; rmdir "$back" ;; *) fail "no sandbox path in: $out" ;; esac
  [ "$rc" -eq 1 ] || fail "a sandbox that stays must fail the run (exit $rc): $out"
  if printf '%s\n' "$out" | has 'left a process'; then fail "a sandbox that could not be deleted was blamed on a process: $out"; fi
  printf '%s\n' "$out" | has -E '^bash-tests: the sandbox of t/a\.test\.sh could not be deleted: .*Permission denied' || fail "the suite and the delete's error are not named: $out"
  rm -rf "$d" "$m"
  echo "PASS: test_a_sandbox_that_cannot_be_deleted_is_not_blamed_on_a_process"
}

test_every_suite_prints_when_it_starts() {
  local d out rc=0
  d="$(mktemp -d)"
  git -C "$d" init -q; mkdir -p "$d/t"
  echo true > "$d/t/a.test.sh"; echo true > "$d/t/s.test.sh"
  git -C "$d" add t
  out="$(BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=1 BASH_TESTS_SERIAL=$'t/s.test.sh\tfixture: the serial phase prints its start too' BASH_TESTS_EXCLUDED="" bash "$RUNNER" 2>&1)" || rc=$?
  [ "$rc" -eq 0 ] || fail "fixture run exited $rc: $out"
  printf '%s\n' "$out" | has -E '^START +par +t/a\.test\.sh +20[0-9-]+T[0-9:]+Z$' || fail "no start line for the pool suite: $out"
  printf '%s\n' "$out" | has -E '^START +ser +t/s\.test\.sh +20[0-9-]+T[0-9:]+Z$' || fail "no start line for the serial suite: $out"
  rm -rf "$d"
  echo "PASS: test_every_suite_prints_when_it_starts"
}

test_a_suite_whose_sandbox_cannot_be_made_fails_instead_of_running() {
  local o out
  o="$(mktemp -d)"; : > "$o/x.test.sh"
  # A PATH stub makes mktemp fail the same way on every platform (BSD mktemp ignores a bad TMPDIR and falls back to /tmp).
  mkdir -p "$o/stub"; printf '#!/bin/sh\nexit 1\n' > "$o/stub/mktemp"; chmod +x "$o/stub/mktemp"
  out="$(PATH="$o/stub:$PATH" bash "$RUNNER" --run-one par "$o/x.test.sh" "$o" p001 2>&1)"
  [ "$(cat "$o/p001.rc")" = 2 ] || fail "a missing sandbox must fail the suite (rc file: $(cat "$o/p001.rc" 2>/dev/null)): $out"
  printf '%s\n' "$out" | has 'FAIL  par' || fail "the failure is not reported: $out"
  rm -rf "$o"
  echo "PASS: test_a_suite_whose_sandbox_cannot_be_made_fails_instead_of_running"
}

test_the_sindri_home_and_local_bin_overrides_are_scrubbed_per_suite() {
  local d m out rc=0
  d="$(mktemp -d)"; m="$(mktemp -d)"
  git -C "$d" init -q; mkdir -p "$d/t"
  printf '%s\n' 'echo "${AW_SINDRI_HOME:-unset}|${CLAUDE_LOCAL_BIN:-unset}" >> "$MARK/seen"' > "$d/t/a.test.sh"
  git -C "$d" add t
  out="$(MARK="$m" AW_SINDRI_HOME=/caller/sindri CLAUDE_LOCAL_BIN=/caller/bin BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=1 BASH_TESTS_SERIAL="" BASH_TESTS_EXCLUDED="" bash "$RUNNER" 2>&1)" || rc=$?
  [ "$rc" -eq 0 ] || fail "fixture run exited $rc: $out"
  [ "$(cat "$m/seen")" = "unset|unset" ] || fail "a suite still saw the caller's AW_SINDRI_HOME or CLAUDE_LOCAL_BIN: $(cat "$m/seen")"
  rm -rf "$d" "$m"
  echo "PASS: test_the_sindri_home_and_local_bin_overrides_are_scrubbed_per_suite"
}

test_the_lane_environment_is_stripped_per_suite() {
  local d m out rc=0 v seen
  d="$(mktemp -d)"; m="$(mktemp -d)"
  git -C "$d" init -q; mkdir -p "$d/t"
  # Every variable a lane or meta pane exports, and the runner's own test hooks (#7618); a suite must see none of them, and still see what it legitimately needs.
  printf '%s\n' 'for v in AW_META_TEAM AW_META_DIR AW_META_LANE AW_META_LANE_PID AW_META_LANE_AGENT AW_META_LANE_PROC AW_SINDRI_CHILD AW_SINDRI_LAUNCH AW_LAUNCHER_CONFIG TMUX TMUX_PANE BASH_TESTS_ROOT BASH_TESTS_EXCLUDED BASH_TESTS_SERIAL; do eval "[ -z \"\${$v+x}\" ]" || echo "leaked $v" >> "$MARK/seen"; done
[ -n "${GIT_CONFIG_GLOBAL:-}" ] && [ -n "${PATH:-}" ] || echo "lost a needed variable" >> "$MARK/seen"' > "$d/t/a.test.sh"
  git -C "$d" add t
  out="$(MARK="$m" GIT_CONFIG_GLOBAL=/caller/gitconfig AW_META_TEAM=t AW_META_DIR=/x AW_META_LANE=l AW_META_LANE_PID=1 AW_META_LANE_AGENT=a AW_META_LANE_PROC=p \
    AW_SINDRI_CHILD=1 AW_SINDRI_LAUNCH=x AW_LAUNCHER_CONFIG=/caller/launcher.json TMUX=/tmp/fake,1,0 TMUX_PANE=%1 BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=1 BASH_TESTS_SERIAL="" BASH_TESTS_EXCLUDED="" bash "$RUNNER" 2>&1)" || rc=$?
  [ "$rc" -eq 0 ] || fail "fixture run exited $rc: $out"
  seen="$(cat "$m/seen" 2>/dev/null || true)"
  [ -z "$seen" ] || fail "a suite saw the lane environment: $seen"
  rm -rf "$d" "$m"
  echo "PASS: test_the_lane_environment_is_stripped_per_suite"
}

test_bad_configuration_is_a_tool_error() {
  local d m rc
  d="$(mktemp -d)"; m="$(mktemp -d)"
  make_fixture "$d"
  rc=0; MARK="$m" BASH_TESTS_ROOT="$d" BASH_TESTS_JOBS=0 BASH_TESTS_SERIAL="$FIXTURE_SERIAL" \
    BASH_TESTS_EXCLUDED="$FIXTURE_EXCLUDED" bash "$RUNNER" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 2 ] || fail "BASH_TESTS_JOBS=0 must exit 2, got $rc"
  rc=0; MARK="$m" BASH_TESTS_ROOT="$d" BASH_TESTS_EXCLUDED="$FIXTURE_EXCLUDED" \
    BASH_TESTS_SERIAL=$'t/nope.test.sh\tfixture: a serial path that is not tracked at all' \
    bash "$RUNNER" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 2 ] || fail "an untracked serial suite must exit 2, got $rc"
  rc=0; bash "$RUNNER" --bogus >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 2 ] || fail "an unknown flag must exit 2, got $rc"
  rm -rf "$d" "$m"
  echo "PASS: test_bad_configuration_is_a_tool_error"
}

# CI gives suites /dev/null, so it cannot catch a terminal prompt on a read-only Git object.
test_no_bare_recursive_rm_in_script_suites() {
  local rc=0
  git -C "$ROOT" grep -nE '(^|[^[:alnum:]_])rm[[:space:]]+-[rR][[:space:]]+(--[[:space:]]+)?"[$]' -- 'scripts/tests/*.test.sh' || rc=$?
  case "$rc" in
    0) fail "use rm -rf for temporary fixtures so cleanup cannot prompt on a terminal" ;;
    1) echo "PASS: test_no_bare_recursive_rm_in_script_suites" ;;
    *) fail "could not scan script suites for interactive cleanup" ;;
  esac
}

# #5309: under `set -o pipefail`, `producer | grep -q` fails at random. grep -q exits at the first match, the producer
# dies on the closed pipe, and pipefail turns the match into a failure; a row that fails ON a match then passes.
# pipes_into_grep_q ROOT: one `file:line` per statement of a tracked *.test.sh with pipefail that pipes into a quiet
# grep: grep, egrep, fgrep or rg, also by path or as `\grep`, with -q inside any flag group, --quiet or --silent, quoted or
# not, before or after the pattern. The argument of -e, -f, --regexp and --file is no flag (`grep -e -q`), and a `#` word
# ends the command. In front of it may stand `(`, `{`, `!`, if, while, until, VAR=x, and command, exec, env, timeout, nice,
# nohup, time or stdbuf with their flags and numbers. A statement is a line plus the lines it continues on (a trailing `\`
# or `|`); the line is the statement's first. pipefail counts for the whole file, also from a subshell, when `set` starts a
# statement or follows `;`, `&`, `&&`, `||`, `(`, `{`, then, do or else.
# It fails when awk fails on any file.
# Not read, so a review has to catch them (#5384, #5396): a grep that is not the first command after the pipe (`| { read
# -r x; grep -q y; }`), one named by a variable, a quoted path or a function, a prefix that takes a word (`env -u NAME`,
# `timeout "$n"`), a redirect, a `...` or a $(...) two levels deep between grep and its -q, a string that spans lines
# (as the pattern, or ending on the line of a pipe with a comment), and other readers that stop early (`head -1`, `sed
# q`). A quoted "-e", "-f" or "--" counts as a pattern. It is no shell parser: a pipe in heredoc text, a quoted string
# or a trailing comment counts as code. Comment lines are skipped, and so is WATCHER_TEXT: one line of a PR watcher
# script that two hook suites hand to the hooks as input and never run. (The '' below keeps this file's own copy of that
# line from being a hit.)
WATCHER_TEXT='gh pr view 7 --repo acme/app --json state -q .state | ''grep -q MERGED'
pipes_into_grep_q() {
  local root="$1" f input
  git -C "$root" ls-files '*.test.sh' | while IFS= read -r f; do
    [ -f "$root/$f" ] || continue
    input=""
    case "$f" in config/hooks/tests/dup-script.test.sh | config/hooks/tests/retry-guard.test.sh) input="$WATCHER_TEXT" ;; esac
    awk -v name="$f" -v input="$input" '
      BEGIN {
        sp = "[[:space:]]+"
        # One shell word is made of parts: a plain character, an escaped one, a quoted string, or a $(...). `first` starts
        # a word that is neither a flag nor a comment. `mark` ends the letters of a flag group (the "$n" of -m"$n").
        special = "[:space:]\\\\|;&()<>`\"\047"
        quoted = "[\\\\].|\"([^\"\\\\]|[\\\\].)*\"|\047[^\047]*\047"
        other = quoted "|[$][(]([^()]|[(][^()]*[)])*[)]"
        part = "([^" special "]|" other ")"
        first = "([^" special "#-]|" other ")"
        mark = "([^" special "A-Za-z0-9-]|" other ")"
        # -e and -f take the rest of their word, or else the next word, so no q in there is a flag: `opt` is any other
        # flag letter. A lone `--` is no word here, for what follows it is no flag.
        opt = "[A-Za-dg-z0-9]"
        group = "-" opt "*(" mark part "*|[ef]" part "+|[ef]" sp "(-|" first ")" part "*)?"
        word = "(" first part "*|" group "|--" part "+)"
        prefix = "(([({!]|if|while|until|command|exec|env|timeout|nice|nohup|time|stdbuf|[A-Za-z_][A-Za-z0-9_]*=" part "*|-[^" special "]+|[0-9.]+[smhd]?)" sp ")*"
        quiet = "(^|[^|])[|]&?[[:space:]]*[(]?" prefix "([^[:space:]|;&()<>`\"\047=]*/)?[\\\\]?([ef]?grep|rg)(" sp word ")*" sp "[\"\047]?(-" opt "*q[A-Za-z0-9]*|--quiet|--silent)([^A-Za-z0-9-]|$)"
        # A comment after a trailing pipe. The pipe is outside quotes: `echo "| # |" | ...` holds no comment.
        comment = "^([^\"\047\\\\]|" quoted ")*[|][[:space:]]+#"
        # The long patterns are slow on busybox awk, so a short one in front of each (below) skips most lines.
        setpf = "(^|[;&({]|[|][|]|(^|[;[:space:]])(then|do|else)[[:space:]])[[:space:]]*set" sp "[^;&|]*pipefail"
      }
      function flush(  at) {
        if (input != "" && (at = index(stmt, input)) > 0) stmt = substr(stmt, 1, at - 1) substr(stmt, at + length(input))
        if (stmt ~ setpf) pf = 1
        gsub(/[[:space:]]--(regexp|file)[[:space:]]/, " -e ", stmt)
        if (stmt ~ /[|].*(grep|rg)/ && stmt ~ quiet)
          hits[++n] = name ":" start
        stmt = ""
      }
      /^[[:space:]]*#/ { next }
      {
        line = $0
        if (stmt == "") start = FNR
        more = 0
        if (line ~ /[|][[:space:]]+#/ && match(line, comment)) { line = substr(line, 1, RLENGTH); sub(/[[:space:]]+#$/, "", line) }
        if (line ~ /\\$/) { sub(/\\$/, " ", line); more = 1 }
        else if (line ~ /\|&?[[:space:]]*$/ && line !~ /\|\|[[:space:]]*$/) more = 1
        stmt = stmt line " "
        if (!more) flush()
      }
      END { flush(); if (pf) for (i = 1; i <= n; i++) print hits[i] }' "$root/$f" || exit
  done
}

test_the_grep_q_scan_fails_when_awk_dies_on_one_file() {
  local d f
  d="$(mktemp -d)"
  git -C "$d" init -q . && mkdir -p "$d/t"
  for f in a b c; do echo 'set -o pipefail' > "$d/t/$f.test.sh"; done
  git -C "$d" add -A
  if (
    # shellcheck disable=SC2317 # called by the scan
    awk() { case "${!#}" in */b.test.sh) return 2 ;; esac; command awk "$@"; }
    pipes_into_grep_q "$d"
  ); then fail "awk died on the second of three suites and the scan still passed"; fi
  echo "PASS: test_the_grep_q_scan_fails_when_awk_dies_on_one_file"
}

test_no_suite_with_pipefail_pipes_into_grep_q() {
  local d hits want n set
  # The scan itself, on a planted repo: lines 3 to 18 are hits, one per form; the lines after them are safe. GREP stands
  # for grep, so these lines are not hits in this file.
  d="$(mktemp -d)"
  git -C "$d" init -q . && mkdir -p "$d/t"
  sed 's/GREP/grep/' > "$d/t/a.test.sh" <<'SH'
#!/usr/bin/env bash
set -euo pipefail
printf '%s\n' "$out" | GREP -q 'x'
echo "$out" | GREP -Fq x
echo "$out" | GREP -qF x
echo "$out" | GREP -qE 'x|y'
echo "$out" | GREP -qx -- "$want"
echo "$out" | GREP --quiet x
echo "$out" | GREP -i -q x || exit 1
echo "$out" | GREP -m 1 -q x
echo "$out" | LC_ALL=C GREP -q x
echo "$out" | { GREP -q x; }
if ! sed -n 1p f | fGREP -q"$x"; then exit 1; fi
some_command |
  GREP -q x
some_command --flag \
  | GREP -q x
some_command |& GREP -q x
# echo "$out" | GREP -q commented
GREP -q x <<< "$out"
echo "$out" | GREP x > /dev/null
echo "$out" | GREP -c x
echo "$out" | GREP -- --quieter
true || GREP -q x file
true ||
  GREP -q x file
SH
  # The forms of #5384: lines 3 to 15 are hits, and so are the last three statements; the lines between are safe. RG stands for rg.
  sed 's/GREP/grep/; s/RG/rg/' > "$d/t/b.test.sh" <<'SH'
#!/usr/bin/env bash
set -euo pipefail
echo "$out" | GREP -m1q x
echo "$out" | GREP x -q
echo "$out" | GREP -e x -q
echo "$out" | GREP -F 'x | y' --quiet
echo "$out" | GREP -i "$want" -q
echo "$out" | /usr/bin/GREP -q x
echo "$out" | timeout 5 GREP -q x
echo "$out" | timeout -k 1 5s GREP -q x
echo "$out" | LC_ALL=C env -i GREP -q x
echo "$out" | if GREP -q x; then :; fi
echo "$out" | while GREP -q x; do break; done
echo "$out" | RG -q x
echo "$out" | RG x --quiet
echo "$out" | GREP -- -q
echo "$out" | GREP -c -- x -q
echo "$out" | GREP 'x -q'
echo "$out" | GREP x | sort -q
echo "$out" | mygrep -q x
echo "$out" | xargs GREP -q x
echo "$out" | GREP x > f; GREP -q x f
echo "$out" | GREP x > f && GREP x f -q
echo "$out" | while read -r w; do GREP -q "$w" f; done
[ "$(echo "$out" | GREP -c x)" -eq 1 ]
[ `echo "$out" | GREP -c x` -eq 1 ]
echo "a | # b"
GREP -q x f
echo "| # | x |" | GREP -q x
some_command | # a note
  GREP -q x
some_command 'a | # b' | # a note | # and another
  GREP -q x
SH
  # The forms of #5396: lines 3 to 37 are hits, and so is the statement on lines 38 and 39; the lines after them are safe.
  sed 's/GREP/grep/' > "$d/t/c.test.sh" <<'SH'
#!/usr/bin/env bash
set -euo pipefail
echo "$out" | until GREP -q x; do :; done
echo "$out" | command GREP -q x
echo "$out" | exec GREP -q x
echo "$out" | nice -n 5 GREP -q x
echo "$out" | nohup GREP -q x
echo "$out" | time -p GREP -q x
echo "$out" | stdbuf -oL GREP -q x
echo "$out" | (GREP -q x)
echo "$out" | ( GREP -q x )
echo "$out" | if ! GREP -q x; then :; fi
echo "$out" | \GREP -q x
echo "$out" | eGREP -q x
echo "$out" | GREP --color=never -q x
echo "$out" | GREP --silent x
echo "$out" | GREP x - -q
echo "$out" | GREP -qe x
echo "$out" | GREP -Fe x -q
echo "$out" | GREP -ex -q
echo "$out" | GREP -e -q -q
echo "$out" | GREP -f "$list" -q
echo "$out" | GREP --regexp x -q
echo "$out" | GREP --regexp=x -q
echo "$out" | GREP --file "$list" -q
echo "$out" | X=$(pwd) GREP -q x
echo "$out" | GREP -m$((n)) -q x
echo "$out" | GREP $(pattern) -q
echo "$out" | GREP -e"a\"b" -q
echo "$out" | GREP "a\"b" -q
echo "$out" | GREP a\ b -q
echo "$out" | GREP x\|y -q
echo "$out" | GREP "x" "-q"
echo "$out" | GREP x '--quiet'
echo "$out" | GREP x#y -q
echo "$out" | GREP '#' -q
echo "$out" | GREP \# -q
echo it\'s | # a note
  GREP -q x
echo "$out" | GREP -e -q f
echo "$out" | GREP -F -e -q
echo "$out" | GREP -eq
echo "$out" | GREP -f -q
echo "$out" | GREP --regexp -q
echo "$out" | GREP --file -q
echo "$out" | GREP -- --regexp -q
echo "$out" | GREP -e "-q"
echo "$out" | GREP -- '-q'
echo "$out" | GREP 'x' '--quieter'
echo "$out" | GREP "a\" -q "
echo "$out" | GREP x  # not -q
echo "$out" | GREP -e x # not -q
SH
  printf '#!/usr/bin/env bash\ncd x && set -o pipefail\necho x | %s -q x\n' grep > "$d/t/pf-and.test.sh"
  printf '#!/usr/bin/env bash\nset -e \\\n  -o pipefail\necho x | %s -q x\n' grep > "$d/t/pf-continued.test.sh"
  printf '#!/usr/bin/env bash\nset -e; set -o pipefail\necho x | %s -q x\n' grep > "$d/t/pf-semicolon.test.sh"
  # More places where `set` starts a command: each of these files has one hit, on its last line. The two pf-no files have none.
  n=0
  for set in 'x || set -o pipefail' 'x & set -o pipefail' '(set -o pipefail; x)' '{ set -o pipefail; }' \
    'if x; then set -o pipefail; fi' 'while x; do set -o pipefail; done' 'if x; then y; else set -o pipefail; fi' \
    $'x || \\\n  set -o pipefail' $'if x\nthen set -o pipefail; fi'; do
    n=$((n + 1)); printf '#!/usr/bin/env bash\n%s\necho x | %s -q x\n' "$set" grep > "$d/t/pf-in-$n.test.sh"
  done
  printf '#!/usr/bin/env bash\nx | set -o pipefail\necho x | %s -q x\n' grep > "$d/t/pf-no-pipe.test.sh"
  printf '#!/usr/bin/env bash\necho "undo set pipefail"\necho x | %s -q x\n' grep > "$d/t/pf-no-word.test.sh"
  printf '#!/usr/bin/env bash\nset -eu\necho "set pipefail"\necho x | %s -q x\n' grep > "$d/t/pf-in-text.test.sh"
  printf '#!/usr/bin/env bash\nset -eu\necho x | %s -q x\n' grep > "$d/t/no-pipefail.test.sh"
  printf '#!/usr/bin/env bash\nset -euo pipefail\necho x | %s -q x\n' grep > "$d/t/not-a-suite.sh"
  git -C "$d" add -A
  hits="$(pipes_into_grep_q "$d")"
  want="$(for n in 3 4 5 6 7 8 9 10 11 12 13 14 16 18; do echo "t/a.test.sh:$n"; done
    for n in 3 4 5 6 7 8 9 10 11 12 13 14 15 29 30 32; do echo "t/b.test.sh:$n"; done
    for n in $(seq 3 38); do echo "t/c.test.sh:$n"; done
    echo "t/pf-and.test.sh:3"; echo "t/pf-continued.test.sh:4"
    for n in 1:3 2:3 3:3 4:3 5:3 6:3 7:3 8:4 9:4; do echo "t/pf-in-${n%:*}.test.sh:${n#*:}"; done; echo "t/pf-semicolon.test.sh:3")"
  [ "$hits" = "$want" ] || fail "the grep -q scan on the planted suite (< want, > got):
$(diff <(printf '%s\n' "$want") <(printf '%s\n' "$hits") || true)"
  # The tree: no tracked suite has one.
  hits="$(pipes_into_grep_q "$ROOT")"
  [ -z "$hits" ] || fail "a suite with pipefail pipes into grep -q (#5309): use a here-string (grep -q x <<< \"\$out\"), capture the command's output first, or pipe into \`has\` (scripts/lib/test-grep.sh).
The scan reads heredoc text, quoted strings and trailing comments as code: if the line is only text, reword it or keep the pipe and the grep apart ('| ''grep').
$hits"
  echo "PASS: test_no_suite_with_pipefail_pipes_into_grep_q"
}

test_no_bare_recursive_rm_in_script_suites
test_lists_every_tracked_suite_except_the_excluded
test_suites_outside_the_old_globs_are_listed
test_every_exclusion_is_tracked_and_has_a_reason
test_every_serial_suite_is_listed_and_has_a_reason
test_the_timing_sensitive_suites_are_serial
test_the_two_platforms_split_the_list
test_every_macos_entry_matches_a_suite_and_has_a_reason
test_the_parity_suite_stays_with_the_suites_it_stands_for
test_a_platform_runs_only_its_own_suites
test_the_two_phases_run_every_suite_once
test_ci_runs_both_platforms
test_pool_runs_in_parallel_and_serial_suites_run_alone
test_a_failing_suite_fails_the_run_and_shows_its_log
test_every_suite_gets_its_own_fresh_home_and_state_dir_whatever_the_caller_exported
test_a_suites_temp_files_and_nuget_cache_stay_in_its_sandbox
test_a_suite_that_leaves_a_temp_dir_in_its_tmpdir_fails_with_the_names
test_a_suite_that_writes_into_home_or_the_state_dir_fails_with_the_paths
test_a_sandbox_that_comes_back_after_its_suite_names_that_suite
test_each_suites_start_and_end_go_to_the_leak_checks_file
test_a_sandbox_that_cannot_be_deleted_is_not_blamed_on_a_process
test_every_suite_prints_when_it_starts
test_a_suite_whose_sandbox_cannot_be_made_fails_instead_of_running
test_the_sindri_home_and_local_bin_overrides_are_scrubbed_per_suite
test_the_lane_environment_is_stripped_per_suite
test_bad_configuration_is_a_tool_error
test_the_grep_q_scan_fails_when_awk_dies_on_one_file
test_no_suite_with_pipefail_pipes_into_grep_q
