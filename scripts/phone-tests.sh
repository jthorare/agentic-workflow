#!/usr/bin/env bash
# The phone app's tests in two processes at once. Usage: scripts/phone-tests.sh <log-prefix> [dotnet test options...]
# One process has one Avalonia UI thread, so its headless tests run one after another however many cores there are.
# Half "a" runs the classes named below, half "b" runs every other test: the two filters are each other's complement,
# so every test runs exactly once, also a new one and one of a renamed class. It never builds (two builds of one tree
# clash): build tests/Aw.Sindri.Ui.Phone.Tests first, and hold the heavy lock or the build slot around both.
# Writes <log-prefix>-a.log and <log-prefix>-b.log. Exit: 0 both passed, 1 a half failed, 2 usage.
set -uo pipefail

[ $# -ge 1 ] || { echo "usage: scripts/phone-tests.sh <log-prefix> [dotnet test options...]" >&2; exit 2; }
prefix=$1
shift
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

# The two classes with the most cases under the headless session: about half of its cases.
classes=(
  Aw.Sindri.Ui.Phone.Tests.Views.ScreenTests
  Aw.Sindri.Ui.Phone.Tests.Views.MateLargestTextTests
)

half() {
  local name=$1 filter=$2
  shift 2
  dotnet test --project "$root/tests/Aw.Sindri.Ui.Phone.Tests" --no-build "$@" "$filter" "${classes[@]}" > "$prefix-$name.log" 2>&1
}

half a --filter-class "$@" &
first=$!
half b --filter-not-class "$@" &
second=$!
status=0
for started in "a $first" "b $second"; do
  read -r name pid <<< "$started"
  wait "$pid"
  code=$?
  echo "$name exit $code"
  [ "$code" = 0 ] || status=1
  grep -E '^ *(total|failed|succeeded|skipped|duration):|^failed ' "$prefix-$name.log" | head -30
done
exit "$status"
