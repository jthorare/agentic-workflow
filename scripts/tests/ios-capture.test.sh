#!/usr/bin/env bash
# scripts/ios-capture.sh against stub Mac tools: what each verb calls, the display it shoots per pose, and which failures are the app's (exit 2).
# No Xcode, no simulator, no real dotnet. Run: bash scripts/tests/ios-capture.test.sh
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
# shellcheck source=scripts/tests/mac-stubs.sh
. "$ROOT/scripts/tests/mac-stubs.sh"
. "$ROOT/scripts/mac/common.sh"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
mac_stubs "$T/mac"; F=$MAC/fake

R="$T/re po"; P=$IOS_PROJECT_DEFAULT; export AW_IOS_CAPTURE_DIR="$T/run"
mkdir -p "$R/scripts" "$R/$(dirname "$P")" "$AW_IOS_CAPTURE_DIR" "$R/artifacts/ios-hinge/Build/Products"
cp "$ROOT/scripts/ios-sim.sh" "$ROOT/scripts/ios-capture.sh" "$R/scripts/"; cp -R "$ROOT/scripts/mac" "$R/scripts/"
mkdir -p "$R/config"; cp -R "$ROOT/config/lib" "$R/config/"; unset AW_STATE_DIR; export AW_IOS_SIM_LOCK_HELD=1   # as ios-run calls it
echo '{"sdk":{"version":"10.0.403"}}' >"$R/global.json"; echo '<Project/>' >"$R/$P"; : >"$R/artifacts/ios-hinge/Build/Products/H.xctestrun"
# the driver: records its arguments, and fails the verb named in $F/driver-fails
cat >"$R/scripts/aw-ui-driver.sh" <<S
#!/bin/bash
echo "\$* dir=\${AW_UI_DRIVER_DIR:-}" >>"$MAC/calls/driver"
[ ! -f "$F/publish-fails" ] || { echo "aw-ui-driver.sh: publishing aw-ui-driver failed" >&2; exit 1; }
case " \$* " in *" \$(cat "$F/driver-fails" 2>/dev/null || echo none) "*) echo "AW-UIDRIVER-004 no" >&2; exit 2 ;; *" tree "*) echo '{"id":"0"}' ;; esac
S
chmod +x "$R/scripts/aw-ui-driver.sh"
# the folding test: answers each pose until its folder is gone
mac_stub xcodebuild <<'S'
case " $* " in
  *" -version "*) echo "Xcode $(cat "$F/xcode")" ;;
  *" build-for-testing "*) exit "$(cat "$F/hinge.exit" 2>/dev/null || echo 0)" ;;
  *" test-without-building "*) [ ! -f "$F/no-fold" ] || { [ "$(cat "$F/no-fold")" != once ] || rm "$F/no-fold"; echo "error: no hinge"; exit 65; }
    H=$TEST_RUNNER_AW_HINGE_DIR; while [ -d "$H" ]; do cp "$H/pose" "$H/posed" 2>/dev/null; sleep 0.1; done ;;
esac
exit 0
S
mac_stub md5 <<'S'
for last; do :; done; cksum <"$last"
S
mac_stub ps <<'S'
[ ! -f "$F/app-gone" ]
S
sed -i.bak 's/{"name":"iPhone 18",/{"name":"iPhone Duo","udid":"DUO","deviceTypeIdentifier":"x.iPhone-Duo","state":"Shutdown","isAvailable":true},&/' "$F/devices.json"
printf 'Port:\n  UUID: TV\n  Default width: 7680\nPort:\n  UUID: INNER\n  Default width: 2007\nPort:\n  UUID: OUTER\n  Default width: 1398\n' >"$F/displays"
cap() { mac_run "$MAC_BASH" "$R/scripts/ios-capture.sh" "$@"; }

echo "== prepare"
cap; expect "no verb is usage" 1 "usage"
AW_IOS_SIM_LOCK_HELD="" cap prepare; expect "without the simulator lock it opens nothing" 1 "ui-evidence ios-run"; check_not "not even a build" called dotnet "build"
cap prepare; expect "names the simulator last" 0 "iPhone Duo, Xcode 27.0"
check "installs, and opens no window" called xcrun "simctl install DUO"; check_not "no app is opened" called xcrun "simctl launch"; check_not "no simulator window" test -s "$MAC/calls/open"
check "the clock stands still" called xcrun "simctl status_bar DUO override --time 9:41"
calls_reset; cap prepare --device "iPhone 18"; expect "another iPhone is refused" 1 "is no iPhone Duo"
check_not "refused before the app is built" called dotnet "build"
echo 1 >"$F/build.exit"; echo "/x/A.cs(3,4): error CS1002: ; expected" >"$F/build.out"; cap prepare; expect "a failed build says why" 1 "error CS1002"; echo 0 >"$F/build.exit"
echo 1 >"$F/hinge.exit"; cap prepare; expect "a folding test that does not build" 1 "folding test did not build"; rm "$F/hinge.exit"
touch "$F/publish-fails"; cap prepare; expect "a UI driver that does not build" 1 "the UI driver did not build"; rm "$F/publish-fails"
cap prepare

check "the simulator stays open for the next verb" grep -q '"DUO"[^}]*Booted' "$F/devices.json"

echo "== look"
cap look dark-large; expect "takes a look" 0
check "dark" called xcrun "simctl ui DUO appearance dark"; check "the first size over 1.5" called xcrun "simctl ui DUO content_size accessibility-medium"
calls_reset; cap look light; check "light" called xcrun "simctl ui DUO appearance light"; check "the phone's own size" called xcrun "simctl ui DUO content_size large"
cap look sepia; expect "an unknown look" 1 "a look is"

echo "== pose, show and picture"
cap show 6-home; expect "nothing is shown while nothing holds the phone" 1 "nothing holds the phone"
touch "$F/no-fold"; cap pose closed; expect "a phone that does not fold" 1 "the folding test ended 3 times" "no hinge"
cap pose sideways; expect "an unknown pose" 1 "closed or open"
echo once >"$F/no-fold"; cap pose closed; expect "folds, also when the test is killed once" 0; p=$(cat "$AW_IOS_CAPTURE_DIR/hinge.pid")
calls_reset; cap show 6-home; expect "shows a screen" 0
check "with its made-up data and the driver on" grep -qx "SIMCTL_CHILD_AW_PHONE_FIXTURE=6-home" "$MAC/env/xcrun.launch"
check "waits for the screen that was asked for" called driver "wait-for --automation-id 6-home --state visible"
check_not "puts no keyboard up" called driver "focus"
cap picture "$T/a.png" "$T/a.json"; expect "takes its picture" 0
check "the outer screen when closed" called xcrun "screenshot --display=OUTER $T/a.png"
check "saves the tree" grep -q '"id":"0"' "$T/a.json"
calls_reset; cap pose open; cap picture "$T/b.png" "$T/b.json"; check "the inner screen when open" called xcrun "screenshot --display=INNER $T/b.png"
echo open >"$AW_IOS_CAPTURE_DIR/hinge/pose"; calls_reset; cap pose open; expect "the pose it has is answered at once" 0; check_not "without asking the phone again" called xcrun "simctl io DUO enumerate"
check_not "the app keeps running over the fold" called xcrun "simctl launch"
check "one folding test for both poses" test "$(cat "$AW_IOS_CAPTURE_DIR/hinge.pid")" = "$p"
cap show 6c-card --keyboard "Reply to the agent"; expect "puts the keyboard up" 0; check "by the focus" called driver "action --name Reply to the agent --do focus"
cap show 6c-card --type "Reply to the agent" "Go on"; expect "types a draft" 0; check "in the box" called driver "type --name Reply to the agent --value Go on --replace"
cap show 6c-card --type "Reply"; expect "a draft needs its words" 1 "usage"
echo action >"$F/driver-fails"; cap show 6c-card --keyboard Nope; expect "a box the screen hasn't is the frame's failure" 2 "has no text box Nope"
echo wait-for >"$F/driver-fails"; cap show nope; expect "a name no screen has is the frame's failure" 2 "no screen named nope"
echo ready >"$F/driver-fails"; cap show 6-home; expect "a silent app is the frame's failure" 2 "driver did not answer"; rm "$F/driver-fails"
echo 7 >"$F/launch.exit"; cap show 6-home; expect "an app that does not open is the frame's failure" 2 "did not open"; rm "$F/launch.exit"
cap show 6-home
touch "$F/app-gone"; cap picture "$T/c.png" "$T/c.json"; expect "an app that closes is the frame's failure" 2 "closed by itself on 6-home"; rm "$F/app-gone"
echo c.png >"$F/shot-fails"; cap picture "$T/c.png" "$T/c.json"; expect "no picture is the run's failure" 1 "no picture"; rm "$F/shot-fails"

echo "== done"
cap done; expect "lets the phone go" 0
check_not "no folding test is left" kill -0 "$p"; check "the real clock is back" called xcrun "simctl status_bar DUO clear"
check "the simulator it opened is closed" called xcrun "simctl shutdown DUO"; check_not "none is open" grep -q Booted "$F/devices.json"
cap done; expect "a second time too" 0
echo 1 >"$F/hinge.exit"; calls_reset; cap prepare; cap done; check "a prepare that fails after the start is closed by done" called xcrun "simctl shutdown DUO"; rm "$F/hinge.exit"
sed -i.bak 's/"udid":"DUO",\([^}]*\)Shutdown/"udid":"DUO",\1Booted/' "$F/devices.json"
calls_reset; cap prepare; cap done; check_not "a simulator that was open before stays open" called xcrun "simctl shutdown"
finish
