# scripts/mac/common.sh: what ios-sim.sh, the Mac box and the TestFlight release share. Source it, never run it.
# shellcheck shell=bash
# bash 3.2 (macOS /bin/bash): no associative arrays, no mapfile, no ${x,,}; an empty array under set -u is an error.

# shellcheck disable=SC2034  # read by the scripts that source this
IOS_PROJECT_DEFAULT=src/Sindri/Aw.Sindri.Ui.iOS.Host/Aw.Sindri.Ui.iOS.Host.csproj

# git_ ARGS...: git that reads no config but the repo's own. A job of the Mac box can write your git config, and that config can
# send a fetch somewhere else or name programs for git to run.
git_() {
  GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1 GIT_ATTR_NOSYSTEM=1 git -c credential.helper= -c core.hooksPath=/dev/null \
    -c core.fsmonitor=false -c core.attributesFile=/dev/null "$@"
}

# aw_unpack CLONE REF DIR: the files of REF into DIR. 1 and git's or tar's own words when not. The archive goes through a
# file: through a pipe, tar can stop reading before git has written the padding, and git then dies of SIGPIPE (macOS).
aw_unpack() {
  local file=$3.tar m rc=0
  m=$( { git_ -C "$1" archive --format=tar -o "$file" "$2" && tar -xf "$file" -C "$3"; } 2>&1 ) || rc=1
  rm -f "$file"
  [ "$rc" = 0 ] || printf '%s\n' "$m" | tail -n 3
  return "$rc"
}

# aw_real PATH: the path with its links resolved, also when the file or folder is not there
aw_real() { python3 -I -c 'import os, sys; print(os.path.realpath(sys.argv[1]))' "$1"; }

# aw_key_folder: the real path of the folder of the signing key. 1 when AW_IOS_RELEASE_HOME names no folder, or a sandbox
# profile can't hold the path.
aw_key_folder() {
  local d=${AW_IOS_RELEASE_HOME:-$HOME/.aw-ios-release} r
  [ -z "${AW_IOS_RELEASE_HOME:-}" ] || [ -d "$d" ] || return 1
  [ ! -e "$d" ] || (cd "$d") 2>/dev/null || return 1
  case "$d" in /*) ;; *) return 1 ;; esac
  r=$(aw_real "$d") || return 1
  case "$r" in "" | *[\"\\]*) return 1 ;; esac
  printf '%s\n' "$r"
}

# aw_sb_no_keychain [restore]: the profile line that keeps a sandboxed command away from the services that hand out keychain items.
# "restore" leaves com.apple.SecurityServer open: without it .NET opens no TLS connection ("bad certificate format"), so no
# package downloads. That service unlocks keychains, the System keychain by itself, and can ask for a password. What holds then
# is that the command can't read a keychain's file: aw_sb_common denies both folders. Only the release's restore uses it.
aw_sb_no_keychain() {
  local server=' (global-name "com.apple.SecurityServer")'
  [ "${1:-}" != restore ] || server=""
  echo "(deny mach-lookup$server (global-name \"com.apple.securityd\") (global-name \"com.apple.securityd.xpc\") (global-name \"com.apple.secd\"))"
}

# aw_sb_keychains_closed COMMAND...: 0 when neither keychain folder can be listed through COMMAND, which runs its arguments
# under a profile. Seatbelt is asked each time, because a profile that reads well can still hold nothing back.
aw_sb_keychains_closed() {
  local d
  for d in /Library/Keychains "$(aw_real "$HOME")/Library/Keychains"; do ! "$@" /bin/ls "$d" >/dev/null 2>&1 || return 1; done
}

# aw_sb_deny OPERATIONS: a profile line for each path on stdin, by the path as named and by where its links lead
aw_sb_deny() {
  local d
  while IFS= read -r d; do
    case "$d" in "" | *[\"\\]*) continue ;; esac
    printf '%s\n' "$d"; aw_real "$d"
  done | sort -u | while IFS= read -r d; do
    case "$d" in "" | *[\"\\]*) continue ;; esac
    echo "(deny $1 (subpath \"$d\"))"
  done
}

# aw_sb_common HOME [restore]: what every sandboxed command of these scripts is kept from, the box's jobs and the release's build alike:
# the account's logins and keys, writing its git config and launch agents, the keychain, tmux and the ssh agent.
aw_sb_common() {
  local h=$1
  printf '%s\n' "$h/.aw-ios-release" "$h/.ssh" "$h/.config/gh" "$h/.gnupg" "$h/.aws" "$h/.claude" "$h/.claude.json" "$h/.codex" \
    "$h/Library/Keychains" /Library/Keychains "$h/.git-credentials" "$h/.netrc" "$h/.config/git/credentials" | aw_sb_deny "file-read* file-write*"
  printf '%s\n' "$h/Library/LaunchAgents" "$h/.gitconfig" "$h/.config/git" "$h/.config/git/config" | aw_sb_deny "file-write*"
  aw_sb_no_keychain "${2:-}"
  echo "(deny network-outbound (remote unix-socket (subpath \"/private/tmp/tmux-$(id -u)\")))"
  echo '(deny network-outbound (remote unix-socket (regex #"/com\.apple\.launchd\.[^/]*/Listeners$")))'   # your ssh agent
}

# aw_fenced SOURCE: stdin is text a PR's code may have written. It comes out marked the way Sindri marks such text, cut, and
# unable to close its own mark. A Claude session reads it as data.
aw_fenced() {
  printf '<untrusted source="%s">\n' "$1"
  tr -d '\000-\010\013-\037\177' | head -n 40 | cut -c1-300 | sed -e 's/&/\&amp;/g' -e 's/</\&lt;/g' -e 's/>/\&gt;/g' -e 's/"/\&quot;/g'
  echo '</untrusted>'
}

# aw_private PATH: 0 when nobody but the owner has any access to it
aw_private() {
  [ -e "$1" ] && [ -z "$(find -L "$1" -maxdepth 0 \( -perm -040 -o -perm -020 -o -perm -010 -o -perm -004 -o -perm -002 -o -perm -001 \) 2>/dev/null)" ]
}

# aw_conf FILE KEY [DEFAULT]: the value of the last KEY=value line. The file is read as text and never sourced, so a value
# can't run anything. One pair of quotes around the value goes, and a leading ~/ or $HOME/ becomes the home folder.
aw_conf() {
  local v
  v=$(sed -n "s/^[[:space:]]*$2=//p" "$1" 2>/dev/null | tail -n 1 | sed -e 's/[[:space:]]*$//')
  case "$v" in \"*\") v=${v#\"}; v=${v%\"} ;; \'*\') v=${v#\'}; v=${v%\'} ;; esac
  # shellcheck disable=SC2088,SC2016
  case "$v" in '~/'*) v=$HOME/${v#'~/'} ;; '$HOME/'*) v=$HOME/${v#'$HOME/'} ;; esac
  if [ -n "$v" ]; then printf '%s\n' "$v"; else printf '%s\n' "${3:-}"; fi
}

# aw_xml: escape stdin for a plist string
aw_xml() { sed -e 's/&/\&amp;/g' -e 's/</\&lt;/g' -e 's/>/\&gt;/g'; }

# aw_notify TITLE TEXT: a macOS notification. The text is an argument of the script, never part of its source.
aw_notify() {
  osascript -e 'on run argv' -e 'display notification (item 2 of argv) with title (item 1 of argv)' -e 'end run' -- "$1" "$2" >/dev/null 2>&1 || true
}

# aw_started PID: when the process started, so a pid that was used again is not taken for the old process
aw_started() { LC_ALL=C ps -o lstart= -p "$1" 2>/dev/null | tr -s ' ' | sed -e 's/^ //' -e 's/ $//'; }

# aw_lock DIR: 0 when this process holds the lock now, 1 when a live process does (its pid in aw_lock_pid). A lock whose
# process is gone is taken over: moved aside first, so of two processes that see it only one gets it.
# shellcheck disable=SC2034  # aw_lock_pid is read by the callers
aw_lock() {
  local pid started old; aw_lock_pid=unknown
  if ! mkdir "$1" 2>/dev/null; then
    pid=$(sed -n 1p "$1/owner" 2>/dev/null); started=$(sed -n 2p "$1/owner" 2>/dev/null)
    aw_lock_pid=$pid
    if [ -z "$pid" ]; then   # made a moment ago and not signed yet, or its process died in between
      sleep 2; pid=$(sed -n 1p "$1/owner" 2>/dev/null); started=$(sed -n 2p "$1/owner" 2>/dev/null); aw_lock_pid=$pid
    fi
    if [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null && [ "$(aw_started "$pid")" = "$started" ]; then return 1; fi
    old=$1.stale.$$
    mv "$1" "$old" 2>/dev/null || return 1
    if [ "$(sed -n 1p "$old/owner" 2>/dev/null)" != "$pid" ]; then   # someone else took it over first: give it back
      mv "$old" "$1" 2>/dev/null; return 1
    fi
    rm -rf "$old"; mkdir "$1" 2>/dev/null || return 1
  fi
  { echo $$; aw_started $$; } >"$1/owner"
}

aw_child=
# aw_limit SECONDS COMMAND...: run it in its own process group and end the whole group after SECONDS (exit 124) or when
# this shell is told to stop. macOS has no timeout(1). aw_child is the group while it runs.
aw_limit() {
  local secs=$1 rc end begin=$SECONDS; shift
  set -m; "$@" & aw_child=$!; set +m
  end=$((begin + secs))
  while kill -0 "$aw_child" 2>/dev/null; do
    if [ "$SECONDS" -ge "$end" ]; then aw_end_child; wait "$aw_child" 2>/dev/null; aw_child=; return 124; fi
    if [ $((SECONDS - begin)) -lt 5 ]; then sleep 0.1; else sleep 1; fi
  done
  wait "$aw_child"; rc=$?
  kill -KILL -- "-$aw_child" 2>/dev/null   # what the command left behind in its group
  aw_child=; return $rc
}
aw_end_child() {
  [ -n "$aw_child" ] || return 0
  kill -TERM -- "-$aw_child" 2>/dev/null; sleep 2; kill -KILL -- "-$aw_child" 2>/dev/null; return 0
}

# aw_dotnet ARGS...: every call that evaluates a project goes through here, so the box can put it in its sandbox
aw_dotnet() { dotnet "$@"; }

# ---- Xcode, the .NET iOS workload, simulators ----

aw_major_minor() { echo "$1" | sed -E 's/^([0-9]+)(\.([0-9]+))?.*$/\1.\3/; s/\.$/.0/'; }
aw_xcode_version() { xcodebuild -version 2>/dev/null | sed -n 's/^Xcode //p'; }
aw_sim_rid() { if [ "$(uname -m)" = arm64 ]; then echo iossimulator-arm64; else echo iossimulator-x64; fi; }

# aw_ios_missing ROOT PROJECT [sim]: one "- what: fix" line for each thing a build needs and this Mac lacks; 0 when none.
# With sim, an iOS simulator is needed too. DEVELOPER_DIR, when set, picks the Xcode.
aw_ios_missing() {
  local root=$1 project=$2 n=0 sdk xc want workload tools=1
  miss() { echo "- $1"; n=$((n + 1)); }
  xc=$(aw_xcode_version)
  if [ -z "$xc" ]; then
    miss "Xcode: install it from the App Store or developer.apple.com, then: sudo xcode-select -s /Applications/Xcode.app (xcode-select points at $(xcode-select -p 2>/dev/null || echo nothing))"
  elif ! xcodebuild -checkFirstLaunchStatus >/dev/null 2>&1; then
    miss "Xcode's first start: sudo xcodebuild -license accept && sudo xcodebuild -runFirstLaunch"
  fi
  sdk=$(sed -nE 's/.*"version": *"([^"]+)".*/\1/p' "$root/global.json" | head -n 1)
  # SDK 10.0.403's own workload set targets Xcode 27.1. A later set in the same SDK band targets 27.3.
  workload=$sdk
  if [ "$sdk" = 10.0.403 ] && [ "$(aw_major_minor "$xc")" = 27.3 ]; then workload=10.0.405.2; fi
  if [ "$(cd "$root" && aw_dotnet --version 2>/dev/null)" != "$sdk" ]; then
    tools=0; miss ".NET SDK $sdk (global.json pins it): curl -fsSL https://dot.net/v1/dotnet-install.sh -o dotnet-install.sh && bash dotnet-install.sh --version $sdk, with ~/.dotnet first on PATH"
  elif ! (cd "$root" && aw_dotnet workload list 2>/dev/null) | grep -E '^ios[[:space:]]' >/dev/null; then
    tools=0; miss "the .NET iOS workload: dotnet workload install ios --version $workload (with sudo when dotnet is under /usr/local)"
  fi
  if [ ! -f "$root/$project" ]; then
    miss "this checkout has no phone app yet ($project): update to a main that has it"
  elif [ "$tools" = 1 ] && [ -n "$xc" ]; then
    # the workload builds with one Xcode major.minor only and stops the build on any other
    want=$(cd "$root" && aw_dotnet msbuild "$project" -getProperty:RecommendedXcodeVersion 2>/dev/null | tr -d '[:space:]')
    if [ -n "$want" ] && [ "$(aw_major_minor "$want")" != "$(aw_major_minor "$xc")" ]; then
      miss "the installed .NET iOS workload needs Xcode $want and this is $xc: dotnet workload install ios --version $workload, or install Xcode $want next to it and set DEVELOPER_DIR=/Applications/<that Xcode>.app/Contents/Developer"
    fi
  fi
  if [ "${3:-}" = sim ] && [ -n "$xc" ] && [ -z "$(aw_sim_pick "")" ]; then
    miss "an iPhone simulator: xcodebuild -downloadPlatform iOS"
  fi
  [ "$n" = 0 ]
}

# aw_sim_pick NAME|UDID [newest]: "<udid>\t<name>\t<runtime id>\t<device type id>" of the simulator to use: the named one on its newest iOS, else an iPhone that
# is already open (not with newest), else the newest iOS's iPhone Pro, else any iPhone. Nothing when there is none.
# An iPhone Duo comes before all of these: it is the one phone the owner has.
aw_sim_pick() {
  xcrun simctl list devices -j 2>/dev/null | python3 -I -c '
import json, re, sys
want, newest, found = sys.argv[1], sys.argv[2], []
for rt, devs in json.load(sys.stdin).get("devices", {}).items():
    m = re.search(r"iOS-(\d+)-(\d+)", rt)
    if not m: continue
    for d in devs:
        n = d.get("name", "")
        if not d.get("isAvailable", True) or n.startswith("aw-macbox"): continue
        if want and want not in (n, d["udid"]) or not want and not n.startswith("iPhone"): continue
        pro = bool(re.fullmatch(r"iPhone \d+ Pro", n))
        duo = n == "iPhone Duo"
        found.append((duo, d.get("state") == "Booted" and not newest, (int(m[1]), int(m[2])), pro, n, d["udid"], rt, d.get("deviceTypeIdentifier", "")))
if found: print("\t".join(max(found)[k] for k in (5, 4, 6, 7)))' "$1" "${2:-}" 2>/dev/null
}
aw_sim_names() {
  xcrun simctl list devices -j 2>/dev/null | python3 -I -c '
import json, sys
print("\n".join(sorted({d["name"] for rt, v in json.load(sys.stdin).get("devices", {}).items() if "iOS-" in rt for d in v if d.get("isAvailable", True)})))' 2>/dev/null
}

# One simulator at a time on a Mac (#7650): five open ones took 1,095 processes and 15 GB. ios-sim.sh, `ui-evidence ios-run`, the Mac box
# (job.sh) and the iOS skills (skills/_shared/sim-session.sh) hold the lock folder aw_sim_lock names (config/lib/locks.sh) for as long as
# their simulator is open. Call aw_sim_boot and aw_sim_close only with it held. <lock>.booted has the udid of the simulator that the holder
# opened, so a run that was killed leaves word of what to close.
aw_sim_lock() { echo "${AW_STATE_DIR:-$HOME/.agentic-workflow}/locks/ios-sim"; }

# aw_sims_open: "<udid>\t<name>" of each open simulator
aw_sims_open() {
  xcrun simctl list devices -j 2>/dev/null | python3 -I -c '
import json, sys
for v in json.load(sys.stdin).get("devices", {}).values():
    for d in v:
        if d.get("state") in ("Booted", "Booting"): print(d["udid"] + "\t" + d["name"])' 2>/dev/null
}

# aw_sim_boot UDID NAME: open it and wait until it is ready. 75 when another one is open, 1 when it does not start; the reason is the last line.
aw_sim_boot() {
  local open
  mkdir -p "$(dirname "$(aw_sim_lock)")"
  aw_sim_close   # what a killed run left open
  open=$(aw_sims_open)
  if ! printf '%s\n' "$open" | cut -f1 | grep -qxF -- "$1"; then
    if [ -n "$open" ]; then
      echo "Another simulator is open, and a Mac runs one at a time: $(printf '%s\n' "$open" | head -n 1 | cut -f2). When nobody needs it: xcrun simctl shutdown $(printf '%s\n' "$open" | head -n 1 | cut -f1)"
      return 75
    fi
    echo "$1" >"$(aw_sim_lock).booted" || return 1
  fi
  # in the background: bash runs a trap during wait, but not during a command
  xcrun simctl bootstatus "$1" -b >/dev/null 2>&1 &
  wait $! || { echo "The simulator $2 did not start."; return 1; }
}

# aw_sim_close: close the simulator that aw_sim_boot opened. One that was open before stays open.
aw_sim_close() {
  local booted; booted=$(aw_sim_lock).booted
  [ -s "$booted" ] || return 0
  xcrun simctl shutdown "$(cat "$booted")" >/dev/null 2>&1
  rm -f "$booted"
}

# aw_built_app ROOT PROJECT CONFIG RID: the newest .app of that build. This repo builds into artifacts/bin/<project>/debug_<rid>/
# (Directory.Build.props); a project without that, into its own bin/Debug/<framework>/<rid>/.
aw_built_app() {
  find "$1/artifacts/bin/$(basename "$2" .csproj)" "$1/$(dirname "$2")/bin" -type d -name '*.app' -ipath "*/$3[_/]*" -path "*[_/]$4/*" -prune -exec ls -td {} + 2>/dev/null | head -n 1
}
aw_plist_value() { plutil -extract "$2" raw -o - "$1" 2>/dev/null; }

# aw_build_errors LOG: the distinct compiler and build errors, without the project in brackets
aw_build_errors() { grep -hE '(: |^)error [A-Z]+[0-9]+ ?:|:[0-9]+:[0-9]+: (fatal )?error:|^error:' "$1" | sed -E 's/^[[:space:]]*//; s/ \[[^]]*\]$//' | sort -u | head -n "${2:-20}"; }

# Use the app build's sandbox wrapper and a private module cache.
aw_swift_probe() {
  local t
  for t in swiftc appintentsmetadataprocessor; do
    "$@" xcrun --find "$t" >/dev/null || { echo "Seatbelt cannot find $t"; return 1; }
  done
  "$@" /bin/bash -c '
    set -eu
    scratch=$(mktemp -d)
    trap "find \"\$scratch\" -depth -delete" EXIT
    export CLANG_MODULE_CACHE_PATH="$scratch/clang" SWIFTC_MODULECACHE_PATH="$scratch/swift"
    echo "import AppIntents" | xcrun --sdk iphoneos swiftc -target arm64-apple-ios17.0 \
      -sdk "$(xcrun --sdk iphoneos --show-sdk-path)" -module-cache-path "$scratch/swift" -parse-as-library -c - -o "$scratch/probe.o"
  '
}
