#!/usr/bin/env bash
# Tests for scripts/main-watch.sh on a scratch repo with its own bare origin, a stub heavy, a stub dotnet whose results
# come from files in the checked-out tree, and a stub gh that records what it was asked. Nothing reaches GitHub, and HOME
# is never changed. Linux only (the script needs flock).
# Run: bash scripts/tests/main-watch.test.sh
set -uo pipefail
command -v flock > /dev/null || { echo "skip - no flock: main-watch runs on linux only"; exit 0; }
SCRIPT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/main-watch.sh"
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

mkdir -p "$WORK/bin"
# the stub dotnet. In the tree: BREAKBUILD breaks the solution; <project>/fail lists failing tests; together.a + together.b
# fail tests/A.Tests only when both are there.
cat > "$WORK/bin/dotnet" <<'STUB'
#!/usr/bin/env bash
echo "$*" >> "$CALLS"
case "$1" in
  clean) exit 0 ;;
  build)
    if [ -f BREAKBUILD ] && [ "$2" = AgenticWorkflow.slnx ]; then echo "$PWD/x.cs(1,1): error CS1: broken"; exit 1; fi
    exit 0 ;;
esac
dir="" out=""
while [ $# -gt 0 ]; do
  case "$1" in --project) dir=$2 ;; --results-directory) out=$2 ;; esac
  shift
done
failed=$(cat "$dir/fail" 2> /dev/null)
if [ "$dir" = tests/A.Tests ] && [ -f together.a ] && [ -f together.b ]; then failed="N.A.Together"; fi
jq -n --arg f "$failed" '($f | split("\n") | map(select(. != ""))) as $f |
  {results: {summary: {tests: (($f | length) + 1)}, tests: ([{name: "N.A.Ok", status: "passed"}] + ($f | map({name: ., status: "failed"})))}}' \
  > "$out/r.json"
[ -z "$failed" ]
STUB
cat > "$WORK/bin/gh" <<'STUB'
#!/usr/bin/env bash
n=$(($(wc -l < "$GH/log" 2> /dev/null || echo 0) + 1))
echo "$*" >> "$GH/log"
prev=""
for a in "$@"; do [ "$prev" != --body-file ] || cp "$a" "$GH/body.$n"; prev=$a; done
case "$1 $2" in
  "issue list") cat "$GH/open" 2> /dev/null ;;
  "issue create") echo 7001 > "$GH/open" ;;
esac
exit 0
STUB
chmod +x "$WORK/bin/dotnet" "$WORK/bin/gh"
export PATH="$WORK/bin:$PATH"

# new <name>: a scratch origin, clone, state and gh record, with one commit on main and one pass over it
new() {
  R="$WORK/$1"
  export AW_STATE_DIR="$R/state" GH="$R/gh" CALLS="$R/calls"
  mkdir -p "$AW_STATE_DIR/bin-r1b" "$GH"
  printf '#!/bin/sh\nshift\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"; chmod +x "$AW_STATE_DIR/bin-r1b/heavy"
  git init -q --bare -b main "$R/origin.git"
  git clone -q "$R/origin.git" "$R/clone" 2> /dev/null
  mkdir -p "$R/clone/src/Lib" "$R/clone/tests/A.Tests" "$R/clone/tests/B.Tests"
  echo '<Project />' > "$R/clone/src/Lib/Lib.csproj"
  printf '<Project>\n  <ProjectReference Include="..\\..\\src\\Lib\\Lib.csproj" />\n</Project>\n' > "$R/clone/tests/A.Tests/A.Tests.csproj"
  echo '<Project />' > "$R/clone/tests/B.Tests/B.Tests.csproj"
  commit base src/Lib/a.cs
  pass > /dev/null
}
# commit <subject> <file> [content]: one commit on main, pushed
commit() {
  mkdir -p "$(dirname "$R/clone/$2")"; printf '%s\n' "${3:-$1}" >> "$R/clone/$2"
  git -C "$R/clone" add -A; git -C "$R/clone" commit -qm "$1"; git -C "$R/clone" push -q origin HEAD:main
}
pass() { bash "$SCRIPT" --repo "$R/clone" --github o/r "$@" 2>&1; }
remote() { git -C "$R/origin.git" rev-parse -q --verify "refs/heads/$1" 2> /dev/null; }
asked() { cat "$GH/log" 2> /dev/null | grep -c "^$1"; }
ran() { grep -c "^test --project tests/$1" "$CALLS" 2> /dev/null || true; }

new green
check "a green first pass moves main-builds to main" "$(remote main-builds)" "$(remote main)"
check "the first pass of all has no batch and runs no tests" "$(ran A)$(ran B)" "00"
commit "change lib (#2)" src/Lib/a.cs; : > "$CALLS"
pass > /dev/null
check "a change in a library runs the tests that reference it, and no others" "$(ran A)$(ran B)" "10"
: > "$CALLS"; commit "docs (#3)" docs/x.md; pass > /dev/null
check "a change in docs runs no tests and still moves main-builds" "$(ran A)$(ran B) $(remote main-builds)" "00 $(remote main)"
: > "$CALLS"; commit "props (#4)" Directory.Build.props; pass > /dev/null
check "a shared build file runs all tests" "$(ran A)$(ran B)" "11"
: > "$CALLS"; pass > /dev/null
check "main didn't move: the pass does nothing" "$(wc -l < "$CALLS" | tr -d ' ')" "0"
check "no issue was asked for on green" "$(asked 'issue')" "0"

new broken
good=$(remote main-builds)
commit "break (#5)" BREAKBUILD
out=$(pass)
check "a commit that doesn't build never gets main-builds" "$(remote main-builds)" "$good"
check "it says broken" "$(echo "$out" | grep -c ': reported')" "1"
check "the issue has main:red and team:linux" "$(grep -c '^issue create -R o/r --title \[main\] broken: .*#5.* --label main:red --label team:linux' "$GH/log")" "1"
check "State of main gets a broken comment" "$(head -1 "$GH"/body.3)" "Team: linux | broken"
check "no path of this computer is posted" "$(cat "$GH"/body.* | grep -c "$WORK")" "0"
commit "still broken (#6)" src/Lib/a.cs; pass > /dev/null
check "a second broken pass of the same break says nothing" "$(asked 'issue create') $(asked 'issue comment')" "1 1"

new red
commit "bad test (#7)" tests/A.Tests/fail N.A.Bad
pass > /dev/null
check "a red commit that builds gets main-builds" "$(remote main-builds)" "$(remote main)"
check "one issue" "$(asked 'issue create')" "1"
check "State of main gets a red comment" "$(head -1 "$GH"/body.3)" "Team: linux | red"
check "it names the test and the pull request" "$(grep -c -e '- N.A.Bad' -e 'since #7' "$GH/body.3")" "2"
commit "more (#8)" src/Lib/a.cs; pass > /dev/null
check "a test that failed in the last pass too opens no new issue and no comment" "$(asked 'issue create') $(asked 'issue comment')" "1 1"
commit "second bad test (#9)" tests/A.Tests/fail N.A.Worse; pass > /dev/null
check "a second red pass adds a comment on the open issue" "$(asked 'issue create') $(asked 'issue comment 7001')" "1 1"
check "and does not set the label again" "$(grep -c -- '--label main:red --label' "$GH/log") $(grep -c 'edit' "$GH/log")" "1 0"
check "only the new test is named" "$(grep -c -e '- N.A.Worse' "$GH"/body.* | grep -c ':1') $(grep -l -e '- N.A.Worse' "$GH"/body.* | xargs cat | grep -c -e '- N.A.Bad')" "2 0"

new eight
for i in 1 2 3 4 5 6 7 8; do
  if [ "$i" = 6 ]; then
    mkdir -p "$R/clone/tests/A.Tests"; commit "change $i (#1$i)" tests/A.Tests/fail N.A.Bad
  else commit "change $i (#1$i)" src/Lib/a.cs; fi
done
out=$(pass)
check "the bad one of 8 is found" "$(grep -c 'since #16 ' "$GH/body.3")" "1"
check "with 3 looks" "$(echo "$out" | sed -n 's/.*(\([0-9]*\) looks).*/\1/p')" "3"

new together
commit "half one (#21)" together.a; : > /dev/null
commit "half two (#22)" together.b
commit "after (#23)" src/Lib/a.cs
pass > /dev/null
check "two pull requests that only break together: the second one is named" "$(grep -c 'since #22 ' "$GH/body.3")" "1"

new backwards
commit "later (#31)" src/Lib/a.cs
git -C "$R/clone" commit -q --allow-empty -m "ahead"
git -C "$R/clone" push -q origin HEAD:main-builds; ahead=$(remote main-builds)
pass > /dev/null
check "main-builds never goes backwards: an older pass that ends late pushes nothing" "$(remote main-builds)" "$ahead"

new versions
git -C "$R/clone" switch -qc pr-a
file=src/Sindri/Aw.Sindri.Core/Views/ViewSchema.cs
mkdir -p "$R/clone/$(dirname $file)"
echo 'public const int Version = 56;' > "$R/clone/$file"; git -C "$R/clone" add -A
git -C "$R/clone" commit -qm v56; git -C "$R/clone" push -q origin HEAD:main; pass > /dev/null
# two branches take 57
for b in one two; do
  git -C "$R/clone" switch -qc "$b" origin/main
  echo 'public const int Version = 57;' > "$R/clone/$file"; git -C "$R/clone" commit -qam "$b"
done
git -C "$R/clone" push -q origin one:refs/pull/41/head two:refs/pull/42/head
git -C "$R/clone" switch -qC merged origin/main
git -C "$R/clone" checkout -q one -- "$file"; git -C "$R/clone" commit -qm "one (#41)"
git -C "$R/clone" commit -q --allow-empty -m "two (#42)"; git -C "$R/clone" push -q origin HEAD:main
pass > /dev/null
check "a merged pull request whose view version was taken is reported" "$(grep -c 'view version\*\*, #42 ' "$GH/body.3")" "1"
check "and the one that was first is not" "$(grep -c '#41 ' "$GH/body.3")" "0"

new full-disk
printf '#!/bin/sh\necho "Filesystem 1024-blocks Used Available Capacity Mounted"\necho "x 1 1 5000000 1%% /"\n' > "$WORK/bin/df"; chmod +x "$WORK/bin/df"
commit "x (#51)" src/Lib/a.cs; : > "$CALLS"
out=$(pass); rc=$?
rm "$WORK/bin/df"
check "under 10 GB free it stops before it builds, with 75" "$rc $(echo "$out" | grep -c 'GB free') $(grep -c '^build' "$CALLS")" "75 1 0"
check "and the next pass does that batch" "$(pass > /dev/null; ran A)" "1"

new no-slot
printf '#!/bin/sh\nshift\ncase "$*" in *"dotnet test"*) exit 75 ;; esac\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
commit "x (#55)" src/Lib/a.cs
pass > /dev/null; rc=$?
printf '#!/bin/sh\nshift\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"; : > "$CALLS"
check "no heavy slot for the tests ends with 75, not as a green pass" "$rc" "75"
check "and the next pass runs them" "$(pass > /dev/null; ran A)" "1"

new locked
exec 8> "$AW_STATE_DIR/main-watch/loop.lock"; flock 8
commit "x (#61)" src/Lib/a.cs
check "a second pass leaves at once" "$(pass)" "main-watch: a pass is running"
exec 8>&-
check "a flag it doesn't know is exit 2" "$(pass --bogus > /dev/null; echo $?)" "2"
exit $fail
