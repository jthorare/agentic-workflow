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
failed=$(cat "$dir/fail" 2> /dev/null)
# $GH/flaky names a test that fails once
if [ -f "$GH/flaky" ]; then failed=$(cat "$GH/flaky"); mv "$GH/flaky" "$GH/flaked"; fi
jq -n --arg f "$failed" '($f | split("\n") | map(select(. != ""))) as $f |
  {results: {summary: {tests: 3, passed: (2 - ($f | length)), skipped: 1}, tests: ($f | map({name: ., status: "failed"}))}}' > "$out/r.json"
[ -z "$failed" ]
STUB
cat > "$WORK/bin/gh" <<'STUB'
#!/usr/bin/env bash
n=$(($(wc -l < "$GH/log" 2> /dev/null || echo 0) + 1))
echo "$*" >> "$GH/log"
[ ! -f "$GH/down" ] || exit 1
prev=""
for a in "$@"; do [ "$prev" != --body-file ] || cp "$a" "$GH/body.$n"; prev=$a; done
exit 0
STUB
# shellcheck disable=SC2016  # the stubs expand these when they run
printf '#!/bin/sh\necho "$*" >> "$GH/systemd"\n' > "$WORK/bin/systemctl"
# shellcheck disable=SC2016
printf '#!/bin/sh\necho "$*" >> "$GH/run"\n' > "$WORK/bin/systemd-run"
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
{"parts": [{"name": "build"}, {"name": "A.Tests", "project": "tests/A.Tests"}, {"name": "extra", "run": "if [ -f \"$GH/nuget\" ]; then echo NU1301; exit 1; fi; test ! -f BADEXTRA"}]}
JSON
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
check "it searches since the last tag and names the pull request" "$(grep -h -c 'extra\*\* fails since #2 ' "$GH"/body.* | sort -u | tail -1)" "1"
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

new tick
watch --tick > /dev/null
check "the tick starts the full run in its own unit" "$(grep -c -- '--unit=sindri-main-watch-full .*main-watch.sh --full' "$GH/run")" "1"
date +%s > "$AW_STATE_DIR/main-watch/full.started"; commit "x (#4)" x; watch --tick > /dev/null
check "at most one full run in 6 hours" "$(wc -l < "$GH/run" | tr -d ' ')" "1"
echo $(($(date +%s) - 25 * 3600)) > "$AW_STATE_DIR/main-watch/since"; : > "$GH/log"; watch --tick > /dev/null
check "25 hours without a good version opens the issue" "$(grep -c 'issue create .*\[main\] no good version for 25 h --label team:linux' "$GH/log")" "1"

new session
# shellcheck disable=SC2016
printf '#!/bin/sh\nshift\necho "${AW_HEAVY_SESSION_PID:-none}" >> "$GH/heavy"\nexec "$@"\n' > "$AW_STATE_DIR/bin-r1b/heavy"
AW_HEAVY_SESSION_PID=111 watch --tick > /dev/null
check "the timer's run is its own heavy session, not the caller's" "$(sort -u "$GH/heavy" | grep -cvx -e 111 -e none) $(sort -u "$GH/heavy" | wc -l | tr -d ' ')" "1 1"
check "and what it builds does not inherit it" "$(sort -u "$GH/job")" "none"
check "--help says how it waits" "$(bash "$SCRIPT" --help | grep -c 'exit 75')" "1"

new timer
watch --install-timer > /dev/null
U="$XDG_CONFIG_HOME/systemd/user"
echo keep > "$U/other.timer"
check "install writes the two units" "$(cd "$U" && find . -name 'sindri-main-watch.*' | sort | tr '\n' ' ')" "./sindri-main-watch.service ./sindri-main-watch.timer "
check "the service runs the tick from a worktree of its own" \
  "$(grep -c "ExecStart=.*$AW_STATE_DIR/main-watch/self/scripts/main-watch.sh\" --tick --repo \"$R/clone\"" "$U/sindri-main-watch.service")" "1"
watch --uninstall-timer > /dev/null
check "uninstall leaves no file and touches no other timer" "$(ls "$U")" "other.timer"
check "and stops only its own" "$(grep disable "$GH/systemd")" "--user disable --now sindri-main-watch.timer"
exit $fail
