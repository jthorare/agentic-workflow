#!/bin/bash
# scripts/ios-sim.sh: build the phone app and open it in an iPhone simulator on this Mac. One command, nothing to set up here.
#
#   scripts/ios-sim.sh                    check the tools, build (unsigned, Debug), open the app, print what to try
#   scripts/ios-sim.sh --check            only check: print what is missing, each with the command that installs it
#   scripts/ios-sim.sh --install          build and install, open nothing; the last line is "udid<TAB>simulator<TAB>bundle id"
#   scripts/ios-sim.sh --keep             leave the simulator open when the script ends; no other run can open one until you close it
#   scripts/ios-sim.sh --device "NAME"    a simulator by its exact name (default: an iPhone Duo, else the open one, else the newest iPhone Pro)
#   scripts/ios-sim.sh --screen NAME      open on that screen with made-up data (the app reads AW_PHONE_FIXTURE, Debug only)
#   scripts/ios-sim.sh --push KIND        then show the app a made-up notification: needs-you, high-risk, pr-ready or mate
#   --project PATH                        another iOS project, from the repo root
#
# A Mac runs one simulator at a time: a second run waits for the lock ~/.agentic-workflow/locks/ios-sim (AW_IOS_SIM_LOCK_TIMEOUT seconds, 1800).
# The script closes the simulator it opened when it ends, also after a failure or a signal. At a terminal it first waits for Return.
# AW_IOS_SIM_LOCK_HELD=1: the caller (ui-evidence ios-run) holds the lock and closes the simulator.
# It installs nothing itself, signs nothing and needs no Apple account. DEVELOPER_DIR picks another Xcode.
# Exit: 0 open (or ready), 1 something is missing or the build failed, 2 usage, 3 not a Mac, 75 another simulator is in use. macOS /bin/bash is 3.2.
set -uo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
# shellcheck source=scripts/mac/common.sh
. "$ROOT/scripts/mac/common.sh"

usage() { sed -n '4,11p' "$0" | sed 's/^# *//' >&2; echo "usage: scripts/ios-sim.sh [--check | --install] [--keep] [--device NAME] [--screen NAME] [--push KIND] [--project PATH]" >&2; exit 2; }
project=$IOS_PROJECT_DEFAULT check="" install="" keep="" device="" screen="" push=""
while [ $# -gt 0 ]; do
  case "$1" in
    --check) check=1; shift ;;
    --install) install=1; shift ;;
    --keep) keep=1; shift ;;
    --device | --screen | --push | --project)
      [ -n "${2:-}" ] || usage
      case "$1" in --device) device=$2 ;; --screen) screen=$2 ;; --push) push=$2 ;; *) project=$2 ;; esac
      shift 2 ;;
    *) usage ;;
  esac
done
# push_payload KIND: what Sindri's ApplePushRequest sends for it, with made-up ids. The install id is no computer's, so a tap says so.
push_payload() {
  local category title body extra
  case "$1" in
    needs-you) category=SINDRI_NEEDS_YOU title="Fix the login timeout" body="Push the branch?" extra='"target":"crd_sample",' ;;
    high-risk) category=SINDRI_NEEDS_YOU_HIGH_RISK title="Fix the login timeout" body="Delete the old table?" extra='"target":"crd_sample",' ;;
    pr-ready) category=SINDRI_PR_READY title="Fix the login timeout" body="Ready for review" extra='"repo":"demo/app","pr":7,' ;;
    mate) category=SINDRI_MATE_UPDATE title="Fix the login timeout" body="Which branch is the base?" extra='' ;;
    *) return 1 ;;
  esac
  printf '{"aps":{"category":"%s","alert":{"title":"%s","body":"%s"},"sound":"default"},%s"category":"%s","open":"%s"}\n' \
    "$category" "$title" "$body" "$extra" "$category" 00000000000000000000000000000000
}
payload=""
if [ -n "$push" ]; then payload=$(push_payload "$push") || usage; fi
[ "$(uname -s)" = Darwin ] || { echo "This runs on a Mac: the iPhone simulator is part of Xcode." >&2; exit 3; }

if ! missing=$(aw_ios_missing "$ROOT" "$project" sim); then
  echo "Missing on this Mac:"; echo "$missing"; echo "Fix these, then run it again."
  exit 1
fi
echo "Xcode $(aw_xcode_version), .NET SDK and iOS workload: ready."
[ -z "$check" ] || exit 0

pick=$(aw_sim_pick "$device")
if [ -z "$pick" ]; then echo "No simulator is named \"$device\". These are here:"; aw_sim_names | sed 's/^/  /'; exit 1; fi
udid=$(echo "$pick" | cut -f1); name=$(echo "$pick" | cut -f2)

rid=$(aw_sim_rid); log=$ROOT/artifacts/ios-sim.log; mkdir -p "$ROOT/artifacts"   # one log, written anew each time
echo "Building the phone app. The first build takes several minutes."
if ! (cd "$ROOT" && dotnet build "$project" -c Debug "-p:RuntimeIdentifier=$rid") >"$log" 2>&1; then
  echo "The build failed:"; aw_build_errors "$log"; echo "log: $log"
  exit 1
fi
app=$(aw_built_app "$ROOT" "$project" Debug "$rid")
[ -n "$app" ] || { echo "The build passed but made no .app for $rid under artifacts/bin. log: $log"; exit 1; }
bundle=$(aw_plist_value "$app/Info.plist" CFBundleIdentifier)
[ -n "$bundle" ] || { echo "The built app has no bundle id in its Info.plist: $app"; exit 1; }

lock=$(aw_sim_lock); held=""
let_go() {
  trap '' INT TERM HUP   # a second Ctrl-C must not leave the simulator open
  [ -n "$held" ] || return 0
  aw_sim_close; release_lock "$lock"
}
if [ "${AW_IOS_SIM_LOCK_HELD:-}" != 1 ]; then
  # shellcheck source=config/lib/locks.sh
  . "$ROOT/config/lib/locks.sh"
  mkdir -p "$(dirname "$lock")"
  trap let_go EXIT; trap 'exit 130' INT; trap 'exit 143' TERM; trap 'exit 129' HUP
  acquire_lock "$lock" "${AW_IOS_SIM_LOCK_TIMEOUT:-1800}" || { echo "Another run still has the simulator (process $(cat "$lock/pid" 2>/dev/null), lock $lock). Try again later."; exit 75; }
  held=1
fi
[ -n "$install" ] || echo "Opening it on $name."
aw_sim_boot "$udid" "$name" || exit $?
dev=$(xcode-select -p)
[ -n "$install" ] || for sim in "$dev/Applications/Simulator.app" "$dev/../Applications/DeviceHub.app"; do   # the window moved in later Xcodes
  if [ -d "$sim" ]; then open "$sim"; break; fi
done
xcrun simctl install "$udid" "$app" || { echo "The simulator refused the app: $app"; exit 1; }
keep_open() { [ -z "$keep" ] || rm -f "$lock.booted"; }   # let_go closes what this file names
if [ -n "$install" ]; then keep_open; printf '%s\t%s\t%s\n' "$udid" "$name" "$bundle"; exit 0; fi
if [ -n "$screen" ]; then export SIMCTL_CHILD_AW_PHONE_FIXTURE="$screen"; fi
xcrun simctl launch --terminate-running-process "$udid" "$bundle" >/dev/null || { echo "The app did not open. Crash reports: ~/Library/Logs/DiagnosticReports"; exit 1; }

if [ -n "$payload" ]; then
  printf '%s\n' "$payload" | xcrun simctl push "$udid" "$bundle" - || { echo "iOS refused the notification. In the app open Computers > Notifications, turn on a computer and tap Allow. Then run this again."; exit 1; }
  echo "Sent a made-up $push notification."
fi

cat <<'LIST'
Open. Try this:
 1. Touch ID: in Device Hub's menu turn on Device > Touch ID > Enrolled, open the app, then choose Authorized with Touch ID.
 2. Add a computer: host 127.0.0.1, your user name, port 22. First turn on System Settings > General > Sharing > Remote Login.
 3. Check the fingerprint it shows against: ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub
 4. The password is asked once. iOS must not offer to save it.
 5. Type in each field: the keyboard never covers the field or the button.
 6. Open the app switcher: the app's card must not show your data.
 7. Leave the app, come back: it says it is connecting and never shows old data as live.
 8. Quit Sindri on the computer: the phone gives the reason and a Retry.
 9. Open and close the phone in Device Hub with the app running: the layout follows and nothing is lost.
Run it again after a change; the app keeps its data. Delete the app in the simulator to start over.
LIST
if [ -n "$keep" ]; then
  keep_open; echo "It stays open. To close it: xcrun simctl shutdown $udid"
elif [ -n "$held" ] && [ -s "$lock.booted" ]; then
  if [ -t 0 ]; then echo "Press Return here to close the simulator. No other run can open one before that."; read -r _
  else echo "Closing $name: no terminal to wait at. --keep leaves it open."; fi
fi
