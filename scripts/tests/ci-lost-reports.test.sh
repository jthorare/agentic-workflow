#!/usr/bin/env bash
# scripts/ci/lost-reports.sh with a stub dotnet on a scratch solution: only a project without a report runs again, with the arguments
# of the first run; a failure or a second loss is red.
set -uo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../lib/test-grep.sh"
LOST="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/ci/lost-reports.sh"
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }
W="$(mktemp -d)"
trap 'find "$W" -delete' EXIT
mkdir -p "$W/bin" "$W/res"
printf '<Solution><Project Path="tests/Aw.One.Tests/Aw.One.Tests.csproj" /><Project Path="tests/Aw.Two.Tests/Aw.Two.Tests.csproj" /></Solution>\n' > "$W/AgenticWorkflow.slnx"
printf 'version: 1\npackages:\n  - id: One\n    projectPrefix: Aw.One\n' > "$W/deps.yaml"
report() { # <project>
  printf '{"results":{"tool":{"name":"xUnit.net v3"},"summary":{"tests":1,"passed":1,"failed":0},"extra":{"suites":[{"id":"s","filePath":"/x/%s.dll","start":1,"stop":2}]},"tests":[{"name":"t","status":"passed","duration":1,"start":1,"stop":2,"labels":{"Lane":"unit"},"extra":{"type":"T","method":"m"}}]}}' "$1" > "$W/res/$1.ctrf"
}
cat > "$W/bin/dotnet" << 'D'
#!/usr/bin/env bash
echo "$*" >> "$W/calls"
[ -z "${NO_REPORT:-}" ] && cp "$W/two.ctrf" "$W/res/two-again.ctrf"
exit "${TEST_RC:-0}"
D
chmod +x "$W/bin/dotnet"
run() { : > "$W/calls"; OUT="$(W="$W" PATH="$W/bin:$PATH" LOST_REPORTS_ROOT="$W" bash "$LOST" "$W/res" Release "$@" 2>&1)"; RC=$?; }
report Aw.Two.Tests; mv "$W/res/Aw.Two.Tests.ctrf" "$W/two.ctrf"; report Aw.One.Tests

run --filter-not-method A.B
[ "$RC" = 0 ] && [ "$(wc -l < "$W/calls" | tr -d ' ')" = 1 ] && has -F 'Aw.Two.Tests.csproj' "$W/calls" && ok "only the project without a report runs again" || fail "rc=$RC $OUT $(cat "$W/calls")"
has -F -e '--filter-not-trait Lane=heavy --ignore-exit-code 8 --filter-not-method A.B' "$W/calls" && ok "with the arguments of the first run" || fail "arguments: $(cat "$W/calls")"
run; [ "$RC" = 0 ] && [ ! -s "$W/calls" ] && ok "with every report there, nothing runs" || fail "rc=$RC $OUT"
rm "$W/res/two-again.ctrf"
: > "$W/calls"; OUT="$(W="$W" PATH="$W/bin:$PATH" LOST_REPORTS_ROOT="$W" bash "$LOST" --projects tests/Aw.One.Tests "$W/res" Release 2>&1)"; RC=$?
[ "$RC" = 0 ] && [ ! -s "$W/calls" ] && ok "a project that was not in the run is not missed" || fail "rc=$RC $OUT"
export TEST_RC=1; run; unset TEST_RC
[ "$RC" = 1 ] && ok "a failure in the second run is red" || fail "rc=$RC $OUT"
rm "$W/res/two-again.ctrf"; export NO_REPORT=1; run; unset NO_REPORT
[ "$RC" = 1 ] && has -F 'still no report' <<<"$OUT" && ok "a report lost twice is red" || fail "rc=$RC $OUT"
OUT="$(bash "$LOST" "$W/nope" Release 2>&1)"; [ $? = 2 ] && ok "no results folder: exit 2" || fail "$OUT"
[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
