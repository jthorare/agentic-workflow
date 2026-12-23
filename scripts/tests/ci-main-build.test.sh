#!/usr/bin/env bash
# .github/workflows/main-build.yml and ci.yml's main concurrency (#5561): the fast build on main must be the same build as
# CI's (-warnaserror included, or it misses the errors CI would report), and CI must not queue one run per main commit.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CI="$ROOT/.github/workflows/ci.yml"
MB="$ROOT/.github/workflows/main-build.yml"
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }

# The build command of a workflow, with ci.yml's "$SLN" read as the one solution it names.
build_of() { sed -n 's/^ *run: \(dotnet build .*\)$/\1/p' "$1" | sed 's/"\$SLN"/AgenticWorkflow.slnx/' | sort -u; }

[ -n "$(build_of "$MB")" ] && [ "$(build_of "$MB")" = "$(build_of "$CI")" ] \
  && ok "main-build runs CI's build command" || fail "build commands differ: main-build '$(build_of "$MB")', ci '$(build_of "$CI")'"
grep -qF -- '-warnaserror' <<<"$(build_of "$MB")" && ok "warnings are errors" || fail "no -warnaserror"
grep -qF 'run: bash scripts/dotnet-verify-packages.sh' "$MB" && ok "it restores as CI does" || fail "another restore"
grep -qF 'github.event.pull_request.number || github.ref }}' "$CI" && ok "CI groups main runs by branch" \
  || fail "ci.yml does not group main runs by github.ref"

[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
