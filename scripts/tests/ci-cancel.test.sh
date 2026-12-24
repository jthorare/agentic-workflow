#!/usr/bin/env bash
# .github/workflows/ci-cancel.yml (#6218): a merged or closed PR cancels its ci.yml run that is still going. It does so from
# a file of its own, so it posts no check under a CI name: a skipped one could hide another PR's red run on the same commit.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CI="$ROOT/.github/workflows/ci.yml"
CANCEL="$ROOT/.github/workflows/ci-cancel.yml"
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }

[ -f "$CANCEL" ] || { fail "no .github/workflows/ci-cancel.yml"; exit 1; }

name_of() { sed -n 's/^name: //p' "$1"; }
# The group a file yields for the run of pull request 1234.
group_of() {
  sed -n 's/^  group: //p' "$1" | sed -e "s/\${{ github\.workflow }}/$(name_of "$1")/g" \
    -e 's/\${{ github\.event\.pull_request\.number || github\.ref }}/1234/g' \
    -e 's/\${{ github\.event\.pull_request\.number }}/1234/g'
}
# The lines under one top-level key.
block() { awk -v key="$2:" '$0 == key {on=1; next} on && /^[^ #]/ {exit} on && NF' "$1"; }
job_ids() { block "$1" jobs | sed -n 's/^  \([A-Za-z0-9_-]*\):$/\1/p'; }

ci_group="$(group_of "$CI")"
if [ -n "$ci_group" ] && [ "$(group_of "$CANCEL")" = "$ci_group" ]; then
  ok "both files put PR 1234 in $ci_group"
else
  fail "the groups differ: ci.yml '$ci_group', ci-cancel.yml '$(group_of "$CANCEL")'"
fi
grep -qxF '  cancel-in-progress: true' "$CANCEL" && ok "the new run cancels the one going" || fail "cancel-in-progress isn't true"

[ "$(block "$CANCEL" on)" = "$(printf '  pull_request:\n    types: [closed]')" ] \
  && ok "only a closed PR starts it" || fail "ci-cancel.yml has another trigger"
grep -qF 'closed' <<<"$(block "$CI" on)" && fail "ci.yml starts on closed" || ok "ci.yml doesn't start on closed"

[ "$(grep -E '^ *permissions:' "$CANCEL")" = 'permissions: {}' ] && ok "it has no permission" || fail "ci-cancel.yml asks for a permission"
grep -qE '^ *(- )?uses:' "$CANCEL" && fail "ci-cancel.yml runs an action or checks out" || ok "it checks nothing out"

[ "$(name_of "$CANCEL")" != "$(name_of "$CI")" ] && ok "its workflow name isn't ci.yml's" || fail "both workflows have one name"
[ "$(job_ids "$CANCEL" | grep -c .)" = 1 ] && ok "it has one job" || fail "ci-cancel.yml needs exactly one job"
job_name="$(block "$CANCEL" jobs | sed -n 's/^    name: //p')"
if [ -z "$job_name" ] || grep -qF -- "$job_name" <<<"$(block "$CI" jobs | sed -n 's/^    name: //p'; job_ids "$CI")"; then
  fail "the job needs a name that ci.yml doesn't have, got '$job_name'"
else
  ok "no check of it reads like a CI check"
fi

[ "$fails" = 0 ] && { echo "all passed"; exit 0; }
exit 1
