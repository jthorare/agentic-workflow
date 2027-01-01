# scripts/mac/lib.sh: helpers of the Mac box (macbox.sh, job.sh). Source it, never run it.
# shellcheck shell=bash disable=SC2034
#
# State is outside the repo, in $AW_MACBOX_HOME (default ~/.aw-macbox): config, bin/ (the copy that runs), repo.git (its own
# clone), src/ (the tree of the job), runs/<sha>/, baseline/, done/<issue>, events.log, heartbeat, now, STOP, lock/.
MACBOX=${AW_MACBOX_HOME:-$HOME/.aw-macbox}
CONF=$MACBOX/config
CLONE=$MACBOX/repo.git
SRC=$MACBOX/src
SIM_NAME=aw-macbox
# shellcheck source=scripts/mac/common.sh
. "$HERE/common.sh"

# ev TEXT: one line in events.log. The same text twice in a row is written once: a pass runs every two minutes.
ev() {
  mkdir -p "$MACBOX"
  [ "$(tail -n 1 "$MACBOX/events.log" 2>/dev/null | cut -c13-)" = "$*" ] && return 0
  echo "$(date '+%m-%d %H:%M') $*" | tee -a "$MACBOX/events.log" >&2
}
die() { echo "error: $*" >&2; exit 1; }

load_config() {
  local dev
  # the box's own git reads no config of yours: a job can write it. The job itself gets an environment of its own (boxed).
  export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1 GIT_ATTR_NOSYSTEM=1
  key_dir=$(aw_key_folder) || key_dir=""   # once, here: what runs refuses to start without it (need_key_folder)
  [ -f "$CONF" ] || die "$CONF is missing: bash scripts/mac/macbox.sh install"
  aw_private "$CONF" || die "others can read or write $CONF, and it decides whose code runs here: chmod 600 $CONF"
  repo=$(aw_conf "$CONF" REPO jthorare/agentic-workflow)
  [[ $repo =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]] || die "REPO in $CONF is not owner/name"
  authors=$(aw_conf "$CONF" ALLOWED_AUTHORS | tr ',' ' ' | tr '[:upper:]' '[:lower:]')
  project=$(aw_conf "$CONF" IOS_PROJECT "$IOS_PROJECT_DEFAULT")
  screens=$(aw_conf "$CONF" SCREENS | tr -d ' ')
  test_projects=$(aw_conf "$CONF" TEST_PROJECTS); walk=$(aw_conf "$CONF" WALK 0)
  post_reports=$(aw_conf "$CONF" POST_REPORTS 0); agent_review=$(aw_conf "$CONF" AGENT_REVIEW 0); sandbox=$(aw_conf "$CONF" SANDBOX 1)
  let_apps_read_key=$(aw_conf "$CONF" LET_PR_APPS_READ_MY_RELEASE_KEY 0)
  main_hours=$(num MAIN_EVERY_HOURS 24); poll=$(num POLL 120); min_free=$(num MIN_FREE_GB 20); keep_runs=$(num KEEP_RUNS 20)
  build_min=$(num BUILD_MINUTES 60); test_min=$(num TEST_MINUTES 30); settle=$(num SETTLE_SECONDS 8)
  dev=$(aw_conf "$CONF" DEVELOPER_DIR); if [ -n "$dev" ]; then export DEVELOPER_DIR="$dev"; fi
}
num() { local v; v=$(aw_conf "$CONF" "$1" "$2"); case "$v" in *[!0-9]*) die "$1 in $CONF is not a whole number" ;; esac; echo "$v"; }

need_key_folder() {
  [ -n "$key_dir" ] || die "AW_IOS_RELEASE_HOME is ${AW_IOS_RELEASE_HOME:-unset}, which is no folder this box can deny to a job. Fix it, then start again."
}
# has_release: 0 when this macOS user also holds the TestFlight release: its hourly agent, or its key or config. A PR's app in
# the simulator runs outside the sandbox and reads what this user reads.
has_release() {
  local d
  [ ! -e "$HOME/Library/LaunchAgents/dev.agentic-workflow.ios-release.plist" ] || return 0
  for d in "$key_dir" "$HOME/.aw-ios-release"; do
    [ -z "$d" ] || { [ ! -e "$d/AuthKey.p8" ] && [ ! -e "$d/release.conf" ]; } || return 0
  done
  return 1
}
may_run_prs() { ! has_release || [ "$let_apps_read_key" = 1 ]; }
shared_text() {
  echo "this macOS user holds the TestFlight release (its key, config or hourly agent), and a pull request's app in the simulator can read it. Run the box as another macOS user (docs/ios/mac-box.md), or set LET_PR_APPS_READ_MY_RELEASE_KEY=1 in $CONF"
}
# gh_push_scopes: the scopes of gh's token when they let it push code, else nothing. Only classic and sign-in tokens list
# their scopes. A fine-grained one says nothing about itself, so nothing is guessed.
gh_push_scopes() {
  local u
  u=$(gh api -i user 2>/dev/null | tr -d '\r' | sed -n 's/^[Xx]-[Oo][Aa]uth-[Ss]copes: *//p')
  case ", $u," in *", repo,"* | *", public_repo,"*) printf '%s\n' "$u" ;; esac
}
# shared_warnings: what else this user holds that such an app can read. Many people have these, so it is said, not refused.
shared_warnings() {
  if has_release && may_run_prs; then echo "WARNING: LET_PR_APPS_READ_MY_RELEASE_KEY=1: a pull request's app in the simulator can read the TestFlight release's key"; fi
  if grep -qs "PRIVATE KEY" "$HOME"/.ssh/*; then echo "WARNING: ~/.ssh holds a private key, and a pull request's app in the simulator can read it"; fi
  if [ -s "$HOME/.git-credentials" ] || [ -s "$HOME/.config/git/credentials" ]; then echo "WARNING: this user has a git credentials file, and a pull request's app in the simulator can read it"; fi
}

# the repo is public: git_ (common.sh) uses no login, and leaves none where a job could find it
fetch_main() {
  [ -d "$CLONE" ] || git_ clone -q --bare "https://github.com/$repo.git" "$CLONE" 2>/dev/null || return 1
  git_ -C "$CLONE" fetch -q origin "+refs/heads/main:refs/heads/main" 2>/dev/null
}
main_sha() { git_ -C "$CLONE" rev-parse -q --verify 'refs/heads/main^{commit}' 2>/dev/null; }

# parse_title TITLE: "<pr> <sha>" for exactly "[validate] #<pr> <40-character sha>", "main" for exactly "[validate] main"
parse_title() {
  if [[ $1 =~ ^\[validate\]\ \#([1-9][0-9]{0,8})\ ([0-9a-f]{40})$ ]]; then echo "${BASH_REMATCH[1]} ${BASH_REMATCH[2]}"
  elif [ "$1" = "[validate] main" ]; then echo main; fi
}
allowed() { case " $authors " in *" $(echo "$1" | tr '[:upper:]' '[:lower:]') "*) return 0 ;; esac; return 1; }

# authorize ISSUE: may this request run, as GitHub has it right now? 0 and REQUEST="main" or "<pr> <sha>"; 1 and WHY when not;
# 2 and WHY when GitHub did not answer (asked again on the next pass). The one gate between a public repo and this Mac: it
# is called when the queue is read and once more right before the checkout.
authorize() {
  local n=$1 line state author title renames pr sha fork owner name head
  REQUEST=; WHY="GitHub did not answer about #$n"
  line=$(gh issue view "$n" -R "$repo" --json state,author,title -q '[.state, .author.login, .title] | @tsv') || return 2
  IFS=$'\t' read -r state author title <<<"$line"
  [ "$state" = OPEN ] || { WHY="#$n is not open"; return 1; }
  allowed "$author" || { WHY="#$n: author ${author:-unknown} is not in ALLOWED_AUTHORS"; return 1; }
  REQUEST=$(parse_title "$title")
  [ -n "$REQUEST" ] || { WHY="#$n is not titled [validate] #<PR> <full sha> or [validate] main"; return 1; }
  # anyone who can write to the repo can edit a title, so a title that changed is no longer its author's word
  renames=$(gh api "repos/$repo/issues/$n/events?per_page=100" --paginate -q '[.[] | select(.event == "renamed")] | length') || return 2
  [ -n "$renames" ] || return 2
  ! echo "$renames" | grep -v '^0$' >/dev/null || { WHY="#$n: its title was changed after it was opened; open a new issue"; return 1; }
  [ "$REQUEST" != main ] || return 0
  pr=${REQUEST% *}; sha=${REQUEST#* }
  line=$(gh pr view "$pr" -R "$repo" --json state,isCrossRepository,headRepositoryOwner,headRepository,headRefOid \
    -q '[.state, (.isCrossRepository | tostring), (.headRepositoryOwner.login // "-"), (.headRepository.name // "-"), .headRefOid] | @tsv') || return 2
  IFS=$'\t' read -r state fork owner name head <<<"$line"
  [ -n "$head" ] || return 2
  [ "$state" = OPEN ] || { WHY="#$n: PR $pr is $state"; return 1; }
  if [ "$fork" != false ] || [ "$(echo "$owner/$name" | tr '[:upper:]' '[:lower:]')" != "$(echo "$repo" | tr '[:upper:]' '[:lower:]')" ]; then
    WHY="#$n: PR $pr is not from a branch of $repo"; return 1
  fi
  [ "$head" = "$sha" ] || { WHY="#$n: PR $pr's head is now $head, not $sha; open a new issue"; return 1; }
}

free_gb() { df -Pk "$MACBOX" | awk 'NR == 2 { print int($4 / 1048576) }'; }
# make_room: drop the last job's tree and all but the newest KEEP_RUNS runs; 1 when MIN_FREE_GB is still not free
make_room() {
  # shellcheck disable=SC2012
  ls -1dt "$MACBOX"/runs/*/ 2>/dev/null | tail -n "+$((keep_runs + 1))" | while IFS= read -r d; do rm -rf "$d"; done
  [ "$(free_gb)" -ge "$min_free" ] && return 0
  rm -rf "$SRC"
  [ "$(free_gb)" -ge "$min_free" ]
}

# ---- what a job runs in ----
real() { (cd "$1" 2>/dev/null && pwd -P) || echo "$1"; }
# write_profile FILE [RESULTS]: the Seatbelt profile of a job. Everything is allowed but: the folders and the services that
# hold keys and logins; writing what starts programs later (launchd agents, your git config); connecting to tmux; and writing
# in the box's own folder, where only the tree of the job and RESULTS (its test results) stay open. So what the box reads
# back without a sandbox (its scripts, this profile, the report it posts, the Claude session's settings) is out of a job's
# reach. A later rule wins. Seatbelt compares resolved paths, so a denied link is named twice: as it is and where it leads.
# RESULTS is named under the box's folder and never resolved: a job can put a link there.
write_profile() {
  local d h m; h=$(real "$HOME")
  [ -n "$key_dir" ] || return 1
  mkdir -p "$MACBOX/denied"; echo "a job must not read this" >"$MACBOX/denied/probe"; m=$(real "$MACBOX")
  {
    echo "(version 1)"; echo "(allow default)"
    echo "(deny file-write* (subpath \"$m\"))"
    echo "(allow file-write* (subpath \"$m/src\"))"
    [ -z "${2:-}" ] || echo "(allow file-write* (subpath \"$m/${2#"$MACBOX"/}\"))"
    aw_sb_common "$h"
    echo "(deny network-outbound (remote unix-socket (subpath \"$m/agent\")))"
    { printf '%s\n' "$m/denied" "$key_dir"
      aw_conf "$CONF" DENY_READ | tr ',' '\n' | sed -e 's/^ *//' -e 's/ *$//' -e "s#^~/#$h/#"; } | aw_sb_deny "file-read* file-write*"
  } >"$1"
  grep -qF "(deny file-read* file-write* (subpath \"$key_dir\"))" "$1"
}
# boxed COMMAND...: run it with a small, named environment (no token, no ssh agent, nothing that names the key folder), under
# Seatbelt. No build server may outlive the job.
boxed() {
  local e
  e=(env -i "HOME=$HOME" "PATH=$PATH" "TMPDIR=${TMPDIR:-/tmp}" LANG=en_US.UTF-8 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
    MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0 UseSharedCompilation=false)
  if [ -n "${DEVELOPER_DIR:-}" ]; then e+=("DEVELOPER_DIR=$DEVELOPER_DIR"); fi
  if [ -n "${DOTNET_ROOT:-}" ]; then e+=("DOTNET_ROOT=$DOTNET_ROOT"); fi
  # why: the round before a release compiles the whole app (docs/ios/testflight.md)
  if [ -n "${AwSimulatorAot:-}" ]; then e+=("AwSimulatorAot=$AwSimulatorAot"); fi
  if [ "$sandbox" = 0 ]; then "${e[@]}" "$@"; else "${e[@]}" sandbox-exec -f "$MACBOX/job.sb" "$@"; fi
}
# sandbox_holds [RESULTS]: write the profile; it really stops a read, tried on a probe file and both keychain folders before each job
sandbox_holds() {
  [ "$sandbox" = 0 ] && return 0
  write_profile "$MACBOX/job.sb" "${1:-}" || return 1
  boxed /bin/cat "$(real "$MACBOX")/bin/config.example" >/dev/null 2>&1 || return 1
  ! boxed /bin/cat "$(real "$MACBOX")/denied/probe" >/dev/null 2>&1 || return 1
  aw_sb_keychains_closed boxed
}
# sandbox_tools: 1 and the name when a tool that works outside the profile does not work inside it. Call it after sandbox_holds.
sandbox_tools() {
  local t a
  [ "$sandbox" = 0 ] && return 0
  for t in xcodebuild xcrun dotnet; do
    case $t in xcodebuild) a="-version" ;; xcrun) a="--find actool" ;; *) a="--version" ;; esac
    # shellcheck disable=SC2086
    if "$t" $a >/dev/null 2>&1 && ! boxed "$t" $a >/dev/null 2>&1; then echo "$t does not run under Seatbelt"; return 1; fi
  done
}

# sim_shot UDID FILE: a picture of the simulator's lit screen. An iPhone Duo has two screens and simctl shoots the inner one, which is black
# while the phone is closed. So with two screens it takes the first one that is not blank.
# simctl's own words stay on stderr: the walk reports the last line when a picture fails.
sim_shot() {
  local d all
  all=$(xcrun simctl io "$1" enumerate 2>/dev/null | awk '
    /^Port:/ { if (fb && cls == "0") print u; u = ""; fb = 0; cls = "" }
    /UUID:/ && u == "" { u = $2 }
    /Port Identifier: com.apple.framebuffer.display/ { fb = 1 }
    /Display class:/ { cls = $3 }
    END { if (fb && cls == "0") print u }')
  if [ "$(echo "$all" | grep -c .)" -lt 2 ]; then xcrun simctl io "$1" screenshot "$2" >/dev/null; return; fi
  for d in $all; do
    xcrun simctl io "$1" screenshot --display="$d" "$2" >/dev/null || return 1
    python3 -I "$HERE/report.py" blank "$2" || return 0
  done
}

# box_sim: the udid of the box's own simulator, made when missing. The owner's simulators are never used.
box_sim() {
  local u pick
  u=$(xcrun simctl list devices -j 2>/dev/null | python3 -I -c '
import json, sys
for v in json.load(sys.stdin).get("devices", {}).values():
    for d in v:
        if d["name"] == sys.argv[1] and d.get("isAvailable", True): print(d["udid"]); sys.exit()' "$SIM_NAME" 2>/dev/null)
  if [ -z "$u" ]; then
    pick=$(aw_sim_pick "" newest); [ -n "$pick" ] || return 1
    u=$(xcrun simctl create "$SIM_NAME" "$(echo "$pick" | cut -f4)" "$(echo "$pick" | cut -f3)" 2>/dev/null)
  fi
  [ -n "$u" ] && echo "$u"
}
