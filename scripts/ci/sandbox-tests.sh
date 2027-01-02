#!/usr/bin/env bash
# scripts/ci/sandbox-tests.sh — run the test classes that need a real bubblewrap sandbox or a real socat, and fail when
# one of their tests did not run (#5640). The main "dotnet test" step has neither tool, so it skips them in a green run.
#
# Usage: scripts/ci/sandbox-tests.sh [--projects A,B | --canary-only] <main-results-dir | -> <out-dir>
#        scripts/ci/sandbox-tests.sh --skips-only <main-results-dir>   only the check of the main run's skips (below)
#        scripts/ci/sandbox-tests.sh --list-projects                   the tests/ folders with a listed class
#   The test projects are already built in Release: all of them, those of --projects, or Aw.Sindri.Tests for --canary-only.
#   --projects     only the listed classes of these projects (names or tests/ folders; one without a listed class is refused)
#   --canary-only  only SeparateLoginHooksRunCanaryTests: the real hooks in a real sandbox, for a change of hooks or judge
#   <main-results-dir> holds the CTRF reports of the main test run: a test skipped there for want of bwrap or socat whose
#   class is not listed below fails the step, so a new sandbox class can't go unrun. With --canary-only the folder may hold no
#   report, because such a change can reach no test project. `-` leaves the check out: in ci.yml the main run is on other
#   runners, and each of them does it with --skips-only.
# Exit: 0 every listed class ran and nothing in it was skipped; 1 otherwise; 2 usage.
set -uo pipefail
usage() { echo "usage: $0 [--projects A,B | --canary-only] <main-results-dir | -> <out-dir> | --skips-only <main-results-dir> | --list-projects" >&2; exit 2; }
only="" canary=0 skips_only=0 list=0
case "${1:-}" in
  --projects) [ -n "${2:-}" ] || usage; only="$2"; shift 2 ;;
  --canary-only) canary=1; shift ;;
  --skips-only) skips_only=1; [ "$#" -eq 2 ] && [ "$2" != - ] || usage; set -- "$2" "" ;;
  --list-projects) list=1; [ "$#" -eq 1 ] || usage; set -- - "" ;;
esac
[ "$#" -eq 2 ] || usage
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
if [ "$list" = 1 ]; then awk 'NF { print "tests/" $1 }' <<<"$classes" | sort -u; exit 0; fi
listed="$(awk 'NF { print $1 "." $2 }' <<<"$classes")"
run="$classes"
if [ "$canary" = 1 ]; then
  run="$(grep 'SeparateLoginHooksRunCanaryTests$' <<<"$classes")"
elif [ -n "$only" ]; then
  run=""
  for project in ${only//,/ }; do
    rows="$(awk -v p="${project##*/}" '$1 == p' <<<"$classes")"
    [ -n "$rows" ] || { echo "sandbox-tests: $project has no listed class" >&2; exit 2; }
    run="$run$rows"$'\n'
  done
fi
[ "$skips_only" = 0 ] || run=""
fail=0
[ "$skips_only" = 1 ] || mkdir -p "$out"

for project in $(awk 'NF { print $1 }' <<<"$run" | sort -u); do
  filters=()
  while read -r name; do filters+=("$name"); done < <(awk -v p="$project" '$1 == p { print p "." $2 }' <<<"$run")
  dotnet test --project "tests/$project" --no-build --configuration Release --results-directory "$out/$project" \
    --report-xunit-ctrf --filter-class "${filters[@]}" || fail=1
done

# rows <dir>: one "status<TAB>class<TAB>test<TAB>message" line per test of every CTRF report under <dir>.
rows() {
  find "$1" -name '*.ctrf*' -type f -exec jq -r '.results.tests[]
    | [.status, (.name | sub("\\(.*"; "") | sub("\\.[^.]*$"; "")), .name, (.message // "")] | @tsv' {} +
}
ran=""
[ "$skips_only" = 1 ] || ran="$(rows "$out")"
while read -r class; do
  [ -n "$class" ] || continue
  awk -F'\t' -v c="$class" '$1 == "passed" && $2 == c { found = 1 } END { exit !found }' <<<"$ran" \
    || { echo "sandbox-tests: no test of $class passed"; fail=1; }
done < <(awk 'NF { print $1 "." $2 }' <<<"$run")
while IFS=$'\t' read -r status _ name message; do
  [ "$status" = skipped ] || continue
  echo "sandbox-tests: skipped: $name: $message"; fail=1
done <<<"$ran"

before=""
[ "$main" = - ] || before="$(rows "$main")"
[ -n "$before" ] || [ "$main" = - ] || [ "$canary" = 1 ] || { echo "sandbox-tests: no CTRF report under $main"; fail=1; }
while IFS=$'\t' read -r status class name message; do
  [ "$status" = skipped ] || continue
  grep -qiE 'bwrap|bubblewrap|socat' <<<"$message" || continue
  grep -qxF "$name" <<<"$expected" && continue
  grep -qxF "$class" <<<"$listed" || { echo "sandbox-tests: $name is skipped for want of a tool ($message) and $class is not listed"; fail=1; }
done <<<"$before"

if [ "$fail" -eq 0 ]; then
  if [ "$skips_only" = 1 ]; then echo "sandbox-tests: no test outside the list was skipped for want of a tool"
  else echo "sandbox-tests: every class asked for ran, none skipped"; fi
fi
exit "$fail"
