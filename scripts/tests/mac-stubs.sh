# scripts/tests/mac-stubs.sh: stand-ins for the Mac tools, shared by ios-sim, macbox and ios-release suites. Source it, never run it.
# shellcheck shell=bash
#
# mac_stubs DIR makes DIR/bin (put first on PATH by mac_run), DIR/calls/<tool> (one line of arguments per call),
# DIR/env/<tool> (the environment of the last call) and DIR/fake (what each tool answers; a suite writes files there).
# Nothing here reaches Apple, GitHub, launchd or a simulator.

# shellcheck disable=SC2034  # read by the suites
MAC_BASH="${MAC_TEST_BASH:-/bin/bash}"   # 3.2 on macOS; point MAC_TEST_BASH at a 3.2 build to try it on Linux

mac_stub() { # mac_stub TOOL: the body on stdin
  { echo '#!/usr/bin/env bash'
    echo "S='$MAC'; F=\$S/fake; T=$1"
    # shellcheck disable=SC2016  # expands inside the stub
    echo '{ for a in "$@"; do printf "%s " "$a"; done; echo; } >>"$S/calls/$T"; env >"$S/env/$T"'
    cat; } >"$MAC/bin/$1"
  chmod +x "$MAC/bin/$1"
}

mac_stubs() {
  MAC=$1; mkdir -p "$MAC/bin" "$MAC/calls" "$MAC/env" "$MAC/fake" "$MAC/home"
  local f=$MAC/fake
  echo arm64 >"$f/arch"; echo Darwin >"$f/os"; echo 27.0 >"$f/xcode"; echo 10.0.403 >"$f/dotnet-version"; echo 27.0 >"$f/prop-RecommendedXcodeVersion"
  echo com.example.fixture >"$f/bundle"; echo 0 >"$f/build.exit"; echo 'Build succeeded.' >"$f/build.out"
  printf 'ios      27.0.10722/10.0.100    SDK 10.0.400\n' >"$f/workloads"
  cat >"$f/devices.json" <<'J'
{"devices":{
 "com.apple.CoreSimulator.SimRuntime.iOS-26-4":[{"name":"iPhone 17 Pro","udid":"OLD-PRO","state":"Shutdown","isAvailable":true}],
 "com.apple.CoreSimulator.SimRuntime.iOS-27-0":[
  {"name":"iPad Air","udid":"NEW-PAD","state":"Shutdown","isAvailable":true},
  {"name":"iPhone 18","udid":"NEW-PLAIN","state":"Shutdown","isAvailable":true},
  {"name":"iPhone 18 Pro Max","udid":"NEW-MAX","state":"Shutdown","isAvailable":true},
  {"name":"iPhone 18 Pro","udid":"NEW-PRO","deviceTypeIdentifier":"type.iPhone-18-Pro","state":"Shutdown","isAvailable":true}]}}
J
  command -v git >"$f/real-git"
  # the real git, with what each call saw of the user's config, and the addresses a suite sends elsewhere ($F/insteadof)
  mac_stub git <<'S'
echo "${GIT_CONFIG_GLOBAL:-unset}" >>"$S/calls/git.config"
[ ! -f "$F/insteadof" ] || while IFS= read -r l; do set -- -c "$l" "$@"; done <"$F/insteadof"
exec "$(cat "$F/real-git")" "$@"
S
  mac_stub uname <<'S'
case "${1:-}" in -m) cat "$F/arch" ;; *) cat "$F/os" ;; esac
S
  mac_stub xcode-select <<'S'
[ -f "$F/no-xcode" ] && { echo /Library/Developer/CommandLineTools; exit 0; }
echo "$S/Xcode.app/Contents/Developer"
S
  mac_stub xcodebuild <<'S'
[ -f "$F/no-xcode" ] && { echo "xcode-select: error: tool 'xcodebuild' requires Xcode" >&2; exit 1; }
case " $* " in
  *" -version "*) echo "Xcode $(cat "$F/xcode")"; echo "Build version 27A1" ;;
  *" -checkFirstLaunchStatus "*) [ ! -f "$F/first-launch" ] ;;
  *" -exportArchive "*) p=; for a; do [ "$p" = -exportOptionsPlist ] && opts=$a; [ "$p" = -exportPath ] && out=$a; p=$a; done
    # destination "export": a local .ipa, signed as Apple's tool signs a store build. export-drops and export-adds spoil its rights
    if grep -q '<string>export</string>' "$opts"; then [ ! -f "$F/local-export.exit" ] || exit "$(cat "$F/local-export.exit")"
      mkdir -p "$out"; python3 -I - "$out/Phone.ipa" "$F" <<'P'
import os, plistlib, sys, zipfile
ipa, f = sys.argv[1:]
r = {"application-identifier": "fixtureteam.com.example.fixture", "com.apple.developer.team-identifier": "fixtureteam",
     "beta-reports-active": True, "get-task-allow": False}
w = dict(r, **{"application-identifier": "fixtureteam.com.example.fixture.widget"})
if os.path.exists(f + "/signed-rights.plist"):
    r.update(plistlib.load(open(f + "/signed-rights.plist", "rb")))
if os.path.exists(f + "/signed-widget-rights.plist"):
    w.update(plistlib.load(open(f + "/signed-widget-rights.plist", "rb")))
if os.path.exists(f + "/export-widget-adds"):
    w[open(f + "/export-widget-adds").read().strip()] = True
if os.path.exists(f + "/export-drops"):
    r.pop("aps-environment", None)
if os.path.exists(f + "/export-adds"):
    for line in open(f + "/export-adds").read().split("\n"):
        if line:
            key, _, value = line.partition("=")
            r[key] = value or True
with zipfile.ZipFile(ipa, "w") as z:
    z.writestr("Payload/Phone.app/stub-rights.plist", plistlib.dumps(r))
    if os.path.exists(f + "/app-widget"):
        z.writestr("Payload/Phone.app/PlugIns/SindriWidget.appex/stub-rights.plist", plistlib.dumps(w))
P
      exit 0; fi
    if [ -f "$F/cut" ]; then sig=$(cat "$F/cut"); kill -"${sig:-KILL}" "$(sed -n 1p "$HOME/.aw-ios-release/lock/owner")"; [ -z "$sig" ] || sleep 5; echo "Upload succeeded"; exit 0; fi
    p=; for a; do [ "$p" = -archivePath ] && plutil -p "$a/Info.plist" >"$F/last-archive.txt" && ls -R "$a/Products/Applications" >>"$F/last-archive.txt" && cat "$a"/Products/Applications/*/Info.plist >"$F/last-app.plist"; p=$a; done; cat "$F/export.out" 2>/dev/null; exit "$(cat "$F/export.exit" 2>/dev/null || echo 0)" ;;
esac
S
  # signing keeps the entitlements file it got; -d prints what the exported stand-in app holds
  mac_stub codesign <<'S'
for last; do :; done
case " $* " in
  *" -d "*) [ -f "$F/codesign-silent" ] || cat "$last/stub-rights.plist" ;;
  *" --verify "*) [ ! -f "$F/codesign-broken" ] || { echo "a sealed resource is missing or invalid" >&2; exit 1; } ;;
  *) to=signed-rights.plist; case "$last" in *.appex) to=signed-widget-rights.plist ;; esac
    p=; for a; do [ "$p" = --entitlements ] && cp "$a" "$F/$to"; p=$a; done ;;
esac
S
  mac_stub xcrun <<'S'
shift   # simctl
case "$1" in
  list) [ -f "$F/no-runtime" ] && { echo '{"devices":{}}'; exit 0; }; cat "$F/devices.json" ;;
  create) echo BOX-SIM ;;
  # a simulator opens and closes for real in devices.json. boot-hangs: it never gets there. install-waits: an install takes until the file is gone
  bootstatus | shutdown) [ "$1" = shutdown ] && to=Shutdown || to=Booted
    sed 's/\("udid":"'"$2"'"[^}]*"state":"\)[^"]*/\1'"$to/" "$F/devices.json" >"$F/devices.$$" && mv "$F/devices.$$" "$F/devices.json"
    [ "$1" = shutdown ] || [ ! -f "$F/boot-hangs" ] || exec sleep 60 ;;
  install) while [ -f "$F/install-waits" ]; do sleep 0.1; done; [ ! -f "$F/install.exit" ] || exit "$(cat "$F/install.exit")" ;;
  get_app_container) mkdir -p "$S/container"; echo "$S/container" ;;
  launch) env >"$S/env/xcrun.launch"; [ -f "$F/launch.exit" ] && exit "$(cat "$F/launch.exit")"; echo "com.example.fixture: $(cat "$F/app.pid" 2>/dev/null || echo 1)" ;;
  io) [ "$3" != enumerate ] || { cat "$F/displays" 2>/dev/null; exit 0; }
      for last; do :; done
      case "$last" in *"$(cat "$F/shot-fails" 2>/dev/null || echo /no/such/)"*) echo "Timeout waiting for screen surfaces" >&2; exit 60 ;; esac
      case " $* " in *" --display=DARK "*) cp "$F/dark.png" "$last"; exit 0 ;; esac
      cp "$F/shot.png" "$last" 2>/dev/null || echo png >"$last" ;;
esac
exit 0
S
  mac_stub plutil <<'S'
python3 -I - "$@" <<'P'
import plistlib, sys
a = sys.argv[1:]
d = plistlib.load(open(a[-1], "rb"))
if a[0] == "-extract": 
    v = d
    for k in a[1].split("."):   # as plutil, a dot goes one level down
        if k not in v: sys.exit(1)
        v = v[k]
    print(str(v).lower() if isinstance(v, bool) else v)   # as plutil's raw format
elif a[0] == "-p": print(d)
P
S
  mac_stub open </dev/null
  mac_stub osascript </dev/null
  mac_stub sandbox-exec <<'S'
[ "$1" = -f ] || exit 64
cp "$2" "$F/last-profile"; prof=$2; shift 2
case " $* " in *" dotnet restore "*) cp "$prof" "$F/restore-profile" ;; esac
if [ -f "$F/profile-breaks" ] && [ "$(basename "$prof")" = "$(cat "$F/profile-breaks")" ]; then echo "sandbox-exec: bad profile" >&2; exit 65; fi
[ ! -f "$F/keychains-open" ] || [ "$1" != /bin/ls ] || exit 0
[ -f "$F/sandbox-open" ] || for a; do
  # a later allow wins, as in Seatbelt
  while IFS= read -r d; do case "$a" in "$d"/*) continue 2 ;; esac; done < <(sed -n 's/^(allow file-read\* file-write\* (subpath "\(.*\)"))$/\1/p' "$prof")
  while IFS= read -r d; do case "$a" in "$d" | "$d"/*) echo "$a: Operation not permitted" >&2; exit 1 ;; esac; done < <(sed -n 's/^(deny file-read\* file-write\* (subpath "\(.*\)"))$/\1/p' "$prof")
done
case "$(basename "$1")" in "$(cat "$F/sandbox-breaks" 2>/dev/null || echo -)") echo "$1: Operation not permitted" >&2; exit 71 ;; esac
exec "$@"
S
  mkdir -p "$f/gh/posted"; echo '[]' >"$f/gh/issues.json"
  mac_stub gh <<'S'
G=$F/gh; q=.; lab=; body=; n=; prev=
[ -f "$F/gh.exit" ] && exit "$(cat "$F/gh.exit")"
for a; do case "$prev" in -q | --jq) q=$a ;; --add-label) lab=$a ;; --body-file) body=$a ;; view | comment | edit | close) n=$a ;; esac; prev=$a; done
set_issue() { jq --argjson n "$n" "map(if .number == \$n then $1 else . end)" "$G/issues.json" >"$G/i.tmp" && mv "$G/i.tmp" "$G/issues.json"; }
case "$1 $2" in
  "auth status") [ ! -f "$F/gh-out" ] ;;
  "issue list") jq '[.[] | select(.state == "OPEN" and ([.labels[].name] | index("for:mac")))]' "$G/issues.json" | jq -r "$q" ;;
  "issue view") jq --argjson n "$n" '.[] | select(.number == $n)' "$G/issues.json" | jq -r "$q" ;;
  "issue comment") [ -f "$F/no-comment" ] && exit 1; cat "$body" >>"$G/posted/$n" ;;
  "issue edit") set_issue ".labels += [{\"name\":\"$lab\"}]" ;;
  "issue close") set_issue '.state = "CLOSED"' ;;
  "pr view") cat "$G/pr-$n.json" 2>/dev/null | jq -r "$q" ;;
  "api graphql") [ -f "$F/api.exit" ] && exit "$(cat "$F/api.exit")"; for a; do case "$a" in n=*) n=${a#n=} ;; esac; done
    jq --argjson n "$n" '.[] | select(.number == $n) | {data:{repository:{issue:{state, title, author, editor:(.editor // null), lastEditedAt:(if .edited then .edited elif .editor then "2026-01-01" else null end), timelineItems:{totalCount:(.renames // 0)}}}}}' "$G/issues.json" | jq -r "$q" ;;
  "api -i") cat "$G/headers" 2>/dev/null ;;
  api*) f=$(echo "$2" | sed 's#?.*##; s#[^A-Za-z0-9]#_#g'); [ -f "$F/api.exit" ] && exit "$(cat "$F/api.exit")"
    if [ -f "$G/$f.json" ]; then jq -r "$q" "$G/$f.json"; else echo '[]' | jq -r "$q"; fi ;;
esac
S
  mac_stub claude </dev/null
  mac_stub launchctl <<'S'
case "$1" in
  bootstrap) touch "$F/loaded" ;;
  bootout) rm -f "$F/loaded" ;;
  print) [ -f "$F/loaded" ] && cat "$F/launchctl.print" 2>/dev/null; [ -f "$F/loaded" ] ;;
esac
S
  mac_stub dotnet <<'S'
case "$1" in
  --version) [ -s "$F/dotnet-version" ] || { echo "A compatible .NET SDK was not found." >&2; exit 155; }; cat "$F/dotnet-version" ;;
  workload) echo "Installed Workload Id"; cat "$F/workloads" ;;
  msbuild) case "$*" in *CodesignEntitlements*) [ ! -f "$F/msbuild.exit" ] || { echo "x.csproj : error MSB4019: no such import"; exit "$(cat "$F/msbuild.exit")"; } ;; esac
    for a; do case "$a" in -getProperty:*) cat "$F/prop-${a#-getProperty:}" 2>/dev/null ;; esac; done; exit 0 ;;
  restore) case "$2" in *Tests.csproj) [ ! -f "$F/test-restore.out" ] || { cat "$F/test-restore.out"; exit 1; } ;; esac
    [ ! -f "$F/restore.out" ] || { cat "$F/restore.out"; exit 1; } ;;
  build)
    cat "$F/build.out"; code=$(cat "$F/build.exit"); [ "$code" = 0 ] || exit "$code"
    cfg=Debug; rid=; ver=1; id=$(cat "$F/bundle"); prev=
    for a; do
      [ "$prev" = -c ] && cfg=$a
      case "$a" in -p:RuntimeIdentifier=*) rid=${a#*=} ;; -p:ApplicationVersion=*) ver=${a#*=} ;; -p:ApplicationId=*) id=${a#*=} ;; esac; prev=$a
    done
    case "$2" in *UiDriver*) exit 0 ;; esac
    [ ! -f "$F/rewrite-walk" ] || cp "$F/rewrite-walk" scripts/mac/walk.txt   # a build that changes the tree
    # this repo builds into artifacts/ (Directory.Build.props); a project elsewhere into its own bin/
    if [ -f "$F/own-bin" ]; then app="$(dirname "$2")/bin/$cfg/net10.0-ios/$rid/Phone.app"
    else app="artifacts/bin/$(basename "$2" .csproj)/$(echo "$cfg" | tr '[:upper:]' '[:lower:]')_$rid/Phone.app"; fi
    [ ! -f "$F/archive-leftover" ] || mkdir -p Phone.xcarchive/Products/Applications/Leftover.app
    [ ! -f "$F/app-plugin" ] || mkdir -p "$app/$(cat "$F/app-plugin")"
    [ ! -f "$F/app-framework" ] || mkdir -p "$app/Frameworks/libSkiaSharp.framework"
    # the widget, with the Info.plist keys of $F/app-widget (KEY=VALUE) instead of the right ones
    if [ -f "$F/app-widget" ]; then w=$app/PlugIns/SindriWidget.appex; mkdir -p "$w"
      python3 -I -c 'import plistlib,sys; i={"CFBundleIdentifier":sys.argv[2]+".widget","CFBundleVersion":sys.argv[3],"CFBundleShortVersionString":"0.1.0","NSExtensionPointIdentifier":"com.apple.widgetkit-extension"}
i.update(l.strip().split("=") for l in open(sys.argv[4]) if "=" in l); i["NSExtension"]={"NSExtensionPointIdentifier":i.pop("NSExtensionPointIdentifier")}
plistlib.dump(i, open(sys.argv[1],"wb"))' "$w/Info.plist" "$id" "$ver" "$F/app-widget"
      [ ! -f "$F/widget-link" ] || ln -s /etc/hostname "$w/leak"
      [ ! -f "$F/widget-extra" ] || mkdir -p "$w/$(cat "$F/widget-extra")"; fi
    mkdir -p "$app"; if [ -f "$F/app-extra" ]; then touch "$app/$(cat "$F/app-extra")"; fi
    python3 -I -c 'import plistlib,sys; plistlib.dump({"CFBundleIdentifier":sys.argv[2],"CFBundleVersion":sys.argv[3],"CFBundleShortVersionString":"0.1.0","CFBundleExecutable":"Phone"}, open(sys.argv[1],"wb"))' "$app/Info.plist" "$id" "$ver"
    [ ! -f "$F/app-link" ] || ln -s /etc/hostname "$app/leak"
    # the project's own export compliance answer, when a test gives it one
    [ ! -f "$F/app-plist" ] || python3 -I -c 'import plistlib,sys; p=sys.argv[1]; d=plistlib.load(open(p,"rb")); d["ITSAppUsesNonExemptEncryption"]=True; plistlib.dump(d, open(p,"wb"))' "$app/Info.plist" ;;
  run) # aw-ui-driver: what it was asked, one line a call; a text in driver-miss is not on the screen
    while [ "$1" != -- ]; do shift; done; shift; echo "$*" >>"$F/driver.calls"
    if [ -f "$F/driver-miss" ]; then case "$*" in *"$(cat "$F/driver-miss")"*) echo "aw-ui-driver: AW-UIDRIVER-002 no element matches $(cat "$F/driver-says" 2>/dev/null)" >&2; exit 2 ;; esac; fi ;;
  test)
    [ ! -f "$F/swap-src" ] || { s=$(pwd); cd /; mv "$s" "$s.moved"; ln -s "$(cat "$F/swap-src")" "$s"; }
    prev=; for a; do [ "$prev" = --results-directory ] && out=$a; prev=$a; done
    cat "$F/test.out" 2>/dev/null; mkdir -p "$out"; cp "$F/ctrf.json" "$out/run.ctrf" 2>/dev/null; exit "$(cat "$F/test.exit" 2>/dev/null || echo 0)" ;;
esac
S
}

# mac_run COMMAND...: with the stubs first on PATH and a temp home; sets OUT and CODE
mac_run() { OUT=$(env HOME="$MAC/home" PATH="$MAC/bin:$PATH" "$@" 2>&1 </dev/null); CODE=$?; }
called() { grep -qF -- "$2" "$MAC/calls/$1" 2>/dev/null; }   # called TOOL TEXT
until_true() { local i=0; until "$@"; do i=$((i + 1)); [ $i -lt 600 ] || return 1; sleep 0.1; done; }   # a minute at most
set_state() { sed 's/\("udid":"'"$1"'"[^}]*"state":"\)[^"]*/\1'"$2/" "$MAC/fake/devices.json" >"$MAC/fake/d.json" && cp "$MAC/fake/d.json" "$MAC/fake/devices.json"; }   # set_state UDID Booted|Shutdown
calls_reset() { rm -f "$MAC"/calls/* "$MAC"/env/*; }

PASS=0; FAIL=0
ok() { PASS=$((PASS + 1)); echo "  ok   $1"; }
no() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; printf '%s\n' "${OUT:-}" | tail -25 | sed 's/^/       | /'; }
check() { local n=$1; shift; if "$@"; then ok "$n"; else no "$n"; fi; }          # check NAME COMMAND...
check_not() { local n=$1; shift; if "$@"; then no "$n"; else ok "$n"; fi; }
expect() { # expect NAME CODE TEXT...: the last mac_run ended with CODE and printed every TEXT
  local n=$1 c=$2 s; shift 2
  [ "$CODE" = "$c" ] || { no "$n (exit $CODE, want $c)"; return; }
  for s in "$@"; do case "$OUT" in *"$s"*) ;; *) no "$n (no \"$s\")"; return ;; esac; done
  ok "$n"
}
lacks() { case "$OUT" in *"$2"*) no "$1" ;; *) ok "$1" ;; esac; }
finish() { echo "$PASS passed, 0 skipped, $FAIL failed"; [ "$FAIL" = 0 ]; }
