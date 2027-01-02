#!/usr/bin/env bash
# Tests for scripts/check-review-deps.sh on a scratch repo: a checker that answers passes, a refused or missing one fails with its reason.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../lib/test-grep.sh"
CHECK="$(cd "$(dirname "$0")/.." && pwd)/check-review-deps.sh"
W="$(mktemp -d "${TMPDIR:-/tmp}/check-review-deps-test.XXXXXX")"
trap 'rm -rf "$W"' EXIT
fails=0
R="$W/repo"
mkdir -p "$R/.agentic-workflow"
git -C "$R" init -q
commit() { git -C "$R" add -A && git -C "$R" -c user.name=t -c user.email=t@example.invalid commit -q -m "$1"; }
entry() { jq -n --argjson a "$1" '{version: 1, entries: [{id: "check-deps", run: {argv: $a, cwd: "repo"}, effects: "read-only"}]}' > "$R/.agentic-workflow/commands.json"; }
expect() { # name, exit code, text in the output
  local out rc=0
  out="$(bash "$CHECK" --root "$R" 2>&1)" || rc=$?
  if [ "$rc" = "$2" ] && has -F -- "$3" <<<"$out"; then echo "PASS: $1"; else echo "FAIL: $1: exit $rc, want $2 and '$3': $out"; fails=$((fails + 1)); fi
}

printf 'exit "$(cat "$1/rc")"\n' > "$R/deps.sh"
echo 0 > "$R/rc"; entry '["bash","deps.sh","{head}"]'; commit ok
expect "a checker that passes is an answer" 0 "answers: pass"
ln -s rc "$R/inside"; commit inside
expect "a tracked link inside the tree is fine" 0 "answers: pass"
echo 1 > "$R/rc"; commit rules
expect "a failing rule is an answer" 0 "answers: fail"
ln -s /nonexistent-fixture-root/x "$R/out"; commit out
expect "a tracked link out of the tree fails and is named" 1 "(head-symlink): the PR's out is a symlink"
git -C "$R" rm -q out; entry '["bash","deps.sh"]'; commit nohead
expect "an entry without {head} fails" 1 "(no-head-root)"
git -C "$R" rm -q .agentic-workflow/commands.json; commit none
expect "no check-deps entry fails" 1 "(no-commands-file)"

[ "$fails" -eq 0 ] && echo "check-review-deps.test.sh: all passed"
exit "$fails"
