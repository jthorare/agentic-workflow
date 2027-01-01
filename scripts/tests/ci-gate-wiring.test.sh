#!/usr/bin/env bash
# The merge gate runs every check script: each tracked scripts/check-*.sh and .mjs is in scripts/ci/gate-checks.json (or is the one that
# builds .NET and is a step of the dotnet job), and scripts/ci/run-gate-checks.sh runs that list side by side, names each
# failed check, and never passes a list it could not read. Also the rules for cutover-prove.yml and the main test reports.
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

# --- the dotnet job's order, and the main reports ---
dotnet="$(job "$CI" dotnet)"
line() { grep -nF -- "$1" <<<"$dotnet" | head -1 | cut -d: -f1; }
judge="$(line judge-cs-hook-surface.test.sh)" bwrap="$(line 'apt-get install -y -qq bubblewrap socat')" smoke="$(line 'run: bash src/Sindri/aot-smoke/run.sh')" sandbox="$(line 'scripts/ci/sandbox-tests.sh')"
[ -n "$judge" ] && [ -n "$bwrap" ] && [ -n "$smoke" ] && [ -n "$sandbox" ] && [ "$judge" -lt "$bwrap" ] && [ "$bwrap" -lt "$smoke" ] && [ "$smoke" -lt "$sandbox" ] \
  && ok "the judge hook contract runs before bubblewrap is there, the Sindri smoke and the sandbox tests after" || fail "order: judge=$judge bwrap=$bwrap smoke=$smoke sandbox=$sandbox"
[ "$(grep -c 'apt-get install .*bubblewrap' <<<"$dotnet")" = 1 ] && ok "bubblewrap is installed once" || fail "bubblewrap is installed more than once"
has -F "always() && github.ref == 'refs/heads/main'" <<<"$dotnet" && has -F 'retention-days: 14' <<<"$dotnet" && ok "main keeps its test reports for 14 days" || fail "main's test reports are not uploaded"

# --- cutover-prove.yml ---
grep -qF 'run: bash scripts/cutover-prove.sh' "$CI" && fail "a pull request still runs cutover-prove.sh" || ok "no pull request runs cutover-prove.sh"
grep -qF 'run: bash scripts/cutover-prove.sh' "$PROVE" && grep -qF 'cron: "0 4 * * 0"' "$PROVE" && grep -qE '^  workflow_dispatch:' "$PROVE" \
  && ok "the weekly workflow runs it" || fail "cutover-prove.yml does not run it weekly and by hand"
alert="$(job "$PROVE" alert)"
has -F "if: failure() && github.ref == 'refs/heads/main'" <<<"$alert" && has -F 'issues: write' <<<"$alert" && ok "a red run on main opens an issue" || fail "no alert job"
has -F 'uses:' <<<"$alert" && fail "the job that can write issues must check nothing out and run no action" || ok "the alert job runs no repo code"
[ "$(grep -c 'issues: write' "$PROVE")" = 1 ] && ok "only the alert job can write" || fail "issues: write is not limited to the alert job"

[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
