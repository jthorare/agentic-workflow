#!/usr/bin/env bash
# scripts/ci/check-test-lanes.sh — names every test that has no Lane trait (LANE-TEST-002), from the built test programs.
#
# The lane cap reads lanes from the reports of a test run, so it sees a test without a lane only after the whole unfiltered
# run. This asks each built test program for the tests that no lane selects (`-list tests -trait- "Lane=*"`). It runs no
# test, so CI can stop before the test step. A test with several lanes, or an unknown one, stays the lane cap's.
#
# Usage: scripts/ci/check-test-lanes.sh [--configuration <name>] [--bin <dir>]
#   --configuration  the build to read: Release (default) or Debug
#   --bin            where the builds are (default: artifacts/bin of this checkout): <dir>/<Project>.Tests/<configuration>/<Project>.Tests
# Output: `checked: <project>` per test program that listed, `LANE-TEST-002 <project> <test>: no Lane trait` per test, then one
# summary line. A program that can't list is named on stderr with its exit code and its first five lines.
# Exit: 0 every test has a lane, 1 a test has none, 2 usage, no test program found, or one that could not list its tests.
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
config=release bin="$ROOT/artifacts/bin"
usage() { echo "usage: scripts/ci/check-test-lanes.sh [--configuration <name>] [--bin <dir>]" >&2; exit 2; }
while [ $# -gt 0 ]; do
  case "$1" in
  --configuration) [ $# -ge 2 ] || usage; config="$(printf '%s' "$2" | tr '[:upper:]' '[:lower:]')"; shift 2 ;;
  --bin) [ $# -ge 2 ] || usage; bin="$2"; shift 2 ;;
  *) usage ;;
  esac
done
[ -d "$bin" ] || { echo "check-test-lanes: no folder $bin" >&2; exit 2; }

projects=0 without=0 broken=0
for dir in "$bin"/*.Tests; do
  [ -d "$dir/$config" ] || continue
  name="$(basename "$dir")"
  program="$dir/$config/$name"
  projects=$((projects + 1))
  if [ ! -x "$program" ]; then
    echo "check-test-lanes: $name has no test program at $program" >&2; broken=$((broken + 1)); continue
  fi
  out="$("$program" -list tests -trait- "Lane=*" 2>&1)"; rc=$?
  out="$(printf '%s\n' "$out" | sed $'s/\x1b\\[[0-9;]*m//g' | tr -d '\r')"
  # why: the runner's first line proves that it understood the call; without it an error text would count as test names
  if [ "$rc" != 0 ] || ! grep -q '^xUnit\.net v3 ' <<<"$out"; then
    echo "check-test-lanes: $name could not list its tests (exit $rc)" >&2
    printf '%s\n' "$out" | head -5 >&2
    broken=$((broken + 1)); continue
  fi
  echo "checked: $name"
  while IFS= read -r test; do
    [ -n "$test" ] || continue
    echo "LANE-TEST-002 $name $test: no Lane trait"
    without=$((without + 1))
  done < <(grep -v '^xUnit\.net v3 ' <<<"$out")
done

[ "$projects" -gt 0 ] || { echo "check-test-lanes: no built test project under $bin (configuration $config)" >&2; exit 2; }
echo "test lanes: $projects test projects, $without tests without a lane, $broken that could not be read"
[ "$broken" = 0 ] || exit 2
[ "$without" = 0 ]
