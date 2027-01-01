#!/usr/bin/env bash
# The flaky-test quarantine (docs/testing/quarantine.md): the rule, the list's checks and the publisher (ci-quarantine.unit.mjs, with a
# fake gh), the command line of scripts/ci/quarantine.mjs on report files and on a fake GitHub API, the guard on a scratch repo, and the
# rules for quarantine.yml and ci.yml.
#
# Usage: ci-quarantine.test.sh [--real-filter <configuration>]
#   --real-filter runs the built tests/Aw.Redaction.Tests with and without the filter and nothing else. CI's .NET job does that.
set -uo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../lib/test-grep.sh"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
Q="$ROOT/scripts/ci/quarantine.mjs"
WF="$ROOT/.github/workflows/quarantine.yml"
CI="$ROOT/.github/workflows/ci.yml"
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }
is()   { [ "$2" = "$3" ] && ok "$1" || fail "$1: got '$2', want '$3'"; }
W="$(mktemp -d)"
trap 'find "$W" -delete' EXIT
unset GITHUB_STEP_SUMMARY
finish() { [ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }; echo "all passed"; exit 0; }

if [ "${1:-}" = --real-filter ]; then
  # A [Theory], so the filter has to take every row of it. Aw.Redaction is on the denylist, so the arguments are written here by hand.
  flaky=Aw.Redaction.Tests.RuleGateTests.Plain_status_text_skips_every_rule
  conf="${2:?--real-filter needs a configuration}"
  results() { # <folder> [<filter argument>...]
    local out="$W/$1"; shift
    dotnet test --project "$ROOT/tests/Aw.Redaction.Tests" --no-build --configuration "$conf" --results-directory "$out" --report-xunit-ctrf \
      --filter-not-trait "Lane=heavy" "$@" > "$out.log" 2>&1 || { fail "dotnet test"; tail -20 "$out.log"; return; }
    jq -r '.results.tests[] | "\(.extra.type).\(.extra.method)"' "$out"/*.ctrf | sort | uniq -c | sed 's/^ *//' > "$out.tests"
  }
  cd "$ROOT" || exit 2
  results all
  results filtered --filter-not-method "$flaky" Aw.Nothing.Has.This.Name
  has -E "^([2-9]|[0-9]{2,}) $flaky\$" "$W/all.tests" && ok "without the filter every row of the [Theory] runs" || fail "the test did not run: $flaky"
  is "the filter leaves out that test and nothing else" "$(cat "$W/filtered.tests")" "$(grep -vF " $flaky" "$W/all.tests")"
  finish
fi

node --test "$ROOT/scripts/tests/ci-quarantine.unit.mjs" > "$W/unit.log" 2>&1 && ok "ci-quarantine.unit.mjs" || { fail "ci-quarantine.unit.mjs"; cat "$W/unit.log"; }

# --- evaluate on report files ---
NOW=2027-01-20T12:00:00Z
T=Aw.Foo.Tests.BarTests.Works
report() { # <run> <hour on 2027-01-19> <status>
  mkdir -p "$W/reports/$1"
  printf '{"results":{"tests":[{"name":"Aw Foo: works","status":"%s","message":"SECRET-IN-A-MESSAGE","extra":{"type":"Aw.Foo.Tests.BarTests","method":"Works"}}]}}' "$3" > "$W/reports/$1/a.ctrf"
  printf '{"run":%s,"at":"2027-01-19T%s:00:00Z","dir":"%s"}\n' "$1" "$2" "$1"
}
{ report 11 01 passed; report 12 02 failed; report 13 03 passed; report 14 04 failed; report 15 05 passed; } > "$W/list"
jq -s . "$W/list" > "$W/reports/reports.json"
echo '{"version":1,"entries":[]}' > "$W/empty.json"
evaluate() { OUT="$(node "$Q" evaluate --now "$NOW" "$@" 2> "$W/err")"; RC=$?; }

evaluate --reports "$W/reports" --manifest "$W/empty.json" --json
is "two flaky failures: exit 0" "$RC" 0
is "the JSON names the test, its filter and the runs it failed in" "$(jq -c '[.quarantined, .filterArgs, .manifest.entries[0].runs, .changed]' <<<"$OUT")" "[[\"$T\"],[\"--filter-not-method\",\"$T\"],[12,14],true]"
has -F SECRET <<<"$OUT" && fail "a failure message got into the plan" || ok "no failure message gets into the plan"
jq '.manifest' <<<"$OUT" > "$W/listed.json"

printf '{' > "$W/reports/13/a.ctrf"
evaluate --reports "$W/reports" --manifest "$W/listed.json" --json
is "a report that can't be read: exit 2 and no plan" "$RC:$OUT" "2:"
mkdir "$W/none"; echo '[]' > "$W/none/reports.json"
evaluate --reports "$W/none" --manifest "$W/listed.json" --json
is "no report at all never empties the list: exit 2 and no plan" "$RC:$OUT" "2:"
evaluate --reports "$W/none" --manifest "$W/empty.json" --json
is "no report and nothing listed is fine" "$RC:$(jq .changed <<<"$OUT")" "0:false"
echo '{"version":1}' > "$W/bad.json"
evaluate --reports "$W/none" --manifest "$W/bad.json" --json
is "a bad list: exit 1 and no plan" "$RC:$OUT" "1:"

# --- evaluate on a fake GitHub API ---
report 13 03 passed > /dev/null
mkdir "$W/bin"
for run in 11 12 13 14 15; do (cd "$W/reports/$run" && zip -q "$W/$run.zip" a.ctrf); done
cat > "$W/bin/gh" << 'GH'
#!/usr/bin/env bash
# runs 12 and 14 failed; 90 is a fork's pull request from its own main, 91 another branch, 92 expired, 93 another workflow, 94 started by hand
echo "$*" >> "$FAKE/calls"
for url in "$@"; do :; done
case "$url" in
  *artifacts\?*)
    if [ -n "${FLAKY_API:-}" ] && [ ! -e "$FAKE/tried" ]; then touch "$FAKE/tried"; echo "gh: API rate limit exceeded (HTTP 403)" >&2; exit 1; fi
    [ -z "${DEAD_API:-}" ] || { echo "gh: HTTP 502" >&2; exit 1; }
    row() { printf '{"id":%s,"name":"main-ctrf","expired":%s,"created_at":"2027-01-19T%s:00:00Z","workflow_run":{"id":%s,"head_branch":"%s"}}' "$1" "${4:-false}" "$2" "$1" "${3:-main}"; }
    echo "[{\"artifacts\":[$(row 15 05),$(row 14 04),$(row 90 04),$(row 91 04 dev)]},{\"artifacts\":[$(row 13 03),$(row 12 02),$(row 11 01),$(row 92 01 main true),$(row 93 06),$(row 94 06)]}]" ;;
  */zip) id="${url%/zip}"; cat "$FAKE/${id##*/}.zip" ;;
  *actions/runs/90) echo '{"id":90,"head_branch":"main","event":"pull_request","head_repository":{"full_name":"evil/r"},"path":".github/workflows/ci.yml"}' ;;
  *actions/runs/93) echo '{"id":93,"head_branch":"main","event":"push","head_repository":{"full_name":"o/r"},"path":".github/workflows/other.yml"}' ;;
  *actions/runs/94) echo '{"id":94,"head_branch":"main","event":"workflow_dispatch","head_repository":{"full_name":"o/r"},"path":".github/workflows/ci.yml"}' ;;
  *actions/runs/*) echo "{\"id\":${url##*/},\"head_branch\":\"main\",\"event\":\"push\",\"head_repository\":{\"full_name\":\"o/r\"},\"path\":\".github/workflows/ci.yml\"}" ;;
  *) echo "fake gh: unknown $url" >&2; exit 1 ;;
esac
GH
chmod +x "$W/bin/gh"
remote() { # <list>; FLAKY_API and DEAD_API come from the caller
  OUT="$(FAKE="$W" PATH="$W/bin:$PATH" node "$Q" evaluate --now "$NOW" --repo o/r --workflow ci.yml --manifest "$1" --retry-waits 0,0 --json 2> "$W/err")"; RC=$?
}
remote "$W/empty.json"
is "reports from GitHub give the same answer, over two pages and in order of time" "$RC:$(jq -c '[.quarantined, .manifest.entries[0].runs]' <<<"$OUT")" "0:[[\"$T\"],[12,14]]"
got="$(sed -n 's|.*artifacts/\([0-9]*\)/zip|\1|p' "$W/calls" | sort | tr '\n' ' ')"
is "only main's own push and schedule runs of the named workflow are unpacked" "$got" "11 12 13 14 15 "
export FLAKY_API=1; remote "$W/empty.json"; unset FLAKY_API
is "a rate limit is waited out" "$RC" 0
export DEAD_API=1; remote "$W/listed.json"; unset DEAD_API
is "an API that stays down: exit 2 and no plan" "$RC:$OUT" "2:"

# --- filter-args ---
args() { OUT="$(GITHUB_STEP_SUMMARY="$W/summary" node "$Q" filter-args --now "$NOW" --manifest "$1" 2> "$W/err")"; RC=$?; }
args "$W/listed.json"
is "filter-args prints one argument per line" "$RC:$OUT" "0:--filter-not-method
$T"
has -F "$T" "$W/summary" && has -F '::warning' "$W/err" && ok "the run's summary and a warning name the skipped test" || fail "no skip warning"
args "$W/empty.json"; is "nothing listed, nothing printed" "$RC:$OUT" "0:"
args "$W/missing.json"; is "no list, nothing printed" "$RC:$OUT" "0:"
: > "$W/blank.json"; args "$W/blank.json"; is "an empty file, nothing printed" "$RC:$OUT" "0:"
args "$W/bad.json"; is "a bad list skips nothing" "$RC:$OUT" "0:"
has -F 'Every test runs' "$W/err" && ok "and says so" || fail "a bad list was silent"

# --- guard on a scratch repo ---
R="$W/repo"; mkdir -p "$R/.github"; cd "$R" || exit 2
git init -q -b main . && git config user.email t@example.invalid && git config user.name t
commit() { git add -A && git commit -qm "$1"; }
cp "$W/empty.json" .github/quarantine.json; commit one
guard() { OUT="$(node "$Q" guard --base main --head HEAD --repo o/r "$@" 2>&1)"; RC=$?; }
git checkout -qb feature; echo x > code; commit code
guard --author me --actor me --app "" --head-repo o/r --head-ref feature; is "a pull request that leaves the list alone passes, App or not" "$RC" 0
cp "$W/listed.json" .github/quarantine.json; commit list
guard --author me --actor me --app "" --head-repo o/r --head-ref feature; is "a person can't add a test" "$RC" 1
guard --author me --actor me --app "q[bot]" --head-repo o/r --head-ref ci/quarantine-sync; is "the branch name alone is not enough" "$RC" 1
git checkout -qb ci/quarantine-sync main; cp "$W/listed.json" .github/quarantine.json; commit list
guard --author "q[bot]" --actor "q[bot]" --app "q[bot]" --head-repo o/r --head-ref ci/quarantine-sync; is "the App can" "$RC" 0
echo y > code; commit more
guard --author "q[bot]" --actor "q[bot]" --app "q[bot]" --head-repo o/r --head-ref ci/quarantine-sync; is "but with no other file" "$RC" 1
git checkout -q main; cp "$W/listed.json" .github/quarantine.json; commit list
git checkout -qb fix; cp "$W/empty.json" .github/quarantine.json; echo fixed > code; commit fix
guard --author me --actor me --app "" --head-repo fork/r --head-ref fix; is "a person who fixed the test takes it out in the same pull request" "$RC" 0
cp "$W/bad.json" .github/quarantine.json; commit bad
guard --author me --actor me --app "" --head-repo o/r --head-ref fix; is "a bad list fails" "$RC" 1
OUT="$(node "$Q" guard 2>&1)"; is "on main a bad list fails too" "$?" 1
OUT="$(node "$Q" guard --base nope 2>&1)"; is "a base that is no commit: exit 2" "$?" 2
cd "$ROOT" || exit 2

# --- the workflows ---
job() { awk -v id="  $2:" '$0 == id {on=1; next} on && /^  [a-z-]+:$/ {exit} on' "$1"; }
evaluate_job="$(job "$WF" evaluate)" publish_job="$(job "$WF" publish)"
OUT="$(node "$Q" guard 2>&1)"; is "the repo's own list is valid" "$?" 0
grep -qE '^  (pull_request|pull_request_target|workflow_run|push):' "$WF" && fail "quarantine.yml must start on its schedule or by hand only" || ok "only the schedule and a person start quarantine.yml"
only_main="$(awk '/- name: Only on main/ {on=1; next} on && /run: \|/ {body=1; next} body && /^      - / {exit} body' "$WF")"
[ -n "$only_main" ] && GITHUB_REF=refs/heads/main bash -c "$only_main" > /dev/null && ok "it runs on main" || fail "the main check fails on main"
GITHUB_REF=refs/heads/dev bash -c "$only_main" > /dev/null && fail "it runs on another branch" || ok "it stops on another branch"
has -F "github.ref == 'refs/heads/main'" <<<"$publish_job" && has -F 'environment: quarantine' <<<"$publish_job" && ok "publish is for main and its environment" || fail "publish is not limited to main"
has -F "vars.QUARANTINE_APP_LOGIN != ''" <<<"$publish_job" && ok "publish waits until the App is set up" || fail "publish runs without an App"
has -F 'secrets.' <<<"$evaluate_job" && fail "evaluate reads a secret" || ok "evaluate has no secret"
has -E 'github\.token|GITHUB_TOKEN' <<<"$publish_job" && fail "publish uses GITHUB_TOKEN" || ok "publish uses the App's token only"
has -E '^ *(contents|issues|pull-requests|actions|checks): write' "$WF" && fail "a job's own token can write" || ok "no job's own token can write"
has -F 'persist-credentials: false' <<<"$evaluate_job" && has -F 'persist-credentials: false' <<<"$publish_job" && ok "no checkout keeps a token" || fail "a checkout keeps its token"
step="$(awk '/- name: Flaky tests to leave out/ {on=1} on && /- name: dotnet test$/ {exit} on' "$CI")"
has -F "github.event_name == 'pull_request' || github.event_name == 'merge_group'" <<<"$step" && ok "main runs every test" || fail "the filter is not limited to pull requests"
has -F 'git fetch --quiet --depth=1 origin refs/heads/main' <<<"$step" && has -F 'git show FETCH_HEAD:.github/quarantine.json' <<<"$step" && ok "the list comes from main, not from the pull request" || fail "the list is not read from main"
has -F '"${leave_out[@]}"' "$CI" && ok "dotnet test gets the arguments" || fail "dotnet test does not get the arguments"
finish
