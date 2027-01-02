#!/bin/bash
# scripts/mac/job.sh ISSUE: one validation of one commit on this Mac. macbox.sh runs it; it posts nothing itself. ISSUE 0 is
# the box's own run of main, which no issue asked for.
#   1. ask GitHub again whether the request may run, then export the commit into $AW_MACBOX_HOME/src (a tree with no .git, so the
#      code under test can't leave a git hook or a changed ref behind for the box)
#   2. build the phone app for the simulator, run TEST_PROJECTS, open the app on each of SCREENS in the box's own simulator and
#      take a picture. Code of the commit runs only through `boxed` (lib.sh) and inside the simulator.
# Writes runs/<sha>/: build.log, tests/, shots/, fails.txt, new.txt, report.md (scrubbed) and verdict: pass, fail, compile-fail or
# box-error (this Mac's problem, reason in box-error.txt). steps.txt holds the finished steps, so a rerun goes on from there.
# Exit: 0 a verdict is written, 3 the request no longer holds, 4 try again at the next pass: GitHub did not answer, or another run has the
# simulator (a Mac runs one, common.sh). macOS /bin/bash is 3.2.
set -uo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
# shellcheck source=scripts/mac/lib.sh
. "$HERE/lib.sh"
load_config
# the installed box has the lock's files beside this one, a checkout in config/lib
locks=$HERE/locks.sh; [ -f "$locks" ] || locks=$HERE/../../config/lib/locks.sh
# shellcheck source=config/lib/locks.sh
. "$locks" || exit 4   # an older box gets them from main at its next pass
lock=$(aw_sim_lock); held=""
let_go() {
  [ -n "$held" ] || return 0
  trap '' TERM INT   # a second signal must not leave the simulator open
  aw_sim_close; release_lock "$lock"; held=""
  trap 'aw_end_child; exit 143' TERM INT
}
trap let_go EXIT; trap 'aw_end_child; exit 143' TERM INT
n=$1
if [ "$n" = 0 ]; then REQUEST=main rc=0; else authorize "$n"; rc=$?; fi
case $rc in 1) ev "refused: $WHY"; exit 3 ;; 2) ev "waiting: $WHY"; exit 4 ;; esac
fetch_main || { ev "waiting: could not fetch $repo"; exit 4; }
if [ "$REQUEST" = main ]; then pr=main; sha=$(main_sha)
else
  pr=${REQUEST% *}; sha=${REQUEST#* }
  git_ -C "$CLONE" fetch -q origin "+refs/pull/$pr/head:refs/macbox/pr" 2>/dev/null || { ev "waiting: could not fetch PR $pr"; exit 4; }
fi
git_ -C "$CLONE" cat-file -e "$sha^{commit}" 2>/dev/null || { ev "refused: #$n: commit $sha is not in PR $pr"; exit 3; }
O=$MACBOX/runs/$sha
[ ! -L "$O/tests" ] || rm -f "$O/tests"   # a job may write there, so it may have left a link
mkdir -p "$O/shots" "$O/tests"
echo "$pr $sha" >"$MACBOX/job"
step() { echo "$(date +%H:%M) $*" >"$O/step"; ev "#$n ${sha:0:7} $*"; }
did() { grep -qx "$1" "$O/steps.txt" 2>/dev/null; }
# box_error TEXT [RAW]: TEXT is the box's own words, since status shows it and the Claude session reads status. RAW may hold
# what the PR's code printed; it stays in a file.
box_error() { echo "$1" >"$O/box-error.txt"; [ -z "${2:-}" ] || printf '%s\n' "$2" >"$O/box-error.detail"; echo box-error >"$O/verdict"; exit 0; }
problem() { echo "$1" >>"$O/problems.txt"; }
aw_dotnet() { boxed dotnet "$@"; }
# in_src COMMAND...: from the tree, in this shell. In a ( subshell ) the trap above would wait for the command to end.
in_src() { local rc; cd "$SRC" || return 1; "$@"; rc=$?; cd "$MACBOX" || return 1; return $rc; }
# open_app SCREEN: the app's pid. Uses u, the simulator, and id, the bundle id.
open_app() {
  (
    [ "$1" = first ] || export SIMCTL_CHILD_AW_PHONE_FIXTURE="$1"
    xcrun simctl launch --terminate-running-process "$u" "$id" 2>/dev/null | sed -n 's/^.*: \([0-9][0-9]*\)$/\1/p'
  )
}
# drive VERB FLAGS...: one call of the commit's own aw-ui-driver (docs/csharp/ui-driver.md), in the sandbox
drive() { in_src aw_limit 90 boxed dotnet run --no-build --project "$UI_DRIVER" -- --dir "$drv" --timeout-ms 60000 "$@"; }
# quoted TEXT LENGTH: text of the PR's code, for a code span of the public report: it can't end the span or mention anyone
quoted() { printf '%s' "$1" | tr -d '`\r' | sed 's/@/@ /g' | cut -c1-"$2"; }
# walk_app: the steps of the commit's scripts/mac/walk.txt, in order, until one fails. The file is data: only the verbs below exist, and
# a text is one argument of the driver. It is read from git, not from the tree: the build may have rewritten the tree, and a line
# that is no step ends up in the public report.
walk_app() {
  local f=$O/walk.txt line=0 verb arg why drv
  git_ -C "$CLONE" show "$sha:scripts/mac/walk.txt" >"$f" 2>/dev/null || { problem "WALK is on and this commit has no scripts/mac/walk.txt."; return; }
  step "walk"
  in_src aw_limit 600 boxed dotnet build "$UI_DRIVER" >"$O/walk.log" 2>&1 || { problem "Walk: $UI_DRIVER did not build."; return; }
  drv=$(xcrun simctl get_app_container "$u" "$id" data 2>/dev/null); [ -n "$drv" ] || { problem "Walk: the app has no data folder."; return; }
  drv=$drv/tmp/aw-ui-driver; export SIMCTL_CHILD_AW_UI_DRIVER=1 SIMCTL_CHILD_AW_UI_DRIVER_DIR="$drv"
  while read -r verb arg <&3 || [ -n "$verb" ]; do
    line=$((line + 1)); why=""
    case "$verb" in "" | "#"*) continue ;; screen | shot) case "$arg" in "" | *[!A-Za-z0-9._-]*) why="not a name" ;; esac ;; esac
    if [ -z "$why" ]; then
      case "$verb" in
        screen) rm -rf "$drv"; if [ -z "$(open_app "$arg")" ]; then echo "the app did not open" >"$O/walk.err"; else drive ready; fi ;;
        click) drive click --text "$arg" ;;
        wait) drive wait-for --state visible --name "$arg" ;;
        see) drive wait-for --state visible --contains "$arg" ;;
        type) drive type --name "${arg%%=*}" --value "${arg#*=}" --replace ;;
        shot) sleep 1; sim_shot "$u" "$O/shots/walk-$arg.png" ;;
        *) echo "no such step" >"$O/walk.err"; false ;;
      esac >>"$O/walk.log" 2>"$O/walk.err" || { why=$(tail -n 1 "$O/walk.err"); why=${why:-it failed}; }
      [ "$verb" != screen ] || [ ! -s "$O/walk.err" ] || why=$(tail -n 1 "$O/walk.err")
      [ -n "$why" ] || continue
    fi
    problem "Walk, line $line, \`$(quoted "$verb $arg" 80)\`: \`$(quoted "${why:-it failed}" 200)\`"
    sim_shot "$u" "$O/shots/walk-stopped.png" 2>/dev/null; break
  done 3<"$f"
  unset SIMCTL_CHILD_AW_UI_DRIVER SIMCTL_CHILD_AW_UI_DRIVER_DIR
}
UI_DRIVER=src/UiDriver/Aw.UiDriver.Cli
rm -f "$O/box-error.txt" "$O/box-error.detail" "$O/build.exit" "$O/verdict"

if [ "$(cat "$MACBOX/src.sha" 2>/dev/null)" != "$sha" ] || [ ! -d "$SRC" ]; then
  step "checkout"
  rm -rf "$SRC" "$MACBOX/src.sha"; mkdir -p "$SRC"
  m=$(aw_unpack "$CLONE" "$sha" "$SRC") || box_error "could not write the tree of $sha" "$m"
  echo "$sha" >"$MACBOX/src.sha"
fi
sandbox_holds "$O/tests" || box_error "Seatbelt does not stop a job from reading a denied folder (sandbox-exec). Nothing ran."
m=$(sandbox_tools) || box_error "$m, so nothing ran. SANDBOX=0 in the config runs jobs without it; that is your choice."

# 1. build
if ! did build; then
  rm -f "$O/problems.txt" "$O/errors.txt"
  if [ ! -f "$SRC/$project" ]; then problem "This commit has no phone app ($project)."
  else
    missing=$(aw_ios_missing "$SRC" "$project" sim) || box_error "this Mac lacks something a build needs; the list is in $O/box-error.detail" "$missing"
    step "build"
    in_src aw_limit $((build_min * 60)) boxed dotnet build "$project" -c Debug "-p:RuntimeIdentifier=$(aw_sim_rid)" >"$O/build.log" 2>&1; rc=$?
    if [ $rc -ne 0 ]; then
      # no network, no disk, no workload, the wrong Xcode, the sandbox: this Mac's problem, never the PR's
      here_only='NU1301|NETSDK1147|requires Xcode|No space left on device|Operation not permitted'
      echo "$rc" >"$O/build.exit"
      if grep -qE "$here_only" "$O/build.log"; then
        box_error "the build could not run here ($(grep -ohE "$here_only" "$O/build.log" | head -n 1), exit $rc); see $O/build.log" "$(grep -hE "$here_only" "$O/build.log" | head -n 1)"
      fi
      if [ $rc = 124 ]; then problem "The build was still running after $build_min minutes."; else aw_build_errors "$O/build.log" 40 | sed "s#$(real "$SRC")/##g; s#$SRC/##g" >"$O/errors.txt"; fi
      echo compile-fail >"$O/verdict"
    fi
  fi
  [ -f "$O/verdict" ] || [ -s "$O/problems.txt" ] || echo build >>"$O/steps.txt"
fi

if did build; then
  # 2. tests
  echo "$test_projects" | tr ',' '\n' | sed -e 's/^ *//' -e 's/ *$//' -e '/^$/d' >"$O/test-projects.txt"; i=0
  while IFS= read -r t <&3; do
    i=$((i + 1)); did "test $t" && continue
    [ -e "$SRC/$t" ] || { problem "TEST_PROJECTS names $t, which this commit does not have."; continue; }
    step "test $t"; rm -rf "$O/tests/$i"
    in_src aw_limit $((test_min * 60)) boxed dotnet test --project "$t" --report-xunit-ctrf --results-directory "$O/tests/$i" \
      --filter-not-trait Lane=heavy --ignore-exit-code 8 >"$O/test-$i.log" 2>&1; rc=$?
    if [ $rc = 124 ]; then problem "The tests of $t were still running after $test_min minutes."
    elif [ $rc -ne 0 ] && [ -z "$(python3 -I "$HERE/report.py" list "$O/tests/$i")" ]; then problem "The tests of $t did not run (exit $rc)."; fi
    echo "test $t" >>"$O/steps.txt"
  done 3<"$O/test-projects.txt"

  # 3. the app itself
  if ! did screens; then
    step "simulator"
    u=$(box_sim) || box_error "no iPhone simulator could be made: xcodebuild -downloadPlatform iOS"
    # a simulator in use is no problem of the PR or of this Mac: the next pass goes on from here
    mkdir -p "$(dirname "$lock")"
    acquire_lock "$lock" "${AW_IOS_SIM_LOCK_TIMEOUT:-1800}" || { ev "waiting: another run still has the simulator (process $(cat "$lock/pid" 2>/dev/null), lock $lock)"; exit 4; }
    held=1
    xcrun simctl shutdown "$u" >/dev/null 2>&1; xcrun simctl erase "$u" >/dev/null 2>&1   # nothing of the last job stays
    aw_limit 600 aw_sim_boot "$u" "$SIM_NAME" >"$O/boot.log" 2>&1; rc=$?
    case $rc in 0) ;; 75) ev "waiting: $(tail -n 1 "$O/boot.log")"; exit 4 ;; *) box_error "the simulator did not start within 10 minutes" ;; esac
    app=$(aw_built_app "$SRC" "$project" Debug "$(aw_sim_rid)"); id=""
    [ -z "$app" ] || id=$(aw_plist_value "$app/Info.plist" CFBundleIdentifier)
    if [ -z "$id" ]; then problem "The build made no app with a bundle id."
    elif ! aw_limit 300 xcrun simctl install "$u" "$app" >"$O/install.log" 2>&1; then problem "The simulator refused to install the app."
    else
      for look in light dark; do
        xcrun simctl ui "$u" appearance "$look" || { problem "Could not set $look appearance."; continue; }
        for s in $(echo "${screens:-first}" | tr ',' ' '); do
          case "$s" in *[!A-Za-z0-9._-]*) problem "SCREENS has a name that is not letters, digits, dot, dash: skipped."; continue ;; esac
          step "screen $s"
          pid=$(open_app "$s")
          [ -n "$pid" ] || { problem "The app did not open on the screen $s."; continue; }
          sleep "$settle"
          # a simulator app is a process of this Mac. ps, not kill -0: it also sees a process of another user
          if ! ps -p "$pid" >/dev/null 2>&1; then problem "The app closed by itself on the screen $s."; continue; fi
          sim_shot "$u" "$O/shots/$s-$look.png" 2>/dev/null || { problem "No picture of the screen $s."; continue; }
          if python3 -I "$HERE/report.py" blank "$O/shots/$s-$look.png"; then problem "The screen $s looks blank."; fi
        done
      done
      [ "$walk" = 0 ] || walk_app
    fi
    let_go
    echo screens >>"$O/steps.txt"
  fi
fi

# 4. verdict: a problem, or a red that main's last run did not have
python3 -I "$HERE/report.py" list "$O/tests" | sed '/^$/d' >"$O/fails.txt"
if [ "$pr" != main ] && [ -f "$MACBOX/baseline/fails.txt" ]; then comm -23 "$O/fails.txt" "$MACBOX/baseline/fails.txt" >"$O/new.txt"; else cp "$O/fails.txt" "$O/new.txt"; fi
if [ -f "$O/verdict" ]; then v=compile-fail; elif [ -s "$O/problems.txt" ] || [ -s "$O/new.txt" ]; then v=fail; else v=pass; fi
{
  echo "**Mac validation: $v** of $([ "$pr" = main ] && echo main || echo "PR #$pr") \`$sha\` (Xcode $(aw_xcode_version))."; echo
  if [ -s "$O/problems.txt" ]; then sort -u "$O/problems.txt" | sed 's/^/- /'; echo; fi
  if [ -s "$O/errors.txt" ]; then echo "The build failed:"; echo; sed 's/^/    /; s/@/@ /g' "$O/errors.txt"; echo; fi
  if did build; then
    echo "Tests: $(python3 -I "$HERE/report.py" counts "$O/tests"). Screens: $(find "$O/shots" -name '*.png' | wc -l | tr -d ' ') screenshots, kept on the Mac."; echo
    if [ -s "$O/fails.txt" ]; then
      python3 -I "$HERE/report.py" table "$O/tests"; echo
      if [ "$pr" = main ]; then :
      elif [ ! -f "$MACBOX/baseline/fails.txt" ]; then echo "The Mac has no run of main to compare with, so every red counts."
      elif [ -s "$O/new.txt" ]; then echo "New against main's last run on the Mac:"
        # shellcheck disable=SC2016  # Markdown code spans
        sed 's/`//g; s/^/- `/; s/$/`/' "$O/new.txt" | head -n 100
      else echo "Every red is also red on main."; fi
    fi
  fi
} >"$O/report.md"
python3 -I "$HERE/report.py" scrub "$O/report.md" || box_error "could not scrub the report"
echo "$v" >"$O/verdict"; step "done: $v"
