#!/bin/bash
# scripts/ios-release-agent.sh: run scripts/ios-release.sh every hour on the owner's Mac, as a launchd agent of their login.
#
#   scripts/ios-release-agent.sh install [--interval SECONDS]   default 3600, at least 300
#   scripts/ios-release-agent.sh status                         loaded?, the last outcome, the last build
#   scripts/ios-release-agent.sh uninstall                      stop it and remove it; the key, config and state stay
#
# launchd, not cron: an agent runs in the login session, so xcodebuild reaches the keychain, and a run missed in sleep starts on
# wake. What it runs is a small stub that always runs main's copy of the release (scripts/ios-release-stub.sh).
# Exit: 0 ok, 1 no, 2 usage, 3 not a Mac. macOS /bin/bash is 3.2.
set -uo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
# shellcheck source=scripts/mac/common.sh
. "$HERE/mac/common.sh"
LABEL=dev.agentic-workflow.ios-release
HOME_DIR=${AW_IOS_RELEASE_HOME:-$HOME/.aw-ios-release}
PLIST=$HOME/Library/LaunchAgents/$LABEL.plist
DOMAIN=gui/$(id -u)
usage() { sed -n '4,6p' "$0" | sed 's/^# *//' >&2; exit 2; }
die() { echo "error: $1" >&2; exit 1; }
cmd=${1:-}; [ $# -eq 0 ] || shift
interval=3600
if [ "${1:-}" = --interval ] && [ "$cmd" = install ]; then interval=${2:-}; [ $# -ge 2 ] && shift 2; fi
[ $# -eq 0 ] || usage
case "$cmd" in install | status | uninstall) ;; *) usage ;; esac
[ "$(uname -s)" = Darwin ] || { echo "This runs on the owner's Mac." >&2; exit 3; }
loaded() { launchctl print "$DOMAIN/$LABEL" >/dev/null 2>&1; }

if [ "$cmd" = status ]; then
  if loaded; then echo "agent: loaded"; else echo "agent: not loaded"; fi
  echo "last outcome: $(cat "$HOME_DIR/state/outcome" 2>/dev/null || echo none)"
  echo "last build: $(cat "$HOME_DIR/state/last-build-number" 2>/dev/null || echo none) from $(cat "$HOME_DIR/state/last-published-sha" 2>/dev/null || echo "no commit")"
  [ ! -f "$HOME_DIR/state/failures" ] || echo "failures in a row: $(cut -d' ' -f2 "$HOME_DIR/state/failures")"
  echo "log: $HOME_DIR/logs/agent.log"
  exit 0
fi
if [ "$cmd" = uninstall ]; then
  launchctl bootout "$DOMAIN/$LABEL" >/dev/null 2>&1; rm -f "$PLIST" "$HOME_DIR/bin/ios-release.sh"
  if loaded; then die "launchd still has it: launchctl bootout $DOMAIN/$LABEL"; fi
  echo "removed the hourly release. $HOME_DIR still holds your key, config and state: delete it by hand when you are done with them."
  exit 0
fi

case "$interval" in "" | *[!0-9]*) usage ;; esac
[ "$interval" -ge 300 ] || { echo "error: --interval is at least 300 seconds" >&2; exit 2; }
for f in "$HOME_DIR/release.conf" "$HOME_DIR/AuthKey.p8"; do
  [ -s "$f" ] || die "$f is missing (docs/ios/testflight.md)"
  aw_private "$f" || die "others can read $f: chmod 600 $f"
done
aw_private "$HOME_DIR" || die "others can read $HOME_DIR: chmod 700 $HOME_DIR"
# the box runs pull requests' apps in the simulator, outside its sandbox: in this macOS user they could read the key
if [ -e "$HOME/Library/LaunchAgents/dev.agentic-workflow.macbox.plist" ]; then
  [ "$(aw_conf "$HOME_DIR/release.conf" LET_PR_APPS_READ_MY_RELEASE_KEY 0)" = 1 ] \
    || die "the Mac box runs as this macOS user, and a pull request's app could read the signing key. Uninstall the box here and run it as another user (docs/ios/mac-box.md), or set LET_PR_APPS_READ_MY_RELEASE_KEY=1 in $HOME_DIR/release.conf"
  echo "WARNING: LET_PR_APPS_READ_MY_RELEASE_KEY=1: a pull request's app in the Mac box can read the signing key"
fi
# launchd starts an agent with a bare PATH: give it the folders the tools are in now
path=""
for t in git gh node dotnet python3 xcodebuild; do
  d=$(command -v "$t") || die "$t is not on PATH"
  d=$(dirname "$d"); case ":$path:" in *":$d:"*) ;; *) path=${path:+$path:}$d ;; esac
done
(umask 077; mkdir -p "$HOME_DIR/bin" "$HOME_DIR/logs"); mkdir -p "$(dirname "$PLIST")"
cp "$HERE/ios-release-stub.sh" "$HOME_DIR/bin/ios-release.sh" && chmod 700 "$HOME_DIR/bin/ios-release.sh" || die "could not write $HOME_DIR/bin"
launchctl bootout "$DOMAIN/$LABEL" >/dev/null 2>&1
cat >"$PLIST" <<XML
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>Label</key><string>$LABEL</string>
  <key>ProgramArguments</key><array><string>/bin/bash</string><string>$(echo "$HOME_DIR/bin/ios-release.sh" | aw_xml)</string></array>
  <key>EnvironmentVariables</key><dict>
    <key>PATH</key><string>$(echo "$path:/usr/bin:/bin:/usr/sbin:/sbin" | aw_xml)</string>
    <key>AW_IOS_RELEASE_HOME</key><string>$(echo "$HOME_DIR" | aw_xml)</string>
  </dict>
  <key>StartInterval</key><integer>$interval</integer>
  <key>RunAtLoad</key><false/>
  <key>ProcessType</key><string>Background</string>
  <key>StandardOutPath</key><string>$(echo "$HOME_DIR/logs/agent.log" | aw_xml)</string>
  <key>StandardErrorPath</key><string>$(echo "$HOME_DIR/logs/agent.log" | aw_xml)</string>
</dict></plist>
XML
launchctl bootstrap "$DOMAIN" "$PLIST" || { rm -f "$PLIST"; die "launchd did not take the agent"; }
echo "installed: every $interval s. Log: $HOME_DIR/logs/agent.log"
echo "Run it now: launchctl kickstart $DOMAIN/$LABEL"
