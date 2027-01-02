#!/usr/bin/env bash
# Tests for scripts/ci/pr-base.sh — the commit a pull request's run diffs against. GitHub's event names the main it recorded, which can be
# older than the main its merge commit sits on. Main's commits in between then looked like the pull request's (runs 53250471088, 53254639068).
set -euo pipefail
CI="$(cd "$(dirname "${BASH_SOURCE[0]}")/../ci" && pwd)"
W="$(mktemp -d)"; trap 'rm -rf "$W"' EXIT
R="$W/repo"
fail() { echo "FAIL: $*"; exit 1; }
commit() { # <file>: adds it and prints the commit
  mkdir -p "$(dirname "$R/$1")"; echo x > "$R/$1"; git -C "$R" add -A; git -C "$R" commit -qm "$1"; git -C "$R" rev-parse HEAD
}
git init -q -b main "$R"
git -C "$R" config user.name t; git -C "$R" config user.email t@localhost
recorded="$(commit README.md)"
git -C "$R" switch -qc work; head="$(commit docs/mine.md)"
git -C "$R" switch -q main; merged_onto="$(commit src/theirs.cs)"
git -C "$R" switch -q --detach; git -C "$R" merge -q --no-ff -m "Merge $head into $merged_onto" "$head"
base() { (cd "$R" && bash "$CI/pr-base.sh" "$@" 2>/dev/null); }

got="$(base "$recorded" "$head")"
[ "$got" = "$merged_onto" ] || fail "want the main that GitHub merged onto, $merged_onto, got $got"
changed="$(git -C "$R" diff --name-only "$got" HEAD)"
[ "$changed" = docs/mine.md ] || fail "only the pull request's own file may count, got: $changed"
echo "PASS: main's newer commits don't count as the pull request's"

[ "$(base "$merged_onto" "$head")" = "$merged_onto" ] || fail "a current base must stay"
echo "PASS: a base that is current stays"

# Anything that isn't that merge keeps the event's base, which can only add files.
[ "$(base "$recorded" "$merged_onto")" = "$recorded" ] || fail "a merge of another head must keep the event's base"
[ "$(base "$recorded" "")" = "$recorded" ] || fail "no head must keep the event's base"
[ "$(base "$head" "$head")" = "$head" ] || fail "a base that the merge's main doesn't hold must stay"
[ -z "$(base "" "$head")" ] || fail "no base must stay empty: changed-areas.sh then runs everything"
git -C "$R" switch -q work
[ "$(base "$recorded" "$head")" = "$recorded" ] || fail "a checkout that is no merge must keep the event's base"
echo "PASS: every other case keeps the event's base"

# The two steps of ci.yml that pick files from the diff ask for it.
yml="$CI/../../.github/workflows/ci.yml"
[ "$(grep -c 'scripts/ci/pr-base.sh "' "$yml")" = 2 ] || fail "ci.yml's changes and format jobs must both call pr-base.sh"
echo "PASS: the changes job and the format job use it"
