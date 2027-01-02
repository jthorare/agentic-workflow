#!/usr/bin/env bash
# scripts/ci/sandbox-tests.sh (#5640): a stub `dotnet` writes CTRF reports, so no build and no sandbox is needed.
# The step passes only when every listed class has a passed test and no skip, and no unlisted class skipped for want of a tool.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
S="$ROOT/scripts/ci/sandbox-tests.sh"
T="$(mktemp -d "${TMPDIR:-/tmp}/sandbox-tests.XXXXXX")"
trap 'rm -rf "$T"' EXIT
fail=0
mkdir -p "$T/bin" "$T/main"
# The stub reports one test per --filter-class name. STUB_SKIP makes that class skip; STUB_DROP leaves it out.
cat >"$T/bin/dotnet" <<'STUB'
#!/usr/bin/env bash
while [ $# -gt 0 ]; do
  case "$1" in
    --results-directory) dir="$2"; shift 2 ;;
    --filter-class) shift; break ;;
    *) shift ;;
  esac
done
mkdir -p "$dir"
for class in "$@"; do
  case "$class" in *"${STUB_DROP:-none-dropped}") continue ;; esac
  status=passed; case "$class" in *"${STUB_SKIP:-none-skipped}") status=skipped ;; esac
  jq -nc --arg n "$class.A_test(x: \"a.b\")" --arg s "$status" '{name: $n, status: $s, message: "why"}'
done | jq -sc '{results: {tests: .}}' >"$dir/report.ctrf"
STUB
chmod +x "$T/bin/dotnet"
report() { jq -nc --arg n "$1" --arg m "$2" '{results: {tests: [{name: $n, status: "skipped", message: $m}]}}' >"$T/main/main.ctrf"; }

check() { # name expected-exit expected-text [env...]
  local name="$1" want="$2" text="$3" got rc=0; shift 3
  rm -rf "$T/out"
  # shellcheck disable=SC2086  # OPTS is a list of options
  got="$(env PATH="$T/bin:$PATH" "$@" bash "$S" ${OPTS:-} "$T/main" "$T/out" 2>&1)" || rc=$?
  if [ "$rc" = "$want" ] && grep -qF "$text" <<<"$got"; then echo "ok - $name"; else echo "not ok - $name (exit $rc)"; printf '%s\n' "$got" | sed 's/^/  | /'; fail=1; fi
}
report "Aw.Sindri.Tests.Sandbox.Bubblewrap.BubblewrapSecretsTests.A_test" "bwrap cannot create a sandbox here: x"
check "every listed class ran" 0 "none skipped"
check "a skipped test fails the step" 1 "skipped: Aw.Context.Tests.Infrastructure.GraphifyProcessDieWithParentTests.A_test" STUB_SKIP=GraphifyProcessDieWithParentTests
check "a class that ran no test fails the step" 1 "no test of Aw.CodeIndex.Tests.Graph.GraphProcessDieWithParentTests passed" STUB_DROP=GraphProcessDieWithParentTests
report "Aw.Sindri.Tests.Sandbox.NewSandboxTests.A_test(path: \"a.b\")" "no root-owned bwrap at /usr/bin/bwrap"
check "an unlisted class that skips for want of bwrap fails the step" 1 "Aw.Sindri.Tests.Sandbox.NewSandboxTests is not listed"
report "Aw.Sindri.Tests.Sessions.MacTests.A_test" "the macOS sources run on macOS"
check "a skip for another reason is left alone" 0 "none skipped"
plan=Aw.Sindri.Tests.PlanSandbox.PlanSandboxTests
report "$plan.PlanSandbox_in_the_product_host_on_an_unsupported_platform_is_refused_with_014" "Linux registers bubblewrap and macOS registers Seatbelt"
check "the one test that always skips on Linux is expected" 0 "none skipped"
report "$plan.Another_test" "Linux registers bubblewrap"
check "another test of that class is not expected" 1 "$plan is not listed"
rm "$T/main/main.ctrf"
check "no report of the main run fails the step" 1 "no CTRF report"
ran() { ls "$T/out" | tr '\n' ' '; }
is() { if [ "$2" = "$3" ]; then echo "ok - $1"; else echo "not ok - $1: '$2', want '$3'"; fail=1; fi; }
OPTS="--canary-only"
check "the canary alone needs no report of the main run" 0 "none skipped"
is "and runs one class" "$(jq -r '.results.tests[].name' "$T"/out/*/report.ctrf)" 'Aw.Sindri.Tests.Sandbox.Bubblewrap.SeparateLoginHooksRunCanaryTests.A_test(x: "a.b")'
check "a skipped canary fails the step" 1 "skipped: Aw.Sindri.Tests.Sandbox.Bubblewrap.SeparateLogin" STUB_SKIP=SeparateLoginHooksRunCanaryTests
OPTS="--projects tests/Aw.Context.Tests,Aw.CodeIndex.Tests"
check "some projects still need the reports of their own run" 1 "no CTRF report"
report "Aw.Context.Tests.Other.A_test" "the macOS sources run on macOS"
check "some projects run only their classes" 0 "none skipped"
is "and no other project" "$(ran)" "Aw.CodeIndex.Tests Aw.Context.Tests "
OPTS="--projects Aw.Nothing.Tests"
check "a project without a listed class is refused" 2 "Aw.Nothing.Tests has no listed class"
OPTS=""

# The listed classes exist in the tree, so a rename can't leave the list behind.
while read -r project class; do
  [ -n "$project" ] || continue
  if git -C "$ROOT" grep -qwF "class ${class##*.}" -- "tests/$project"; then :; else echo "not ok - $project has no class ${class##*.}"; fail=1; fi
done < <(sed -n "/^classes='$/,/^'$/p" "$S" | grep '^Aw\.')

[ "$fail" -eq 0 ] && echo "PASS: ci-sandbox-tests" || { echo "FAIL: ci-sandbox-tests"; exit 1; }
