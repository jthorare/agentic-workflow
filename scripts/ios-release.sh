#!/bin/bash
# scripts/ios-release.sh: publish the newest commit of main to TestFlight from the owner's Mac.
#
#   scripts/ios-release.sh --dry-run     show every step up to the upload, build the app and run the phone tests, with no key, no Apple, no state
#   scripts/ios-release.sh               publish, if there is something to publish
#   scripts/ios-release.sh --force       again: this commit was published, gave up, or changes nothing the app ships
#   scripts/ios-release.sh --build N     use N as the build number; it must be above the last one
#
# Neither flag skips the phone tests. One run:
#   1. lock; fetch main into its own clone
#   2. take the newest commit of main. It asks no GitHub check, tag or comment. Never the last published commit again.
#   3. stop when nothing the phone app ships changed, or when this commit failed MAX_FAILURES times
#   4. the build number: App Store Connect's highest plus 1, and always above the last one used here
#   5. build unsigned from a fresh copy of the commit, with an environment that holds no id and no key; then run the phone tests
#      of that copy the same way. A failed build, a failed test, no test at all or a full disk: nothing is uploaded.
#   6. put the app in an .xcarchive; xcodebuild signs and uploads it. Only xcodebuild gets the key. An app with rights
#      (entitlements, only those in RIGHTS) is signed with them here first, and a local export of it is read before the upload
#   7. write down the commit. The build number was written down before the upload, so a number is never used twice
# Reads $AW_IOS_RELEASE_HOME (default ~/.aw-ios-release, mode 700): release.conf and AuthKey.p8, mode 600 each. Setup:
# docs/ios/testflight.md. Exit: 0 published or nothing to do (it says which), 1 failed, 2 usage, 3 not a Mac. bash 3.2.
set -uo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
# shellcheck source=scripts/mac/common.sh
. "$HERE/mac/common.sh"
# no git call here reads your git config: a job of the Mac box can write it, and it can send a fetch somewhere else
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1 GIT_ATTR_NOSYSTEM=1
HOME_DIR=${AW_IOS_RELEASE_HOME:-$HOME/.aw-ios-release}
# every right (entitlement) a released app and its widget may hold; @BUNDLE_ID@ is release.conf's. The project's templates must name
# exactly these, or nothing
RIGHTS='{"aps-environment": "production", "com.apple.security.application-groups": ["group.@BUNDLE_ID@"]}'
WIDGET_RIGHTS='{"com.apple.security.application-groups": ["group.@BUNDLE_ID@"]}'
WIDGET=PlugIns/SindriWidget.appex WIDGET_TEMPLATE=../Aw.Sindri.Ui.iOS.Widget/SindriWidget.entitlements.template   # from the project's folder
CONF=$HOME_DIR/release.conf KEY=$HOME_DIR/AuthKey.p8 CLONE=$HOME_DIR/repo.git SRC=$HOME_DIR/src STATE=$HOME_DIR/state LOCK=$HOME_DIR/lock
dry="" force="" build=""
usage() { sed -n '4,7p' "$0" | sed 's/^# *//' >&2; echo "usage: scripts/ios-release.sh [--dry-run | [--force] [--build N]]" >&2; exit 2; }
while [ $# -gt 0 ]; do
  case "$1" in
    --dry-run) dry=1; shift ;;
    --force) force=1; shift ;;
    --build) build=${2:-}; case "$build" in "" | *[!0-9]*) usage ;; esac; [ ${#build} -le 15 ] || usage; shift 2 ;;
    *) usage ;;
  esac
done
[ "$(uname -s)" = Darwin ] || { echo "This runs on the owner's Mac." >&2; exit 3; }

put() { echo "$2" >"$STATE/$1.new" && mv -f "$STATE/$1.new" "$STATE/$1"; }
get() { cat "$STATE/$1" 2>/dev/null; }
# say TEXT: the outcome, for status
say() { echo "$1"; [ -n "$dry" ] || put outcome "$(date '+%Y-%m-%d %H:%M') $1"; }
sha=""
# failed TEXT: count the run, and the commit (before one is chosen, the setup). failed-runs counts failed runs in a row, whatever
# the commit, and notifies once, at MAX_FAILURES: a main that moves every hour and stays broken is noticed too. The count per
# commit is what gives a commit up. nocount: the fault is this Mac's, so the commit is not blamed.
nocount=""
failed() {
  local key=${sha:-setup} n=0 k c runs
  echo "error: $1"; [ -z "$dry" ] || exit 1
  if [ -d "$STATE" ]; then
    runs=$(get failed-runs); runs=$((${runs:-0} + 1)); put failed-runs "$runs"
    put reason "$1"; put outcome "$(date '+%Y-%m-%d %H:%M') failed: $1"
    [ "$runs" != "${max:-3}" ] || aw_notify "Phone app release" "Failed $runs times in a row: $1"
    if [ -z "$nocount" ]; then
      read -r k c <<<"$(get failures)"; [ "${k:-}" != "$key" ] || n=$c
      n=$((n + 1)); put failures "$key $n"
      if [ "$n" = "${max:-3}" ]; then echo "That is $n times${sha:+ for $sha; it waits for a new commit, or --force}."; fi
    fi
  fi
  exit 1
}
# quiet: a real run that found nothing to do ends a row of failures
quiet() { [ -n "$dry" ] || rm -f "$STATE/failed-runs"; }

# rights_check RIGHTS PLIST [APP_ID TEAM_ID]: fails and says what differs from RIGHTS. With the ids it reads an exported app: Apple
# puts them in every store build, so they must be there and be this app's
rights_check() {
  python3 -I - "$@" <<'PY'
import json, plistlib, re, sys
want = json.loads(sys.argv[1])
try:
    with open(sys.argv[2], "rb") as f:
        got = dict(plistlib.load(f))
except Exception:
    sys.exit("could not be read")
if len(sys.argv) > 3:
    want.update({"application-identifier": sys.argv[3], "com.apple.developer.team-identifier": sys.argv[4]})
    got.pop("beta-reports-active", None)
    if got.get("get-task-allow") is False:
        del got["get-task-allow"]
names = lambda keys: ", ".join(sorted(re.sub(r"[^A-Za-z0-9_.-]", "?", str(k))[:80] for k in keys))
missing = [k for k in want if k not in got]
other = [k for k in got if got[k] != want.get(k)]
if missing or other:
    sys.exit("; ".join(t % names(k) for t, k in (("missing: %s", missing), ("not on the list: %s", other)) if k))
PY
}

# ---- settings ----
umask 077; mkdir -p "$HOME_DIR"; [ -n "$dry" ] || mkdir -p "$STATE"
# by its real path from here on: a sandbox profile compares those
HOME_DIR=$(aw_key_folder) || { echo "error: AW_IOS_RELEASE_HOME is no folder a sandbox profile can name"; exit 1; }
CONF=$HOME_DIR/release.conf KEY=$HOME_DIR/AuthKey.p8 CLONE=$HOME_DIR/repo.git SRC=$HOME_DIR/src STATE=$HOME_DIR/state LOCK=$HOME_DIR/lock
NUGET=$HOME_DIR/nuget PROFILE=$HOME_DIR/build.sb RESTORE_PROFILE=$HOME_DIR/restore.sb
gaps=""
aw_private "$HOME_DIR" || failed "others can read $HOME_DIR: chmod 700 $HOME_DIR"
for f in "$CONF" "$KEY"; do
  if [ ! -s "$f" ]; then gaps="$gaps $f is missing (docs/ios/testflight.md)."; elif ! aw_private "$f"; then failed "others can read $f: chmod 600 $f"; fi
done
# Apple's export compliance question is the owner's to answer. No default, and only release.conf counts: it is outside the repo.
encryption=$(aw_conf "$CONF" ITSAppUsesNonExemptEncryption)
case "$encryption" in
  true | false | ask) ;;   # ask: the app says nothing, and App Store Connect asks the owner about each build
  "") gaps="$gaps ITSAppUsesNonExemptEncryption is not set in $CONF: answer Apple's encryption question first (docs/ios/testflight.md)." ;;
  *) failed "ITSAppUsesNonExemptEncryption in $CONF must be true, false or ask" ;;
esac
[ -z "$gaps" ] || [ -n "$dry" ] || failed "${gaps# }"
setting() { # setting KEY PATTERN DEFAULT FILL: the value, checked; FILL stands in for a missing one in a dry run
  local v; v=$(aw_conf "$CONF" "$1" "$3")
  if [ -z "$v" ] && [ -n "$dry" ]; then v=$4; fi
  [[ $v =~ ^$2$ ]] || { echo "$1 in $CONF is missing or not valid"; return 1; }
  echo "$v"
}
team=$(setting APPLE_TEAM_ID '[A-Za-z0-9]+' "" dryrun) || failed "$team"
key_id=$(setting ASC_KEY_ID '[A-Za-z0-9]+' "" dryrun) || failed "$key_id"
issuer=$(setting ASC_ISSUER_ID '[A-Za-z0-9-]+' "" dryrun) || failed "$issuer"
bundle=$(setting BUNDLE_ID '[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*' "" com.example.phone) || failed "$bundle"
repo=$(setting REPO '[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+' jthorare/agentic-workflow "") || failed "$repo"
m=$(setting MAX_FAILURES '[1-9][0-9]?' 3 "") || failed "$m"; max=$m   # failed() compares with max, so it never holds the error
internal=$(setting INTERNAL_ONLY '[01]' 1 "") || failed "$internal"
min_free=$(setting MIN_FREE_GB '[1-9][0-9]{0,3}' 8 "") || failed "$min_free"
project=$(aw_conf "$CONF" IOS_PROJECT "$IOS_PROJECT_DEFAULT")
PHONE_TESTS=tests/Aw.Sindri.Ui.Phone.Tests/Aw.Sindri.Ui.Phone.Tests.csproj
dev=$(aw_conf "$CONF" DEVELOPER_DIR); [ -z "$dev" ] || export DEVELOPER_DIR="$dev"

# shellcheck disable=SC2154  # aw_lock sets it
aw_lock "$LOCK" || { echo "another release is running (pid $aw_lock_pid): nothing to do"; exit 0; }
raw=""
# drop_src: remove the copy of the code and what was built from it, gigabytes of it; the logs stay. Only ever the folder
# src inside the signing folder: the build could have put a link there.
drop_src() { [ -L "$SRC" ] || [ "$(aw_real "$SRC")" != "$HOME_DIR/src" ] || { cd / && rm -rf "$HOME_DIR/src"; }; }
tidy() { [ -z "$raw" ] || rm -f "$raw"; rm -f "${options:-}"; drop_src; rm -rf "$LOCK"; }
trap tidy EXIT; trap 'aw_end_child; exit 143' TERM INT

# ---- 1. main ----
[ -d "$CLONE" ] || git_ clone -q --bare "https://github.com/$repo.git" "$CLONE" 2>/dev/null || failed "could not fetch $repo"
git_ -C "$CLONE" fetch -q origin "+refs/heads/main:refs/heads/main" 2>/dev/null || failed "could not fetch $repo"
last=$(get last-published-sha); last_build=$(get last-build-number); last_build=${last_build:-0}
case "$last_build" in *[!0-9]*) failed "$STATE/last-build-number is not a number: write the last build number of App Store Connect in it" ;; esac
if [ -n "$last" ] && ! git_ -C "$CLONE" merge-base --is-ancestor "$last" refs/heads/main 2>/dev/null; then
  failed "the last published commit $last is not in main any more; if main was rewritten on purpose, delete $STATE/last-published-sha"
fi

# ---- 2. the newest commit of main ----
# No GitHub check, tag or comment is asked: the build and the phone tests here decide.
sha=$(git_ -C "$CLONE" rev-parse refs/heads/main 2>/dev/null) || failed "$repo has no main"
short=${sha:0:7}
if [ "$sha" = "$last" ]; then
  say "$last is already build $last_build: nothing to do"; [ -n "$dry$force" ] || { quiet; exit 0; }
fi

# an upload of this commit left and its end was never written down: a second one could put the same app up twice
if [ -z "$dry$force" ] && [ "$(get uploading-sha)" = "$sha" ] && [ "$sha" != "$last" ]; then
  failed "$sha may already be in TestFlight: its upload started and did not finish. Look in App Store Connect; --force uploads it again"
fi

# ---- 3. worth a build? ----
read -r k n <<<"$(get failures)"
if [ -z "$dry$force" ] && [ "${k:-}" = "$sha" ] && [ "${n:-0}" -ge "$max" ]; then
  say "gave up on $sha after $n tries ($(get reason)): waits for a new commit, or --force"; exit 0
fi
if [ -n "$last" ] && [ "$last" != "$sha" ] && [ -z "$force" ]; then
  paths=$(aw_conf "$CONF" APP_PATHS | tr ' ' '\n')
  # no list (a build variable in a reference) means no skip
  [ -n "$paths" ] || paths=$(node "$HERE/ios-ship-paths.mjs" "$CLONE" "$sha" "$project" 2>/dev/null) || paths=""
  if [ -n "$paths" ]; then
    specs=(); while IFS= read -r p; do [ -z "$p" ] || specs+=(":(top,literal)$p"); done <<<"$paths"
    if git_ -C "$CLONE" diff --quiet "$last" "$sha" -- "${specs[@]}"; then
      say "nothing the phone app ships changed between ${last:0:7} and $short: no new build"; [ -n "$dry" ] || { quiet; exit 0; }
    fi
  fi
fi

# ---- 4. build number ----
logs=$HOME_DIR/logs/$(date +%Y%m%d-%H%M%S)-$short; mkdir -p "$logs"
find "$HOME_DIR/logs" -mindepth 1 -maxdepth 1 -type d | sort -r | tail -n +11 | while IFS= read -r d; do rm -rf "$d"; done
if [ -n "$build" ]; then
  [ "$build" -gt "$last_build" ] || { echo "error: --build $build is not above the last build number $last_build" >&2; exit 2; }
elif [ -n "$dry" ]; then build=$((last_build + 1))
else
  build=$(AW_ASC_KEY_FILE="$KEY" AW_ASC_KEY_ID="$key_id" AW_ASC_ISSUER_ID="$issuer" AW_ASC_BUNDLE_ID="$bundle" node "$HERE/ios-asc.mjs" next-build-number 2>"$logs/asc.log") \
    || failed "no build number: $(sed 's/^error: //' "$logs/asc.log" | head -n 1)"
  # Apple lists an upload only after it has processed it
  [ "$build" -gt "$last_build" ] || build=$((last_build + 1))
fi
echo "publishing $sha as build $build. Logs: $logs"

# ---- 5. build, unsigned ----
rm -rf "$SRC"
# the app and the phone tests are several GB. Checked after the old copy went
read -r free disk <<<"$(df -Pk "$HOME_DIR" | awk 'NR == 2 { free = int($4 / 1048576); $1 = $2 = $3 = $4 = $5 = ""; sub(/^ +/, ""); print free, $0 }')"
[ "${free:-0}" -ge "$min_free" ] || { nocount=1; failed "only ${free:-0} GB free on ${disk:-the disk of $HOME_DIR}, and a release needs $min_free (MIN_FREE_GB): nothing is built or uploaded"; }
mkdir -p "$SRC"
m=$(aw_unpack "$CLONE" "$sha" "$SRC") || failed "could not write the files of $sha to $SRC: $m"
# The build runs main's code and its packages, third parties' included. It gets no key: a profile denies it the signing folder
# but for the copy of the code and a package cache of its own, and what the Mac box's jobs are kept from too (aw_sb_common): the
# keychain and the account's other logins. Signing runs outside the profile. The package restore has a profile of its own: the
# same, but for the one service .NET needs to open a TLS connection.
# write_build_profile FILE [restore]
write_build_profile() {
  local d h; h=$(aw_real "$HOME")
  {
    echo "(version 1)"; echo "(allow default)"
    aw_sb_common "$h" "${2:-}"
    echo "(deny file-read* file-write* (subpath \"$HOME_DIR\"))"
    echo "(allow file-read-metadata (literal \"$HOME_DIR\"))"
    for d in "$SRC" "$NUGET"; do echo "(allow file-read* file-write* (subpath \"$d\"))"; done
  } >"$1"
}
# under PROFILE COMMAND...
under() {
  local e profile=$1; shift
  e=(env -i "HOME=$HOME" "PATH=$PATH" "TMPDIR=${TMPDIR:-/tmp}" "NUGET_PACKAGES=$NUGET" LANG=en_US.UTF-8 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
    MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0 UseSharedCompilation=false)
  if [ -n "${DEVELOPER_DIR:-}" ]; then e+=("DEVELOPER_DIR=$DEVELOPER_DIR"); fi
  if [ -n "${DOTNET_ROOT:-}" ]; then e+=("DOTNET_ROOT=$DOTNET_ROOT"); fi
  "${e[@]}" sandbox-exec -f "$profile" "$@"
}
clean() { under "$PROFILE" "$@"; }
aw_dotnet() { clean dotnet "$@"; }
# test_outcome DIR: "PASSED SKIPPED FAILED names of the first red ones" from the CTRF reports xUnit wrote. A name is the commit's text.
test_outcome() {
  python3 -I - "$1" <<'PY'
import glob, json, os, re, sys
tests = []
for path in glob.glob(os.path.join(sys.argv[1], "**", "*.ctrf*"), recursive=True):
    try:
        with open(path, encoding="utf-8") as f:
            tests += json.load(f)["results"]["tests"]
    except (OSError, ValueError, KeyError, TypeError):
        pass
count = lambda status: sum(1 for t in tests if t.get("status") == status)
names = sorted({re.sub(r"[^\w.() ,=:-]", "?", str(t.get("name", "?")))[:160] for t in tests if t.get("status") == "failed"})
print(count("passed"), count("skipped"), count("failed"), ", ".join(names[:3]) + (", and %d more" % (len(names) - 3) if len(names) > 3 else ""))
PY
}
mkdir -p "$NUGET"; write_build_profile "$PROFILE"; write_build_profile "$RESTORE_PROFILE" restore; echo "the build must not read this" >"$HOME_DIR/probe"
# the phone tests' profile: the build's, and no writing where the built app is, so a test does not change by accident what gets signed
TEST_PROFILE=$HOME_DIR/test.sb
{ cat "$PROFILE"; for d in "$SRC/artifacts/bin/$(basename "$project" .csproj)" "$SRC/$(dirname "$project")/bin"; do echo "(deny file-write* (subpath \"$d\"))"; done; } >"$TEST_PROFILE"
for p in "$PROFILE" "$RESTORE_PROFILE" "$TEST_PROFILE"; do
  under "$p" /bin/cat "$SRC/global.json" >/dev/null 2>&1 || failed "Seatbelt (sandbox-exec) does not run here: nothing is built"
  ! under "$p" /bin/cat "$HOME_DIR/probe" >/dev/null 2>&1 || failed "Seatbelt does not keep the build from the signing folder: nothing is built"
  aw_sb_keychains_closed under "$p" || failed "Seatbelt does not keep the build from the keychains: nothing is built"
done
missing=$(aw_ios_missing "$SRC" "$project") || failed "this Mac lacks something the build needs: $(echo "$missing" | sed 's/^- //' | tr '\n' ' ')"
cd "$SRC" || failed "no $SRC"
# An unsigned build has no entitlements. The ones the project names for a phone build are compared with RIGHTS, and step 6
# signs with that list, never with the project's file. A file every build would sign with is refused.
[ ! -f "$(dirname "$project")/Entitlements.plist" ] || failed "the phone app has an Entitlements.plist, which every build would sign with: name a file for the phone build instead"
# no answer is not "no rights": a call that failed would ship the app without them
rights=$(aw_dotnet msbuild "$project" -p:Configuration=Release -p:RuntimeIdentifier=ios-arm64 -getProperty:CodesignEntitlements 2>"$logs/entitlements.log") \
  || { printf '%s\n' "$rights" >>"$logs/entitlements.log"; failed "could not read the app's entitlements ($logs/entitlements.log)"; }   # msbuild prints its errors to stdout
rights=$(printf %s "$rights" | tr -d '\r\n')
if [ -n "$rights" ]; then
  file=${rights//\\//}; case "$file" in /*) ;; *) file=$(dirname "$project")/$file ;; esac
  m=$(rights_check "$RIGHTS" "$file" 2>&1) || failed "the phone app's entitlements ($rights) are not the ones this release signs, $m. The list is RIGHTS in scripts/ios-release.sh"
fi
# the widget has a template of its own, and an app without the app's rights can't share a folder with it
widget=""
if [ -e "$(dirname "$project")/$WIDGET_TEMPLATE" ]; then
  widget=1
  [ -n "$rights" ] || failed "the phone app has a widget but names no entitlements, so the two would share nothing"
  m=$(rights_check "$WIDGET_RIGHTS" "$(dirname "$project")/$WIDGET_TEMPLATE" 2>&1) \
    || failed "the widget's entitlements are not the ones this release signs, $m. The list is WIDGET_RIGHTS in scripts/ios-release.sh"
fi
aw_swift_probe under "$PROFILE" || failed "Seatbelt cannot compile Swift App Intents"
echo "building (unsigned)"
# masked COMMAND...: run it with its output in a log, without the ids. They are in the file only until the command ends
masked() {
  local log=$1 rc; shift; raw=$logs/.raw
  aw_limit 5400 "$@" >"$raw" 2>&1; rc=$?
  sed -e "s/$team/***/g" -e "s/$key_id/***/g" -e "s/$issuer/***/g" "$raw" >"$log"; rm -f "$raw"; raw=""
  return $rc
}
masked "$logs/restore.log" under "$RESTORE_PROFILE" dotnet restore "$project" -p:Configuration=Release -p:RuntimeIdentifier=ios-arm64 -p:EnableCodeSigning=false \
  || failed "the packages did not restore: $(aw_build_errors "$logs/restore.log" 3 | tr '\n' ' ')($logs/restore.log)"
# The entitlements stay out of this build: with them it asks for a provisioning profile (MT7139). Step 6 signs with RIGHTS
masked "$logs/build.log" clean dotnet build "$project" --no-restore -c Release -p:RuntimeIdentifier=ios-arm64 -p:EnableCodeSigning=false "-p:ApplicationId=$bundle" "-p:ApplicationVersion=$build" -p:CodesignEntitlements= \
  || failed "the build failed: $(aw_build_errors "$logs/build.log" 3 | tr '\n' ' ')($logs/build.log)"
# The phone tests, from the same copy of the commit: restored under the restore's profile and run under one that is the build's
# and more, so they get no key either. They run before the checks of the app, because they are the commit's code too.
echo "running the phone tests"
[ -f "$SRC/$PHONE_TESTS" ] || failed "$sha has no phone tests ($PHONE_TESTS): not uploaded"
masked "$logs/test-restore.log" under "$RESTORE_PROFILE" dotnet restore "$PHONE_TESTS" \
  || failed "the packages of the phone tests did not restore: $(aw_build_errors "$logs/test-restore.log" 3 | tr '\n' ' ')($logs/test-restore.log)"
results=$SRC/test-results; rm -rf "$results"   # the build could have left a report there
masked "$logs/test.log" under "$TEST_PROFILE" dotnet test --project "$PHONE_TESTS" --no-restore --report-xunit-ctrf --results-directory "$results" \
  --filter-not-trait Lane=heavy --ignore-exit-code 8
rc=$?
read -r passed skipped red names <<<"$(test_outcome "$results")"
[ "${red:-0}" = 0 ] || failed "$red phone test(s) failed: $names ($logs/test.log)"
[ "$rc" != 124 ] || failed "the phone tests were still running after 90 minutes ($logs/test.log)"
if [ "$rc" != 0 ] && [ "${passed:-0}" = 0 ]; then
  failed "the phone tests did not run (exit $rc): $(aw_build_errors "$logs/test.log" 3 | tr '\n' ' ')($logs/test.log)"
fi
[ "$rc" = 0 ] || failed "the phone test run did not finish well (exit $rc) after $passed tests passed ($logs/test.log)"
[ "${passed:-0}" != 0 ] || failed "no phone test ran, and an empty run proves nothing ($logs/test.log)"
echo "$passed phone tests passed, $skipped skipped"
app=$(aw_built_app "$SRC" "$project" Release ios-arm64)
[ -n "$app" ] || failed "the build made no .app ($logs/build.log)"
[ "$(aw_plist_value "$app/Info.plist" CFBundleIdentifier)" = "$bundle" ] || failed "the built app does not have the BUNDLE_ID of release.conf: is CFBundleIdentifier fixed in its Info.plist?"
[ "$(aw_plist_value "$app/Info.plist" CFBundleVersion)" = "$build" ] || failed "the built app is not build $build: is CFBundleVersion fixed in its Info.plist?"
# a link could point at a file of this Mac, and the upload would carry it to Apple. An iOS app has none.
[ -z "$(find "$app" "$(dirname "$app")"/*.dSYM -type l -print 2>/dev/null | head -n 1)" ] || failed "the built app or its symbols hold a link: not uploaded"
# only the app's and the widget's rights are signed and read, so any other bundle inside would go up unchecked. Frameworks may only
# be in the app itself
extra=$(find "$app" -mindepth 1 \( -name PlugIns -o -name Extensions -o -name '*.appex' -o -name '*.app' -o -name '*.xpc' -o -name Watch -o -name AppClips -o -path "$app/PlugIns/*" -type d -name Frameworks \) -print 2>/dev/null \
  | sed "s#^$app/##" | if [ -n "$widget" ]; then grep -vx -e PlugIns -e "$WIDGET"; else cat; fi | head -n 1)
[ -z "$extra" ] || failed "the built app has an extension, a watch app or an app clip that this release doesn't know ($extra): not uploaded"
if [ -n "$widget" ]; then
  other=$(find "$app/PlugIns" -mindepth 1 -maxdepth 1 ! -name "$(basename "$WIDGET")" -print 2>/dev/null | head -n 1)
  [ -z "$other" ] || failed "the built app has something beside its widget in PlugIns ($(basename "$other")): not uploaded"
  [ -d "$app/$WIDGET" ] || failed "the built app has no $WIDGET, and the project has a widget: not uploaded"
  for pair in "NSExtension.NSExtensionPointIdentifier=com.apple.widgetkit-extension" "CFBundleIdentifier=$bundle.widget" "CFBundleVersion=$build" \
    "CFBundleShortVersionString=$(aw_plist_value "$app/Info.plist" CFBundleShortVersionString)"; do
    got=$(aw_plist_value "$app/$WIDGET/Info.plist" "${pair%%=*}")
    [ "$got" = "${pair#*=}" ] || failed "the widget's ${pair%%=*} is \"$got\" and not \"${pair#*=}\": not uploaded"
  done
fi
# the UI driver lets another program press buttons in the app: a debug tool that no released app may hold
[ -z "$(find "$app" -iname '*UiDriver*' -print 2>/dev/null | head -n 1)" ] || failed "the built app has the UI driver in it, a debug tool: the project must refer to Aw.UiDriver in Debug only"
answer=$(aw_plist_value "$app/Info.plist" ITSAppUsesNonExemptEncryption) || answer=""
[ -z "$answer" ] || [ -z "$encryption" ] || [ "$answer" = "$encryption" ] \
  || failed "the app's Info.plist and release.conf say different things for ITSAppUsesNonExemptEncryption ($answer, $encryption)"
if [ -n "$dry" ]; then
  echo "would upload $(basename "$app") $(aw_plist_value "$app/Info.plist" CFBundleShortVersionString) (build $build) to TestFlight."
  echo "Not done in a dry run: ask App Store Connect for the number, sign, upload, write down the commit."
  [ -z "$gaps" ] || echo "Before a real run:$gaps"
  exit 0
fi

# ---- 6. archive, sign, upload ----
archive=$SRC/Phone.xcarchive
# the build could write the copy of the code. What it left where the archive and the export go is removed first, and only when
# that copy still is the folder inside the signing folder
[ "$(aw_real "$SRC")" = "$HOME_DIR/src" ] || failed "$SRC does not lead to the folder inside $HOME_DIR any more: nothing is signed"
rm -rf "$archive" "$SRC/export"
mkdir -p "$archive/Products/Applications" "$archive/dSYMs"
for d in "$(dirname "$app")"/*.dSYM; do [ ! -d "$d" ] || mv "$d" "$archive/dSYMs/"; done
mv "$app" "$archive/Products/Applications/" || failed "could not write the archive"
python3 -I - "$archive" "$(basename "$app")" "$encryption" <<'PY' || failed "could not write the archive"
import datetime, plistlib, sys
archive, app, encryption = sys.argv[1:]
with open("%s/Products/Applications/%s/Info.plist" % (archive, app), "rb") as f:
    head = f.read(8)
    f.seek(0)
    info = plistlib.load(f)
# the owner's answer goes into the app, which is not signed yet
if encryption != "ask":
    info["ITSAppUsesNonExemptEncryption"] = encryption == "true"
with open("%s/Products/Applications/%s/Info.plist" % (archive, app), "wb") as f:
    plistlib.dump(info, f, fmt=plistlib.FMT_BINARY if head == b"bplist00" else plistlib.FMT_XML)
props = {k: info[k] for k in ("CFBundleIdentifier", "CFBundleShortVersionString", "CFBundleVersion")}
props.update(ApplicationPath="Applications/" + app, Architectures=["arm64"], SigningIdentity="")
with open(archive + "/Info.plist", "wb") as f:
    plistlib.dump({"ApplicationProperties": props, "ArchiveVersion": 2, "CreationDate": datetime.datetime.now(), "Name": "Phone", "SchemeName": "Phone"}, f)
PY
if [ -n "$rights" ]; then
  # write_rights RIGHTS FILE: the list with the real bundle id
  write_rights() { python3 -I -c 'import json,plistlib,sys; plistlib.dump(json.loads(sys.argv[1]), open(sys.argv[2], "wb"))' "${1//@BUNDLE_ID@/$bundle}" "$2"; }
  write_rights "$RIGHTS" "$logs/app-rights.plist" && write_rights "$WIDGET_RIGHTS" "$logs/widget-rights.plist" || failed "could not write the list of rights"
  # a local signature, no certificate: the export signs again and takes the rights from it. Nested code goes first
  signed=$archive/Products/Applications/$(basename "$app")
  for d in "$signed"/Frameworks/*; do
    [ ! -e "$d" ] || codesign --force --sign - "$d" >>"$logs/sign.log" 2>&1 || failed "could not sign $(basename "$d") ($logs/sign.log)"
  done
  if [ -n "$widget" ]; then
    codesign --force --sign - --entitlements "$logs/widget-rights.plist" --generate-entitlement-der "$signed/$WIDGET" >>"$logs/sign.log" 2>&1 \
      || failed "could not sign the widget with its rights ($logs/sign.log)"
  fi
  codesign --force --sign - --entitlements "$logs/app-rights.plist" --generate-entitlement-der "$signed" >>"$logs/sign.log" 2>&1 \
    || failed "could not sign the app with its rights ($logs/sign.log)"
  codesign --verify --deep --strict "$signed" >>"$logs/sign.log" 2>&1 || failed "the signed app does not verify ($logs/sign.log)"
fi
options=$logs/ExportOptions.plist
# write_options DESTINATION: "upload" sends the app to Apple, "export" leaves an .ipa here
write_options() {
  cat >"$options" <<XML
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>method</key><string>app-store-connect</string>
  <key>destination</key><string>$1</string>
  <key>signingStyle</key><string>automatic</string>
  <key>teamID</key><string>$team</string>
  <key>uploadSymbols</key><true/>
  <key>manageAppVersionAndBuildNumber</key><false/>
  <key>testFlightInternalTestingOnly</key><$([ "$internal" = 1 ] && echo true || echo false)/>
</dict></plist>
XML
}
# export_archive DIR LOG
export_archive() {
  masked "$2" xcodebuild -exportArchive -archivePath "$archive" -exportPath "$1" -exportOptionsPlist "$options" \
    -allowProvisioningUpdates -authenticationKeyPath "$KEY" -authenticationKeyID "$key_id" -authenticationKeyIssuerID "$issuer"
}
if [ -n "$rights" ]; then
  echo "checking the rights of a local export (nothing is uploaded)"
  check=$SRC/export-check; rm -rf "$check"
  write_options export
  export_archive "$check" "$logs/export-check.log" \
    || failed "the local export failed, nothing is uploaded ($logs/export-check.log): $(grep -m 1 -i 'error' "$logs/export-check.log")"
  unzip -q "$check"/*.ipa -d "$check/app" 2>/dev/null || failed "the local export left no .ipa to read: nothing is uploaded"
  exported=$(echo "$check"/app/Payload/*.app)
  codesign --verify --deep --strict "$exported" >>"$logs/sign.log" 2>&1 || failed "the exported app does not verify ($logs/sign.log): nothing is uploaded"
  # exported_rights NAME BUNDLE RIGHTS ID
  exported_rights() {
    codesign -d --entitlements - --xml "$2" >"$check/rights.plist" 2>/dev/null || failed "could not read the rights of the exported $1: nothing is uploaded"
    m=$(rights_check "${3//@BUNDLE_ID@/$bundle}" "$check/rights.plist" "$team.$4" "$team" 2>&1) || failed "the exported $1 does not have the listed rights, $m. Nothing is uploaded"
  }
  exported_rights app "$exported" "$RIGHTS" "$bundle"
  [ -z "$widget" ] || exported_rights widget "$exported/$WIDGET" "$WIDGET_RIGHTS" "$bundle.widget"
fi
write_options upload
echo "signing and uploading"
# both must be on disk before anything leaves: the number is then never used twice, and the commit never goes up twice unasked
{ put last-build-number "$build" && put uploading-sha "$sha"; } || failed "could not write the state: nothing is uploaded"
export_archive "$SRC/export" "$logs/upload.log"
rc=$?
if [ "$rc" != 0 ]; then
  # A log that says "Upload succeeded" is up, whatever failed after it.
  if grep "Upload succeeded" "$logs/upload.log" >/dev/null; then
    failed "the app is uploaded, but Xcode failed after it ($logs/upload.log): look in App Store Connect before you use --force"
  fi
  # xcodebuild itself said no, so nothing is up and the next run tries again. Stopped by the time limit or a signal: unknown.
  [ "$rc" = 124 ] || [ "$rc" -ge 128 ] || rm -f "$STATE/uploading-sha"
  failed "the upload failed ($logs/upload.log): $(grep -m 1 -i 'error' "$logs/upload.log")"
fi
grep "Upload succeeded" "$logs/upload.log" >/dev/null || failed "xcodebuild ended well but its log has no \"Upload succeeded\" ($logs/upload.log)"

# ---- 7. the record ----
put last-published-sha "$sha" || failed "uploaded $sha as build $build, but could not write that down: --force would upload it again"
rm -f "$STATE/failures" "$STATE/reason" "$STATE/failed-runs" "$STATE/uploading-sha"
say "uploaded $sha as build $build. TestFlight shows it once Apple has processed it."
[ "$encryption" != ask ] || echo "Now answer Apple's encryption questions about build $build: App Store Connect > the app > TestFlight. Testers get it after that."
