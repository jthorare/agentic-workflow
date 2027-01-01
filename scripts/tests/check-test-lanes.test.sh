#!/usr/bin/env bash
# scripts/ci/check-test-lanes.sh: a test program that lists nothing without a lane passes; one that lists two tests fails
# and names both with LANE-TEST-002; the call asks for the tests no lane selects; a program that fails, prints no runner
# line or is missing exits 2; no built test project exits 2; the other configuration is not read; bad usage exits 2.
# The test programs here are small shell scripts in the layout of artifacts/bin, so nothing is built.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CHECK="$ROOT/scripts/ci/check-test-lanes.sh"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

fails=0
ok() { echo "PASS: $1"; }
bad() { echo "FAIL: $1"; fails=$((fails + 1)); }

# program <bin> <project> <configuration> <body>: a fake test program that records its arguments, then runs the body.
program() {
  mkdir -p "$1/$2/$3"
  { echo '#!/usr/bin/env bash'; echo "printf '%s\n' \"\$*\" > \"$1/$2.args\""; echo "$4"; } > "$1/$2/$3/$2"
  chmod +x "$1/$2/$3/$2"
}
HEAD_LINE='printf "\033[0mxUnit.net v3 In-Process Runner v4.0.2 (64-bit .NET 10.0.14)\n\n"'

B="$TMP/clean"
program "$B" Aw.One.Tests release "$HEAD_LINE"
program "$B" Aw.Two.Tests release "$HEAD_LINE"
out="$(bash "$CHECK" --bin "$B" 2>&1)"; rc=$?
{ [ "$rc" = 0 ] && grep -qx 'test lanes: 2 test projects, 0 tests without a lane, 0 that could not be read' <<<"$out"; } \
  && ok "test programs that list nothing pass" || bad "clean rc=$rc out=$out"
{ grep -qx 'checked: Aw.One.Tests' <<<"$out" && grep -qx 'checked: Aw.Two.Tests' <<<"$out"; } && ok "every project that listed is named" || bad "checked lines: $out"
grep -qx -- '-list tests -trait- Lane=\*' "$B/Aw.One.Tests.args" && ok "it asks for the tests that no lane selects" || bad "args: $(cat "$B/Aw.One.Tests.args")"

B="$TMP/red"
program "$B" Aw.One.Tests release "$HEAD_LINE"
program "$B" Aw.Two.Tests release "$HEAD_LINE; printf 'Demo.NoLane(source: \"a\")\r\nDemo.Other\n'"
out="$(bash "$CHECK" --bin "$B" 2>&1)"; rc=$?
if [ "$rc" = 1 ] && grep -qx 'LANE-TEST-002 Aw.Two.Tests Demo.NoLane(source: "a"): no Lane trait' <<<"$out" \
  && grep -qx 'LANE-TEST-002 Aw.Two.Tests Demo.Other: no Lane trait' <<<"$out" \
  && grep -qx 'test lanes: 2 test projects, 2 tests without a lane, 0 that could not be read' <<<"$out"; then
  ok "a test without a lane fails, named with its project"
else
  bad "red rc=$rc out=$out"
fi
grep -q 'Aw.One.Tests ' <<<"$out" && bad "the clean project was named" || ok "the clean project is not named"

B="$TMP/failing"
program "$B" Aw.One.Tests release "$HEAD_LINE; echo 'error: no such option'; exit 3"
out="$(bash "$CHECK" --bin "$B" 2>&1)"; rc=$?
{ [ "$rc" = 2 ] && grep -q 'Aw.One.Tests could not list its tests (exit 3)' <<<"$out" && grep -q 'error: no such option' <<<"$out" && ! grep -q 'LANE-TEST-002\|checked: ' <<<"$out"; } \
  && ok "a program that fails exits 2, is named with its own first lines, and counts as not checked" || bad "failing rc=$rc out=$out"

B="$TMP/other-output"
program "$B" Aw.One.Tests release "echo 'error: unknown option: -list'"
out="$(bash "$CHECK" --bin "$B" 2>&1)"; rc=$?
{ [ "$rc" = 2 ] && ! grep -q LANE-TEST-002 <<<"$out"; } && ok "output without the runner's line exits 2, not a finding" || bad "other output rc=$rc out=$out"

B="$TMP/missing-program"
mkdir -p "$B/Aw.One.Tests/release"
bash "$CHECK" --bin "$B" > /dev/null 2>&1; rc=$?
[ "$rc" = 2 ] && ok "a build folder without its test program exits 2" || bad "missing program rc=$rc"

B="$TMP/debug-only"
program "$B" Aw.One.Tests debug "$HEAD_LINE; echo Demo.NoLane"
bash "$CHECK" --bin "$B" > /dev/null 2>&1; rc=$?
[ "$rc" = 2 ] && ok "no build of the asked configuration exits 2" || bad "debug only rc=$rc"
bash "$CHECK" --bin "$B" --configuration Debug > /dev/null 2>&1; rc=$?
[ "$rc" = 1 ] && ok "--configuration Debug reads the debug build" || bad "--configuration rc=$rc"

bash "$CHECK" --bin "$TMP/nowhere" > /dev/null 2>&1; rc=$?
[ "$rc" = 2 ] && ok "a missing folder exits 2" || bad "missing folder rc=$rc"
bash "$CHECK" --what > /dev/null 2>&1; rc=$?
[ "$rc" = 2 ] && ok "an unknown option exits 2" || bad "unknown option rc=$rc"

[ "$fails" = 0 ] && echo "all passed" || { echo "$fails failed"; exit 1; }
