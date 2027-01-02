#!/usr/bin/env bash
# scripts/ci/lost-reports.sh — run each test project again whose CTRF report another one overwrote. CI calls it after a green dotnet test.
#
# Why: xUnit names a report <user>_<machine>_<start time in microseconds>.ctrf. `dotnet test --solution` starts several programs at
# once, and two that start in the same microsecond write the same file. --report-xunit-ctrf-filename would give all of them one name.
#
# Usage: scripts/ci/lost-reports.sh [--projects A,B] <results folder> <configuration> [<dotnet test argument>...]
#   --projects: the run was for these test projects only (names or folders). Without it every one of the solution needs a report.
#   The arguments are the ones the first run left tests out with, such as --filter-not-method <test>.
# Exit: 0 every project has its report, 1 a project failed or has none after its second run, 2 a usage or tool error.
# LOST_REPORTS_ROOT: another checkout, for the test of this script.
set -euo pipefail

only=()
[ "${1:-}" != --projects ] || { only=(--projects "${2:-}"); shift 2 || exit 2; }
[ $# -ge 2 ] && [ -d "$1" ] || { echo "usage: lost-reports.sh [--projects A,B] <results folder> <configuration> [<dotnet test argument>...]" >&2; exit 2; }
results="$1" conf="$2"; shift 2
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="${LOST_REPORTS_ROOT:-$(cd "$here/../.." && pwd)}"
missing() { node "$here/lane-budgets.mjs" --root "$root" --from-results "$results" --list-missing ${only[@]+"${only[@]}"} || exit 2; }

lost="$(missing)"
[ -n "$lost" ] || { echo "lost-reports: every test project has its report"; exit 0; }
rc=0
while IFS= read -r project; do
  echo "lost-reports: $project passed but has no report; running it again"
  dotnet test --project "$root/$project" --no-build --configuration "$conf" --results-directory "$results" --report-xunit-ctrf \
    --filter-not-trait "Lane=heavy" --ignore-exit-code 8 "$@" < /dev/null || { echo "lost-reports: $project failed"; rc=1; }
done <<<"$lost"
lost="$(missing)"
[ -z "$lost" ] || { echo "lost-reports: still no report: $lost"; rc=1; }
exit "$rc"
