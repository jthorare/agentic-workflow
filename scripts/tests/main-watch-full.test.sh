#!/usr/bin/env bash
# Tests for scripts/main-watch.sh --full, --tick and the timer, and for scripts/ci/full-run.json. A scratch repo with its
# own bare origin, a stub heavy, dotnet, gh, systemctl and systemd-run; HOME is never changed, nothing reaches GitHub or
# systemd. Linux only (flock).
# Run: bash scripts/tests/main-watch-full.test.sh
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SCRIPT="$ROOT/scripts/main-watch.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

# full-run.json lists every test project of the repo, and nothing that isn't there
listed=$(jq -r '.parts[] | .project // empty' "$ROOT/scripts/ci/full-run.json" | sort)
check "full-run.json lists every test project" "$listed" "$(cd "$ROOT" && for d in tests/*.Tests; do echo "$d"; done | sort)"
check "every part is a project, a command or the build, with a time and needs_linux" \
  "$(jq '[.parts[] | select(((.project // .run) == null and .name != "build") or (has("seconds") | not) or (.needs_linux | type) != "boolean")] | length' "$ROOT/scripts/ci/full-run.json")" "0"

check "full-run.json runs the checks of CI that this computer can" \
  "$(jq -r '.parts[].name' "$ROOT/scripts/ci/full-run.json" | grep -cxE 'binaries|packages|build|phone-stand-in|gate-checks|lane-cap|aot-smokes|cutover-prove|scaffold-e2e|tla|bash-suites|hook-contract-judge|hook-contract-sindri|format')" "14"
# #6254: the style check of the whole solution held the slot for big builds for up to 90 minutes
check "the format part checks one project per heavy entry, outside the slot for big builds" \
  "$(jq -r '.parts[] | select(.name == "format") | "\(.each | type) \(.slot // "light") \(.run | test("AgenticWorkflow.slnx") | not) \(.minutes <= 20)"' "$ROOT/scripts/ci/full-run.json")" \
  "string light true true"
check "and its list is every project of the solution" \
  "$(cd "$ROOT" && bash -c "$(jq -r '.parts[] | select(.name == "format") | .each // "true"' scripts/ci/full-run.json)" | while read -r f; do [ -f "$f" ] && echo "$f"; done | wc -l | tr -d ' ')" \
  "$(grep -c '<Project ' "$ROOT/AgenticWorkflow.slnx")"
command -v flock > /dev/null || { echo "skip - no flock: main-watch runs on linux only"; exit $fail; }
WORK="$(mktemp -d)"
trap 'find "$WORK" -delete 2> /dev/null' EXIT
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_SYSTEM=/dev/null XDG_CONFIG_HOME="$WORK/config"
export GIT_AUTHOR_NAME=t GIT_AUTHOR_EMAIL=t@example.invalid GIT_COMMITTER_NAME=t GIT_COMMITTER_EMAIL=t@example.invalid
mkdir -p "$WORK/bin"
cat > "$WORK/bin/dotnet" <<'STUB'
#!/usr/bin/env bash
echo "${AW_HEAVY_SESSION_PID:-none}" >> "$GH/job"
[ "$1" = test ] || exit 0
[ ! -f "$GH/kill" ] || exit 137
args="$*"
while [ $# -gt 0 ]; do
  case "$1" in --project) dir=$2 ;; --results-directory) out=$2 ;; esac
  shift
done
failed=$(cat "$dir/fail" 2> /dev/null) passed=""
# <project>/whole names a test that fails only when the whole project runs
[ ! -f "$dir/whole" ] || case "$args" in *--filter-method*) passed=$(cat "$dir/whole") ;; *) failed=$(cat "$dir/whole") ;; esac
echo "$dir" >> "$GH/job.projects"
case "$dir" in tests/A.Tests) echo "$TMPDIR" >> "$GH/tmpdir"; echo "$TMPDIR" >> "$GH/testtmp" ;; esac
# $GH/flaky names tests that fail once; $GH/flaked keeps them, and a later run shows them passed
if [ -f "$GH/flaky" ]; then failed=$(cat "$GH/flaky"); mv "$GH/flaky" "$GH/flaked"
elif [ -f "$GH/flaked" ]; then
  [ ! -f "$GH/then-crash" ] || exit 134
  passed=$(cat "$GH/flaked")
  [ ! -f "$GH/then-one" ] || passed=$(head -1 "$GH/flaked")
fi
# a project with no result file, or half of one
[ ! -f "$dir/silent" ] || exit 0
[ ! -f "$dir/full-disk" ] || { echo "System.IO.IOException: No space left on device"; [ ! -f "$GH/fills" ] || : > "$GH/disk-full"; }
[ ! -f "$dir/truncated" ] || { printf '{"results": {"summ' > "$out/r.ctrf"; exit 0; }
ran=2; [ ! -f "$dir/zero" ] || ran=0
# a second result file that says nothing
[ ! -f "$dir/extra" ] || cat "$dir/extra" > "$out/x.ctrf"
jq -n --arg f "$failed" --arg p "$passed" --argjson ran "$ran" '($f | split("\n") | map(select(. != ""))) as $f |
  ($p | split("\n") | map(select(. != ""))) as $p |
  {results: {summary: {tests: ($ran + 1), passed: (if $ran == 0 then 0 else $ran - ($f | length) end), failed: ($f | length), skipped: 1},
    tests: (($f | map({name: ., status: "failed"})) + ($p | map({name: ., status: "passed"})))}}' > "$out/r.ctrf"
[ ! -f "$GH/crash-once" ] || { rm "$GH/crash-once"; exit 134; }
[ -z "$failed" ] || { [ ! -f "$dir/crashes" ] || exit 134; exit 1; }
STUB
cat > "$WORK/bin/gh" <<'STUB'
#!/usr/bin/env bash
n=$(($(wc -l < "$GH/log" 2> /dev/null || echo 0) + 1))
echo "$*" >> "$GH/log"
[ ! -f "$GH/down" ] || exit 1
prev=""
for a in "$@"; do [ "$prev" != --body-file ] || cp "$a" "$GH/body.$n"; prev=$a; done
case "$*" in "issue comment 6031"*) echo "https://github.com/o/r/issues/6031#issuecomment-$n" ;; esac
case "$*" in "issue list"*"no good version"*) cat "$GH/open" 2> /dev/null ;; esac
exit 0
STUB
# shellcheck disable=SC2016  # the stubs expand these when they run
printf '#!/bin/sh\necho "$*" >> "$GH/systemd"\n' > "$WORK/bin/systemctl"
# shellcheck disable=SC2016
printf '#!/bin/sh\necho "$*" >> "$GH/run"\n' > "$WORK/bin/systemd-run"
# shellcheck disable=SC2016
printf '#!/bin/sh\ncat "$GH/linger" 2> /dev/null || echo yes\n' > "$WORK/bin/loginctl"
# The free disk is a fixed 20 GB, so a nearly full computer does not fail these tests. $GH/disk-full: the two places look full to the script's own question; $GH/no-shm-room: /dev/shm has too little for a run
# shellcheck disable=SC2016
printf '#!/bin/sh\nif [ "$1" = -Pk ]; then printf "h\\nx 1 1 20971520 1%%%% /\\n"; exit 0; fi\nif [ "$1" = -Pm ]; then\n  if [ $# = 3 ] && [ -f "$GH/disk-full" ]; then printf "h\\nx 9 9 10 99%% /\\n"; exit 0; fi\n  if [ $# = 2 ] && [ -f "$GH/no-shm-room" ]; then printf "h\\nx 9 9 10 99%% /dev/shm\\n"; exit 0; fi\nfi\nexec %s "$@"\n' "$(command -v df)" > "$WORK/bin/df"
chmod +x "$WORK"/bin/*
export PATH="$WORK/bin:$PATH"

new() {
  R="$WORK/$1"
  export AW_STATE_DIR="$R/state" GH="$R/gh"
  mkdir -p "$AW_STATE_DIR/bin-r1b" "$GH"
  printf '#!/bin/sh\nshift\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"; chmod +x "$AW_STATE_DIR/bin-r1b/heavy"
  git init -q --bare -b main "$R/origin.git"
  git clone -q "$R/origin.git" "$R/clone" 2> /dev/null
  mkdir -p "$R/clone/scripts/ci" "$R/clone/tests/A.Tests"
  echo '<Project />' > "$R/clone/tests/A.Tests/A.Tests.csproj"
  cat > "$R/clone/scripts/ci/full-run.json" <<'JSON'
{"parts": [
  {"name": "packages", "run": "if [ -f \"$GH/nuget\" ]; then echo NU1301; exit 1; fi; if [ -f \"$GH/twice\" ]; then c=$(cat \"$GH/twice\"); cat \"$GH/then\" 2> /dev/null > \"$GH/twice\" || echo 2 > \"$GH/twice\"; exit $c; fi; test ! -f BADEXTRA"},
  {"name": "build"},
  {"name": "A.Tests", "project": "tests/A.Tests"},
  {"name": "bash-suites", "run": "bash scripts/ci/tmp-leak-check.sh -- bash scripts/ci/bash-tests.sh"},
  {"name": "hook-contract-judge", "run": "true"},
  {"name": "binaries", "run": "true"}, {"name": "gate-checks", "run": "true"}, {"name": "phone-stand-in", "run": "true"}, {"name": "lane-cap", "run": "true"},
  {"name": "aot-smokes", "run": "true"}, {"name": "cutover-prove", "run": "true"}, {"name": "scaffold-e2e", "run": "true"}, {"name": "tla", "run": "true"},
  {"name": "hook-contract-sindri", "run": "true"},
  {"name": "format", "run": "cat \"$GH/format\" 2> /dev/null; true"}
]}
JSON
  cp "$ROOT/scripts/ci/tmp-leak-check.sh" "$ROOT/scripts/ci/affected-tests.sh" "$R/clone/scripts/ci/"
  cat > "$R/clone/scripts/ci/bash-tests.sh" <<'SUITES'
#!/usr/bin/env bash
case "${1:-}" in
  --list) [ ! -f "$GH/no-list" ] || exit 2; printf 's/a.test.sh\ns/b.test.sh\n'; exit 0 ;;
  --run-one)
    rc=0; [ ! -f BADSUITE ] || [ -f "$GH/whole-only" ] || rc=1
    echo "$rc" > "$4/$5.rc"; : > "$4/$5.log"; exit 0 ;;
esac
echo "$TMPDIR" >> "$GH/tmpdir"
[ ! -f "$GH/beside" ] || mktemp -d "$(cat "$GH/beside")/tmp.XXXXXX" > /dev/null
[ ! -f LEAK ] || mktemp -d > /dev/null
echo "PASS  par  s/a.test.sh  0s"
# $GH/crash-suite: s/b ends with that code once
if [ -f "$GH/crash-suite" ]; then c=$(cat "$GH/crash-suite"); rm "$GH/crash-suite"; echo "FAIL  par  s/b.test.sh  0s  exit $c"; echo "bash suites: 2 run, 1 failed, 0 excluded"; echo "  failed: s/b.test.sh"; exit 1; fi
[ -f "$GH/unsaid" ] || { if [ -f BADSUITE ] || [ -f "$GH/suite-once" ]; then rm -f "$GH/suite-once"; echo "FAIL  par  s/b.test.sh  0s  exit 1"; echo "bash suites: 2 run, 1 failed, 0 excluded"; echo "  failed: s/b.test.sh"; exit 1; fi; echo "PASS  par  s/b.test.sh  0s"; }
echo "bash suites: 2 run, 0 failed, 0 excluded"
SUITES
  mkdir -p "$R/clone/s"; : > "$R/clone/s/a.test.sh"; : > "$R/clone/s/b.test.sh"
  cp "$SCRIPT" "$R/clone/scripts/main-watch.sh"
  commit base x
}
commit() { # subject file [content]
  mkdir -p "$(dirname "$R/clone/$2")"; printf '%s\n' "${3:-$1}" >> "$R/clone/$2"
  git -C "$R/clone" add -A; git -C "$R/clone" commit -qm "$1"; git -C "$R/clone" push -q origin HEAD:main
}
watch() { bash "$SCRIPT" --repo "$R/clone" --github o/r "$@" 2>&1; }
asked_issue() { cat "$GH/log" 2> /dev/null | grep -c '^issue create'; }
tags() { git -C "$R/origin.git" tag --list 'good/*' | wc -l | tr -d ' '; }

new green
watch --full > /dev/null
check "a green run pushes exactly one tag, in the form of seam 6" \
  "$(git -C "$R/origin.git" tag --list 'good/*' | grep -cE '^good/[0-9]{8}T[0-9]{4}Z$') $(tags)" "1 1"
check "State of main gets good, the full sha and the counts" \
  "$(head -1 "$GH/body.1") / $(grep -c "$(git -C "$R/clone" rev-parse HEAD).*passed 2, skipped 1, failed 0" "$GH/body.1")" "Team: linux | good / 1"
watch --full > /dev/null
check "a second run on the same commit adds no tag and no comment" "$(tags) $(wc -l < "$GH/log" | tr -d ' ')" "1 1"

new red
watch --full > /dev/null
commit "extra breaks (#2)" BADEXTRA
commit "more (#3)" x
: > "$GH/log"; watch --full > /dev/null
check "a red run pushes no tag" "$(tags)" "1"
check "it searches since the last tag and names the pull request" "$(grep -h -c 'packages\*\* fails since #2 ' "$GH"/body.* | sort -u | tail -1)" "1"
check "it opens one main:red issue" "$(grep -c '^issue create .*--label main:red' "$GH/log")" "1"

new no-slot
# shellcheck disable=SC2016
printf '#!/bin/sh\nshift\ncase "$*" in *"dotnet test"*) exit 75 ;; esac\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
watch --full > /dev/null; rc=$?
check "a full run that gets no slot for its tests ends with 75 and tags nothing" "$rc $(tags)" "75 0"

new flaky
echo "N.A.Sometimes" > "$GH/flaky"
watch --full > /dev/null
check "a test that fails and then passes doesn't stop the good version" "$(tags) $(asked_issue)" "1 0"
check "and the good comment names it as flaky" "$(grep -c -e '^Flaky' -e '- tests/A.Tests N.A.Sometimes' "$GH/body.1")" "2"

new fault
touch "$GH/nuget"
watch --full > /dev/null; rc=$?
check "a part that can't reach the feed is no red main" "$rc $(tags) $(asked_issue)" "75 0 0"
watch --full > /dev/null; watch --full > /dev/null; watch --full > /dev/null
check "and is said once after 3 in a row" "$(cat "$GH"/body.* 2> /dev/null | grep -c "can't run")" "1"
rm "$GH/nuget"; touch "$GH/kill"; watch --full > /dev/null; rc=$?
check "a killed test run is no red main either" "$rc $(tags) $(asked_issue)" "75 0 0"

new tag-refused
# shellcheck disable=SC2016
printf '#!/bin/sh\ncase "$1" in refs/tags/*) exit 1 ;; esac\n' > "$R/origin.git/hooks/update"; chmod +x "$R/origin.git/hooks/update"
watch --full > /dev/null; rc=$?
check "a refused tag ends with 2 and says nothing" "$rc $(tags) $(cat "$GH/log" 2> /dev/null | wc -l | tr -d ' ')" "2 0 0"
rm "$R/origin.git/hooks/update"; : > "$GH/job"
watch --full > /dev/null
check "the next run only pushes the tag and says good once, without testing again" \
  "$(tags) $(cat "$GH"/body.* | grep -c '^Team: linux | good') $(wc -l < "$GH/job" | tr -d ' ')" "1 1 0"

new owed
touch "$GH/down"
watch --full > /dev/null; rc=$?
check "a good comment that fails ends with 2" "$rc" "2"
find "$GH/down" -delete
watch --full > /dev/null
check "and the next run sends it, with still one tag" "$(tags) $(cat "$GH"/body.* | grep -c '^Team: linux | good')" "1 1"

# good <name of the case> <what the check says>: no tag, and no `good`
notag() { check "$1" "$(tags) $(cat "$GH"/body.* 2> /dev/null | grep -c '^Team: linux | good')" "0 0"; }
project() { # name, a file that marks what it does: a new project that full-run.json lists
  mkdir -p "$R/clone/tests/$1"; echo '<Project />' > "$R/clone/tests/$1/$1.csproj"
  jq --arg n "$1" '.parts += [{name: $n, project: ("tests/" + $n)}]' "$R/clone/scripts/ci/full-run.json" > "$R/json"
  cp "$R/json" "$R/clone/scripts/ci/full-run.json"; commit "add $1" "tests/$1/$2"
}
why() { cat "$AW_STATE_DIR"/main-watch/logs/full/*/verdict 2> /dev/null; }

# the check decides from the result file alone
new verdict
CI_PARTS="binaries gate-checks phone-stand-in lane-cap aot-smokes cutover-prove scaffold-e2e tla"
full() { # a complete file of a green run
  printf 'run\tabc\tr1\n'
  printf 'expect\t%s\t%s\n' build build packages run tests/A tests bash-suites run hook-contract-judge run hook-contract-sindri run format run
  for p in $CI_PARTS; do printf 'expect\t%s\trun\ndone\t%s\t0\t-\tr1\n' "$p" "$p"; done
  printf 'suite\ts/a\npass\ts/a\nran\t1\n'
  printf 'done\t%s\t%s\t%s\tr1\n' build 0 - packages 0 - tests/A 0 3 bash-suites 0 - hook-contract-judge 0 - hook-contract-sindri 0 - format 0 -
  printf 'end\tr1\n'
}
says() { bash "$SCRIPT" --verdict "$1" abc; echo "rc $?"; }
full > "$R/f"; check "a complete result file is good" "$(says "$R/f")" "rc 0"
way() { # name, sed program, expected line
  full | sed "$2" > "$R/f"; check "$1" "$(says "$R/f" | grep -c -e "$3" -e '^rc 1$')" "2"
}
way "another commit's file" '1s/abc/def/' 'not of this run'
way "no run line" '1d' 'not of this run'
way "a CI check that the list drops" '/lane-cap/d' 'part lane-cap is not in the list'
way "a fixed part that isn't listed" '/format/d' 'part format is not in the list'
way "a part with no result" '/^done\tpackages/d' 'packages has no result'
way "a part with two results" 's/^done\tpackages.*/&\n&/' 'two result lines'
way "a part that was not expected" 's/^done\tbuild.*/&\ndone\tother\t0\t-\tr1/' 'other was not expected'
way "a part that failed with nothing named" 's/^done\tpackages\t0/done\tpackages\t1/' 'packages ended with 1'
way "a failed item with no second pass" 's/^done\tpackages\t0\t-\tr1/done\tpackages\t1\t-\tr1\nfail\tpackages\tx/' 'failed: packages x'
way "a project that ran no test" 's/^\(done\ttests\/A\t0\t\)3/\10/' 'passed no test'
way "a project whose count is unknown" 's/^\(done\ttests\/A\t0\t\)3/\1unknown/' 'passed no test'
way "no test project at all" '/tests\/A/d' 'no test project'
way "a suite with no pass" '/^pass/d' 'no pass of the suite s/a'
way "no suite at all" '/s\/a/d' 'no bash suite'
way "a result of another run" 's/^\(done\tpackages.*\)r1$/\1r0/' 'of another run'
way "no end line, as after a signal" '/^end/d' 'no end line'
# shellcheck disable=SC2016
way "a line after the end" '$a done\tx\t0\t-\tr1' 'after the end'
way "fewer suites ran than are listed" 's/^ran\t1/ran\t0/' 'did not say'
way "the suites say nothing" '/^ran/d' 'did not say'
way "a line it does not know" '2s/.*/&\nunreadable\tfull-run.json/' 'not understood'
: > "$R/f"; check "an empty file is not good" "$(says "$R/f" | grep -c -e 'no bash suite' -e '^rc 1$')" "2"
check "nor a missing one" "$(says "$R/none" | grep -c -e 'no result file' -e '^rc 1$')" "2"

new broken-list
commit "conflict (#2)" scripts/ci/full-run.json '<<<<<<< HEAD'
watch --full > /dev/null; notag "a full-run.json that can't be read tags nothing"
check "and the reason is kept" "$(grep -q 'full-run.json' <<< "$(why)" && echo kept)" "kept"

new empty-list
echo '{"parts": []}' > "$R/clone/scripts/ci/full-run.json"; commit "no parts (#2)" x
watch --full > /dev/null; notag "an empty list of parts tags nothing"

new no-list
touch "$GH/no-list"; watch --full > /dev/null; notag "a list of suites that can't be read tags nothing"

new unsaid
touch "$GH/unsaid"; watch --full > /dev/null; notag "a suite that says nothing tags nothing"

for how in silent truncated zero; do
  new "$how"
  project B.Tests "$how"
  watch --full > /dev/null; notag "a project with a $how result tags nothing"
  check "and it is named" "$(why | grep -c 'tests/B.Tests passed no test')" "1"
done

new unlisted
mkdir -p "$R/clone/tests/C.Tests"; echo '<Project />' > "$R/clone/tests/C.Tests/C.Tests.csproj"; commit "add C" tests/C.Tests/x
watch --full > /dev/null; notag "a test project that nobody listed is not good"
check "but it still ran" "$(grep -c 'tests/C.Tests' "$GH/job.projects")" "1"

new then-crash
echo "N.A.Sometimes" > "$GH/flaky"; touch "$GH/then-crash"
watch --full > /dev/null; notag "a second run that crashes proves no flaky test"

new then-one
printf 'N.A.One\nN.A.Two\n' > "$GH/flaky"; touch "$GH/then-one"
watch --full > /dev/null; notag "a second run that leaves a test out proves nothing for it"

new twice
echo 1 > "$GH/twice"; watch --full > /dev/null; notag "a part that ends with 1 and then 2 is not flaky"

new crashed
project D.Tests crashes; echo N.D.x > "$R/clone/tests/D.Tests/fail"; commit "D fails (#3)" x
rm "$R/clone/tests/D.Tests/fail"
watch --full > /dev/null; notag "a crash with a failed test is not only that test"
check "and the crash is named" "$(why | grep -c 'tests/D.Tests (crashed with 134)')" "1"

new suite-flaky
touch "$GH/suite-once"; watch --full > /dev/null
check "a suite that passes alone on the second run is flaky" "$(tags) $(grep -c -e '- bash-suites s/b.test.sh' "$GH/body.1")" "1 1"

new format-error
echo "a.cs(1,1): error IDE0005: x" > "$GH/format"
watch --full > /dev/null; notag "a format run that prints an error and ends with 0 tags nothing"

# #6254: a part with "each" runs its command once per line that "each" prints, and takes a heavy entry for each
new each-item
# shellcheck disable=SC2016
printf '#!/bin/sh\nfor a in "$@"; do p=$l; l=$a; done\necho "$1 $p $l" >> "$GH/heavy"\nshift\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
# shellcheck disable=SC2016
jq '(.parts[] | select(.name == "format")) += {each: "printf \"src/A/A.csproj\\nsrc/B/B.csproj\\n\"", slot: "expensive", minutes: 1,
  run: "echo \"$0 $1\" >> \"$GH/formatted\"; if grep -qxF \"$1\" bad-style 2> /dev/null; then echo \"$1(1,1): error IDE0005: x\"; exit 2; fi; if grep -qxF \"$1\" quiet-error 2> /dev/null; then echo \"$1(1,1): error IDE0005: x\"; fi; ! grep -qxF \"$1\" slow 2> /dev/null || sleep 30"}' \
  "$R/clone/scripts/ci/full-run.json" > "$R/json"
cp "$R/json" "$R/clone/scripts/ci/full-run.json"; commit "format by project (#40)" x
watch --full > /dev/null
check "a part with each runs once per item, green" "$(tr '\n' ' ' < "$GH/formatted")/ $(tags)" "format src/A/A.csproj format src/B/B.csproj / 1"
check "each item has a heavy entry of its own, in the part's slot" \
  "$(grep -- ' format ' "$GH/heavy" | tr '\n' ' ')" "--expensive format src/A/A.csproj --expensive format src/B/B.csproj "
commit "bad style (#41)" bad-style src/B/B.csproj
watch --full > /dev/null; rc=$?
check "an item that fails is a red main, and the item is named" "$rc $(tags) $(why | grep -c 'failed: format src/B/B.csproj')" "0 1 1"
git -C "$R/clone" rm -q bad-style; commit "quiet error (#42)" quiet-error src/A/A.csproj
watch --full > /dev/null
check "an item that prints an error and ends with 0 is named too" "$(tags) $(why | grep -c 'failed: format src/A/A.csproj')" "1 1"
git -C "$R/clone" rm -q quiet-error
jq '(.parts[] | select(.name == "format")).minutes = 0.02' "$R/clone/scripts/ci/full-run.json" > "$R/json"
cp "$R/json" "$R/clone/scripts/ci/full-run.json"; commit "slow item (#43)" slow src/A/A.csproj
: > "$GH/formatted"; watch --full > /dev/null; rc=$?
check "an item that runs into the limit is a fault of the computer, and the next item does not start" \
  "$rc $(tags) $(tr '\n' ' ' < "$GH/formatted")" "75 1 format src/A/A.csproj "
git -C "$R/clone" rm -q slow
jq '(.parts[] | select(.name == "format")) += {each: "true", minutes: 1}' "$R/clone/scripts/ci/full-run.json" > "$R/json"
cp "$R/json" "$R/clone/scripts/ci/full-run.json"; commit "empty list (#44)" x
watch --full > /dev/null
check "a list with no item is not a pass" "$(tags) $(why | grep -c 'failed: format (the run ended with 2)')" "1 1"

new dirty
commit "run writes a file (#2)" scripts/ci/bash-tests.sh ': > left-behind'
sed -i 's/^\[ ! -f LEAK \].*/: > left-behind\n&/' "$R/clone/scripts/ci/bash-tests.sh"; commit "writes (#3)" x
watch --full > /dev/null; notag "a run that leaves files in the tree tags nothing"
check "and says so" "$(why | grep -c 'the run left files in the tree')" "1"

new tmpdir
mkdir -p "$R/other"; echo "$R/other" > "$GH/beside"
watch --full > /dev/null
check "what another one leaves in another temp folder is not the run's leak" "$(tags)" "1"
t=$(sort -u "$GH/tmpdir" | grep -v '^/dev/shm' | tail -1)
check "the run has a short TMPDIR of its own" "$([[ $t =~ ^/tmp/mw\.[A-Za-z0-9]{4}$ ]] && echo short)" "short"
check "which is gone after it" "$([ -e "$t" ] || echo gone)" "gone"

new leak
commit "a suite leaks (#2)" LEAK
watch --full > /dev/null; notag "a real leak of a suite still fails the run"

new leak-and-flaky
commit "a suite leaks (#2)" LEAK
touch "$GH/suite-once"; watch --full > /dev/null; notag "a leak is not hidden by a flaky suite that passes alone"

new skipped
project E.Tests x
watch --full > /dev/null
check "the counts add up over the projects" "$(grep -c 'passed 4, skipped 2, failed 0' "$GH/body.1")" "1"

new part-moves-tree
commit "a part moves the tree (#2)" scripts/ci/bash-tests.sh 'git checkout -q HEAD~1'
sed -i 's/^\[ ! -f LEAK \].*/git checkout -q HEAD~1\n&/' "$R/clone/scripts/ci/bash-tests.sh"; commit "moves (#3)" x
watch --full > /dev/null; notag "a tested tree that left the commit is not good"
check "and says so" "$(why | grep -c 'no longer at the commit')" "1"

new narrowed
# shellcheck disable=SC2016
printf '#!/bin/sh\necho "root=${BASH_TESTS_ROOT:-} ex=${BASH_TESTS_EXCLUDED-unset}" >> "$GH/env"\n' > "$R/clone/env.sh"
sed -i 's/^\[ ! -f LEAK \].*/bash env.sh\n&/' "$R/clone/scripts/ci/bash-tests.sh"; commit "env (#2)" x
BASH_TESTS_ROOT=/elsewhere BASH_TESTS_EXCLUDED=s/a watch --full > /dev/null
check "nothing of the caller narrows the bash suites" "$(sort -u "$GH/env")" "root= ex=unset"

new incremental
# shellcheck disable=SC2016
printf '#!/bin/sh\nshift\ncase "$*" in *"dotnet build AgenticWorkflow"*) echo "$*" >> "$GH/builds"; [ -f "$GH/built-once" ] || { : > "$GH/built-once"; exit 1; } ;; esac\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
watch --full > /dev/null
check "the second build after a failed one is not incremental" "$(grep -c -- '--no-incremental' "$GH/builds")" "1"

new leak-beside
commit "a suite leaks (#2)" LEAK
echo "N.A.Sometimes" > "$GH/flaky"; watch --full > /dev/null; notag "a leak is not hidden by a flaky test"

new test-leak
mkdir -p "$R/clone/scripts/ci"
# shellcheck disable=SC2016
printf '#!/bin/sh\nshift\nif [ -f "$GH/flaky" ]; then case "$*" in *"dotnet test"*) echo "tmp-leak-check: 1 new entries" ;; esac; fi\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
echo "N.A.Sometimes" > "$GH/flaky"; watch --full > /dev/null; notag "a leak in a test run is not excused by its flaky test"

new name-taken
# shellcheck disable=SC2016
printf '#!/bin/sh\ncase "$1" in refs/tags/*) exit 1 ;; esac\n' > "$R/origin.git/hooks/update"; chmod +x "$R/origin.git/hooks/update"
watch --full > /dev/null; watch --full > /dev/null
: > "$GH/job"; watch --full > /dev/null
check "a tag the remote refuses three times doesn't block later full runs" \
  "$([ -s "$GH/job" ] && echo ran)" "ran"

new full-no-sdk
# shellcheck disable=SC2016
printf '#!/usr/bin/env bash\nshift\nif [[ "$*" == *"dotnet build AgenticWorkflow"* ]]; then echo "error : A compatible .NET SDK was not found."; exit 1; fi\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
watch --full > /dev/null; rc=$?
check "a full run on a computer that can't build posts a note, not broken" \
  "$rc $(tags) $(asked_issue) $(cat "$GH"/body.* | grep -c "can't build")" "75 0 0 1"

new full-stale-lock
# shellcheck disable=SC2016
printf '#!/usr/bin/env bash\nshift\necho "$*" >> "$GH/heavy"\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
watch --full > /dev/null
check "every build and test run of a full run restores in locked mode" \
  "$(grep -E 'dotnet (build|test)' "$GH/heavy" | grep -vc -- '-p:RestoreLockedMode=true')" "0"

new crash-part
echo 134 > "$GH/twice"; echo 0 > "$GH/then"; watch --full > /dev/null; notag "a part that crashes and then passes is not flaky"

new crash-tests
touch "$GH/crash-once"; watch --full > /dev/null; notag "a test run that ends with 134 and then passes is not flaky"

for extra in '' '{}'; do
  new "extra-${#extra}"
  project B.Tests x; printf '%s' "$extra" > "$R/clone/tests/B.Tests/extra"; commit "extra (#5)" x
  watch --full > /dev/null; notag "a result file that holds '$extra' tags nothing"
done

new silent-no
touch "$GH/unsaid"; watch --full > /dev/null
check "a full run without a tag says why, with the sha, fenced and as news" \
  "$(head -1 "$GH/body.1") $(grep -c "the full run of $(git -C "$R/clone" rev-parse HEAD) ended without a tag" "$GH/body.1") $(grep -c '^```' "$GH/body.1")" \
  "Team: linux | news 1 2"
commit "x (#6)" x; watch --full > /dev/null
check "the same reasons on another commit edit that comment" \
  "$(grep -c '^issue comment 6031' "$GH/log") $(grep -c '^api -X PATCH repos/.*/issues/comments/1 ' "$GH/log")" "1 1"

new away
# shellcheck disable=SC2016
printf '#!/bin/sh\ncase "$1" in refs/tags/*) exit 1 ;; esac\n' > "$R/origin.git/hooks/update"; chmod +x "$R/origin.git/hooks/update"
watch --full > /dev/null
rm "$R/origin.git/hooks/update"; mv "$R/origin.git" "$R/away.git"
for _ in 1 2 3; do watch --full > /dev/null 2>&1; done
mv "$R/away.git" "$R/origin.git"; : > "$GH/job"; watch --full > /dev/null
check "a tag that could not be sent because the remote was away is still sent, without testing again" \
  "$(tags) $(wc -l < "$GH/job" | tr -d ' ')" "1 0"

new whole-test
project B.Tests x; commit "only whole (#7)" tests/B.Tests/whole N.B.Whole
watch --full > /dev/null; notag "a test that fails only when the whole project runs tags nothing"

new whole-suite
touch "$GH/whole-only"; commit "bad suite (#8)" BADSUITE
watch --full > /dev/null; notag "a suite that fails in the whole shell part and passes alone tags nothing"

new suite-crash
echo 139 > "$GH/crash-suite"; watch --full > /dev/null
notag "a suite that ends with 139 and then passes is not flaky"
check "and the crash is named" "$(why | grep -c 's/b.test.sh ended with 139')" "1"

# the smoke loop of the real list: a smoke's own exit code is kept
new smoke-loop
for c in 1 134; do mkdir -p "$R/s$c/src/X.AotSmoke"; echo "exit $c" > "$R/s$c/src/X.AotSmoke/run.sh"; done
loop=$(jq -r '.parts[] | select(.name == "aot-smokes") | .run' "$ROOT/scripts/ci/full-run.json")
check "a smoke that fails with 1 is named, one that crashes gets a (" \
  "$(cd "$R/s1" && bash -c "$loop") | $(cd "$R/s134" && bash -c "$loop")" \
  "  failed: src/X.AotSmoke/run.sh |   failed: (src/X.AotSmoke/run.sh ended with 134)"

new shm
mkdir -p "$R/clone/scripts/ci"
# shellcheck disable=SC2016
printf '#!/bin/sh\nshift\nlong=$GH/a-folder-name-that-is-much-too-long-for-a-socket\nmkdir -p "$long"\nTMPDIR=$long exec "$@"\n' > "$R/clone/scripts/ci/shm-tmp.sh"
commit "shm (#9)" x; watch --full > /dev/null
check "the short TMPDIR reaches the tests" "$(sort -u "$GH/testtmp" 2> /dev/null | sed -E 's#^(/tmp|/dev/shm)/mw\.[A-Za-z0-9]{4}$#short#')" "short"
check "and is gone after the run" "$(sort -u "$GH/testtmp" | while read -r d; do [ ! -e "$d" ] || echo "$d"; done | wc -l | tr -d ' ')" "0"

new away-told
# shellcheck disable=SC2016
printf '#!/bin/sh\ncase "$1" in refs/tags/*) exit 1 ;; esac\n' > "$R/origin.git/hooks/update"; chmod +x "$R/origin.git/hooks/update"
watch --full > /dev/null
rm "$R/origin.git/hooks/update"; mv "$R/origin.git" "$R/away.git"
for _ in 1 2 3 4 5; do watch --full > /dev/null 2>&1; done
check "a tag push that fails 3 times without a refusal is told once" "$(cat "$GH"/body.* 2> /dev/null | grep -c 'could not be pushed 3 times')" "1"

if [ -w /dev/shm ]; then
  new swept
  dead=$(mktemp -d /dev/shm/mw.XXXX); live=$(mktemp -d /dev/shm/mw.XXXX)
  sh -c 'echo $$' > "$dead/.owner"; echo $$ > "$live/.owner"
  : > "$GH/no-shm-room"; watch --full > /dev/null
  check "a folder in memory of a dead run is swept, one of a live run stays" \
    "$([ -e "$dead" ] || echo gone) $([ -e "$live" ] && echo stays)" "gone stays"
  find "$live" -delete; [ ! -e "$dead" ] || find "$dead" -delete
fi

new full-disk
project B.Tests x; echo N.B.x > "$R/clone/tests/B.Tests/fail"; echo x > "$R/clone/tests/B.Tests/full-disk"; commit "disk (#10)" x
touch "$GH/fills"; watch --full > /dev/null; rc=$?
check "a full disk that fails a named test is no result" "$rc $(tags) $(asked_issue)" "75 0 0"

new prints-disk
project B.Tests x; echo N.B.x > "$R/clone/tests/B.Tests/fail"; echo x > "$R/clone/tests/B.Tests/full-disk"; commit "prints (#11)" x
watch --full > /dev/null; rc=$?
check "a test that only prints the disk text is a red like any other" \
  "$rc $(tags) $(why | grep -c 'failed: tests/B.Tests N.B.x')" "0 0 1"

new slow-part
jq '(.parts[] | select(.name == "format")) += {run: "echo \"  failed: x\"; sleep 30", minutes: 0.02}' "$R/clone/scripts/ci/full-run.json" > "$R/json"
cp "$R/json" "$R/clone/scripts/ci/full-run.json"; commit "slow format (#12)" x
watch --full > /dev/null; rc=$?
check "a part that runs into its time limit is a fault of the computer, never of main and never a pass" \
  "$rc $(tags) $(asked_issue)" "75 0 0"

new stubborn-child
# the command dies from TERM, the child it started ignores it
jq '(.parts[] | select(.name == "format")) += {run: "bash -c '"'"'trap \"\" TERM; exec sleep 60'"'"' & echo $! > \"$GH/child\"; wait", minutes: 0.02}' \
  "$R/clone/scripts/ci/full-run.json" > "$R/json"
cp "$R/json" "$R/clone/scripts/ci/full-run.json"; commit "stubborn child (#13)" x
watch --full > /dev/null; rc=$?
child=$(cat "$GH/child" 2> /dev/null)
check "after the limit nothing of the part stays running, a child that ignores TERM too" \
  "$rc ${child:+started} $(kill -0 "$child" 2> /dev/null && echo running || echo gone)" "75 started gone"
[ -z "$child" ] || kill -KILL "$child" 2> /dev/null

new stubborn-part
jq '(.parts[] | select(.name == "format")) += {run: "trap \"\" TERM; echo \"  failed: x\"; sleep 50", minutes: 0.02}' \
  "$R/clone/scripts/ci/full-run.json" > "$R/json"
cp "$R/json" "$R/clone/scripts/ci/full-run.json"; commit "stubborn part (#14)" x
watch --full > /dev/null; rc=$?
check "a part that had to be killed at its limit counts like one that stopped at it" "$rc $(tags) $(asked_issue)" "75 0 0"

new heavy-ends
# heavy ends a job as here: TERM to the job's process group, a short grace, then KILL to it
jq '(.parts[] | select(.name == "format")) += {run: "bash -c '"'"'trap \"\" TERM; exec sleep 60'"'"' & echo $! > \"$GH/child\"; wait # stubborn"}' \
  "$R/clone/scripts/ci/full-run.json" > "$R/json"
cp "$R/json" "$R/clone/scripts/ci/full-run.json"; commit "heavy ends the job (#16)" x
cat > "$AW_STATE_DIR/bin-r1b/heavy" <<'STUB'
#!/usr/bin/env bash
shift
case "$*" in *"# stubborn"*) ;; *) exec "$@" ;; esac
setsid "$@" & job=$!
for _ in $(seq 1 200); do [ ! -s "$GH/child" ] || break; sleep 0.1; done
kill -TERM -- "-$job" 2> /dev/null
for _ in $(seq 1 50); do kill -0 -- "-$job" 2> /dev/null || break; sleep 0.1; done
kill -KILL -- "-$job" 2> /dev/null
exit 124
STUB
watch --full > /dev/null; rc=$?
child=$(cat "$GH/child" 2> /dev/null)
check "when heavy ends the job, nothing of the step stays running" \
  "$rc ${child:+started} $(kill -0 "$child" 2> /dev/null && echo running || echo gone)" "75 started gone"
[ -z "$child" ] || kill -KILL "$child" 2> /dev/null

new interrupt
jq '(.parts[] | select(.name == "format")) += {run: "trap \"exit 0\" INT; kill -INT $$; sleep 1; echo \"  failed: deaf to INT\"; exit 1"}' \
  "$R/clone/scripts/ci/full-run.json" > "$R/json"
cp "$R/json" "$R/clone/scripts/ci/full-run.json"; commit "int (#15)" x
watch --full > /dev/null
check "a part under its limit can still be interrupted" "$(why | grep -c 'deaf to INT')" "0"

new limits
# read from the script: the reruns and the clean-ups only run after a red
# shellcheck disable=SC2016
steps=$(grep -oE '"\$HEAVY" "?--.*' "$SCRIPT")
check "every step behind the heavy entry has a limit inside it" \
  "$([ -n "$steps" ] && echo found) $(grep -vc 'LIMITED\[@\]}" ' <<< "$steps")" "found 0"

new tick
watch --tick > /dev/null
check "the tick starts the full run in its own unit" "$(grep -c -- '--unit=sindri-main-watch-full .*main-watch.sh --full' "$GH/run")" "1"
date +%s > "$AW_STATE_DIR/main-watch/full.started"; commit "x (#4)" x; watch --tick > /dev/null
check "at most one full run in 6 hours" "$(wc -l < "$GH/run" | tr -d ' ')" "1"
echo $(($(date +%s) - 25 * 3600)) > "$AW_STATE_DIR/main-watch/since"; : > "$GH/log"; watch --tick > /dev/null
check "25 hours without a good version opens the issue" "$(grep -c 'issue create .*\[main\] no good version for 25 h --label team:linux' "$GH/log")" "1"

watch --tick > /dev/null
check "the same news is opened once" "$(asked_issue)" "1"

new open-issue
watch --tick > /dev/null
echo $(($(date +%s) - 25 * 3600)) > "$AW_STATE_DIR/main-watch/since"; : > "$GH/log"
echo 7 > "$GH/open"; watch --tick > /dev/null
check "no second issue while one is open" "$(asked_issue)" "0"

new session
# shellcheck disable=SC2016
printf '#!/bin/sh\nshift\necho "${AW_HEAVY_SESSION_PID:-none}" >> "$GH/heavy"\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
AW_HEAVY_SESSION_PID=111 watch --tick > /dev/null
check "the timer's run is its own heavy session, not the caller's" "$(sort -u "$GH/heavy" | grep -cvx -e 111 -e none) $(sort -u "$GH/heavy" | wc -l | tr -d ' ')" "1 1"
check "and what it builds does not inherit it" "$(sort -u "$GH/job")" "none"
check "--help says how it waits" "$(bash "$SCRIPT" --help | grep -c 'exit 75')" "1"

new timer
said=$(watch --install-timer)
check "with linger on, install says nothing about it" "$(grep -c linger <<< "$said")" "0"
echo no > "$GH/linger"
check "with linger off, install says so" "$(watch --install-timer | grep -c 'loginctl enable-linger')" "1"
check "--help says the timer needs linger" "$(bash "$SCRIPT" --help | grep -c 'enable-linger')" "1"
U="$XDG_CONFIG_HOME/systemd/user"
echo keep > "$U/other.timer"; echo keep > "$U/sindri-serve.service"
check "install writes the two units" "$(cd "$U" && find . -name 'sindri-main-watch.*' | sort | tr '\n' ' ')" "./sindri-main-watch.service ./sindri-main-watch.timer "
check "the service runs the tick from a worktree of its own" \
  "$(grep -c "ExecStart=.*$AW_STATE_DIR/main-watch/self/scripts/main-watch.sh\" --tick --repo \"$R/clone\"" "$U/sindri-main-watch.service")" "1"
watch --uninstall-timer > /dev/null
check "uninstall leaves no file and touches no other timer" "$(ls "$U")" "$(printf 'other.timer\nsindri-serve.service')"
check "it stops a run that is on its way" "$(grep -c -x -- '--user stop sindri-main-watch.service sindri-main-watch-full.service' "$GH/systemd")" "1"
check "and stops only its own" "$(grep disable "$GH/systemd")" "--user disable --now sindri-main-watch.timer"
exit $fail
