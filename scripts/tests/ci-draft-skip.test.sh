#!/usr/bin/env bash
# .github/workflows/ci.yml on a draft PR (#5936): the long jobs skip and come with ready_for_review, and the result's check says
# it was skipped, so no reader (aw-meta's ci gate included) takes a draft run for a full pass.
# On a merged or closed PR (#6218): the `closed` run cancels the PR's run in progress and skips every job of its own.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CI="$ROOT/.github/workflows/ci.yml"
LONG="bash-tests dotnet dotnet-format dotnet-budgets scaffold tla"
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }

# One job's lines: from "  <id>:" to the next job.
job() { awk -v id="  $1:" '$0 == id {on=1; next} on && /^  [a-z-]+:$/ {exit} on' "$CI"; }

grep -qxF '    types: [opened, synchronize, reopened, ready_for_review, closed]' "$CI" \
  && ok "ready_for_review and closed start a run" || fail "the pull_request types aren't opened, synchronize, reopened, ready_for_review, closed"
for id in $LONG; do
  grep -qF 'if: ${{ !github.event.pull_request.draft }}' <<<"$(job "$id")" && ok "$id skips a draft" || fail "$id runs on a draft"
done
for id in changes gate pr-description; do
  grep -qF 'pull_request.draft' <<<"$(job "$id")" && fail "$id skips a draft" || ok "$id runs on a draft"
done
grep -qF "name: \"\${{ github.event.pull_request.draft && 'CI result (skipped: draft)' || 'CI result' }}\"" <<<"$(job ci-result)" \
  && ok "a draft's result check says it was skipped" || fail "the result check's name hides the draft skip"

# The closed run lands in the PR's own group and cancels what runs there. Main's group is its ref, and nothing on main is cancelled.
grep -qxF '  group: ci-${{ github.workflow }}-${{ github.event.pull_request.number || github.ref }}' "$CI" \
  && ok "a PR's runs share one group, apart from main's" || fail "the concurrency group changed"
grep -qxF "  cancel-in-progress: \${{ github.event_name == 'pull_request' }}" "$CI" \
  && ok "only a pull request's run cancels" || fail "cancel-in-progress changed"

# Every job skips on closed: by its own condition, or with `changes`. A status function in `if` would run it all the same.
NOT_CLOSED="github.event.action != 'closed'"
ids="$(awk '/^jobs:$/ {on=1; next} on && /^  [A-Za-z0-9_-]+:/ {sub(/:.*/, ""); print $1}' "$CI")"
[ -n "$ids" ] || fail "no jobs found in ci.yml"
for id in $ids; do
  cond="$(job "$id" | grep -E '^    if:')"
  if [ "$id" = ci-result ]; then
    want="    if: \${{ always() && $NOT_CLOSED }}"
  elif grep -qE '^    needs: (changes$|\[(.*, )?changes[],])' <<<"$(job "$id")"; then
    grep -qE '(always|failure|cancelled|success)\(' <<<"$cond" && fail "$id runs on a closed PR" || ok "$id skips a closed PR with changes"
    continue
  else
    want="    if: \${{ $NOT_CLOSED }}"
  fi
  [ "$cond" = "$want" ] && ok "$id skips a closed PR" || fail "$id runs on a closed PR, or its condition isn't: ${want#    }"
done

# GitHub starts no job of a workflow file that isn't valid YAML, so nothing on GitHub can report it.
if python3 -c 'import yaml' 2>/dev/null; then
  for f in "$ROOT"/.github/workflows/*.yml; do
    why="$(python3 -c 'import sys, yaml; yaml.safe_load(open(sys.argv[1], encoding="utf-8"))' "$f" 2>&1)" \
      && ok "${f##*/} is valid YAML" || fail "${f##*/} is not valid YAML: $(tail -1 <<<"$why")"
  done
else
  echo "SKIP: python3 has no yaml module, so the workflow files weren't parsed"
fi

# The result step's script, run as the workflow runs it.
step="$(job ci-result | awk '/^        run: \|$/ {on=1; next} on' | sed 's/^          //')"
needs() { # <result of the long jobs> <result of gate>
  local out="{\"gate\":{\"result\":\"$2\"}" id
  for id in $LONG; do out+=",\"$id\":{\"result\":\"$1\"}"; done
  echo "$out}"
}
result() { NEEDS="$(needs "$2" "$3")" DRAFT="$1" bash -c "$step" >/dev/null 2>&1; echo $?; }

[ "$(result true skipped success)" = 0 ] && ok "a draft with skipped long jobs passes" || fail "a draft run is red"
[ "$(result true skipped failure)" = 1 ] && ok "a draft with a red quick job fails" || fail "a red quick job passed on a draft"
[ "$(result false skipped success)" = 1 ] && ok "a ready PR with a skipped job fails" || fail "a skipped job passed on a ready PR"
[ "$(result false success success)" = 0 ] && ok "a ready PR with every job green passes" || fail "a full pass is red"

[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
