#!/usr/bin/env bash
# scripts/ci/sandbox-tests.sh — run the test classes that need a real bubblewrap sandbox or a real socat, and fail when
# one of their tests did not run (#5640). The main "dotnet test" step has neither tool, so it skips them in a green run.
#
# Usage: scripts/ci/sandbox-tests.sh <main-results-dir> <out-dir>   (the solution is already built in Release)
#   <main-results-dir> holds the CTRF reports of the main test run: a test skipped there for want of bwrap or socat whose
#   class is not listed below fails the step, so a new sandbox class can't go unrun.
# Exit: 0 every listed class ran and nothing in it was skipped; 1 otherwise; 2 usage.
set -uo pipefail
[ "$#" -eq 2 ] || { echo "usage: $0 <main-results-dir> <out-dir>" >&2; exit 2; }
main="$1" out="$2"

classes='
Aw.Sindri.Tests Sandbox.Bubblewrap.BubblewrapSandboxContractTests
Aw.Sindri.Tests Sandbox.Bubblewrap.BubblewrapLoginCanaryTests
Aw.Sindri.Tests Sandbox.Bubblewrap.BubblewrapHumanTokenCanaryTests
Aw.Sindri.Tests Sandbox.Bubblewrap.BubblewrapLinkedPathsTests
Aw.Sindri.Tests Sandbox.Bubblewrap.BubblewrapSecretsTests
Aw.Sindri.Tests Sandbox.Bubblewrap.SeparateLoginHooksRunCanaryTests
Aw.Sindri.Tests Sandbox.SandboxExecSurvivesThreadTests
Aw.Sindri.Tests CheckSandbox.CheckAgainFindsWhatALaunchFindsTests
Aw.Sindri.Tests Sandbox.Egress.EgressInitRunTests
Aw.Sindri.Tests Sandbox.Egress.EgressIntegrationTests
Aw.Context.Tests Infrastructure.GraphifyProcessDieWithParentTests
Aw.CodeIndex.Tests Graph.GraphProcessDieWithParentTests
'
# Tests of classes not listed here whose skip names one of the tools and is right on Linux. One exact test name a line.
#   PlanSandbox..._unsupported_platform_...: runs only where neither bubblewrap nor Seatbelt is registered.
expected='
Aw.Sindri.Tests.PlanSandbox.PlanSandboxTests.PlanSandbox_in_the_product_host_on_an_unsupported_platform_is_refused_with_014
'
listed="$(awk 'NF { print $1 "." $2 }' <<<"$classes")"
fail=0
mkdir -p "$out"

for project in $(awk 'NF { print $1 }' <<<"$classes" | sort -u); do
  filters=()
  while read -r name; do filters+=("$name"); done < <(awk -v p="$project" '$1 == p { print p "." $2 }' <<<"$classes")
  dotnet test --project "tests/$project" --no-build --configuration Release --results-directory "$out/$project" \
    --report-xunit-ctrf --filter-class "${filters[@]}" || fail=1
done

# rows <dir>: one "status<TAB>class<TAB>test<TAB>message" line per test of every CTRF report under <dir>.
rows() {
  find "$1" -name '*.ctrf*' -type f -exec jq -r '.results.tests[]
    | [.status, (.name | sub("\\(.*"; "") | sub("\\.[^.]*$"; "")), .name, (.message // "")] | @tsv' {} +
}
ran="$(rows "$out")"
while read -r class; do
  awk -F'\t' -v c="$class" '$1 == "passed" && $2 == c { found = 1 } END { exit !found }' <<<"$ran" \
    || { echo "sandbox-tests: no test of $class passed"; fail=1; }
done <<<"$listed"
while IFS=$'\t' read -r status _ name message; do
  [ "$status" = skipped ] || continue
  echo "sandbox-tests: skipped: $name: $message"; fail=1
done <<<"$ran"

before="$(rows "$main")"
[ -n "$before" ] || { echo "sandbox-tests: no CTRF report under $main"; fail=1; }
while IFS=$'\t' read -r status class name message; do
  [ "$status" = skipped ] || continue
  grep -qiE 'bwrap|bubblewrap|socat' <<<"$message" || continue
  grep -qxF "$name" <<<"$expected" && continue
  grep -qxF "$class" <<<"$listed" || { echo "sandbox-tests: $name is skipped for want of a tool ($message) and $class is not listed"; fail=1; }
done <<<"$before"

[ "$fail" -eq 0 ] && echo "sandbox-tests: every listed class ran, none skipped"
exit "$fail"
