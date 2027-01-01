#!/usr/bin/env bash
# The Linux job for changed bash suites: scripts/ci/changed-suites.sh picks them, bash-tests.sh --only runs them, and
# .github/workflows/bash-linux.yml starts only for a pull request that is ready and changes a script.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SELECT="$ROOT/scripts/ci/changed-suites.sh"
RUNNER="$ROOT/scripts/ci/bash-tests.sh"
WF="$ROOT/.github/workflows/bash-linux.yml"
TMP="$(mktemp -d)" || exit 2
trap 'rm -rf "$TMP"' EXIT
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }

repo="$TMP/repo"
g() { git -C "$repo" -c user.name=t -c user.email=t@example.invalid -c commit.gpgsign=false "$@"; }
put() { mkdir -p "$(dirname "$repo/$1")"; printf '%s\n' "$2" > "$repo/$1"; }

git init -q "$repo" || exit 2
put scripts/solo.sh 'echo solo'
put scripts/tests/solo.test.sh 'bash "$ROOT/scripts/solo.sh"'
put scripts/tests/uses-solo.test.sh 'source "$ROOT/scripts/solo.sh"'
put scripts/tests/var-solo.test.sh 'bash "$SCRIPTS/solo.sh"'
put scripts/tests/fixtures/old/solo.sh 'echo frozen copy'
put top.sh 'echo top'
put top.test.sh 'echo no mention'
put scripts/tests/near-miss.test.sh 'bash "$ROOT/scripts/not-solo.sh"; cat solo.shx'
put scripts/tests/other.test.sh 'echo other'
put one/run.sh 'echo one'
put two/run.sh 'echo two'
put one/tests/a.test.sh 'bash "$ROOT/one/run.sh"'
put two/tests/b.test.sh 'bash "$ROOT/two/run.sh"'
put two/tests/run.test.sh 'bash "$HERE/../run.sh"'
put .githooks/pre-commit 'echo hook'
put scripts/tests/hook.test.sh 'bash "$ROOT/.githooks/pre-commit"'
put scripts/tests/ci-runner-parity.test.sh 'bash "$ROOT/scripts/solo.sh"'
put README.md 'solo.sh'
chmod +x "$repo/.githooks/pre-commit"
g add -A && g commit -qm base || exit 2
base="$(g rev-parse HEAD)"

# picks <what> <wanted suites, space separated> <changed file>...: each file gets one more line in one commit on the base.
picks() {
  local what="$1" want="$2" f got
  shift 2
  g reset -q --hard "$base"
  for f in "$@"; do mkdir -p "$(dirname "$repo/$f")"; printf '# more\n' >> "$repo/$f"; done
  g add -A && g commit -qm change
  got="$(BASH_TESTS_ROOT="$repo" BASH_TESTS_EXCLUDED="" BASH_TESTS_SERIAL="" bash "$SELECT" "$base" 2>"$TMP/err" | LC_ALL=C sort | tr '\n' ' ')"
  [ "${got% }" = "$want" ] && ok "$what" || fail "$what: wanted '$want', got '${got% }'"
}

picks "a changed suite runs" "scripts/tests/other.test.sh" scripts/tests/other.test.sh
picks "a changed script runs the suites that name it" "scripts/tests/solo.test.sh scripts/tests/uses-solo.test.sh scripts/tests/var-solo.test.sh" scripts/solo.sh
picks "a shared file name counts only with its folder, or a suite of that name beside it" \
  "two/tests/b.test.sh two/tests/run.test.sh" two/run.sh
picks "a script at the root has its suite beside it" "top.test.sh" top.sh
picks "a git hook is a script" "scripts/tests/hook.test.sh" .githooks/pre-commit
picks "a suite too slow for the job is left out, also when it changed" "scripts/tests/other.test.sh" \
  scripts/tests/ci-runner-parity.test.sh scripts/tests/other.test.sh
picks "no script changed, no suite" "" README.md
picks "a script that no suite names picks none" "" scripts/lonely.sh
picks "a new suite runs" "scripts/tests/new.test.sh" scripts/tests/new.test.sh

g reset -q --hard "$base"
g rm -q scripts/solo.sh && g commit -qm gone
got="$(BASH_TESTS_ROOT="$repo" BASH_TESTS_EXCLUDED="" BASH_TESTS_SERIAL="" bash "$SELECT" "$base" | grep -c 'solo')"
[ "$got" = 3 ] && ok "a deleted script still runs its suites" || fail "a deleted script picked $got suites, not 3"
BASH_TESTS_ROOT="$repo" bash "$SELECT" no-such-commit >/dev/null 2>&1 \
  && fail "a base that doesn't exist reads as no change" || ok "a base that doesn't exist is an error"

# bash-tests.sh --only runs the named suites and no other, serial ones included.
g reset -q --hard "$base"
put s/par.test.sh 'echo par'
put s/ser.test.sh 'echo ser'
put s/red.test.sh 'exit 1'
g add -A && g commit -qm suites
only() { BASH_TESTS_ROOT="$repo" BASH_TESTS_EXCLUDED="" BASH_TESTS_SERIAL="$(printf 's/ser.test.sh\tslow\n')" BASH_TESTS_JOBS=2 bash "$RUNNER" --only "$@" 2>&1; }
out="$(only s/par.test.sh)"; rc=$?
[ "$rc" = 0 ] && grep -qF 'bash suites: 1 run, 0 failed' <<<"$out" && ok "--only runs one suite, past an unnamed serial one" \
  || fail "--only one suite: rc $rc: $out"
out="$(only s/par.test.sh s/ser.test.sh)"; rc=$?
[ "$rc" = 0 ] && grep -qF 'bash suites: 2 run, 0 failed' <<<"$out" && grep -qF 'PASS  ser  s/ser.test.sh' <<<"$out" \
  && ok "--only keeps a serial suite serial" || fail "--only with a serial suite: rc $rc: $out"
out="$(only s/ser.test.sh)"; rc=$?
[ "$rc" = 0 ] && grep -qF 'bash suites: 1 run, 0 failed' <<<"$out" && ! grep -qF 'START par' <<<"$out" && ok "--only with serial suites alone" \
  || fail "--only with a serial suite alone: rc $rc: $out"
out="$(only s/red.test.sh)"; rc=$?
[ "$rc" = 1 ] && ok "--only is red for a red suite" || fail "a red suite exits $rc"
only s/gone.test.sh >/dev/null; rc=$?
[ "$rc" = 2 ] && ok "--only refuses a path that is no suite" || fail "an unknown suite exits $rc"
only >/dev/null; rc=$?
[ "$rc" = 2 ] && ok "--only without a suite is a usage error" || fail "--only without a suite exits $rc"

# The workflow.
if [ -f "$WF" ]; then
  has() { grep -qF -- "$1" "$WF" && ok "$2" || fail "$2"; }
  has 'runs-on: ubuntu-24.04' "it runs on Linux"
  has 'timeout-minutes: 10' "it stops after 10 minutes"
  has 'if: ${{ !github.event.pull_request.draft }}' "a draft skips it"
  has 'types: [opened, synchronize, reopened, ready_for_review]' "ready_for_review starts it"
  has "paths: ['**.sh', '.githooks/**']" "it starts only when a script changed"
  has 'for tool in sqlite3 tmux zsh' "sqlite3, and what suites would else skip on, is there"
  has 'cancel-in-progress: true' "a newer head stops the older run"
  grep -qE '^permissions:$' "$WF" && [ "$(grep -A1 -E '^permissions:$' "$WF" | tail -1)" = "  contents: read" ] \
    && ok "it may only read" || fail "permissions are more than contents: read"
  loose="$(grep -E '^ *(- )?uses:' "$WF" | grep -vE '@[0-9a-f]{40} # v' || true)"
  [ -z "$loose" ] && ok "every action is pinned" || fail "not pinned: $loose"
  grep -vE '^ *#' "$WF" | grep -E 'pull_request_target|workflow_run|secrets\.' >/dev/null && fail "a forbidden trigger or a secret" || ok "no secret, no forbidden trigger"
  grep -qF 'bash-linux' "$ROOT/.github/workflows/ci.yml" && fail "ci.yml depends on it" || ok "CI result does not wait for it"
else
  fail "no .github/workflows/bash-linux.yml"
fi

[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
