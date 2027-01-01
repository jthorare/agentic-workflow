#!/usr/bin/env bash
# Tests for scripts/ci/lane-budgets.mjs — the per-package lane budget check (spec §4b.5,
# .agents/rules/csharp-testing.md "Lane budgets"). It times
# `dotnet test --project <test project> --no-build --configuration <C> --filter-trait "Lane=<lane>" --ignore-exit-code 8`
# per test project, sums the wall clock per package (the deps.yaml projectPrefix, longest
# wins) and fails a package at or over its lane budget. A stub `dotnet` stands in for the SDK.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CHECK="$ROOT/scripts/ci/lane-budgets.mjs"

fail() { echo "FAIL: $*"; exit 1; }

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

# A fixture repo: two packages whose prefixes nest (Aw.Foo, Aw.Foo.Data), a test-support
# project (never run), and a test assembly no package owns (Aw.Architecture.Tests).
make_fixture() {
  local d="$1"
  mkdir -p "$d/tests"
  cat > "$d/deps.yaml" <<'YAML'
version: 1
packages:
  - id: Foo
    kind: package
    tier: 0
    projectPrefix: Aw.Foo
  - id: FooData
    kind: package
    tier: 0
    sublevel: 1
    projectPrefix: Aw.Foo.Data
  - id: Hooks
    kind: shell
YAML
  local p
  for p in Aw.Foo.Tests Aw.Foo.Core.Tests Aw.Foo.Data.Tests Aw.Foo.Testing Aw.Architecture.Tests; do
    mkdir -p "$d/tests/$p"; echo '<Project />' > "$d/tests/$p/$p.csproj"
  done
  cat > "$d/AgenticWorkflow.slnx" <<'XML'
<Solution>
  <Folder Name="/tests/">
    <Project Path="tests/Aw.Foo.Tests/Aw.Foo.Tests.csproj" />
    <Project Path="tests/Aw.Foo.Core.Tests/Aw.Foo.Core.Tests.csproj" />
    <Project Path="tests/Aw.Foo.Data.Tests/Aw.Foo.Data.Tests.csproj" />
    <Project Path="tests/Aw.Foo.Testing/Aw.Foo.Testing.csproj" />
    <Project Path="tests/Aw.Architecture.Tests/Aw.Architecture.Tests.csproj" />
  </Folder>
</Solution>
XML
}

# The stub logs its arguments, sleeps STUB_<project>_<lane> seconds (dots as _), and exits
# STUB_EXIT_<project>_<lane> (default 0).
cat > "$WORK/dotnet" <<'STUB'
#!/usr/bin/env bash
echo "$*" >> "$STUB_LOG"
proj=""; lane=""
while [ $# -gt 0 ]; do
  case "$1" in
    --project) proj="$(basename "$2" .csproj)"; shift ;;
    --filter-trait) lane="${2#Lane=}"; shift ;;
  esac
  shift
done
key="$(echo "${proj}_${lane}" | tr '.' '_')"
s="STUB_${key}"; e="STUB_EXIT_${key}"
o="STUB_OUT_${key}"
[ -z "${!o:-}" ] || cat "${!o}"
sleep "${!s:-0}"
exit "${!e:-0}"
STUB
chmod +x "$WORK/dotnet"

secs_of() { printf '%s\n' "$OUT" | sed -nE "s/^(ok|OVER) +$1 +$2 +([0-9.]+) s .*/\\2/p"; }
at_least() { [ -n "$1" ] && awk -v a="$1" -v b="$2" 'BEGIN { exit !(a + 0 >= b + 0) }'; }

run_check() { # <fixture> [args...]; sets OUT and RC
  local d="$1"; shift
  RC=0
  OUT="$(STUB_LOG="$WORK/log" node "$CHECK" --root "$d" --dotnet "$WORK/dotnet" "$@" 2>&1)" || RC=$?
}

test_sums_each_package_and_passes_under_budget() {
  local d="$WORK/ok"; make_fixture "$d"; : > "$WORK/log"
  export STUB_Aw_Foo_Tests_unit=0.3 STUB_Aw_Foo_Core_Tests_unit=0.3 STUB_Aw_Foo_Data_Tests_integration=0.2
  # Budgets the stubs can't approach: this suite runs in the parallel pool, so only lower
  # bounds on the measured sums are asserted.
  run_check "$d" --budget unit=60,integration=60
  unset STUB_Aw_Foo_Tests_unit STUB_Aw_Foo_Core_Tests_unit STUB_Aw_Foo_Data_Tests_integration
  [ "$RC" -eq 0 ] || fail "under budget must exit 0, got $RC:
$OUT"
  # Foo's unit lane is the sum of its two projects (at least 0.6 s; no upper bound, because
  # this suite runs in the parallel pool); FooData is its own package.
  at_least "$(secs_of Foo unit)" 0.6 || fail "Foo unit should sum both projects (>= 0.6 s):
$OUT"
  printf '%s\n' "$OUT" | has -E '^ok +Foo +unit .* limit 60 s +\(2 projects\)' || fail "Foo unit row should name its limit and 2 projects:
$OUT"
  at_least "$(secs_of FooData integration)" 0.2 || fail "Aw.Foo.Data.Tests should count for FooData (longest prefix):
$OUT"
  printf '%s\n' "$OUT" | has -E '^ok +FooData +integration .*\(1 project\)' || fail "FooData integration is its own one-project row:
$OUT"
  printf '%s\n' "$OUT" | has -E '^ok +\(Aw\.Architecture\.Tests\) +unit' || fail "an unowned test assembly is its own row:
$OUT"
  grep -q 'Aw.Foo.Testing' "$WORK/log" && fail "a *.Testing project is not a test project and must not run"
  grep -q 'Lane=heavy' "$WORK/log" && fail "the heavy lane has no budget and must not run"
  grep -qF -- '--project tests/Aw.Foo.Tests/Aw.Foo.Tests.csproj' "$WORK/log" || fail "dotnet test not called per project:
$(cat "$WORK/log")"
  grep -F -- 'Aw.Foo.Tests.csproj' "$WORK/log" | grep -F -- '--filter-trait Lane=unit' | grep -F -- '--ignore-exit-code 8' | has -F -- '--no-build' \
    || fail "missing lane filter, exit-8 ignore or --no-build:
$(cat "$WORK/log")"
  echo "PASS: test_sums_each_package_and_passes_under_budget"
}

test_a_package_over_budget_warns_with_the_rule_id() {
  local d="$WORK/over"; make_fixture "$d"; : > "$WORK/log"
  # Aw.Foo.Tests is the slower of Foo's two projects, so the fix command names it.
  export STUB_Aw_Foo_Tests_unit=0.6 STUB_Aw_Foo_Core_Tests_unit=0.1
  GITHUB_ACTIONS='' run_check "$d" --budget unit=0.5,integration=5
  [ "$RC" -eq 0 ] || fail "over budget is a warning and must exit 0, got $RC:
$OUT"
  printf '%s\n' "$OUT" | has -E '^OVER +Foo +unit' || fail "the row must still read OVER:
$OUT"
  printf '%s\n' "$OUT" | has -F 'within budget' && fail "a run over budget must not say it is within budget:
$OUT"
  printf '%s\n' "$OUT" | grep -E '^warning: LANE-PKG-001' | grep -F 'Foo' | grep -F 'unit' | grep -F 'limit 0.5 s' \
    | grep -F 'Slowest project: Aw.Foo.Tests' | has -F 'dotnet test --project tests/Aw.Foo.Tests/Aw.Foo.Tests.csproj' \
    || fail "LANE-PKG-001 must name the package, lane, measured s, limit, the slowest project and the fix command:
$OUT"
  printf '%s\n' "$OUT" | has -E '^ok +FooData' || fail "a package under budget still reports ok:
$OUT"
  GITHUB_ACTIONS=true run_check "$d" --budget unit=0.5,integration=5
  printf '%s\n' "$OUT" | has -E '^::warning title=Over the lane budget::LANE-PKG-001 Foo unit' || fail "GitHub must show the warning on the run:
$OUT"
  STUB_EXIT_Aw_Foo_Data_Tests_integration=2 run_check "$d" --budget unit=0.5,integration=5
  unset STUB_Aw_Foo_Tests_unit STUB_Aw_Foo_Core_Tests_unit
  [ "$RC" -eq 1 ] || fail "a failed run still exits 1 when a lane is also over budget, got $RC:
$OUT"
  printf '%s\n' "$OUT" | has -E '^LANE-PKG-002' || fail "the failed run must be named next to the warning:
$OUT"
  echo "PASS: test_a_package_over_budget_warns_with_the_rule_id"
}

test_a_failing_test_run_fails_the_check() {
  local d="$WORK/red"; make_fixture "$d"; : > "$WORK/log"
  export STUB_EXIT_Aw_Foo_Data_Tests_integration=2
  run_check "$d" --budget unit=5,integration=5
  unset STUB_EXIT_Aw_Foo_Data_Tests_integration
  [ "$RC" -eq 1 ] || fail "a failing dotnet test must exit 1, got $RC:
$OUT"
  printf '%s\n' "$OUT" | grep -E '^LANE-PKG-002' | grep -F 'Aw.Foo.Data.Tests' | has -F 'exit 2' \
    || fail "LANE-PKG-002 must name the project and the exit code:
$OUT"
  echo "PASS: test_a_failing_test_run_fails_the_check"
}

test_a_failing_run_names_its_failed_test_past_the_log_lines() {
  local d="$WORK/red-named"; make_fixture "$d"; : > "$WORK/log"
  {
    printf 'failed Aw.Foo.Data.Tests.Widgets.It_breaks (1s 204ms)\n  Assert.True() Failure\n  Expected: True\n'
    for i in $(seq 1 30); do printf '    |   {"timestamp":"2000-01-01T00:00:00.0000000Z","level":"information","message":"line %s"}\n' "$i"; done
    printf 'Test run summary: Failed!\n  total: 2\n  failed: 1\n'
  } > "$WORK/red-named.out"
  export STUB_EXIT_Aw_Foo_Data_Tests_integration=2 STUB_OUT_Aw_Foo_Data_Tests_integration="$WORK/red-named.out"
  run_check "$d" --budget unit=5,integration=5
  unset STUB_EXIT_Aw_Foo_Data_Tests_integration STUB_OUT_Aw_Foo_Data_Tests_integration
  [ "$RC" -eq 1 ] || fail "a failing dotnet test must exit 1, got $RC:
$OUT"
  printf '%s\n' "$OUT" | has -F '    | failed Aw.Foo.Data.Tests.Widgets.It_breaks (1s 204ms)' \
    || fail "LANE-PKG-002 must name the failed test even when log lines fill the run's tail:
$OUT"
  printf '%s\n' "$OUT" | has -F '    |   Assert.True() Failure' || fail "LANE-PKG-002 must show the failed test's message:
$OUT"
  printf '%s\n' "$OUT" | has -F '"timestamp"' && fail "LANE-PKG-002 must leave the host's JSON log lines out:
$OUT"
  echo "PASS: test_a_failing_run_names_its_failed_test_past_the_log_lines"
}

# One failed test as the runner prints it: the name, the assembly, a message and a stack of <frames> lines.
failed_block() { # <name> <frames>
  printf 'failed Aw.Foo.Data.Tests.Widgets.%s (1s 204ms)\n  from /x/Aw.Foo.Data.Tests.dll (net10.0|x64)\n  Assert.True() Failure in %s\n' "$1" "$1"
  local i; for i in $(seq 1 "$2"); do printf '    at Frame%s.Of_%s()\n' "$i" "$1"; done
}

run_red() { # <name> [<exit code>]; the stub prints $WORK/<name>.out and exits with the code (2, failed tests, by default)
  local d="$WORK/$1"; make_fixture "$d"; : > "$WORK/log"
  export STUB_EXIT_Aw_Foo_Data_Tests_integration="${2:-2}" STUB_OUT_Aw_Foo_Data_Tests_integration="$WORK/$1.out"
  run_check "$d" --budget unit=5,integration=5
  unset STUB_EXIT_Aw_Foo_Data_Tests_integration STUB_OUT_Aw_Foo_Data_Tests_integration
  [ "$RC" -eq 1 ] || fail "a failing dotnet test must exit 1, got $RC:
$OUT"
}

count_of() { printf '%s\n' "$OUT" | grep -cF -- "$1" || true; }

test_a_failing_run_prints_each_failed_test_once_and_the_totals() {
  {
    failed_block First 9
    failed_block Second 2
    printf 'skipped Aw.Foo.Data.Tests.Widgets.Not_here\n  no sandbox\n'
    printf '\nTest run summary: Failed!\n  total: 9\n  failed: 2\n  succeeded: 6\n  skipped: 1\n  duration: 3s 010ms\n'
  } > "$WORK/red-two.out"
  run_red red-two
  local name
  for name in First Second; do
    [ "$(count_of "    | failed Aw.Foo.Data.Tests.Widgets.$name (1s 204ms)")" -eq 1 ] || fail "$name must be named once:
$OUT"
    [ "$(count_of "Assert.True() Failure in $name")" -eq 1 ] || fail "$name's message must be printed once:
$OUT"
  done
  printf '%s\n' "$OUT" | has -F 'at Frame1.Of_First()' || fail "the first stack lines must be printed:
$OUT"
  printf '%s\n' "$OUT" | has -F 'at Frame9.Of_First()' && fail "a long stack must be cut:
$OUT"
  printf '%s\n' "$OUT" | has -F '    |   total: 9' || fail "the run's totals must be printed:
$OUT"
  printf '%s\n' "$OUT" | has -F 'Not_here' && fail "a skipped test is not part of a failure:
$OUT"
  echo "PASS: test_a_failing_run_prints_each_failed_test_once_and_the_totals"
}

test_a_failing_run_without_a_failed_test_prints_its_last_40_lines() {
  { printf '  failed to open the port\n'; for i in $(seq 1 60); do printf 'crash line %s.\n' "$i"; done; } > "$WORK/red-crash.out"
  run_red red-crash
  [ "$(count_of '    | crash line ')" -eq 40 ] || fail "a crash must show the last 40 lines:
$OUT"
  printf '%s\n' "$OUT" | has -F 'crash line 21.' || fail "the 40 lines must be the last ones:
$OUT"
  echo "PASS: test_a_failing_run_without_a_failed_test_prints_its_last_40_lines"
}

test_a_failing_run_prints_20_failed_tests_and_counts_the_rest() {
  { for i in $(seq 1 25); do failed_block "Case_$i" 8; done; printf 'Test run summary: Failed!\n  total: 25\n  failed: 25\n'; } > "$WORK/red-many.out"
  run_red red-many
  [ "$(count_of '    | failed Aw.Foo.Data.Tests.Widgets.Case_')" -eq 20 ] || fail "only the first 20 failed tests are printed:
$OUT"
  printf '%s\n' "$OUT" | has -F '    | … and 5 more failed tests' || fail "the rest must be counted:
$OUT"
  printf '%s\n' "$OUT" | has -F '    |   failed: 25' || fail "the totals must follow a long list:
$OUT"
  echo "PASS: test_a_failing_run_prints_20_failed_tests_and_counts_the_rest"
}

test_a_crash_after_a_failed_test_keeps_the_crash_text() {
  { failed_block First 2; printf 'Exit code: 134\n  Error output: Unhandled exception. boom\nTest run summary: Failed!\n  total: 1\n'; } > "$WORK/red-both.out"
  run_red red-both 134
  printf '%s\n' "$OUT" | has -F 'failed Aw.Foo.Data.Tests.Widgets.First' || fail "the failed test must be named:
$OUT"
  printf '%s\n' "$OUT" | has -F 'Unhandled exception. boom' || fail "an exit code other than 2 must show the run's last lines, not only its totals:
$OUT"
  echo "PASS: test_a_crash_after_a_failed_test_keeps_the_crash_text"
}

test_a_message_line_that_starts_with_at_is_not_a_stack_line() {
  {
    printf 'failed Aw.Foo.Data.Tests.Widgets.Rows (3ms)\n  Bad count:\n  at least 3 rows expected\n'
    for i in $(seq 1 7); do printf '  row %s\n' "$i"; done
    printf '    at Frame1.Of_Rows()\nTest run summary: Failed!\n  total: 1\n'
  } > "$WORK/red-at.out"
  run_red red-at
  printf '%s\n' "$OUT" | has -F '    |   row 7' || fail "the whole message must be printed:
$OUT"
  printf '%s\n' "$OUT" | has -F 'at Frame1.Of_Rows()' || fail "the stack must be printed:
$OUT"
  echo "PASS: test_a_message_line_that_starts_with_at_is_not_a_stack_line"
}

test_tool_errors_exit_2() {
  local d="$WORK/bad"; make_fixture "$d"
  run_check "$d" --budget unit=abc
  [ "$RC" -eq 2 ] || fail "a bad --budget must exit 2, got $RC"
  rm "$d/AgenticWorkflow.slnx"
  run_check "$d"
  [ "$RC" -eq 2 ] || fail "a missing solution must exit 2, got $RC"
  run_check "$d" --bogus
  [ "$RC" -eq 2 ] || fail "an unknown flag must exit 2, got $RC"
  run_check "$d" --budget constructor=5
  [ "$RC" -eq 2 ] || fail "an inherited object key is not a lane and must exit 2, got $RC"
  echo "PASS: test_tool_errors_exit_2"
}

test_no_test_project_is_a_tool_error() {
  local d="$WORK/empty"; make_fixture "$d"
  printf '<Solution>\n  <Project Path="src/Aw.Foo/Aw.Foo.csproj" />\n</Solution>\n' > "$d/AgenticWorkflow.slnx"
  run_check "$d"
  [ "$RC" -eq 2 ] || fail "a solution with no *.Tests project must exit 2 (nothing timed is not a pass), got $RC:
$OUT"
  printf '%s\n' "$OUT" | has 'no \*.Tests project' || fail "the error must say there is nothing to time:
$OUT"
  echo "PASS: test_no_test_project_is_a_tool_error"
}

test_path_need_not_be_the_first_attribute() {
  local d="$WORK/attrs"; make_fixture "$d"; : > "$WORK/log"
  printf '<Solution>\n  <Project Type="Classic C#" Path="tests/Aw.Foo.Tests/Aw.Foo.Tests.csproj" />\n</Solution>\n' > "$d/AgenticWorkflow.slnx"
  run_check "$d"
  [ "$RC" -eq 0 ] || fail "expected exit 0, got $RC:
$OUT"
  grep -qF -- '--project tests/Aw.Foo.Tests/Aw.Foo.Tests.csproj' "$WORK/log" || fail "a Project element with Path after another attribute was skipped:
$OUT"
  echo "PASS: test_path_need_not_be_the_first_attribute"
}

test_default_budgets_are_the_rule_numbers() {
  local d="$WORK/defaults"; make_fixture "$d"
  run_check "$d"
  [ "$RC" -eq 0 ] || fail "default run must pass on the instant stub, got $RC:
$OUT"
  # The script's budgets must equal Aw.Kernel.Testing's Lanes.BudgetOf, which the per-test cap reads.
  local unit integration
  unit="$(sed -nE 's/.*TestLane\.Unit => TimeSpan\.FromSeconds\(([0-9]+)\).*/\1/p' "$ROOT/tests/Aw.Kernel.Testing/Lanes.cs")"
  integration="$(sed -nE 's/.*TestLane\.Integration => TimeSpan\.FromSeconds\(([0-9]+)\).*/\1/p' "$ROOT/tests/Aw.Kernel.Testing/Lanes.cs")"
  [ -n "$unit" ] && [ -n "$integration" ] || fail "could not read the budgets from tests/Aw.Kernel.Testing/Lanes.cs"
  printf '%s\n' "$OUT" | has -E "unit .*limit $unit s" || fail "the unit budget must be Lanes.cs's $unit s:
$OUT"
  printf '%s\n' "$OUT" | has -E "integration .*limit $integration s" || fail "the integration budget must be Lanes.cs's $integration s:
$OUT"
  echo "PASS: test_default_budgets_are_the_rule_numbers"
}

test_sindri_ui_budgets_are_130_s_and_17_s() {
  local d="$WORK/sindriui"; make_fixture "$d"
  mkdir -p "$d/tests/Aw.Sindri.Ui.Tests"; echo '<Project />' > "$d/tests/Aw.Sindri.Ui.Tests/Aw.Sindri.Ui.Tests.csproj"
  perl -pi -e 's#^(\s*)</Folder>#$1  <Project Path="tests/Aw.Sindri.Ui.Tests/Aw.Sindri.Ui.Tests.csproj" />\n$1</Folder>#' "$d/AgenticWorkflow.slnx"
  printf '  - id: SindriUi\n    kind: package\n    tier: 4\n    projectPrefix: Aw.Sindri.Ui\n' >> "$d/deps.yaml"
  run_check "$d"
  printf '%s\n' "$OUT" | has -E 'SindriUi +integration +[0-9.]+ s +limit 130 s' || fail "SindriUi's integration limit is 130 s (#2841, 2026-11-12: the slowest of 22 main runs, rounded up to 5 s):
$OUT"
  printf '%s\n' "$OUT" | has -E 'SindriUi +unit +[0-9.]+ s +limit 17 s' || fail "SindriUi's unit limit is 17 s (#1546, 2026-10-31: the slowest of 9 main runs + 25%):
$OUT"
  printf '%s\n' "$OUT" | has -E '^ok +Foo +integration +[0-9.]+ s +limit 60 s' || fail "other packages keep 60 s:
$OUT"
  echo "PASS: test_sindri_ui_budgets_are_130_s_and_17_s"
}

test_sindri_budgets_are_195_s_and_37_s() {
  local d="$WORK/sindri"; make_fixture "$d"
  mkdir -p "$d/tests/Aw.Sindri.Tests"; echo '<Project />' > "$d/tests/Aw.Sindri.Tests/Aw.Sindri.Tests.csproj"
  perl -pi -e 's#^(\s*)</Folder>#$1  <Project Path="tests/Aw.Sindri.Tests/Aw.Sindri.Tests.csproj" />\n$1</Folder>#' "$d/AgenticWorkflow.slnx"
  printf '  - id: Sindri\n    kind: package\n    tier: 4\n    projectPrefix: Aw.Sindri.Tests\n' >> "$d/deps.yaml"
  run_check "$d"
  printf '%s\n' "$OUT" | has -E '^ok +Sindri +integration +[0-9.]+ s +limit 195 s' || fail "Sindri's integration limit is 195 s (#2841, 2026-11-12: the slowest of 22 main runs, rounded up to 5 s):
$OUT"
  printf '%s\n' "$OUT" | has -E 'Sindri +unit +[0-9.]+ s +limit 37 s' || fail "Sindri's unit limit is 37 s (owner, 2026-10-30, #1546):
$OUT"
  printf '%s\n' "$OUT" | has -E '^ok +Foo +integration +[0-9.]+ s +limit 60 s' || fail "other packages keep 60 s:
$OUT"
  echo "PASS: test_sindri_budgets_are_195_s_and_37_s"
}

test_a_listed_test_project_is_its_own_row_outside_the_package_sum() {
  local d="$WORK/engine"; make_fixture "$d"
  local p
  for p in Aw.Sindri.Tests Aw.Sindri.Engine.Tests; do
    mkdir -p "$d/tests/$p"; echo '<Project />' > "$d/tests/$p/$p.csproj"
    perl -pi -e 's#^(\s*)</Folder>#$1  <Project Path="tests/'"$p"'/'"$p"'.csproj" />\n$1</Folder>#' "$d/AgenticWorkflow.slnx"
  done
  printf '  - id: Sindri\n    kind: package\n    tier: 4\n    projectPrefix: Aw.Sindri\n' >> "$d/deps.yaml"
  # Each project is under its own limit; a Sindri sum would count both.
  STUB_Aw_Sindri_Tests_integration=1 STUB_Aw_Sindri_Engine_Tests_integration=1 run_check "$d"
  printf '%s\n' "$OUT" | has -E '^ok +Sindri +integration +[0-9.]+ s +limit 195 s +\(1 project\)' || fail "Aw.Sindri.Tests is the Sindri row on its own (owner, 2026-10-18):
$OUT"
  printf '%s\n' "$OUT" | has -E '^ok +Aw\.Sindri\.Engine\.Tests +integration +[0-9.]+ s +limit 110 s +\(1 project\)' || fail "Aw.Sindri.Engine.Tests is a row of its own, kept out of the Sindri sum (owner, 2026-10-18):
$OUT"
  printf '%s\n' "$OUT" | has -E '^ok +Aw\.Sindri\.Engine\.Tests +unit +[0-9.]+ s +limit 10 s' || fail "the project row keeps the unit limit:
$OUT"
  echo "PASS: test_a_listed_test_project_is_its_own_row_outside_the_package_sum"
}

test_frame_suites_have_separate_180_second_rows() {
  local d="$WORK/frames" p
  make_fixture "$d"
  local projects=(Aw.Sindri.Ui.Frames.Pages.Tests Aw.Sindri.Ui.Frames.Panels.Tests
                  Aw.Sindri.Ui.Frames.Shell.Tests Aw.Sindri.Ui.Frames.Workflows.Tests)
  printf '  - id: SindriUi\n    kind: package\n    tier: 4\n    projectPrefix: Aw.Sindri.Ui\n' >> "$d/deps.yaml"
  for p in Aw.Sindri.Ui.Tests "${projects[@]}"; do
    grep -Fq "Path=\"tests/$p/$p.csproj\"" "$ROOT/AgenticWorkflow.slnx" || fail "CI does not run $p from the solution"
    mkdir -p "$d/tests/$p"; echo '<Project />' > "$d/tests/$p/$p.csproj"
    perl -pi -e 's#^(\s*)</Folder>#$1  <Project Path="tests/'"$p"'/'"$p"'.csproj" />\n$1</Folder>#' "$d/AgenticWorkflow.slnx"
  done
  # One UI thread per assembly and four cores per runner: a fifth assembly only adds start-up time.
  [ "$(grep -c 'Path="tests/Aw\.Sindri\.Ui\.Frames\.' "$ROOT/AgenticWorkflow.slnx")" = "${#projects[@]}" ] || fail "the solution has another number of frame assemblies than ${#projects[@]}"
  run_check "$d"
  [ "$RC" -eq 0 ] || fail "frame fixture failed: $OUT"
  for p in "${projects[@]}"; do
    printf '%s\n' "$OUT" | has -E "^ok +${p//./[.]} +integration +[0-9.]+ s +limit 180 s +\\(1 project\\)" || fail "missing separate 180 s row for $p: $OUT"
  done
  printf '%s\n' "$OUT" | has -E '^ok +SindriUi +integration +[0-9.]+ s +limit 130 s +\(1 project\)' || fail "frame tests counted twice: $OUT"
  echo "PASS: test_frame_suites_have_separate_180_second_rows"
}

test_frame_suites_have_separate_180_second_rows

# A job that "CI result" does not need could go red unnoticed (#5561).
test_ci_times_the_lanes_from_the_test_reports_and_ci_result_needs_every_job() {
  local ci="$ROOT/.github/workflows/ci.yml" jobs needs job step
  jobs="$(awk '/^jobs:/ { on = 1; next } on && /^  [a-z0-9-]+:$/ { sub(/:$/, "", $1); print $1 }' "$ci")"
  needs="$(awk '/^  ci-result:/ { on = 1 } on && /^    needs:/ { gsub(/^ *needs: *\[|\] *$/, ""); gsub(/, */, "\n"); print; exit }' "$ci")"
  for job in $jobs; do
    [ "$job" = ci-result ] || has -x "$job" <<<"$needs" || fail "CI result does not need the job '$job'"
  done
  has -x dotnet-budgets <<<"$jobs" && fail "the dotnet-budgets job is back: it builds and runs every test a second time"
  step="$(awk '/^      - / { if (on) exit; buf = "" } { buf = buf $0 "\n" } /run: node scripts\/ci\/lane-budgets\.mjs --from-results TestResults$/ { on = 1 } END { if (on) printf "%s", buf }' "$ci")"
  [ -n "$step" ] || fail "no step reads the lane times from TestResults"
  has -F 'always()' <<<"$step" || fail "the lane times must be read after a red test run too:
$step"
  echo "PASS: test_ci_times_the_lanes_from_the_test_reports_and_ci_result_needs_every_job"
}

# --- --from-results: the lane times come from the CTRF reports of a test run that is already done ---

# report <dir> <project> <test>...   a test is name:lane:status:start:stop (milliseconds)
report() {
  local dir="$1" project="$2"; shift 2
  mkdir -p "$dir"
  printf '%s\n' "$@" | jq -Rn --arg p "$project" '{results: {
    extra: {suites: [{id: "s", filePath: ("/x/artifacts/bin/" + $p + "/release/" + $p + ".dll")}]},
    tests: [inputs | select(. != "") | split(":") | {name: ($p + "." + .[0]), status: .[2], start: (.[3] | tonumber), stop: (.[4] | tonumber),
      labels: {Lane: .[1]}} + (if .[2] == "failed" then {message: ("broken " + .[0]), trace: "at Frame.Of"} else {} end)]}}' > "$dir/runner_$project.ctrf"
}
# every project of the fixture, with one quick unit test
reports() { local p; for p in Aw.Foo.Tests Aw.Foo.Core.Tests Aw.Foo.Data.Tests Aw.Architecture.Tests; do report "$1" "$p" quick:unit:passed:1000:1100; done; }
run_from() { # <fixture> <results> [args...]; sets OUT, RC and SUMMARY. No dotnet may run.
  local d="$1" r="$2"; shift 2
  RC=0; : > "$WORK/summary"; : > "$WORK/log"
  OUT="$(GITHUB_ACTIONS='' GITHUB_STEP_SUMMARY="$WORK/summary" STUB_LOG="$WORK/log" node "$CHECK" --root "$d" --dotnet "$WORK/dotnet" --from-results "$r" "$@" 2>&1)" || RC=$?
  SUMMARY="$(cat "$WORK/summary")"
  [ ! -s "$WORK/log" ] || fail "--from-results must run no test"
}

test_from_results_counts_overlapping_tests_once() {
  local d="$WORK/fr-union" r="$WORK/fr-union-r"; make_fixture "$d"; reports "$r"
  # 0-4 s, 1-3 s inside it, 3-5 s overlapping, a gap, 7-8 s: 6 s of clock, 9 s when summed. The integration test is not unit time.
  report "$r" Aw.Foo.Tests a:unit:passed:0:4000 b:unit:passed:1000:3000 c:unit:passed:3000:5000 d:unit:skipped:7000:8000 e:integration:passed:0:20000
  run_from "$d" "$r" --budget unit=60,integration=60
  [ "$RC" -eq 0 ] || fail "green reports must exit 0, got $RC:
$OUT"
  # Foo is Aw.Foo.Tests (6 s) and Aw.Foo.Core.Tests (0.1 s)
  [ "$(secs_of Foo unit)" = 6.1 ] || fail "Foo unit must be 6.1 s, the joined intervals of each project:
$OUT"
  [ "$(secs_of Foo integration)" = 20 ] || fail "Foo integration must be 20 s:
$OUT"
  [ "$(secs_of FooData unit)" = 0.1 ] || fail "the project comes from the suite's filePath, and Aw.Foo.Data.Tests is FooData:
$OUT"
  has -F 'Scope: full-solution (4 test projects)' <<<"$SUMMARY" || fail "the step summary must name the scope:
$SUMMARY"
  echo "PASS: test_from_results_counts_overlapping_tests_once"
}

test_from_results_over_budget_warns() {
  local d="$WORK/fr-over" r="$WORK/fr-over-r"; make_fixture "$d"; reports "$r"
  report "$r" Aw.Foo.Data.Tests slow:unit:passed:0:12000
  run_from "$d" "$r"
  [ "$RC" -eq 0 ] || fail "over budget is a warning, got $RC:
$OUT"
  grep -F 'warning: LANE-PKG-001 FooData unit lane: 12 s, limit 10 s' <<<"$OUT" | has -F 'dotnet test --project tests/Aw.Foo.Data.Tests/Aw.Foo.Data.Tests.csproj' \
    || fail "LANE-PKG-001 must name the lane, both times and the command:
$OUT"
  echo "PASS: test_from_results_over_budget_warns"
}

test_from_results_a_failed_test_fails() {
  local d="$WORK/fr-red" r="$WORK/fr-red-r"; make_fixture "$d"; reports "$r"
  report "$r" Aw.Foo.Tests ok:unit:passed:0:10 bad:integration:failed:0:10
  run_from "$d" "$r"
  [ "$RC" -eq 1 ] || fail "a failed test must exit 1, got $RC:
$OUT"
  has -E '^LANE-PKG-002 Aw\.Foo\.Tests: 1 failed test' <<<"$OUT" || fail "LANE-PKG-002 must name the project:
$OUT"
  has -F '| failed Aw.Foo.Tests.bad' <<<"$OUT" && has -F 'broken bad' <<<"$OUT" || fail "the failed test and its message must be printed:
$OUT"
  echo "PASS: test_from_results_a_failed_test_fails"
}

test_from_results_a_project_without_a_report_fails() {
  local d="$WORK/fr-gone" r="$WORK/fr-gone-r"; make_fixture "$d"; reports "$r"
  rm "$r/runner_Aw.Foo.Core.Tests.ctrf"
  run_from "$d" "$r"
  [ "$RC" -eq 1 ] || fail "a missing report must exit 1, got $RC:
$OUT"
  has -E '^LANE-PKG-002 Aw\.Foo\.Core\.Tests: no test report' <<<"$OUT" || fail "the project without a report must be named:
$OUT"
  # a host that died while it wrote
  printf '{"results": {"tests": [' > "$r/runner_Aw.Foo.Core.Tests.ctrf"
  run_from "$d" "$r"
  [ "$RC" -eq 1 ] && has -F 'runner_Aw.Foo.Core.Tests.ctrf' <<<"$OUT" && has -E '^LANE-PKG-002 Aw\.Foo\.Core\.Tests: no test report' <<<"$OUT" \
    || fail "a cut-off report must be named and count as missing, got $RC:
$OUT"
  run_from "$d" "$WORK/none"
  [ "$RC" -eq 1 ] && [ "$(grep -c '^LANE-PKG-002 .*no test report' <<<"$OUT")" -eq 4 ] || fail "without a results folder every project is missing, got $RC:
$OUT"
  echo "PASS: test_from_results_a_project_without_a_report_fails"
}

test_from_results_projects_narrows_the_run() {
  local d="$WORK/fr-some" r="$WORK/fr-some-r"; make_fixture "$d"
  report "$r" Aw.Foo.Tests a:unit:passed:0:10
  run_from "$d" "$r" --projects Aw.Foo.Tests
  [ "$RC" -eq 0 ] || fail "only the listed projects need a report, got $RC:
$OUT"
  has -F 'Scope: affected (1 of 4 test projects). Skipped packages: (Aw.Architecture.Tests), FooData' <<<"$SUMMARY" || fail "the summary must name what was skipped:
$SUMMARY"
  has -E '^ok +FooData' <<<"$OUT" && fail "a skipped package must have no row:
$OUT"
  run_from "$d" "$r" --projects tests/Aw.Foo.Tests/Aw.Foo.Tests.csproj,Aw.Foo.Core.Tests
  [ "$RC" -eq 1 ] && has -E '^LANE-PKG-002 Aw\.Foo\.Core\.Tests: no test report' <<<"$OUT" || fail "a listed project needs its report, got $RC:
$OUT"
  report "$r" Aw.Foo.Data.Tests a:unit:passed:0:10
  run_from "$d" "$r" --projects Aw.Foo.Tests
  [ "$RC" -eq 1 ] && has -F 'Aw.Foo.Data.Tests: has a report but is not in this run' <<<"$OUT" || fail "a report of another run must not pass, got $RC:
$OUT"
  run_from "$d" "$r" --projects Aw.Nope.Tests
  [ "$RC" -eq 2 ] || fail "an unknown project must exit 2, got $RC"
  run_from "$d" "$r" --projects ''
  [ "$RC" -eq 2 ] || fail "an empty list must exit 2, got $RC"
  run_check "$d" --projects Aw.Foo.Tests
  [ "$RC" -eq 2 ] || fail "--projects without --from-results must exit 2, got $RC"
  echo "PASS: test_from_results_projects_narrows_the_run"
}

test_from_results_a_test_without_times_is_a_tool_error() {
  local d="$WORK/fr-drift" r="$WORK/fr-drift-r"; make_fixture "$d"; reports "$r"
  jq 'del(.results.tests[0].start)' "$r/runner_Aw.Foo.Tests.ctrf" > "$WORK/drift" && mv "$WORK/drift" "$r/runner_Aw.Foo.Tests.ctrf"
  run_from "$d" "$r"
  [ "$RC" -eq 2 ] || fail "a report format without start times must not read as 0 s, got $RC:
$OUT"
  echo "PASS: test_from_results_a_test_without_times_is_a_tool_error"
}

test_ci_times_the_lanes_from_the_test_reports_and_ci_result_needs_every_job
test_from_results_counts_overlapping_tests_once
test_from_results_over_budget_warns
test_from_results_a_failed_test_fails
test_from_results_a_project_without_a_report_fails
test_from_results_projects_narrows_the_run
test_from_results_a_test_without_times_is_a_tool_error
test_sums_each_package_and_passes_under_budget
test_sindri_ui_budgets_are_130_s_and_17_s
test_sindri_budgets_are_195_s_and_37_s
test_a_listed_test_project_is_its_own_row_outside_the_package_sum
test_a_package_over_budget_warns_with_the_rule_id
test_a_failing_test_run_fails_the_check
test_a_failing_run_names_its_failed_test_past_the_log_lines
test_a_failing_run_prints_each_failed_test_once_and_the_totals
test_a_failing_run_without_a_failed_test_prints_its_last_40_lines
test_a_failing_run_prints_20_failed_tests_and_counts_the_rest
test_a_crash_after_a_failed_test_keeps_the_crash_text
test_a_message_line_that_starts_with_at_is_not_a_stack_line
test_tool_errors_exit_2
test_no_test_project_is_a_tool_error
test_path_need_not_be_the_first_attribute
test_default_budgets_are_the_rule_numbers
