#!/usr/bin/env bash
# Tests for scripts/main-watch.sh on a scratch repo with its own bare origin, a stub heavy, a stub dotnet whose results
# come from files in the checked-out tree, and a stub gh that records what it was asked. Nothing reaches GitHub, and HOME
# is never changed. Linux only (the script needs flock).
# Run: bash scripts/tests/main-watch.test.sh
set -uo pipefail
command -v flock > /dev/null || { echo "SUITE SKIPPED: no flock: main-watch runs on linux only"; exit 0; }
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
# stands for the claude that is installed
# shellcheck disable=SC2016  # it reads its own arguments
printf '#!/bin/sh\necho "real claude: $* sign-in=${CLAUDE_CONFIG_DIR:-}${ANTHROPIC_API_KEY:-}${ANTHROPIC_AUTH_TOKEN:-}${CLAUDE_CODE_OAUTH_TOKEN:-}"\n' > "$WORK/bin/claude"; chmod +x "$WORK/bin/claude"
# the stub dotnet. In the tree: BREAKBUILD breaks the solution; <project>/fail lists failing tests; together.a + together.b
# fail tests/A.Tests only when both are there.
cat > "$WORK/bin/dotnet" <<'STUB'
#!/usr/bin/env bash
echo "$*" >> "$CALLS"
echo "tmux=${TMUX:-} home=${AW_SINDRI_HOME:-} port=${AW_SINDRI_PORT:-} claude=$(command -v claude)" >> "$GH/env"
# $GH/nuget: restore can't reach the feed. $GH/kill: the test run is killed. $GH/crash: it dies without naming a test.
case "$1" in
  clean) exit 0 ;;
  build)
    if [ -f "$GH/low-after-build" ]; then mv "$GH/low-after-build" "$GH/low"; fi
    if [ -f "$GH/nuget" ]; then echo "error NU1301: Unable to load the service index"; exit 1; fi
    if [ -f "$GH/build-once" ]; then mv "$GH/build-once" "$GH/build-did"; echo "x.cs(1,1): error CS1: once"; exit 1; fi
    if [ -f BREAKBUILD ] && [ "$2" = AgenticWorkflow.slnx ]; then echo "$PWD/x.cs(1,1): error CS1: broken"; exit 1; fi
    [ ! -f "$2/nobuild" ] || exit 1
    # a stale lock file: locked restore refuses it, else the restore rewrites it
    if [ -f STALELOCK ]; then
      case "$*" in *-p:RestoreLockedMode=true*) echo "a.csproj : error NU1004: the lock file is stale"; exit 1 ;; esac
      echo rewritten >> STALELOCK
    fi
    [ ! -f WRITES ] || : > written-by-the-build
    exit 0 ;;
esac
dir="" out="" args="$*"
while [ $# -gt 0 ]; do
  case "$1" in --project) dir=$2 ;; --results-directory) out=$2 ;; esac
  shift
done
[ ! -f "$GH/kill" ] || exit 137
[ ! -f "$dir/crash" ] || exit 134
[ ! -f "$GH/test-145" ] || exit 145
[ ! -f "$dir/hang" ] || exit 124
[ ! -f "$GH/forget" ] || { mkdir -p "$AW_SINDRI_HOME" && : > "$AW_SINDRI_HOME/ledger.db"; }
failed=$(cat "$dir/fail" 2> /dev/null)
# $GH/flaky names a test that fails once
if [ "$dir" = tests/A.Tests ] && [ -f "$GH/flaky" ]; then failed=$(cat "$GH/flaky"); mv "$GH/flaky" "$GH/flaked"; fi
if [ "$dir" = tests/A.Tests ] && [ -f together.a ] && [ -f together.b ]; then failed="N.A.Together"; fi
# a real report lists every test it ran: a name that failed once is there as passed afterwards. <project>/new-test names a
# test that only the tree with that file has.
# <project>/whole names a test that fails only when the whole project runs
[ ! -f "$dir/whole" ] || case "$args" in *--filter-method*) ;; *) failed=$(cat "$dir/whole") ;; esac
known=$GH/known-${dir#tests/}
printf '%s\n' "$failed" >> "$known"
passed=$(printf 'N.A.Ok\n'; grep -vxF -f <(cat "$GH/new" 2> /dev/null; echo //none//) "$known")
jq -n --arg f "$failed" --arg p "$passed" '($f | split("\n") | map(select(. != ""))) as $f |
  ($p | split("\n") | map(select(. != "" and ([.] - $f != []))) | unique) as $p |
  {results: {summary: {tests: (($f | length) + 1), passed: 1, failed: ($f | length)},
    tests: (($p | map({name: ., status: "passed"})) + ($f | map({name: ., status: "failed"})))}}' \
  > "$out/r.ctrf"
[ -z "$failed" ]
STUB
cat > "$WORK/bin/gh" <<'STUB'
#!/usr/bin/env bash
n=$(($(wc -l < "$GH/log" 2> /dev/null || echo 0) + 1))
echo "$*" >> "$GH/log"
prev=""
# $GH/no-<verb> fails that call, such as no-create or no-comment-6031
[ ! -f "$GH/no-$2" ] && [ ! -f "$GH/no-$2-$3" ] || exit 1
for a in "$@"; do [ "$prev" != --body-file ] || cp "$a" "$GH/body.$n"; prev=$a; done
# check-ownership.py's list of the open issues
case "$*" in *"--limit 2000"*) cat "$GH/issues" 2> /dev/null; exit 0 ;; esac
case "$1 $2" in
  "issue list") cat "$GH/open" 2> /dev/null ;;
  "issue create") echo 7001 > "$GH/open" ;;
esac
exit 0
STUB
chmod +x "$WORK/bin/dotnet" "$WORK/bin/gh"
# the watcher's free disk is a fixed number here, so a nearly full computer doesn't fail these tests
real_df=$(command -v df)
fixed_disk() { # free KB
  printf '#!/bin/sh\nif [ "$1" = -Pk ]; then printf "h\\nx 1 1 %s 1%%%% /\\n"; exit 0; fi\nexec %s "$@"\n' "$1" "$real_df" > "$WORK/bin/df"
  chmod +x "$WORK/bin/df"
}
fixed_disk 20971520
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

# --- which pull request is to blame, if any ---
new flaky
echo "N.A.Sometimes" > "$GH/flaky"
commit "innocent (#71)" src/Lib/a.cs
out=$(pass)
check "a test that fails once and then passes opens no issue and blames nobody" "$(asked 'issue')" "0"
check "and is logged as flaky with its name" "$(grep -c 'N.A.Sometimes' "$AW_STATE_DIR/main-watch/flaky.log")" "1"
check "and its commit is not called red" "$(echo "$out" | grep -c ': reported')" "0"

new old
commit "B fails, untested (#72)" tests/B.Tests/fail N.B.Old
rm "$AW_STATE_DIR/main-watch/tested" "$AW_STATE_DIR/main-watch/failed.tsv"; git -C "$R/clone" rev-parse HEAD > "$AW_STATE_DIR/main-watch/tested"
commit "lib and B (#73)" tests/B.Tests/b.cs; out=$(pass); rc=$?
check "the log says why it is not posted" "$(grep -c 'N.B.Old (no pass of it at the base' <<< "$out")" "1"
check "a test that fails at the base too is not posted: it may be the computer" "$rc $(asked 'issue')" "75 0"
pass > /dev/null; pass > /dev/null; rc=$?
check "at the third pass it is taken as known, said once, and nobody is named" \
  "$rc $(asked 'issue create') $(cat "$GH"/body.* | grep -c -e 'taken as known') $(cat "$GH"/body.* | grep -c 'since #')" "0 0 1 0"
check "and the loop has moved on" "$(cat "$AW_STATE_DIR/main-watch/tested")" "$(remote main)"

new mention
commit "at (#74)" tests/A.Tests/fail 'N.A.T(who: "@someone")'; pass > /dev/null
check "test names are posted inside a code block, so nobody is notified" \
  "$(awk '/^```/ { inside = !inside; next } /@someone/ && !inside' "$GH/body.3" | wc -l | tr -d ' ')" "0"

new unbuildable
commit "one (#91)" src/Lib/a.cs
commit "two (#92)" tests/A.Tests/nobuild
rm "$R/clone/tests/A.Tests/nobuild"; commit "three (#93)" tests/A.Tests/fail N.A.Bad
pass > /dev/null
check "a commit in the batch that doesn't build the project is said in the issue" "$(grep -c 'did not build tests/A.Tests' "$GH/body.3")" "1"

# --- faults of the computer are not a red main ---
new nuget
touch "$GH/nuget"; commit "x (#75)" src/Lib/a.cs
pass > /dev/null; rc=$?
check "a restore that can't reach the feed is no broken main" "$rc $(asked 'issue')" "75 0"
pass > /dev/null; check "nor the second time" "$(asked 'issue')" "0"
pass > /dev/null; pass > /dev/null
check "after 3 in a row, one comment on State of main" "$(asked 'issue comment 6031') $(asked 'issue create')" "1 0"
check "that says the loop can't run, without broken or red" \
  "$(grep -c "can't run" "$GH"/body.1) $(head -1 "$GH/body.1")" "1 Team: linux | news"
rm "$GH/nuget"; : > "$CALLS"; pass > /dev/null
check "and the batch is tested once the fault is gone" "$(ran A)" "1"

new killed
touch "$GH/kill"; commit "x (#76)" src/Lib/a.cs
pass > /dev/null; rc=$?
check "a test run that is killed is no red main" "$rc $(asked 'issue')" "75 0"

new crash
commit "x (#77)" tests/A.Tests/crash; pass > /dev/null
check "a run that dies without a test name, twice, is reported" "$(grep -c 'the run ended with 134' "$GH/body.3")" "1"

new once
touch "$GH/build-once"; commit "x (#78)" src/Lib/a.cs; : > "$CALLS"; pass > /dev/null
check "a build that fails once is built again before it is called broken" \
  "$(asked 'issue') $(remote main-builds)" "0 $(remote main)"

# --- a post needs proof ---
new killed-build
commit "bad test (#11)" tests/A.Tests/fail N.A.Bad; commit "innocent (#12)" src/Lib/a.cs; commit "innocent (#13)" src/Lib/a.cs
printf '#!/bin/sh\nshift\ncase "$*" in *"dotnet build tests/A.Tests"*) exit 137 ;; esac\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
pass > /dev/null; rc=$?
check "a killed build in a look blames nobody" "$rc $(asked 'issue')" "75 0"

new heavy-145
# only the two builds of main fail, then heavy works again
# shellcheck disable=SC2016
printf '#!/usr/bin/env bash\nshift\nif [[ "$*" == *"dotnet build AgenticWorkflow.slnx"* ]]; then n=$(($(cat "$GH/n" 2>/dev/null || echo 0) + 1)); echo $n > "$GH/n"; [ $n -gt 2 ] || exit 145; fi\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
commit "x (#14)" src/Lib/a.cs; pass > /dev/null; rc=$?
check "a heavy that fails twice and then works: no broken, no issue, no name" "$rc $(asked 'issue create')" "75 0"

new heavy-always
printf '#!/bin/sh\nshift\ncase "$*" in *"dotnet build"*) exit 145 ;; esac\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
commit "x (#15)" src/Lib/a.cs
for _ in 1 2 3 4; do pass > /dev/null; done
check "a base that built before and doesn't now is the computer, however often" "$(asked 'issue create') $(cat "$GH"/body.* | grep -c 'broken')" "0 0"

new no-base
rm "$AW_STATE_DIR/main-watch/tested"; git -C "$R/origin.git" update-ref -d refs/heads/main-builds
commit "break (#16)" BREAKBUILD; pass > /dev/null; rc=$?
check "with no base at all nothing is posted" "$rc $(asked 'issue')" "75 0"

new from-builds
rm "$AW_STATE_DIR/main-watch/tested"
commit "break (#17)" BREAKBUILD; pass > /dev/null
check "without a tested commit main-builds is the base" "$(grep -c 'since #17 ' "$GH/body.3")" "1"

new unsure-search
commit "a (#24)" src/Lib/a.cs; commit "bad (#25)" tests/A.Tests/fail N.A.Bad; commit "c (#26)" src/Lib/a.cs
# the builds of the project before the newest commit fail, so the search can't prove who did it
# shellcheck disable=SC2016
printf '#!/usr/bin/env bash\nshift\nif [[ "$*" == *"dotnet build tests/A.Tests"* ]] && [ "$(git log -1 --format=%%s)" != "c (#26)" ] && [ "$(git log -1 --format=%%s)" != base ]; then exit 1; fi\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
pass > /dev/null
check "a head proven red with an inconclusive search is posted without a name" \
  "$(head -1 "$GH/body.3") $(grep -c 'cause not found yet' "$GH/body.3") $(grep -c 'since #' "$GH/body.3")" "Team: linux | red 1 0"

new chance
for i in 1 2 3 4 5 6 7; do
  if [ "$i" = 6 ]; then commit "c6 (#36)" tests/A.Tests/fail N.A.Bad; else commit "c$i (#3$i)" src/Lib/a.cs; fi
done
# once, in the middle of the search, the test fails by chance
# shellcheck disable=SC2016
printf '#!/usr/bin/env bash\nshift\nif [[ "$*" == *"dotnet test"* ]]; then case "$(git log -1 --format=%%s)" in "c3 (#33)") [ -f "$GH/once" ] || { : > "$GH/once"; echo N.A.Bad > tests/A.Tests/fail; } ;; esac; fi\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
pass > /dev/null
check "the chance failure happened" "$([ -f "$GH/once" ] && echo yes)" "yes"
check "a test that fails once by chance in the search names no wrong pull request" \
  "$(grep -c "since #3[1-5]" "$GH/body.3") $(grep -c 'N.A.Bad' "$GH/body.3")" "0 1"

new new-test
echo N.A.New > "$GH/new"
commit "adds a failing test (#37)" tests/A.Tests/fail N.A.New; pass > /dev/null
check "a failing test that the base doesn't have still turns main red, with nobody named" \
  "$(head -1 "$GH/body.3") $(grep -c 'cause not found yet' "$GH/body.3")" "Team: linux | red 1"

new hang
commit "hangs (#38)" tests/A.Tests/hang; out=$(pass); rc=$?
check "a test run at its time limit is a failed test, and the loop goes on" \
  "$rc $(grep -c 'ran into the time limit' "$GH/body.3") $(grep -c 'since #38' "$GH/body.3")" "0 1 1"
check "and the commit counts as tested" "$(cat "$AW_STATE_DIR/main-watch/tested")" "$(remote main)"

new forgot
touch "$GH/forget"; commit "x (#39)" src/Lib/a.cs; out=$(pass)
check "a test that writes into the scratch Sindri home is logged" \
  "$(grep -c 'tests/A.Tests ledger.db' "$AW_STATE_DIR/main-watch/forgot.log") $(echo "$out" | grep -c 'scratch Sindri home')" "1 1"
check "and the scratch home is empty again" "$(ls -A "$AW_STATE_DIR/main-watch/sindri-home")" ""

new locked-note
mkdir -p "$AW_STATE_DIR/main-watch/outbox/0-note" "$AW_STATE_DIR/main-watch/outbox/1-post"
echo 9 > "$AW_STATE_DIR/main-watch/outbox/0-note/pr"; echo note > "$AW_STATE_DIR/main-watch/outbox/0-note/body"
echo post > "$AW_STATE_DIR/main-watch/outbox/1-post/body"
touch "$GH/no-comment-9"; pass > /dev/null
check "a note that fails doesn't hold up the other posts" "$(asked 'issue comment 6031')" "1"
pass > /dev/null; out=$(pass); pass > /dev/null
check "and is put aside after 3 tries, with a line in the log" \
  "$(asked 'pr comment 9') $(find "$AW_STATE_DIR/main-watch/aside" -mindepth 1 -maxdepth 1 | wc -l | tr -d ' ') $(echo "$out" | grep -c 'put aside')" "3 1 1"

new new-project
mkdir -p "$R/clone/tests/C.Tests"; echo '<Project />' > "$R/clone/tests/C.Tests/C.Tests.csproj"
commit "adds C with a failing test (#40)" tests/C.Tests/fail N.C.Bad
printf '%s\n' N.C.Bad > "$GH/new"; pass > /dev/null; rc=$?
check "a failing test in a new test project turns main red, with nobody named" \
  "$rc $(head -1 "$GH/body.3") $(grep -c 'cause not found yet' "$GH/body.3")" "0 Team: linux | red 1"

new count-per-item
echo 2 > "$AW_STATE_DIR/main-watch/faults"; echo 2 > "$AW_STATE_DIR/main-watch/faults.pass"
commit "B fails, untested (#41)" tests/B.Tests/fail N.B.Old
git -C "$R/clone" rev-parse HEAD > "$AW_STATE_DIR/main-watch/tested"
commit "lib and B (#42)" tests/B.Tests/b.cs; pass > /dev/null; rc=$?
check "two earlier faults don't make a new failure known at first sight" \
  "$rc $(cat "$AW_STATE_DIR/main-watch/failed.tsv" | grep -c N.B.Old)" "75 0"

new build-never-known
printf '#!/usr/bin/env bash\nshift\nif [[ "$*" == *"dotnet build"* ]]; then echo "x.cs(1,1): error CS1: everywhere"; exit 1; fi\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
commit "x (#43)" src/Lib/a.cs
for _ in 1 2 3 4; do pass > /dev/null; done; rc=$?
check "a build that fails at the base too is never taken as known" "$rc $(cat "$GH"/body.* | grep -c 'taken as known')" "75 0"

new base-turns
commit "bad test (#44)" tests/A.Tests/fail N.A.Bad
# the base passes at the first look, and fails at every look after the search
# shellcheck disable=SC2016
printf '#!/usr/bin/env bash\nshift\nif [[ "$*" == *"dotnet test"* ]] && [ "$(git log -1 --format=%%s)" = base ]; then n=$(($(cat "$GH/n" 2> /dev/null || echo 0) + 1)); echo $n > "$GH/n"; [ $n = 1 ] || echo N.A.Bad > tests/A.Tests/fail; fi\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
pass > /dev/null; rc=$?
check "a base that fails after the search proves nothing" "$rc $(asked 'issue')" "75 0"

# shellcheck disable=SC2016
say_error() { printf '#!/usr/bin/env bash\nshift\nif [[ "$*" == *"dotnet build AgenticWorkflow"* ]] && [ "$(git log -1 --format=%%s)" != base ]; then echo "%s"; exit %s; fi\nexec "$@"\n' "$1" "$2" > "$AW_STATE_DIR/bin-r1b/heavy"; }
new no-sdk
say_error "error : A compatible .NET SDK was not found. @someone" 1
commit "needs an SDK (#45)" global.json; pass > /dev/null; rc=$?
check "a head that needs what this computer lacks is no broken main" "$rc $(asked 'issue create')" "75 0"
check "but a note says that this computer can't build it" \
  "$(head -1 "$GH/body.1") $(grep -c "can't build $(remote main)" "$GH/body.1") $(awk '/^```/ { i = !i; next } /@someone/ && !i' "$GH/body.1" | wc -l | tr -d ' ')" "Team: linux | news 1 0"
pass > /dev/null
check "once per commit" "$(asked 'issue comment 6031')" "1"
commit "more (#53)" src/Lib/a.cs; pass > /dev/null
check "and once for each cause, not once for each head" "$(asked 'issue comment 6031')" "1"

new missing-tool
say_error "a.csproj : error MSB3073: The command node exited with code 127." 1
commit "x (#46)" src/Lib/a.cs; pass > /dev/null
check "a missing tool is no broken main" "$(asked 'issue create')" "0"

new two-errors
# shellcheck disable=SC2016
printf '#!/usr/bin/env bash\nshift\nif [[ "$*" == *"dotnet build AgenticWorkflow"* ]] && [ "$(git log -1 --format=%%s)" != base ]; then echo "x.cs(1,1): error CS$RANDOM$RANDOM: by chance"; exit 1; fi\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
commit "x (#47)" src/Lib/a.cs; pass > /dev/null
check "two builds with different errors are no broken main" "$(asked 'issue create')" "0"

new analyzer
say_error "a.csproj : error NU1605: downgrade [/x/a.csproj]" 1
commit "x (#48)" src/Lib/a.cs; pass > /dev/null
check "the same error twice is broken, whatever it is called" "$(grep -c '^issue create .*broken:' "$GH/log")" "1"

new netsdk-change
say_error "a.csproj : error NETSDK1022: Duplicate 'Compile' items were included. The .NET SDK includes them by default." 1
commit "x (#54)" src/Lib/a.cs; pass > /dev/null
check "a NETSDK error that names the SDK but is the change's fault is broken" "$(grep -c '^issue create .*broken:' "$GH/log")" "1"

new other-order
# the same two errors, the other way round in the second build
# shellcheck disable=SC2016
printf '#!/usr/bin/env bash\nshift\nif [[ "$*" == *"dotnet build AgenticWorkflow"* ]] && [ "$(git log -1 --format=%%s)" != base ]; then a="a.cs(1,1): error CS1: one"; b="b.cs(1,1): error CS2: two"; if [ -f "$GH/turn" ]; then printf "%%s\\n" "$b" "$a"; else printf "%%s\\n" "$a" "$b"; : > "$GH/turn"; fi; exit 1; fi\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
commit "x (#55)" src/Lib/a.cs; pass > /dev/null
check "the same errors in another order are the same errors" "$(grep -c '^issue create .*broken:' "$GH/log")" "1"

new whole-only
commit "only in the whole project (#56)" tests/A.Tests/whole N.A.Whole; pass > /dev/null
check "a test that fails only when the whole project runs is red, not flaky" \
  "$(grep -c '^issue create .*red:.*N.A.Whole since #56' "$GH/log") $(cat "$AW_STATE_DIR/main-watch/flaky.log" 2> /dev/null | grep -c N.A.Whole)" "1 0"

new stale-lock
commit "stale (#49)" STALELOCK; was=$(remote main-builds); pass > /dev/null
check "a stale lock file is broken" "$(remote main-builds) $(grep -c '^issue create .*broken:' "$GH/log")" "$was 1"

new writes
commit "writes (#50)" WRITES; was=$(remote main-builds); pass > /dev/null
check "a build that changes files doesn't move main-builds" "$(remote main-builds)" "$was"
check "and says so" "$(grep -c 'changed files' "$GH/body.1")" "1"

new tmpdir
# shellcheck disable=SC2016
printf '#!/usr/bin/env bash\nshift\necho "$TMPDIR" >> "$GH/tmp"\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
commit "x (#51)" src/Lib/a.cs; pass > /dev/null
t=$(sort -u "$GH/tmp")
check "the tests have a short TMPDIR of their own, not one that other leak checks watch" \
  "$([[ $t =~ ^/tmp/mw\.[A-Za-z0-9]{4}$ ]] && echo short)" "short"
check "which is removed at the end" "$([ -e "$t" ] || echo gone)" "gone"
long=$R/a-rather-long-folder-name; mkdir -p "$long"
check "a TMPDIR that would be too long is refused" \
  "$(AW_MAIN_WATCH_TMP=$long pass | grep -c 'longer than 20') $(find "$long" -mindepth 1 | wc -l | tr -d ' ')" "1 0"

new fenced
touch "$GH/nuget"; commit "x (#52)" src/Lib/a.cs
pass > /dev/null; pass > /dev/null; pass > /dev/null
check "the can't-run note has the reason in a code block" "$(grep -c '^```' "$GH/body.1")" "2"

# --- nothing is posted twice ---
new refused
commit "bad test (#81)" tests/A.Tests/fail N.A.Bad
# shellcheck disable=SC2016
printf '#!/bin/sh\n[ "$1" != refs/heads/main-builds ]\n' > "$R/origin.git/hooks/update"; chmod +x "$R/origin.git/hooks/update"
pass > /dev/null; pass > /dev/null; pass > /dev/null
check "a refused push posts once, not at every pass" "$(asked 'issue create') $(asked 'issue comment')" "1 1"
: > "$CALLS"; pass > /dev/null; rc=$?
check "and only the push is tried again" "$rc $(wc -l < "$CALLS" | tr -d ' ')" "2 0"
rm "$R/origin.git/hooks/update"; pass > /dev/null
check "until it goes through" "$(remote main-builds)" "$(remote main)"

new no-create
touch "$GH/no-create"; commit "bad test (#82)" tests/A.Tests/fail N.A.Bad
pass > /dev/null; rc=$?
check "an issue that can't be opened ends with 2" "$rc" "2"
rm "$GH/no-create"; : > "$CALLS"; pass > /dev/null
check "and is opened at the next pass without testing again" "$(cat "$GH/open") $(wc -l < "$CALLS" | tr -d ' ') $(asked 'issue comment 6031')" "7001 0 1"

new no-comment
touch "$GH/no-comment-6031"; commit "bad test (#83)" tests/A.Tests/fail N.A.Bad
pass > /dev/null; pass > /dev/null; pass > /dev/null
rm "$GH/no-comment-6031"; pass > /dev/null
check "a comment that fails is the only step tried again" "$(asked 'issue create') $(asked 'issue comment 7001')" "1 0"

# --- main-builds ---
new diverged
git -C "$R/clone" switch -qc side; git -C "$R/clone" commit -q --allow-empty -m side
git -C "$R/clone" push -q origin HEAD:main-builds; side=$(remote main-builds)
git -C "$R/clone" switch -q main 2> /dev/null || git -C "$R/clone" switch -qc main origin/main
commit "x (#84)" src/Lib/a.cs; out=$(pass); rc=$?
check "a main-builds that is not behind main is left alone" "$rc $(remote main-builds) $(echo "$out" | grep -c 'left alone')" "0 $side 1"

new raced
git -C "$R/clone" switch -qc side; git -C "$R/clone" commit -q --allow-empty -m side
git -C "$R/clone" push -q origin HEAD:refs/heads/kept; side=$(remote kept)
git -C "$R/clone" switch -q main 2> /dev/null || git -C "$R/clone" switch -qc main origin/main
commit "x (#85)" src/Lib/a.cs
# someone moves main-builds between the look and the push: only a forced push could overwrite it
real_git=$(command -v git)
mkdir -p "$R/bin"
cat > "$R/bin/git" <<STUB
#!/usr/bin/env bash
case "\$*" in *push*refs/heads/main-builds*) "$real_git" -C "$R/origin.git" update-ref refs/heads/main-builds $side ;; esac
exec "$real_git" "\$@"
STUB
chmod +x "$R/bin/git"
PATH="$R/bin:$PATH" pass > /dev/null; rc=$?
check "a push that would overwrite is refused: never forced" "$rc $(remote main-builds)" "2 $side"

# --- what the tests run with, and the worktree ---
new quiet
: > "$GH/env"; commit "x (#86)" src/Lib/a.cs
TMUX=owner AW_SINDRI_HOME=/owner AW_SINDRI_PORT=7410 pass > /dev/null # test-ports: ok: a value the script clears, nothing binds it
check "tests see no terminal and no Sindri of the owner, and a claude that is off" \
  "$(sort -u "$GH/env" | sed "s#$AW_STATE_DIR#S#g")" "tmux= home=S/main-watch/sindri-home port=7499 claude=S/main-watch/stubs/claude" # test-ports: ok: the expected text, nothing binds it
stub="$AW_STATE_DIR/main-watch/stubs/claude"; mkdir -p "$WORK/other"; ln -s "$HOME" "$WORK/linked"
check "claude plugin validate and test reach the real claude, with another HOME and without a sign-in" \
  "$(export CLAUDE_CONFIG_DIR=/owner ANTHROPIC_API_KEY=k ANTHROPIC_AUTH_TOKEN=t CLAUDE_CODE_OAUTH_TOKEN=o HOME="$WORK/other"; "$stub" plugin validate mods 2>&1; "$stub" plugin test mods/x 2>&1)" \
  "$(printf 'real claude: plugin validate mods sign-in=\nreal claude: plugin test mods/x sign-in=')"
check "but not with the owner's HOME, a link to it, or none" \
  "$(for h in "$HOME" "$HOME/" "$WORK/linked" "$WORK/missing" ""; do HOME=$h "$stub" plugin validate mods > /dev/null 2>&1; printf '%s ' $?; done; env -u HOME "$stub" plugin validate mods > /dev/null 2>&1; echo $?)" "97 97 97 97 97 97"
check "and nothing else of claude does" \
  "$(for a in "-p hi" "plugin install x" "plugin" "mcp list" ""; do HOME="$WORK/other" "$stub" $a > /dev/null 2>&1; printf '%s ' $?; done)" "97 97 97 97 97 "
check "heavy tests are left out" "$(grep -c 'test --project .* --filter-not-trait Lane=heavy' "$CALLS")" "1"
rm -r "$AW_STATE_DIR/main-watch/loop"; commit "y (#87)" src/Lib/a.cs; pass > /dev/null; rc=$?
check "a deleted worktree folder doesn't stop the next passes" "$rc" "0"

# --- old logs ---
new "odd path"
odd="$R/e x
y"
mkdir -p "$odd" "$R/e"; touch "$R/e/mine"
find "$AW_STATE_DIR/main-watch/loop" -delete
mv "$AW_STATE_DIR" "$odd/state"; export AW_STATE_DIR="$odd/state"
git -C "$R/clone" worktree prune
logs="$AW_STATE_DIR/main-watch/logs/loop"
mkdir -p "$logs/not-mine" "$R/outside"; touch "$R/outside/mine"
for i in $(seq 10 21); do mkdir -p "$logs/202001${i}T000000Z-0123456789ab"; done
ln -s "$R/outside" "$logs/20190101T000000Z-0123456789ab"
commit "x (#88)" src/Lib/a.cs; (cd "$R" && pass > "$R/odd.log"); rc=$?; [ "$rc" = 0 ] || cat "$R/odd.log"
check "with a space and a newline in the state folder, the pass works" "$rc" "0"
check "it keeps 10 log folders of its own" "$(find "$logs" -mindepth 1 -maxdepth 1 -type d -name '2*' -printf x | wc -c | tr -d ' ')" "10"
check "and deletes nothing else" \
  "$([ -f "$R/e/mine" ] && [ -f "$R/outside/mine" ] && [ -d "$logs/not-mine" ] && [ -L "$logs/20190101T000000Z-0123456789ab" ] && echo kept)" "kept"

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
check "a merge whose view version looks taken gets one note on its pull request" "$(asked 'pr comment 42')" "1"
check "that asks, and names the number to take" "$(cat "$GH"/body.* | grep -c -e 'change view rows' -e 'Take 58')" "2"
check "it is no red main: no issue and no comment on State of main" "$(asked 'issue')" "0"
check "the one that was first gets no note" "$(asked 'pr comment 41')" "0"
rm "$AW_STATE_DIR/main-watch/viewed" "$AW_STATE_DIR/main-watch/seen"
git -C "$R/clone" rev-parse 'origin/main~2' > "$AW_STATE_DIR/main-watch/tested"; pass > /dev/null
check "asked again, the pull request is still noted once" "$(asked 'pr comment 42')" "1"

# an open issue without a row in docs/teams/ownership.tsv is named on State of main, by number, once
new ownerless
issues() { printf '['; local n sep=""; for n in "$@"; do printf '%s{"number":%s,"title":"words of a stranger %s"}' "$sep" "$n" "$n"; sep=,; done; printf ']\n'; }
# posted: the numbers each comment on State of main names, one comment per line
posted() { local n; grep -n '^issue comment' "$GH/log" 2> /dev/null | cut -d: -f1 | while read -r n; do grep -o '#[0-9]*' "$GH/body.$n" | tr '\n' ' '; echo; done; }
issues 1 2 > "$GH/issues"
mkdir -p "$R/clone/docs/teams"; cp "$(dirname "$SCRIPT")/../docs/teams/check-ownership.py" "$R/clone/docs/teams/"
printf 'issue\tteam\twave\tsize\tin_flight\twhy\tblocks_use\n1\tlinux\t2\tS\t-\thas a row\t-\n' > "$R/clone/docs/teams/ownership.tsv"
git -C "$R/clone" add -A; git -C "$R/clone" commit -qm "rows (#2)"; git -C "$R/clone" push -q origin HEAD:main
pass > /dev/null; rc=$?
check "a pass names the issue without a row on State of main, not the one with a row" "$rc $(posted)" "0 #2 "
check "...by number only, never its title" "$(cat "$GH"/body.* | grep -c 'words of a stranger')" "0"
check "...and main is not called red for it" "$(asked 'issue create') $(remote main-builds)" "0 $(remote main)"
pass > /dev/null
check "the same number is not named twice" "$(posted | wc -l | tr -d ' ')" "1"
issues 1 2 3 > "$GH/issues"; pass > /dev/null
check "a new one is named alone, also when main didn't move" "$(posted | tail -1)" "#3 "
issues 1 2 3 4 > "$GH/issues"; touch "$GH/no-list"
out=$(pass); rc=$?
check "GitHub doesn't give the list: the pass says nothing and goes on" "$rc $(posted | wc -l | tr -d ' ') $out" "0 2 "
rm "$GH/no-list"; touch "$GH/no-comment"; pass > /dev/null; rc=$?
check "GitHub doesn't take the comment: the pass goes on" "$rc" "0"
rm "$GH/no-comment"; : > "$GH/log"; pass > /dev/null
check "...and the next pass names it" "$(posted)" "#4 "
issues 1 > "$GH/issues"; : > "$GH/log"; pass > /dev/null
check "no issue without a row: no comment" "$(posted | wc -l | tr -d ' ')" "0"

new low-mid-run
stub_df=$(command -v df)
mkdir -p "$R/bin"
cat > "$R/bin/df" <<STUB
#!/usr/bin/env bash
[ -f "$R/gh/low" ] || exec "$stub_df" "\$@"
rm "$R/gh/low"; echo header; echo "x 1 1 5000000 1% /"
STUB
chmod +x "$R/bin/df"
touch "$GH/low-after-build"; commit "x (#53)" src/Lib/a.cs
PATH="$R/bin:$PATH" pass > /dev/null
check "a note about a low disk is not taken for a failed test" \
  "$(asked 'issue') $(cat "$AW_STATE_DIR/main-watch/flaky.log" 2> /dev/null | grep -c 'low disk')" "0 0"

new full-disk
fixed_disk 6291456
commit "x (#51)" src/Lib/a.cs; : > "$CALLS"
out=$(pass); rc=$?
check "under 10 GB free it stops before it builds, with 75" \
  "$rc $(echo "$out" | grep -c '6 GB free on the disk, 10 needed') $(grep -c '^build' "$CALLS")" "75 1 0"
fixed_disk 10485760
check "with 10 GB free the next pass does that batch" "$(pass > /dev/null; ran A)" "1"
fixed_disk 20971520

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
