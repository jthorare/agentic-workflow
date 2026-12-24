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
while [ $# -gt 0 ]; do
  case "$1" in --project) dir=$2 ;; --results-directory) out=$2 ;; esac
  shift
done
failed=$(cat "$dir/fail" 2> /dev/null) passed=""
case "$dir" in tests/A.Tests) echo "$TMPDIR" >> "$GH/tmpdir" ;; esac
# $GH/flaky names tests that fail once; $GH/flaked keeps them, and a later run shows them passed
if [ -f "$GH/flaky" ]; then failed=$(cat "$GH/flaky"); mv "$GH/flaky" "$GH/flaked"
elif [ -f "$GH/flaked" ]; then
  [ ! -f "$GH/then-crash" ] || exit 134
  passed=$(cat "$GH/flaked")
  [ ! -f "$GH/then-one" ] || passed=$(head -1 "$GH/flaked")
fi
# a project with no result file, or half of one
[ ! -f "$dir/silent" ] || exit 0
[ ! -f "$dir/truncated" ] || { printf '{"results": {"summ' > "$out/r.ctrf"; exit 0; }
ran=2; [ ! -f "$dir/zero" ] || ran=0
jq -n --arg f "$failed" --arg p "$passed" --argjson ran "$ran" '($f | split("\n") | map(select(. != ""))) as $f |
  ($p | split("\n") | map(select(. != ""))) as $p |
  {results: {summary: {tests: ($ran + 1), passed: (if $ran == 0 then 0 else $ran - ($f | length) end), failed: ($f | length), skipped: 1},
    tests: (($f | map({name: ., status: "failed"})) + ($p | map({name: ., status: "passed"})))}}' > "$out/r.ctrf"
[ -z "$failed" ] || { [ ! -f "$dir/crashes" ] || exit 134; exit 1; }
STUB
cat > "$WORK/bin/gh" <<'STUB'
#!/usr/bin/env bash
n=$(($(wc -l < "$GH/log" 2> /dev/null || echo 0) + 1))
echo "$*" >> "$GH/log"
[ ! -f "$GH/down" ] || exit 1
prev=""
for a in "$@"; do [ "$prev" != --body-file ] || cp "$a" "$GH/body.$n"; prev=$a; done
case "$*" in "issue list"*"no good version"*) cat "$GH/open" 2> /dev/null ;; esac
exit 0
STUB
# shellcheck disable=SC2016  # the stubs expand these when they run
printf '#!/bin/sh\necho "$*" >> "$GH/systemd"\n' > "$WORK/bin/systemctl"
# shellcheck disable=SC2016
printf '#!/bin/sh\necho "$*" >> "$GH/run"\n' > "$WORK/bin/systemd-run"
# shellcheck disable=SC2016
printf '#!/bin/sh\ncat "$GH/linger" 2> /dev/null || echo yes\n' > "$WORK/bin/loginctl"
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
  {"name": "packages", "run": "if [ -f \"$GH/nuget\" ]; then echo NU1301; exit 1; fi; if [ -f \"$GH/twice\" ]; then c=$(cat \"$GH/twice\"); echo 2 > \"$GH/twice\"; exit $c; fi; test ! -f BADEXTRA"},
  {"name": "build"},
  {"name": "A.Tests", "project": "tests/A.Tests"},
  {"name": "bash-suites", "run": "bash scripts/ci/tmp-leak-check.sh -- bash scripts/ci/bash-tests.sh"},
  {"name": "hook-contract-judge", "run": "true"},
  {"name": "hook-contract-sindri", "run": "true"},
  {"name": "format", "run": "cat \"$GH/format\" 2> /dev/null; true"}
]}
JSON
  cp "$ROOT/scripts/ci/tmp-leak-check.sh" "$R/clone/scripts/ci/"
  cat > "$R/clone/scripts/ci/bash-tests.sh" <<'SUITES'
#!/usr/bin/env bash
case "${1:-}" in
  --list) [ ! -f "$GH/no-list" ] || exit 2; printf 's/a.test.sh\ns/b.test.sh\n'; exit 0 ;;
  --run-one)
    rc=0; [ ! -f BADSUITE ] || rc=1
    echo "$rc" > "$4/$5.rc"; : > "$4/$5.log"; exit 0 ;;
esac
echo "$TMPDIR" >> "$GH/tmpdir"
[ ! -f "$GH/beside" ] || mktemp -d "$(cat "$GH/beside")/tmp.XXXXXX" > /dev/null
[ ! -f LEAK ] || mktemp -d > /dev/null
echo "PASS  par  s/a.test.sh  0s"
[ -f "$GH/unsaid" ] || { if [ -f BADSUITE ] || [ -f "$GH/suite-once" ]; then rm -f "$GH/suite-once"; echo "FAIL  par  s/b.test.sh  0s  exit 1"; echo "  failed: s/b.test.sh"; exit 1; fi; echo "PASS  par  s/b.test.sh  0s"; }
SUITES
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
project() { mkdir -p "$R/clone/tests/$1"; echo '<Project />' > "$R/clone/tests/$1/$1.csproj"; commit "add $1" "tests/$1/$2"; }

# the check decides from the result file alone
new verdict
full() { # a complete file of a green run
  printf 'run\tabc\n'
  printf 'expect\t%s\t%s\n' build build packages run tests/A tests bash-suites run hook-contract-judge run hook-contract-sindri run format run
  printf 'suite\ts/a\npass\ts/a\n'
  printf 'done\t%s\t%s\t%s\n' build 0 - packages 0 - tests/A 0 3 bash-suites 0 - hook-contract-judge 0 - hook-contract-sindri 0 - format 0 -
}
says() { bash "$SCRIPT" --verdict "$1" abc; echo "rc $?"; }
full > "$R/f"; check "a complete result file is good" "$(says "$R/f")" "rc 0"
way() { # name, sed program, expected line
  full | sed "$2" > "$R/f"; check "$1" "$(says "$R/f" | grep -c -e "$3" -e '^rc 1$')" "2"
}
way "another commit's file" '1s/abc/def/' 'not of this run'
way "no run line" '1d' 'not of this run'
way "a fixed part that isn't listed" '/format/d' 'part format is not in the list'
way "a part with no result" '/^done\tpackages/d' 'packages has no result'
way "a part with two results" 's/^done\tpackages.*/&\n&/' 'two result lines'
way "a part that was not expected" 's/^done\tbuild.*/&\ndone\tother\t0\t-/' 'other was not expected'
way "a part that failed with nothing named" 's/^done\tpackages\t0/done\tpackages\t1/' 'packages ended with 1'
way "a failed item with no second pass" 's/^done\tpackages\t0\t-/done\tpackages\t1\t-\nfail\tpackages\tx/' 'failed: packages x'
way "a project that ran no test" 's/^\(done\ttests\/A\t0\t\)3/\10/' 'ran no test'
way "a project whose count is unknown" 's/^\(done\ttests\/A\t0\t\)3/\1unknown/' 'ran no test'
way "no test project at all" '/tests\/A/d' 'no test project'
way "a suite with no pass" '/^pass/d' 'no pass of the suite s/a'
way "no suite at all" '/s\/a/d' 'no bash suite'
way "a line it does not know" '2s/.*/&\nunreadable\tfull-run.json/' 'not understood'
: > "$R/f"; check "an empty file is not good" "$(says "$R/f" | grep -c -e 'no bash suite' -e '^rc 1$')" "2"
check "nor a missing one" "$(says "$R/none" | grep -c -e 'no result file' -e '^rc 1$')" "2"

new broken-list
commit "conflict (#2)" scripts/ci/full-run.json '<<<<<<< HEAD'
watch --full > /dev/null; notag "a full-run.json that can't be read tags nothing"
check "and is reported" "$(asked_issue)" "1"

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
  check "and it is named" "$(grep -h -c 'tests/B.Tests ran no test' "$GH"/body.* | sort -u | tail -1)" "1"
done

new unlisted
project C.Tests fail
watch --full > /dev/null; notag "a test project that nobody listed still runs"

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
check "and the crash is named" "$(grep -h -c '(the run ended with 134)' "$GH"/body.* | sort -u | tail -1)" "1"

new suite-flaky
touch "$GH/suite-once"; watch --full > /dev/null
check "a suite that passes alone on the second run is flaky" "$(tags) $(grep -c -e '- bash-suites s/b.test.sh' "$GH/body.1")" "1 1"

new format-error
echo "a.cs(1,1): error IDE0005: x" > "$GH/format"
watch --full > /dev/null; notag "a format run that prints an error and ends with 0 tags nothing"

new dirty
commit "run writes a file (#2)" scripts/ci/bash-tests.sh ': > left-behind'
sed -i 's/^\[ ! -f LEAK \].*/: > left-behind\n&/' "$R/clone/scripts/ci/bash-tests.sh"; commit "writes (#3)" x
watch --full > /dev/null; notag "a run that leaves files in the tree tags nothing"
check "and says so" "$(grep -h -c 'the run left files in the tree' "$GH"/body.* | sort -u | tail -1)" "1"

new tmpdir
mkdir -p "$R/other"; echo "$R/other" > "$GH/beside"
watch --full > /dev/null
check "what another one leaves in another temp folder is not the run's leak" "$(tags)" "1"
check "the run has a TMPDIR of its own in the state folder" "$(sort -u "$GH/tmpdir" | tail -1)" "$AW_STATE_DIR/main-watch/tf"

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
echo keep > "$U/other.timer"
check "install writes the two units" "$(cd "$U" && find . -name 'sindri-main-watch.*' | sort | tr '\n' ' ')" "./sindri-main-watch.service ./sindri-main-watch.timer "
check "the service runs the tick from a worktree of its own" \
  "$(grep -c "ExecStart=.*$AW_STATE_DIR/main-watch/self/scripts/main-watch.sh\" --tick --repo \"$R/clone\"" "$U/sindri-main-watch.service")" "1"
watch --uninstall-timer > /dev/null
check "uninstall leaves no file and touches no other timer" "$(ls "$U")" "other.timer"
check "it stops a run that is on its way" "$(grep -c -x -- '--user stop sindri-main-watch.service sindri-main-watch-full.service' "$GH/systemd")" "1"
check "and stops only its own" "$(grep disable "$GH/systemd")" "--user disable --now sindri-main-watch.timer"
exit $fail
