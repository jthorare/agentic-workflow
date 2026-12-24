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
base=$(g rev-parse HEAD)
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
# b merges main in: the merge base holds 57 now, and b still holds the number that a took
g switch -qc merged b; g merge -q --no-edit "$first" > /dev/null 2>&1 || { g checkout -q --theirs -- "$FILE"; g commit -qam merged; }
check "before the merge: the same number after merging main in is still taken" "$(run --head merged --against "$first")" \
  "check-view-version: merged raises the view version to 57, but $first has 57 already. Take 58.
exit=1"
g switch -q main; g switch -qc squashed; g commit -q --allow-empty -m "b after the merge (#3)"
check "after the merge: the same, against the commit before the squash" "$(run --head merged --against squashed^)" \
  "check-view-version: merged raises the view version to 57, but squashed^ has 57 already. Take 58.
exit=1"

# a raise that was taken back is no raise
g switch -qc undone "$base"; version 57 "raise"; version 56 "take it back"
check "a raise that was taken back passes" "$(run --head undone --against "$base")" "check-view-version: not raised
exit=0"
g merge -q --no-edit "$first" > /dev/null 2>&1 || { g checkout -q --theirs -- "$FILE"; g commit -qam merged; }
check "and still passes after main took that number" "$(run --head undone --against "$first")" "check-view-version: not raised
exit=0"

# a raise made only while a conflict of a merge is resolved
g switch -qc side "$base"; echo y > "$REPO/y"; g add -A; g commit -qm side
g switch -qc resolved "$base"; echo z > "$REPO/z"; g add -A; g commit -qm work
g merge -q --no-commit side > /dev/null 2>&1; sed -i.bak 's/= 56;/= 57;/' "$REPO/$FILE"; rm "$REPO/$FILE.bak"; g commit -qam resolved
g switch -qc later side; version 57 "another takes 57"
g switch -q resolved; g merge -q --no-edit later > /dev/null 2>&1 || { g checkout -q --theirs -- "$FILE"; g commit -qam merged; }
check "a raise made in a merge commit counts too" "$(run --head resolved --against later)" \
  "check-view-version: resolved raises the view version to 57, but later has 57 already. Take 58.
exit=1"

g switch -qc lowered main; version 55 "lower"
check "a lowered number is named as lowered" "$(run --head lowered)" \
  "check-view-version: lowered lowers the view version to 55, but main has 57. Keep 57, or take 58.
exit=1"

# origin/main here is older than origin's main: the default mode reads what it has just fetched
g switch -qc stale "$base"; version 57 "raise to 57"
g config remote.origin.fetch '+refs/heads/none:refs/remotes/origin/none'
g update-ref refs/remotes/origin/main "$base"
check "a stale origin/main doesn't pass a taken number" "$(run --head stale)" \
  "check-view-version: stale raises the view version to 57, but main has 57 already. Take 58.
exit=1"
g switch -qc nofile "$base"; g rm -q "$FILE"; g commit -qm "no file"
check "a commit without the file is exit 2" "$(run --head nofile | tail -1)" "exit=2"
g remote set-url origin "$WORK/gone.git"
check "a fetch that fails is exit 2" "$(run --head stale | tail -1)" "exit=2"
check "an unknown ref is exit 2" "$(run --head nope | tail -1)" "exit=2"
check "an unknown flag is exit 2" "$(run --bogus | tail -1)" "exit=2"
exit $fail
