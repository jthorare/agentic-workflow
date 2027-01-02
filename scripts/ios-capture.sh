#!/bin/bash
# scripts/ios-capture.sh VERB: the iPhone Duo simulator for `ui-evidence ios-run`, which calls the verbs in this order.
#
#   prepare [--device NAME]        build the app, the UI driver and the folding test, install the app; the last line names the simulator
#   pose closed|open               fold or unfold the phone and wait until the right screen is lit
#   look light|light-large|dark|dark-large   the phone's appearance and text size, for the next SCREEN
#   show SCREEN [--keyboard BOX | --type BOX DRAFT]   open the app on SCREEN (made-up data); then put the keyboard up for the text box BOX, or type DRAFT in it
#   picture FILE.png TREE          save the picture of what shows now and the app's element tree
#   done                           let the phone go: end the folding test and the app, give the status bar back, close the simulator if prepare opened it
#
# AW_IOS_CAPTURE_DIR is a folder for this run only; what one verb finds out and the next one needs is in it.
# AW_IOS_SIM_LOCK_HELD=1 comes from ios-run: it holds the lock for one simulator at a time (scripts/mac/common.sh) from before prepare until after done.
# Exit: 0 done, 2 the app didn't show SCREEN (show and picture only), 1 anything else: the reason is the last line of stderr. macOS /bin/bash is 3.2.
set -uo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
# shellcheck source=scripts/mac/common.sh
. "$ROOT/scripts/mac/common.sh"
S=${AW_IOS_CAPTURE_DIR:?names a folder for this run}
HINGE=$ROOT/scripts/mac/hinge/Hinge.xcodeproj
BUILT=$ROOT/artifacts/ios-hinge
die() { echo "$1" >&2; exit "${2:-1}"; }
got() { cat "$S/$1" 2>/dev/null; }
driver() { AW_UI_DRIVER_DIR="$(got driver-dir)" "$ROOT/scripts/aw-ui-driver.sh" --timeout-ms 40000 "$@"; }

prepare() {
  local device="" picked line u log=$S/prepare.log
  [ "${AW_IOS_SIM_LOCK_HELD:-}" = 1 ] || die "the simulator lock is not held: run this through \`ui-evidence ios-run\`. If you did, that ui-evidence is too old: scripts/install-cs.sh"
  if [ "${1:-}" = --device ]; then device=${2:?a name}; fi
  # before the build; with no simulator at all, ios-sim.sh says which ones are here
  picked=$(aw_sim_pick "$device")
  [ -z "$picked" ] || case "$(echo "$picked" | cut -f4)" in
    *iPhone-Duo*) ;;
    *) die "$(echo "$picked" | cut -f2) is no iPhone Duo. Make one: xcrun simctl create \"iPhone Duo\" com.apple.CoreSimulator.SimDeviceType.iPhone-Duo" ;;
  esac
  "$ROOT/scripts/ios-sim.sh" --install ${device:+--device "$device"} >"$log" 2>&1 || { tail -n 30 "$log" >&2; die "the app did not build or install: $(tail -n 1 "$log")"; }
  line=$(tail -n 1 "$log"); u=$(echo "$line" | cut -f1)
  echo "$u" >"$S/udid"; echo "$line" | cut -f3 >"$S/bundle"
  xcodebuild build-for-testing -project "$HINGE" -scheme HingeTests -destination "platform=iOS Simulator,id=$u" -derivedDataPath "$BUILT" -quiet >"$S/hinge.log" 2>&1 ||
    die "the folding test did not build: $(grep error "$S/hinge.log" | head -n 1)"
  # built here and not inside the first shoot, where a failed build would read as the app's fault
  # the words, not the exit: with no verb a built driver exits non-zero too, and under pipefail that hides what grep found
  case "$("$ROOT/scripts/aw-ui-driver.sh" 2>&1)" in *"publishing aw-ui-driver failed"*) die "the UI driver did not build: scripts/aw-ui-driver.sh" ;; esac
  # the same clock, battery, look and text size each time, so that only the app can change a picture
  xcrun simctl status_bar "$u" override --time 9:41 --dataNetwork wifi --wifiBars 3 --batteryState charged --batteryLevel 100 || die "the status bar did not take the fixed clock"
  look light
  # iOS's own lesson about sliding over the letters covers the first keyboard of a new simulator, and its guesses of the next word come late
  xcrun simctl spawn "$u" defaults write com.apple.keyboard.preferences DidShowContinuousPathIntroduction -bool true &&
    xcrun simctl spawn "$u" defaults write com.apple.keyboard.preferences KeyboardPrediction -bool false || die "the keyboard's lesson and guesses did not turn off"
  echo "$(echo "$line" | cut -f2), Xcode $(aw_xcode_version)"
}

folding() { kill -0 "$(got hinge.pid)" 2>/dev/null; }
# The folding test holds the pose for as long as $S/hinge is there (scripts/mac/hinge/HingeTests.swift).
start_folding() {
  local runs
  runs=$(find "$BUILT/Build/Products" -name '*.xctestrun' -exec ls -t {} + | head -n 1)
  TEST_RUNNER_AW_HINGE_DIR="$S/hinge" nohup xcodebuild test-without-building -xctestrun "$runs" -destination "platform=iOS Simulator,id=$(got udid)" >"$S/fold.log" 2>&1 </dev/null &
  echo $! >"$S/hinge.pid"
}

pose() {
  local want=$1 i=0 starts=1
  case "$want" in closed | open) ;; *) die "a pose is closed or open" ;; esac
  # the test answers a change only
  if [ "$(got hinge/posed)" = "$want" ] && folding; then return 0; fi
  mkdir -p "$S/hinge"; rm -f "$S/hinge/posed"; echo "$want" >"$S/hinge/asked"; mv "$S/hinge/asked" "$S/hinge/pose"
  folding || start_folding
  while [ "$(got hinge/posed)" != "$want" ]; do
    i=$((i + 1))
    if ! folding; then
      # a busy Mac kills the test now and then before Xcode reaches it
      [ $starts -lt 3 ] || die "the folding test ended $starts times: $(grep -E 'error' "$S/fold.log" | tail -n 1)"
      starts=$((starts + 1)); start_folding
    fi
    # right after a start of the simulator Xcode can lose its service and wait for ever
    if [ $i = 300 ] && [ $starts -lt 3 ]; then kill "$(got hinge.pid)" 2>/dev/null; while folding; do sleep 0.2; done; i=0; starts=$((starts + 1)); start_folding; fi
    [ $i -lt 900 ] || die "the phone was not $want after 3 minutes"
    sleep 0.2
  done
  echo "$want" >"$S/pose"
  # simctl shoots the inner screen unless it is told the display; the outer one is 1398 pixels wide, the inner one 2007
  xcrun simctl io "$(got udid)" enumerate | awk -v w="$([ "$want" = closed ] && echo 1398 || echo 2007)" '/UUID:/ { u = $2 } /Default width:/ && $3 == w { print u; exit }' >"$S/display"
  [ -s "$S/display" ] || die "the simulator lists no screen for the pose $want"
}

# iOS has no size of exactly 1.5: accessibility-medium is the first one over it (28 points for 17).
look() {
  local u size=large; u=$(got udid)
  case "$1" in light | light-large | dark | dark-large) ;; *) die "a look is light, light-large, dark or dark-large" ;; esac
  case "$1" in *-large) size=accessibility-medium ;; esac
  xcrun simctl ui "$u" appearance "${1%-large}" && xcrun simctl ui "$u" content_size "$size" || die "the phone did not take the look $1"
}

show() {
  local screen=$1 how=${2:-} box=${3:-} u bundle pid data
  u=$(got udid); bundle=$(got bundle)
  # the folding test can end early; then the outer screen is dark and a picture proves nothing
  folding || die "nothing holds the phone $(got pose) any more: $(grep -E 'error' "$S/fold.log" | tail -n 1)"
  data=$(xcrun simctl get_app_container "$u" "$bundle" data) || die "the app is not installed"
  echo "$data/tmp/aw-ui-driver" >"$S/driver-dir"; rm -rf "$data/tmp/aw-ui-driver"
  pid=$(SIMCTL_CHILD_TZ=UTC SIMCTL_CHILD_AW_PHONE_FIXTURE="$screen" SIMCTL_CHILD_AW_UI_DRIVER=1 SIMCTL_CHILD_AW_UI_DRIVER_DIR="$data/tmp/aw-ui-driver" \
    xcrun simctl launch --terminate-running-process "$u" "$bundle" 2>"$S/launch.err" | sed -n 's/^.*: \([0-9][0-9]*\)$/\1/p')
  [ -n "$pid" ] || die "the app did not open: $(tail -n 1 "$S/launch.err")" 2
  echo "$pid" >"$S/app.pid"; echo "$screen" >"$S/screen"
  driver ready >/dev/null 2>"$S/driver.err" || die "the app opened and its driver did not answer: $(tail -n 1 "$S/driver.err")" 2
  driver wait-for --automation-id "$screen" --state visible --wait-ms 10000 >/dev/null 2>"$S/driver.err" || die "the app has no screen named $screen" 2
  [ -n "$how" ] || return 0
  if [ "$how" = --type ]; then driver type --name "$box" --value "$4" --replace; else driver action --name "$box" --do focus; fi >/dev/null 2>"$S/driver.err" ||
    die "$screen has no text box $box: $(tail -n 1 "$S/driver.err")" 2
}

picture() {
  local picture=$1 tree=$2 u i=0 before=""
  u=$(got udid)
  folding || die "nothing holds the phone $(got pose) any more: $(grep -E 'error' "$S/fold.log" | tail -n 1)"
  # until two pictures in a row are the same; a screen that always moves (a spinner) is shot as it is after the last try
  while [ $i -lt 8 ]; do
    sleep 0.4
    xcrun simctl io "$u" screenshot --display="$(got display)" "$picture" >/dev/null 2>"$S/shot.err" || die "no picture: $(tail -n 1 "$S/shot.err")"
    [ "$(md5 -q "$picture")" != "$before" ] || break
    before=$(md5 -q "$picture"); i=$((i + 1))
  done
  # a simulator app is a process of this Mac
  ps -p "$(got app.pid)" >/dev/null 2>&1 || die "the app closed by itself on $(got screen)" 2
  driver tree --depth 64 >"$tree" 2>"$S/driver.err" || die "no element tree: $(tail -n 1 "$S/driver.err")"
}

finish() {
  local u pid i=0
  u=$(got udid); pid=$(got hinge.pid)
  rm -rf "$S/hinge"
  while [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null; do
    i=$((i + 1)); [ $i -lt 50 ] || { kill "$pid" 2>/dev/null; break; }
    sleep 0.2
  done
  [ -z "$u" ] || { xcrun simctl terminate "$u" "$(got bundle)" >/dev/null 2>&1; xcrun simctl status_bar "$u" clear >/dev/null 2>&1; }
  # also when prepare stopped before it wrote the udid
  [ "${AW_IOS_SIM_LOCK_HELD:-}" != 1 ] || aw_sim_close
  return 0
}

verb=${1:-}; [ $# = 0 ] || shift
case "$verb:$#:${2:-}" in
  prepare:0: | prepare:2:*) prepare "$@" ;;
  pose:1:) pose "$@" ;;
  look:1:) look "$@" ;;
  show:1: | show:3:--keyboard | show:4:--type) show "$@" ;;
  picture:2:*) picture "$@" ;;
  done:0:) finish ;;
  *) sed -n '4,9p' "$0" | sed 's/^# *//' >&2; die "usage: scripts/ios-capture.sh prepare|pose|look|show|picture|done" ;;
esac
