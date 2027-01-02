#!/usr/bin/env bash
# The merge gate runs every check script: each tracked scripts/check-*.sh and .mjs is in scripts/ci/gate-checks.json (or is the one that
# builds .NET and is a step of the dotnet job), and scripts/ci/run-gate-checks.sh runs that list side by side, names each
# failed check, and never passes a list it could not read. Also what a narrowed pull request still runs, and the
# rules for the workflows on main: cutover-prove.yml, main-watch.yml and nightly-heavy.yml.
set -uo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../lib/test-grep.sh"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CI="$ROOT/.github/workflows/ci.yml"
PROVE="$ROOT/.github/workflows/cutover-prove.yml"
LIST="$ROOT/scripts/ci/gate-checks.json"
RUN="$ROOT/scripts/ci/run-gate-checks.sh"
DOTNET_ONLY="scripts/check-commit-recompile.sh"   # builds .NET, so the dotnet job runs it
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }
W="$(mktemp -d)"
trap 'rm -rf "$W"' EXIT
job() { awk -v id="  $2:" '$0 == id {on=1; next} on && /^  [a-z-]+:$/ {exit} on' "$1"; }

# --- the list ---
missing=""
while IFS= read -r script; do
  [ "$script" = "$DOTNET_ONLY" ] && continue
  jq -e --arg s "$script" '[.checks[] | select(.run | contains($s))] | length == 1' "$LIST" > /dev/null || missing="$missing $script"
done < <(cd "$ROOT" && git ls-files 'scripts/check-*.sh' 'scripts/check-*.mjs')
[ -z "$missing" ] && ok "every check script is in the list once" || fail "not in scripts/ci/gate-checks.json exactly once:$missing"
gone=""
for script in $(jq -r '.checks[].run' "$LIST" | grep -oE 'scripts/check-[a-z-]+\.(sh|mjs)' | sort -u); do [ -f "$ROOT/$script" ] || gone="$gone $script"; done
[ -z "$gone" ] && ok "every script in the list exists" || fail "the list names a script that is gone:$gone"
has -F "run: $DOTNET_ONLY" <<<"$(job "$CI" dotnet)" && ok "the dotnet job runs $DOTNET_ONLY" || fail "no job runs $DOTNET_ONLY"
jq -e '[.checks[] | select(.name == "zizmor" and (.run | contains("binaries-lock.sh fetch zizmor")))] | length == 1' "$LIST" > /dev/null \
  && ok "the pinned zizmor is in the list" || fail "zizmor is not in the list with its pin"
has -F 'run: bash scripts/ci/run-gate-checks.sh' <<<"$(job "$CI" gate)" && ok "the gate job runs the list" || fail "the gate job does not run the list"

# --- the runner ---
manifest() { printf '%s' "$1" > "$W/list.json"; }
run() { OUT="$(env -u GITHUB_ACTIONS "$@" bash "$RUN" --list "$W/list.json" --jobs 4 2>&1)"; RC=$?; }
A=1111111111111111111111111111111111111111

manifest '{"checks": [{"name": "one", "run": "echo from-one"}, {"name": "two", "run": "test -f AGENTS.md"}]}'
run; [ "$RC" = 0 ] && has -E '^pass +one ' <<<"$OUT" && has -E '^pass +two ' <<<"$OUT" && ok "green checks pass, run at the repo root" || fail "green list: rc=$RC $OUT"

manifest '{"checks": [{"name": "bad", "run": "echo why-it-broke; exit 3"}, {"name": "good", "run": "true"}, {"name": "worse", "run": "exit 1"}]}'
run; [ "$RC" = 1 ] && has -F 'why-it-broke' <<<"$OUT" && has -E '^FAIL +bad .*exit 3' <<<"$OUT" && has -E '^FAIL +worse ' <<<"$OUT" && has -E '^pass +good ' <<<"$OUT" \
  && ok "every failed check is named with its output and the others still run" || fail "red list: rc=$RC $OUT"

manifest '{"checks": [{"name": "soft", "run": "echo drifted; exit 1", "warn": true}]}'
run; [ "$RC" = 0 ] && has -E '^warn +soft ' <<<"$OUT" && has -F drifted <<<"$OUT" && ok "a warn check never fails the gate" || fail "warn: rc=$RC $OUT"

manifest '{"checks": [{"name": "diff", "run": "echo base=$BASE; exit 1", "needs": "base"}, {"name": "pr", "run": "echo head=$HEAD; exit 1", "needs": "pr"}]}'
# both end red, because only then is their output printed
run BASE= HEAD= EVENT_NAME=push
[ "$RC" = 0 ] && has -E '^skip +diff ' <<<"$OUT" && has -E '^skip +pr ' <<<"$OUT" && ok "without a base both are skipped by name" || fail "no base: rc=$RC $OUT"
run BASE=0000000000000000000000000000000000000000 HEAD= EVENT_NAME=push
has -E '^skip +diff ' <<<"$OUT" && ok "the all-zero base of a new branch is no base" || fail "zero base: $OUT"
run BASE=$A HEAD=$A EVENT_NAME=push
has -F "base=$A" <<<"$OUT" && has -E '^skip +pr ' <<<"$OUT" && ok "a push runs the diff check, not the pull request one" || fail "push: $OUT"
run BASE=$A HEAD=$A EVENT_NAME=merge_group
has -F "head=$A" <<<"$OUT" && ok "a merge group runs the pull request check" || fail "merge_group: $OUT"

# three checks that each wait for the other two: one after the other, none would end
manifest "$(jq -n --arg w "$W" '{checks: [range(3) | {name: "p\(.)", run: "touch \($w)/p\(.); for i in $(seq 100); do [ -e \($w)/p0 ] && [ -e \($w)/p1 ] && [ -e \($w)/p2 ] && exit 0; sleep 0.1; done; exit 1"}]}')"
run; [ "$RC" = 0 ] && ok "the checks run side by side" || fail "not parallel: $OUT"

for bad in '{"checks": []}' 'not json' '{"checks": [{"name": "x"}]}' '{"checks": [{"name": "x", "run": "true"}, {"name": "x", "run": "true"}]}' \
  '{"checks": [{"name": "a b", "run": "true"}]}' '{"checks": [{"name": "x", "run": "true", "needs": "typo"}]}'; do
  manifest "$bad"; run; [ "$RC" = 2 ] && ok "refused: $bad" || fail "rc=$RC for $bad: $OUT"
done

# --- the .NET jobs ---
build="$(job "$CI" dotnet)" tests="$(job "$CI" dotnet-tests)" hooks="$(job "$CI" dotnet-hooks)" sandbox="$(job "$CI" dotnet-sandbox)"
line() { grep -nF -- "$1" <<<"$sandbox" | head -1 | cut -d: -f1; }
bwrap="$(line 'apt-get install -y -qq bubblewrap socat')" smoke="$(line 'run: bash src/Sindri/aot-smoke/run.sh')" last="$(line 'bash scripts/ci/sandbox-tests.sh - ')"
[ -n "$bwrap" ] && [ -n "$smoke" ] && [ -n "$last" ] && [ "$bwrap" -lt "$smoke" ] && [ "$smoke" -lt "$last" ] \
  && ok "the Sindri smoke and the sandbox tests run after bubblewrap is there" || fail "order: bwrap=$bwrap smoke=$smoke sandbox=$last"
has -F 'judge-cs-hook-surface.test.sh' <<<"$hooks" && [ "$(grep -c 'apt-get install .*bubblewrap' "$CI")" = 1 ] \
  && ok "the judge hook contract runs where no bubblewrap is" || fail "the judge hook contract left dotnet-hooks, or another job installs bubblewrap"
has -F 'run: bash scripts/ci/sandbox-tests.sh --skips-only TestResults' <<<"$tests" && ok "each shard names a test it skips for want of a sandbox" || fail "no shard checks its skips"
[ "$(grep -cF -- '-warnaserror' <<<"$build")" = 2 ] && ! has -F 'RunAnalyzers=false' <<<"$build" && ok "the build job runs the analyzers" || fail "the build job leaves the analyzers out"
for id in dotnet-tests dotnet-hooks dotnet-sandbox dotnet-aot; do
  [ "$(awk '/^    needs: / {print $2}' <<<"$(job "$CI" "$id")")" = changes ] && ok "$id waits for no build" || fail "$id waits for another job"
done

# --- what a narrowed pull request still runs (which job: ci-plan-jobs.test.sh) ---
# if_of <job's text> <step name>: the step's condition
if_of() { awk -v n="      - name: $2" '$0 == n {on=1; next} on && /^      - / {exit} on && /^        if: / {print; exit}' <<<"$1"; }
for name in "Publish the judge and aw-hook (their NativeAOT smokes)" "Hook contract" "Hook contract, judge"; do
  cond="$(if_of "$hooks" "$name")"
  has -F "env.JUDGE_HOOKS == 'true'" <<<"$cond" && has -F "env.SANDBOX == 'true'" <<<"$cond" && ok "$name runs for a hook or sandbox change" || fail "$name: $cond"
done
for name in "Publish the judge and aw-hook (their NativeAOT smokes)" "Hook contract, sindri" "Install bubblewrap and socat" "Sindri host smoke" "Tests that need a real sandbox"; do
  has -F "      - name: $name" <<<"$sandbox" && [ -z "$(if_of "$sandbox" "$name")" ] && ok "$name runs whenever dotnet-sandbox does" || fail "$name in dotnet-sandbox: $(if_of "$sandbox" "$name")"
done
for name in "dotnet test" "Per-test lane cap (LANE-TEST-001/002)" "Test reports lost to a name clash"; do
  has -F "      - name: $name" <<<"$tests" && [ -z "$(if_of "$tests" "$name")" ] && ok "$name runs in every shard" || fail "$name in dotnet-tests: $(if_of "$tests" "$name")"
done
has -F "(env.FULL == 'true' || env.PROJECTS != '')" <<<"$(if_of "$build" "Every test has a lane (LANE-TEST-002)")" && ok "the lane check needs a test project" || fail "the lane check runs without a test project"
[ "$(if_of "$build" "dotnet restore (locked, signature-verified) and the NuGet supply-chain check")" = "        if: steps.sln.outputs.run == 'true'" ] \
  && ok "every .NET change checks the packages" || fail "the package check is narrowed"
for out in $(job "$CI" changes | sed -n 's/^      \([a-z_]*\): \${{ steps.detect.outputs.*/\1/p'); do
  (cd "$ROOT" && bash scripts/ci/changed-areas.sh push) | has "^$out=" && ok "changed-areas.sh prints $out" || fail "the changes job hands on '$out', which changed-areas.sh never prints"
done

# --- main: main-watch.yml and nightly-heavy.yml ---
on="$(awk '/^on:$/ {on=1; next} on && /^[a-z]/ {exit} on' "$CI")"
has -E '^  push:' <<<"$on" && fail "ci.yml runs on a push to main again" || ok "ci.yml runs on no push"
WATCH="$ROOT/.github/workflows/main-watch.yml" NIGHT="$ROOT/.github/workflows/nightly-heavy.yml"
watch="$(job "$WATCH" test)"
grep -qF 'cron: "0 */6 * * *"' "$WATCH" && has -F 'dotnet test --solution AgenticWorkflow.slnx' <<<"$watch" && ok "every 6 hours every test runs on main" || fail "main-watch.yml does not test the solution every 6 hours"
has -E 'quarantine-args|filter-not-method' <<<"$watch" && fail "main leaves out quarantined tests, so none can earn its way out" || ok "main leaves no quarantined test out"
has -F "always() && github.ref == 'refs/heads/main'" <<<"$watch" && has -F 'name: main-ctrf' <<<"$watch" && has -F 'retention-days: 14' <<<"$watch" \
  && ok "main keeps its test reports for 14 days" || fail "main's test reports are not uploaded"
grep -qF -- '--workflow main-watch.yml' "$ROOT/.github/workflows/quarantine.yml" && ok "the quarantine reads main-watch.yml's reports" || fail "the quarantine does not read main-watch.yml"
grep -qF 'run: dotnet format AgenticWorkflow.slnx --verify-no-changes' "$WATCH" && ok "and the whole format check" || fail "main-watch.yml has no format check"
grep -qF 'cron: "0 3 * * *"' "$NIGHT" && grep -qF 'src/*/aot-smoke/run.sh' "$NIGHT" && grep -qF 'bash scripts/scaffold/e2e.sh' "$NIGHT" && grep -qF 'run: node scripts/ci/lane-budgets.mjs' "$NIGHT" \
  && ok "every night the smokes, the scaffold and the lane times run" || fail "nightly-heavy.yml misses a part"

# The hook steps start what a smoke built, so the smoke is in the same job.
for file in "$CI" "$WATCH" "$NIGHT"; do
  grep -qE 'run-native\.sh( |$)' "$file" && grep -qE 'src/(Hooks|\*)/aot-smoke/run\.sh' "$file" && ok "${file##*/} builds aw-hook and runs hook suites on it" || fail "${file##*/} has no hook suite or no aw-hook"
done
gone="$(grep -ohE '(bash|sh) [A-Za-z0-9_./-]+\.sh' "$CI" "$WATCH" "$NIGHT" | cut -d' ' -f2 | sort -u | while IFS= read -r f; do [ -e "$ROOT/$f" ] || echo "$f"; done)"
[ -z "$gone" ] && ok "every script the three workflows run exists" || fail "a workflow runs a script that is gone: $gone"

# --- cutover-prove.yml ---
grep -qF 'run: bash scripts/cutover-prove.sh' "$CI" && fail "a pull request still runs cutover-prove.sh" || ok "no pull request runs cutover-prove.sh"
grep -qF 'run: bash scripts/cutover-prove.sh' "$PROVE" && grep -qF 'cron: "0 4 * * 0"' "$PROVE" && grep -qE '^  workflow_dispatch:' "$PROVE" \
  && ok "the weekly workflow runs it" || fail "cutover-prove.yml does not run it weekly and by hand"

# --- the workflows that run on main by themselves ---
for file in "$PROVE" "$WATCH" "$NIGHT"; do
  name="${file##*/}" alert="$(job "$file" alert)"
  has -F "if: failure() && github.ref == 'refs/heads/main'" <<<"$alert" && has -F 'issues: write' <<<"$alert" && ok "$name: a red run on main opens an issue" || fail "$name: no alert job"
  has -F 'uses:' <<<"$alert" && fail "$name: the job that can write issues must check nothing out and run no action" || ok "$name: the alert job runs no repo code"
  [ "$(grep -cE '^ +[a-z-]+: write' "$file")" = 1 ] && ok "$name: only the alert job can write" || fail "$name: a write permission outside the alert job"
  for id in $(awk '/^jobs:/ {on=1; next} on && /^  [a-z-]+:$/ {sub(/:$/, "", $1); print $1}' "$file"); do
    [ "$id" = alert ] || has -E "^    needs: .*\\b$id\\b" <<<"$alert" || fail "$name: the alert job does not watch $id"
  done
done

[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
