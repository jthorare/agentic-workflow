#!/usr/bin/env bash
# .github/workflows/ci.yml on a draft PR (#5936): the long jobs skip and come with ready_for_review, and the result's check says
# it was skipped, so no reader (aw-meta's ci gate included) takes a draft run for a full pass.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CI="$ROOT/.github/workflows/ci.yml"
OPTIONAL="dotnet-tests dotnet-hooks dotnet-sandbox dotnet-aot scaffold"   # scripts/ci/plan-jobs.mjs chooses them
LONG="bash-tests-linux bash-tests-macos dotnet dotnet-format tla $OPTIONAL"
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }

# One job's lines: from "  <id>:" to the next job.
job() { awk -v id="  $1:" '$0 == id {on=1; next} on && /^  [a-z-]+:$/ {exit} on' "$CI"; }

grep -qF 'types: [opened, synchronize, reopened, ready_for_review]' "$CI" && ok "ready_for_review starts a run" || fail "no ready_for_review type"
for id in bash-tests-linux bash-tests-macos dotnet dotnet-format tla; do
  grep -qF 'if: ${{ !github.event.pull_request.draft }}' <<<"$(job "$id")" && ok "$id skips a draft" || fail "$id runs on a draft"
done
for id in $OPTIONAL; do
  grep -qF "if: \${{ !github.event.pull_request.draft && contains(fromJSON(needs.changes.outputs.jobs || '[]'), '$id') }}" <<<"$(job "$id")" \
    && ok "$id skips a draft and a change that doesn't need it" || fail "$id's condition"
done
grep -qF 'jobs: ${{ steps.plan.outputs.jobs }}' <<<"$(job changes)" && ok "changes hands the chosen jobs on" || fail "no jobs output"
for id in changes gate pr-description; do
  grep -qF 'pull_request.draft' <<<"$(job "$id")" && fail "$id skips a draft" || ok "$id runs on a draft"
done
grep -qF "name: \"\${{ github.event.pull_request.draft && 'CI result (skipped: draft)' || 'CI result' }}\"" <<<"$(job ci-result)" \
  && ok "a draft's result check says it was skipped" || fail "the result check's name hides the draft skip"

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
# needs <jobs skipped, space separated> [<result of gate>]
needs() {
  local out="{\"gate\":{\"result\":\"${2:-success}\"}" id r
  for id in changes $LONG; do
    r=success
    case " $1 " in *" $id "*) r=skipped ;; esac
    out+=",\"$id\":{\"result\":\"$r\"}"
  done
  echo "$out}"
}
# result <draft> <chosen jobs, as JSON> <jobs skipped> [<result of gate>]
result() { NEEDS="$(needs "$3" "${4:-}")" DRAFT="$1" JOBS="$2" bash -c "$step" >/dev/null 2>&1; echo $?; }
is() { local want="$1" what="$2"; shift 2; [ "$(result "$@")" = "$want" ] && ok "$what" || fail "$what"; }

ALL="$(printf '%s\n' $OPTIONAL | jq -Rnc '[inputs]')"
is 0 "a draft with skipped long jobs passes" true "$ALL" "$LONG"
is 1 "a draft with a red quick job fails" true "$ALL" "$LONG" failure
is 0 "a ready PR with every job green passes" false "$ALL" ""
is 0 "a ready PR passes without the optional jobs it didn't need" false '[]' "$OPTIONAL"
for id in $OPTIONAL; do
  is 1 "$id is red when it had to run and was skipped" false "$ALL" "$id"
  is 1 "a skip of $id with no answer from changes is red" false "" "$id"
done
for id in bash-tests-linux bash-tests-macos dotnet dotnet-format tla; do
  is 1 "a ready PR with $id skipped is red" false '[]' "$id"
done

[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
