#!/bin/bash
# scripts/mac/macbox.sh: the Mac box. It checks pull requests of this repo on the iPhone simulator of the owner's Mac.
#
#   bash scripts/mac/macbox.sh install      copy these scripts and an example config to ~/.aw-macbox; starts nothing
#   bash scripts/mac/macbox.sh start        load the launchd agent (runs now, at login and after a crash)
#   bash scripts/mac/macbox.sh status       alive?, the job and step now, why it is paused, the last events
#   bash scripts/mac/macbox.sh pause|resume take no new job / go on
#   bash scripts/mac/macbox.sh selftest     tools, login, sandbox, simulator, disk: what works and what to do about the rest
#   bash scripts/mac/macbox.sh once         one pass in the foreground
#   bash scripts/mac/macbox.sh uninstall    stop, remove the agent and the box's simulator; results and config stay
#   bash scripts/mac/macbox.sh agent start|stop|status   a Claude session for what the box can't do itself, kept at work (agent.sh)
#   bash scripts/mac/macbox.sh next         what that session does now: an item, wait, or start the watcher
#
# A request is an open issue with the label for:mac, opened by someone in ALLOWED_AUTHORS, titled exactly
# "[validate] #<PR> <full sha>" or "[validate] main" (lib.sh authorize has every rule). Each pass takes the oldest one, runs
# job.sh, then comments the report, labels mac:pass or mac:fail and closes the issue, in that order. When the problem is this
# Mac's, nothing is posted or labeled: the box pauses and status says what to fix. Between jobs it takes main's FILES.
# Setup and what this does and does not protect: docs/ios/mac-box.md. Exit: 0 ok, 1 no, 2 usage, 3 not a Mac.
set -uo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
# shellcheck source=scripts/mac/lib.sh
. "$HERE/lib.sh"
agent_tick() { :; }   # a self-update from a copy that did not know agent.sh brings it one pass later
# shellcheck source=scripts/mac/agent.sh
[ ! -f "$HERE/agent.sh" ] || . "$HERE/agent.sh"
LABEL=dev.agentic-workflow.macbox
job_pid=
PLIST=$HOME/Library/LaunchAgents/$LABEL.plist
DOMAIN=gui/$(id -u)
FILES="macbox.sh job.sh lib.sh common.sh report.py agent-review.md config.example agent.sh agent-screen.py agent-role.md locks.sh heavy-config.sh"
# repo_path FILE: where the repo keeps it. The simulator lock's files are shared with the rest of the toolkit.
repo_path() { case "$1" in locks.sh | heavy-config.sh) echo "config/lib/$1" ;; *) echo "scripts/mac/$1" ;; esac; }
NO_SANDBOX="WARNING: SANDBOX=0: jobs run WITHOUT Seatbelt and can read everything you can"
# pause_for TEXT [FILE]: TEXT is the box's own words. FILE may hold what a PR's code printed; status shows it marked.
pause_for() {
  echo "$1" >"$MACBOX/STOP"; rm -f "$MACBOX/STOP.detail"
  [ -z "${2:-}" ] || [ ! -f "$2" ] || cp "$2" "$MACBOX/STOP.detail"
  ev "PAUSED: $1"
}
need_authors() { need_key_folder; [ -n "$(echo "$authors" | tr -d ' ')" ] || die "ALLOWED_AUTHORS is empty in $CONF, so nobody can start a job. Put your GitHub login there."; }

# next_job: the oldest request that may run, as its issue number. Each one that may not is noted once and skipped from then on.
next_job() {
  local q n author title rc
  q=$(gh issue list -R "$repo" --label for:mac --state open --limit 200 --json number,author,title \
    -q 'sort_by(.number)[] | [.number, .author.login, .title] | @tsv') || { ev "waiting: GitHub did not answer"; return 1; }
  while IFS=$'\t' read -r n author title; do
    [ -n "$n" ] && [ ! -f "$MACBOX/done/$n" ] || continue
    if [ -z "$(parse_title "$title")" ] && allowed "$author"; then continue; fi   # some other issue for the Mac: not ours
    authorize "$n" </dev/null; rc=$?
    case $rc in
      0) echo "$n"; return 0 ;;
      1) ev "refused: $WHY"; echo refused >"$MACBOX/done/$n" ;;
      *) ev "waiting: $WHY" ;;
    esac
  done <<<"$q"
}

# finish ISSUE: the last job's verdict goes out. The comment comes first and the close last: a crash in between leaves an open
# issue, and the next pass goes on from runs/<sha>/ without building again.
finish() {
  local n=$1 pr sha O v l
  read -r pr sha <"$MACBOX/job"; O=$MACBOX/runs/$sha; v=$(cat "$O/verdict" 2>/dev/null || echo box-error)
  if [ "$v" = box-error ]; then
    if [ "$(free_gb)" -lt 2 ]; then rm -rf "$O"; pause_for "disk: ${sha:0:7} stopped on a full disk; it runs again once there is room"; return 1; fi
    pause_for "${sha:0:7}: $(cat "$O/box-error.txt" 2>/dev/null || echo "the job stopped without a verdict; see $O"). Then: macbox.sh resume" "$O/box-error.detail"
    rm -f "$O/verdict"; return 1
  fi
  if [ "$pr" = main ] && [ "$v" != compile-fail ]; then mkdir -p "$MACBOX/baseline"; cp "$O/fails.txt" "$MACBOX/baseline/fails.txt"; echo "$sha" >"$MACBOX/baseline/sha"; fi
  [ "$n" != 0 ] || return 0
  if [ "$post_reports" = 1 ]; then
    if [ ! -f "$O/posted-$n" ]; then
      gh issue comment "$n" -R "$repo" --body-file "$O/report.md" >/dev/null 2>&1 || { ev "waiting: the report on #$n was not taken"; return 1; }
      touch "$O/posted-$n"
    fi
    l=mac:fail; [ "$v" != pass ] || l=mac:pass
    gh issue edit "$n" -R "$repo" --add-label "$l" >/dev/null 2>&1 || ev "could not label #$n $l: does the repo have that label?"
    gh issue close "$n" -R "$repo" >/dev/null 2>&1 || { ev "waiting: #$n was not closed"; return 1; }
  fi
  mkdir -p "$MACBOX/done"; echo "$sha $v" >"$MACBOX/done/$n"; ev "finished #$n ${sha:0:7}: $v"
  if [ "$agent_review" = 1 ] && command -v claude >/dev/null 2>&1; then   # off by default: it uses the owner's plan
    (cd "$O" && aw_limit 900 claude -p "$(cat "$HERE/agent-review.md")" --allowedTools Read >review.txt 2>&1); ev "model review of ${sha:0:7}: $O/review.txt"
  fi
}

# run_job ISSUE: job.sh in the background, so this shell beats its heart meanwhile and can stop the job when told to
run_job() {
  local rc
  set -m; bash "$HERE/job.sh" "$1" >>"$MACBOX/job.log" 2>&1 & job_pid=$!; set +m
  while kill -0 "$job_pid" 2>/dev/null; do date +%s >"$MACBOX/heartbeat"; agent_tick; sleep 1; done
  wait "$job_pid"; rc=$?; job_pid=; return $rc
}

once() {
  local n rc
  mkdir -p "$MACBOX/done" "$MACBOX/runs"; date +%s >"$MACBOX/heartbeat"
  if grep -q '^disk:' "$MACBOX/STOP" 2>/dev/null && make_room; then rm -f "$MACBOX/STOP"; ev "disk: $(free_gb) GB free, goes on"; fi
  [ ! -f "$MACBOX/STOP" ] || { echo "paused" >"$MACBOX/now"; return 0; }
  # also here: the release can be set up after the box was started
  may_run_prs || { echo "waiting: see status" >"$MACBOX/now"; ev "waiting: $(shared_text)"; return 0; }
  n=$(next_job) || return 0
  if [ -z "$n" ] && [ "$main_hours" -gt 0 ] && [ -z "$(find "$MACBOX/baseline/sha" -mmin "-$((main_hours * 60))" 2>/dev/null)" ]; then n=0; fi
  [ -n "$n" ] || { echo "idle: nothing to do" >"$MACBOX/now"; return 0; }
  if ! make_room; then pause_for "disk: $(free_gb) GB free, a job needs $min_free; it goes on by itself once there is room"; return 0; fi
  if [ "$n" = 0 ]; then echo "job: main, for its own list of reds" >"$MACBOX/now"; else echo "job: #$n" >"$MACBOX/now"; fi
  run_job "$n"; rc=$?
  case $rc in 0) finish "$n" ;; 3) echo refused >"$MACBOX/done/$n" ;; 4) ;; *) ev "job #$n ended with $rc"; pause_for "a job ended with $rc; see $MACBOX/job.log. Then: macbox.sh resume" ;; esac
  echo "idle: the last job is done" >"$MACBOX/now"
}

# self_update: take main's scripts when they differ, all of them or none, and only when they parse; then go on as the new copy
self_update() {
  local f tmp changed=0
  fetch_main || return 0
  tmp=$(mktemp -d "$MACBOX/new.XXXXXX") || return 0
  for f in $FILES; do
    git_ -C "$CLONE" show "refs/heads/main:$(repo_path "$f")" >"$tmp/$f" 2>/dev/null || { rm -rf "$tmp"; return 0; }
    cmp -s "$tmp/$f" "$HERE/$f" || changed=1
  done
  if [ $changed = 1 ]; then
    for f in "$tmp"/*.sh; do bash -n "$f" 2>/dev/null || { ev "main's scripts/mac do not parse ($(basename "$f")): stays on the old copy"; rm -rf "$tmp"; return 0; }; done
    for f in $FILES; do mv -f "$tmp/$f" "$HERE/$f" || { ev "could not write $HERE: stays on the old copy"; rm -rf "$tmp"; return 0; }; done
    rm -rf "$tmp"; ev "took the scripts of main $(main_sha | cut -c1-7)"
    exec bash "$HERE/macbox.sh" loop
  fi
  rm -rf "$tmp"
}

# end_job: ask the job to stop (it ends its own command's processes), and after 15 s end its group the hard way
end_job() {
  local i
  [ -n "$job_pid" ] || return 0
  kill -TERM "$job_pid" 2>/dev/null
  for i in $(seq 30); do kill -0 "$job_pid" 2>/dev/null || return 0; sleep 0.5; done
  kill -KILL -- "-$job_pid" 2>/dev/null
}

loop() {
  # exec keeps the pid, so the new copy finds its own lock
  if [ "$(sed -n 1p "$MACBOX/lock/owner" 2>/dev/null)" != $$ ] && ! aw_lock "$MACBOX/lock"; then echo "the box already runs (pid $aw_lock_pid)"; exit 1; fi

  trap 'end_job; rm -rf "$MACBOX/lock"; echo "stopped" >"$MACBOX/now"; exit 0' TERM INT
  rm -rf "$MACBOX"/new.*
  [ "$(wc -c <"$MACBOX/events.log" 2>/dev/null || echo 0)" -lt 1000000 ] || { tail -n 2000 "$MACBOX/events.log" >"$MACBOX/events.tmp" && mv "$MACBOX/events.tmp" "$MACBOX/events.log"; }
  ev "up (pid $$)"
  while :; do
    self_update; once; agent_tick
    sleep "$poll" & wait $!   # a wait ends at once on TERM, a plain sleep would not
  done
}

running_pid() { local p; p=$(sed -n 1p "$MACBOX/lock/owner" 2>/dev/null); [ -n "$p" ] && [ "$(aw_started "$p")" = "$(sed -n 2p "$MACBOX/lock/owner")" ] && echo "$p"; }
status() {
  local pid age last; pid=$(running_pid)
  if [ -n "$pid" ]; then echo "box: runs (pid $pid)"; else echo "box: does NOT run: bash scripts/mac/macbox.sh start"; fi
  age=$(($(date +%s) - $(cat "$MACBOX/heartbeat" 2>/dev/null || echo 0)))
  if [ -n "$pid" ] && [ "$age" -gt $((poll * 3 + 60)) ]; then echo "heartbeat: ${age}s ago, too old: it hangs. uninstall, then start"; else echo "heartbeat: ${age}s ago"; fi
  [ ! -f "$MACBOX/STOP" ] || echo "PAUSED: $(cat "$MACBOX/STOP")"
  [ ! -f "$MACBOX/STOP" ] || [ ! -f "$MACBOX/STOP.detail" ] || aw_fenced mac-box-error <"$MACBOX/STOP.detail"
  [ "$sandbox" != 0 ] || echo "$NO_SANDBOX"
  may_run_prs || echo "REFUSED: $(shared_text)"
  shared_warnings
  echo "now: $(cat "$MACBOX/now" 2>/dev/null || echo "never ran")"
  # shellcheck disable=SC2012
  last=$(ls -t "$MACBOX"/runs/*/step 2>/dev/null | head -n 1)
  [ -z "$last" ] || echo "last step: $(cat "$last") ($(dirname "$last"))"
  echo "main's reds: from $(cut -c1-7 "$MACBOX/baseline/sha" 2>/dev/null || echo "no run yet")"
  [ ! -d "$MACBOX/agent" ] || agent_cmd status
  echo "last events:"; tail -n 12 "$MACBOX/events.log" 2>/dev/null
  return 0
}

install() {
  local f t
  for t in git gh python3; do command -v "$t" >/dev/null 2>&1 || die "$t is not on PATH"; done
  mkdir -p "$MACBOX/bin" "$MACBOX/runs"; chmod 700 "$MACBOX"
  if [ "$HERE" != "$MACBOX/bin" ]; then for f in $FILES; do cp "$HERE/../../$(repo_path "$f")" "$MACBOX/bin/$f" || die "could not write $MACBOX/bin"; done; fi
  [ -f "$CONF" ] || (umask 077 && cp "$HERE/config.example" "$CONF")
  echo "Copied to $MACBOX. Nothing runs yet. Next:"
  echo " 1. Put your GitHub login in ALLOWED_AUTHORS in $CONF."
  echo " 2. bash scripts/mac/macbox.sh selftest"
  echo " 3. bash scripts/mac/macbox.sh start"
}

start() {
  local path="" t d moved=""
  [ -f "$MACBOX/bin/macbox.sh" ] || die "not installed: bash scripts/mac/macbox.sh install"
  need_authors
  may_run_prs || die "$(shared_text)"
  shared_warnings
  if [ -f "$A/on" ]; then agent_allowed && agent_token_ok || exit 1; echo "$AGENT_RISK"; fi
  # launchd starts an agent with a bare PATH: give it the folders the tools are in now
  for t in git gh dotnet python3 xcodebuild claude tmux; do
    d=$(command -v "$t") || { case $t in claude | tmux) continue ;; esac; die "$t is not on PATH"; }
    d=$(dirname "$d"); case ":$path:" in *":$d:"*) ;; *) path=${path:+$path:}$d ;; esac
  done
  # launchd does not pass your shell's environment on: a moved key folder has to be in the agent, or a job could read it
  [ -z "${AW_IOS_RELEASE_HOME:-}" ] || moved="<key>AW_IOS_RELEASE_HOME</key><string>$(echo "$key_dir" | aw_xml)</string>"
  mkdir -p "$(dirname "$PLIST")"; launchctl bootout "$DOMAIN/$LABEL" >/dev/null 2>&1
  cat >"$PLIST" <<XML
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>Label</key><string>$LABEL</string>
  <key>ProgramArguments</key><array><string>/bin/bash</string><string>$(echo "$MACBOX/bin/macbox.sh" | aw_xml)</string><string>loop</string></array>
  <key>EnvironmentVariables</key><dict>
    <key>PATH</key><string>$(echo "$path:/usr/bin:/bin:/usr/sbin:/sbin" | aw_xml)</string>
    <key>AW_MACBOX_HOME</key><string>$(echo "$MACBOX" | aw_xml)</string>$moved
  </dict>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><true/>
  <key>ThrottleInterval</key><integer>60</integer>
  <key>ExitTimeOut</key><integer>30</integer>
  <key>ProcessType</key><string>Background</string>
  <key>LimitLoadToSessionType</key><string>Aqua</string>
  <key>StandardOutPath</key><string>/dev/null</string>
  <key>StandardErrorPath</key><string>$(echo "$MACBOX/loop.err" | aw_xml)</string>
</dict></plist>
XML
  launchctl bootstrap "$DOMAIN" "$PLIST" || { rm -f "$PLIST"; die "launchd did not take the agent"; }
  echo "started. Look at it with: bash scripts/mac/macbox.sh status"
}

uninstall() {
  local pid u i
  [ ! -f "$MACBOX/agent/on" ] || agent_cmd stop
  pid=$(running_pid); launchctl bootout "$DOMAIN/$LABEL" >/dev/null 2>&1; rm -f "$PLIST"
  for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15; do [ -n "$(running_pid)" ] || break; [ "$i" != 12 ] || kill -TERM "$pid" 2>/dev/null; sleep 2; done
  if launchctl print "$DOMAIN/$LABEL" >/dev/null 2>&1 || [ -n "$(running_pid)" ]; then die "the agent is still there: launchctl bootout $DOMAIN/$LABEL"; fi
  u=$(box_sim) && xcrun simctl delete "$u" >/dev/null 2>&1
  echo "removed the agent and the box's simulator. Config and results stay in $MACBOX; delete that folder to remove them too."
}

selftest() {
  local bad=0 m u
  no_() { echo "$1"; bad=1; }
  if [ -n "$(echo "$authors" | tr -d ' ')" ]; then echo "allowed to start a job: $authors"; else no_ "ALLOWED_AUTHORS is empty in $CONF: put your GitHub login there"; fi
  if gh auth status >/dev/null 2>&1; then echo "gh: signed in"; else no_ "gh: not signed in: gh auth login"; fi
  u=$(gh_push_scopes)
  [ -z "$u" ] || echo "WARNING: gh's token can push code (scopes: $u), and a pull request's app in the simulator can read it. The box needs one that can only read: docs/ios/mac-box.md"
  may_run_prs || no_ "$(shared_text)"
  shared_warnings
  if fetch_main; then echo "repo: $repo at $(main_sha | cut -c1-7)"; else no_ "repo: could not fetch https://github.com/$repo.git"; fi
  rm -rf "$MACBOX/selftest"; mkdir -p "$MACBOX/selftest"
  if ! m=$(aw_unpack "$CLONE" refs/heads/main "$MACBOX/selftest"); then no_ "the tree of main could not be written: $m"
  elif m=$(aw_ios_missing "$MACBOX/selftest" "$project" sim); then echo "Xcode and .NET: ready"; else no_ "$m"; fi
  rm -rf "$MACBOX/selftest"
  if [ "$sandbox" = 0 ]; then echo "$NO_SANDBOX"; elif sandbox_holds; then
    if m=$(sandbox_tools); then echo "Seatbelt: stops a job from reading the denied folders, and the iOS tools run under it"; else no_ "Seatbelt: $m; the box won't run a job"; fi
  else no_ "Seatbelt: does NOT stop a job; the box won't run one"; fi
  if u=$(box_sim); then echo "simulator: $SIM_NAME"; else no_ "simulator: none could be made: xcodebuild -downloadPlatform iOS"; fi
  if [ "$(free_gb)" -ge "$min_free" ]; then echo "disk: $(free_gb) GB free"; else no_ "disk: $(free_gb) GB free, a job needs $min_free"; fi
  [ $bad = 0 ]
}

cmd=${1:-status}
case "$cmd" in install | start | status | pause | resume | selftest | once | uninstall | loop | next | agent) ;; *) sed -n '4,12p' "$0" | sed 's/^# *//' >&2; exit 2 ;; esac
[ "$(uname -s)" = Darwin ] || { echo "This runs on the owner's Mac." >&2; exit 3; }
[ "$cmd" = install ] || load_config
case "$cmd" in
  once) need_authors; agent_tick() { :; }; aw_lock "$MACBOX/lock" || { echo "the box already runs (pid $aw_lock_pid)"; exit 1; }; trap 'rm -rf "$MACBOX/lock"' EXIT; trap 'end_job; exit 143' TERM INT; fetch_main; once ;;
  loop) need_authors; [ ! -f "$HERE/agent.sh" ] || agent_config; loop ;;
  pause) pause_for "by hand. Then: macbox.sh resume" ;;
  resume) rm -f "$MACBOX/STOP"; ev "resumed" ;;
  next) agent_cmd next ;;
  agent) shift; agent_cmd "$@" ;;
  *) "$cmd" ;;
esac
