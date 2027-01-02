#!/usr/bin/env bash
# scripts/ios-sim.sh against stub Mac tools: what it says is missing (each with its fix), the simulator it picks, the build
# and launch commands, and what a failed build prints. No Xcode, no simulator, no real dotnet.
# Run: bash scripts/tests/ios-sim.test.sh   (MAC_TEST_BASH=<bash 3.2> runs the script under that bash)
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
# shellcheck source=scripts/tests/mac-stubs.sh
. "$ROOT/scripts/tests/mac-stubs.sh"
. "$ROOT/scripts/mac/common.sh"   # the project's path has one home
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
mac_stubs "$T/mac"
F=$MAC/fake

# a repo with the scripts and a phone project
R="$T/re po"; P=$IOS_PROJECT_DEFAULT
mkdir -p "$R/scripts" "$R/$(dirname "$P")"; cp "$ROOT/scripts/ios-sim.sh" "$R/scripts/" 2>/dev/null; cp -R "$ROOT/scripts/mac" "$R/scripts/"
mkdir -p "$R/config"; cp -R "$ROOT/config/lib" "$R/config/"; unset AW_STATE_DIR AW_IOS_SIM_LOCK_HELD AW_IOS_SIM_LOCK_TIMEOUT
echo '{"sdk":{"version":"10.0.403"}}' >"$R/global.json"; echo '<Project/>' >"$R/$P"
set_state() { sed 's/\("udid":"'"$1"'"[^}]*"state":"\)[^"]*/\1'"$2/" "$F/devices.json" >"$T/d.json" && cp "$T/d.json" "$F/devices.json"; }
pick() { mac_run "$MAC_BASH" -c '. "$1"; aw_sim_pick ""' _ "$R/scripts/mac/common.sh"; }
sim() { mac_run "$MAC_BASH" "$R/scripts/ios-sim.sh" "$@"; }

echo "== what is missing"
echo Linux >"$F/os"; sim; expect "not on a Mac: says so, exit 3" 3 "runs on a Mac"; echo Darwin >"$F/os"
sim --check; expect "--check with everything there" 0 "Xcode 27.0" "ready"
check_not "--check builds nothing" grep -q "^build " "$MAC/calls/dotnet"
touch "$F/no-xcode"; sim --check; expect "no Xcode" 1 "Xcode" "xcode-select"; rm "$F/no-xcode"
touch "$F/first-launch"; sim --check; expect "Xcode never opened" 1 "sudo xcodebuild -runFirstLaunch"; rm "$F/first-launch"
: >"$F/dotnet-version"; sim --check; expect "the pinned .NET SDK is missing" 1 "10.0.403" "dotnet-install.sh"; echo 10.0.403 >"$F/dotnet-version"
cp "$F/workloads" "$T/w"; : >"$F/workloads"; sim --check; expect "no iOS workload" 1 "dotnet workload install ios --version 10.0.403"; cp "$T/w" "$F/workloads"
echo 27.1 >"$F/xcode"; sim --check; expect "another Xcode than the workload wants" 1 "needs Xcode 27.0" "this is 27.1" "workload install ios --version 10.0.403" "DEVELOPER_DIR"; echo 27.0.1 >"$F/xcode"
echo 27.3.1 >"$F/xcode"
sim --check; expect "Xcode 27.3 needs a newer workload set with the pinned SDK" 1 "needs Xcode 27.0" "workload install ios --version 10.0.405.2"
: >"$F/workloads"; sim --check; expect "first install on Xcode 27.3" 1 "workload install ios --version 10.0.405.2"
cp "$T/w" "$F/workloads"; echo 27.0.1 >"$F/xcode"
sim --check; expect "a patch release of the same Xcode is fine" 0 "ready"
touch "$F/no-runtime"; sim --check; expect "no iOS simulator" 1 "xcodebuild -downloadPlatform iOS"; rm "$F/no-runtime"
touch "$F/first-launch"; : >"$F/workloads"; sim --check; expect "every missing thing in one go" 1 "runFirstLaunch" "workload install ios"
rm "$F/first-launch"; cp "$T/w" "$F/workloads"
mv "$R/$P" "$T/p"; sim --check; expect "a checkout without the phone app" 1 "has no phone app"; mv "$T/p" "$R/$P"
sim --nope; expect "an unknown flag is usage" 2 "usage"

echo "== build and launch"
calls_reset; sim; expect "builds, installs, opens, prints the checklist" 0 "Try this" "Touch ID" "Open and close the phone"
check "unsigned Debug build for the simulator" called dotnet "-c Debug -p:RuntimeIdentifier=iossimulator-arm64"
check "boots the newest plain Pro, not the iPad, the Max or the older one" called xcrun "simctl bootstatus NEW-PRO -b"
check "installs the app that was built" called xcrun "simctl install NEW-PRO $R/artifacts/bin/$(basename "$P" .csproj)/debug_iossimulator-arm64/Phone.app"
check "launches the bundle id read from the built app" called xcrun "simctl launch --terminate-running-process NEW-PRO com.example.fixture"
check_not "no signing anywhere" grep -rqiE "codesign|authenticationKey" "$MAC/calls"
set_state NEW-PAD Booted; pick; expect "an open iPad is not taken" 0 "NEW-PRO"; set_state NEW-PAD Shutdown
set_state OLD-PRO Booted
calls_reset; sim; check "an iPhone that is already open wins" called xcrun "simctl install OLD-PRO"
cp "$F/devices.json" "$T/no-duo.json"
sed -i.bak 's/{"name":"iPhone 18",/{"name":"iPhone Duo","udid":"DUO","state":"Shutdown","isAvailable":true},&/' "$F/devices.json"
pick; expect "an iPhone Duo comes before an open iPhone" 0 "DUO"; cp "$T/no-duo.json" "$F/devices.json"; set_state OLD-PRO Shutdown
calls_reset; sim --device "iPhone 18"; check "--device by exact name" called xcrun "simctl install NEW-PLAIN"
sim --device "iPhone 3"; expect "an unknown device lists the known ones" 1 "iPhone 18 Pro Max"
calls_reset; sim --screen "home"; expect "--screen passes the fixture screen" 0; check "as SIMCTL_CHILD_AW_PHONE_FIXTURE" grep -qx "SIMCTL_CHILD_AW_PHONE_FIXTURE=home" "$MAC/env/xcrun"
for kind in needs-you high-risk pr-ready mate; do calls_reset; sim --push "$kind"; expect "--push $kind" 0 "made-up $kind"; check "sends it to the app" called xcrun "simctl push NEW-PRO com.example.fixture -"; done
calls_reset; sim --push nope; expect "an unknown kind of notification is usage, before any build" 2 "usage"; check "and builds nothing" test ! -e "$MAC/calls/dotnet"
echo x86_64 >"$F/arch"; calls_reset; sim; check "an Intel Mac builds x64" called dotnet "iossimulator-x64"; echo arm64 >"$F/arch"

calls_reset; sim --install; expect "--install prints what it installed and where" 0 "NEW-PRO	iPhone 18 Pro	com.example.fixture"
check_not "--install opens no app" called xcrun "simctl launch"; check_not "nor the simulator's window" test -s "$MAC/calls/open"

echo "== a failed build"
echo 1 >"$F/build.exit"; echo "/x/A.cs(3,4): error CS1002: ; expected [/x/p.csproj]" >"$F/build.out"
calls_reset; sim; expect "names the error and the log" 1 "error CS1002" "log:"
check_not "and installs nothing" called xcrun "simctl install"
echo 0 >"$F/build.exit"; echo 7 >"$F/launch.exit"; sim; expect "an app that does not launch" 1 "did not open"
echo "== where things land"
mkdir "$T/tmp"; export TMPDIR="$T/tmp"; echo 1 >"$F/build.exit"; rm "$F/launch.exit"; sim; sim; expect "a failed build names its log" 1 "artifacts/ios-sim.log"
check "one log, however often it fails" test "$(find "$R/artifacts" -name 'ios-sim*.log' | wc -l)" -eq 1; check "none in the temp folder" test -z "$(ls -A "$T/tmp")"
echo 0 >"$F/build.exit"; touch "$F/own-bin"; find "$R/artifacts" -name Phone.app -prune -exec mv {} "$T/gone.app" \;; sim; expect "a project with its own bin folder works too" 0 "Open. Try this"
finish
