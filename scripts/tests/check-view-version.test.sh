#!/usr/bin/env bash
# Tests for scripts/check-view-version.sh on a scratch repo with its own bare origin: a pull request that raises
# ViewSchema.Version must raise it above the number on main before its merge; after a squash merge the same question
# is asked of the pull request's head against the commit before that merge; a head that is already in --against is refused.
# Run: bash scripts/tests/check-view-version.test.sh
set -uo pipefail
SCRIPT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/check-view-version.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
WORK="$(mktemp -d)"
trap 'find "$WORK" -delete 2> /dev/null' EXIT
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_SYSTEM=/dev/null
export GIT_AUTHOR_NAME=t GIT_AUTHOR_EMAIL=t@example.invalid GIT_COMMITTER_NAME=t GIT_COMMITTER_EMAIL=t@example.invalid
REPO="$WORK/repo"
git init -q --bare -b main "$WORK/origin.git"
git clone -q "$WORK/origin.git" "$REPO" 2> /dev/null
g() { git -C "$REPO" "$@"; }
FILE=src/Sindri/Aw.Sindri.Core/Views/ViewSchema.cs
# version <n> <note>: write the file with that number and commit it
version() {
  mkdir -p "$REPO/$(dirname "$FILE")"
  printf 'public static class ViewSchema\n{\n    public const int Version = %s;\n}\n' "$1" > "$REPO/$FILE"
  g add -A; g commit -qm "$2"
}
run() { (cd "$REPO" && bash "$SCRIPT" "$@" 2>&1); echo "exit=$?"; }
version 56 base; g push -q origin HEAD:main
g switch -qc a; version 57 "a raises"
g switch -qc b main; version 57 "b raises"
g switch -qc other main; echo x > "$REPO/x"; g add -A; g commit -qm "other"

check "a raise above main passes" "$(run --head a)" "check-view-version: 57 is above 56
exit=0"
check "no raise passes" "$(run --head other)" "check-view-version: not raised
exit=0"

# the first one squash-merges
g switch -q main; g merge -q --squash a > /dev/null; g commit -qm "a (#1)"; g push -q origin HEAD:main
check "two pull requests raise 56 to 57: the second fails and says 58" "$(run --head b)" \
  "check-view-version: b raises the view version to 57, but main has 57 already. Take 58.
exit=1"

# after the merges, the question is asked against the commit before each merge
g merge -q --squash -X theirs b > /dev/null; g commit -qm "b (#2)" --allow-empty; g push -q origin HEAD:main
first=$(g rev-parse main~1) second=$(g rev-parse main)
check "a merged pull request passes against the commit before its merge" "$(run --head a --against "$first^")" \
  "check-view-version: 57 is above 56
exit=0"
check "the second merged one fails against the commit before its merge" "$(run --head b --against "$second^")" \
  "check-view-version: b raises the view version to 57, but $second^ has 57 already. Take 58.
exit=1"
check "a head that is already in --against is refused, not passed" "$(run --head "$first" --against origin/main)" \
  "check-view-version: $first is already in origin/main: compare it with the commit before its merge
exit=2"
check "an unknown ref is exit 2" "$(run --head nope | tail -1)" "exit=2"
check "an unknown flag is exit 2" "$(run --bogus | tail -1)" "exit=2"
exit $fail
