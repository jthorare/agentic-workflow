#!/usr/bin/env bash
# scripts/main-watch.sh — keeps watch on main (docs/teams/protocol.md section 6). The linux computer only (Linux: it needs
# flock). It needs no agent: plain git, dotnet, jq and gh.
#
#   scripts/main-watch.sh [--repo DIR]     one pass of the loop over the merges since the last pass
#   scripts/main-watch.sh --full           the full run on the newest main: every part of scripts/ci/full-run.json
#   scripts/main-watch.sh --tick           what the timer runs: starts the full run when it is due, then a pass
#   scripts/main-watch.sh --install-timer      a systemd timer of the user, every 5 minutes, running in its own worktree
#   scripts/main-watch.sh --uninstall-timer    stops the timer and a run it started, and deletes its two files
#   scripts/main-watch.sh --verdict FILE SHA   says whether a full run's result file proves that commit good (writes nothing)
#
# The full run is due every 6 hours when main moved. Green: it pushes the tag good/<yyyymmdd>T<hhmm>Z (seam 6) and writes
# `good` with the full sha and the counts on State of main. Green needs proof: the run writes result.tsv in its log folder
# (the parts, test projects and bash suites it must run, then what each did), and only a complete file is good. A part with
# no result, a project that ran no test or a line that can't be read is not. Red: no tag; what is new is searched for since the last tag.
# After 24 hours without a good version --tick opens the issue `[main] no good version for <n> h`. The full run has its own
# worktree and lock, so it doesn't stop the passes.
#
# The timer is a timer of the user: without linger (loginctl enable-linger) it runs only while the user is logged in.
#
# How it waits: every build and test goes through heavy. The timer's tick and each full run are a heavy session of their
# own, so they don't queue behind the builds of an agent session. A pass run by hand in a session does: one heavy job at a
# time per session. All still share the computer's slots (one for the whole-solution build, the light ones for a test
# project). heavy gives up after 90 minutes, then this ends with exit 75 and the next run tries again.
# A part of full-run.json with "each" takes a heavy entry per item and gives the slot back in between: the style check
# runs project by project in a light slot, so a big build never waits for all of it (#6254).
#
# One pass builds the newest origin/main. It built: main-builds moves to it, forward only and never forced. Then it runs the
# tests of the projects that changed (with all that reference them; a change to a shared build file runs all). A change in
# docs/, scripts/ or skills/ runs no test here: the full run covers those.
#
# The full run reruns and searches the same way, with the newest good version as the base. A test that fails and then passes
# doesn't stop a good version: the `good` comment names it as flaky.
#
# A post needs proof taken after the search. Main is broken or red only when the head fails again with the same item and the
# base, run now, passes it (or ran all its tests and doesn't have it). A commit is named only when it fails again and its
# parent passes. Otherwise the post says the cause is not found yet. Without such proof nothing is posted: a base that
# built before and doesn't now is a fault of the computer. A test that fails at the base too stays unposted for two passes
# and is then taken as known. A test run that hits its time limit is a failed test.
#
# Nothing is blamed on one look. A build that fails is built again. A test that fails now and did not in the last pass is run
# again: passing then, it is flaky, goes to flaky.log and is not reported. A test that fails at the last tested commit too is
# older than the batch and names nobody. Only what is left is searched for by halves and reported: one open issue with the
# label main:red, and a `broken` or `red` comment on State of main.
#
# Main is `broken` when both builds of the head fail with the same first error, whatever it is called, and the base builds.
# When the computer is the likelier cause (no SDK or workload, a package or feed out of reach, a missing tool, a kill, a full
# disk, no error line, two different errors) the post is a plain note that this computer can't build that commit. Every build
# restores in locked mode, and a build that changes files doesn't move main-builds. Test runs have a short TMPDIR of their own
# under /tmp, which is removed at the end.
#
# A fault of the computer (no heavy slot, a full disk, the NuGet feed, a killed or timed out job) is no result of main: the
# pass ends and the next one tries again. After 3 in a row, one comment on State of main says that the loop can't run.
# A comment or issue that could not be sent waits in the outbox, and a refused push is remembered: the next pass tries only
# that again.
#
#   --repo DIR          the clone to work from (default: this script's). Its main folder is never checked out or written
#   --github OWNER/REPO where issues and comments go (default: from origin's address)
#   --state-issue N     the State of main issue (default 6031)
#
# State, logs and the worktree live in $AW_STATE_DIR/main-watch. Builds go through heavy. Under 10 GB free disk it stops
# before it starts a build. Passes run one at a time; a second one leaves at once.
# Exit: 0 done (also a red main, once reported) or nothing to do, 2 usage or something it could not send or do, 75 a fault of
# the computer.
#
# The whole script is one { } block, so bash has parsed all of it before an update of the file can reach a run.
{
set -uo pipefail
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
REPO=$(dirname "$HERE") GITHUB="" STATE_ISSUE=6031
# affected: the test projects a change can reach
# shellcheck source=ci/affected-tests.sh
. "$HERE/ci/affected-tests.sh" || exit 75 # without it a pass would test nothing and say green
MIN_FREE_GB=10
STATE_DIR=${AW_STATE_DIR:-$HOME/.agentic-workflow}
W=$STATE_DIR/main-watch
TREE=$W/loop
FULL_EVERY=$((6 * 3600))
UNITS=${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user
UNIT=sindri-main-watch

say() { echo "main-watch: $*"; }
die() { say "$1" >&2; exit "${2:-2}"; }
usage() { echo "usage: scripts/main-watch.sh [--full|--tick|--install-timer|--uninstall-timer|--verdict FILE SHA] [--repo DIR] [--github OWNER/REPO] [--state-issue N]" >&2; exit 2; }
# verdict <result file> <sha> [run id]: 0 only when the file proves that commit good. Else it prints why, one reason a
# line. It reads nothing but the file. Its first line names the commit and the run, its last line ends the run.
verdict() {
  [ -r "$1" ] || { echo "no result file"; return 1; }
  awk -F'\t' -v sha="$2" -v id="${3:-}" '
    function no(why) { print why; bad = 1 }
    NR == 1 { if ($1 != "run" || NF != 3 || $2 != sha || (id != "" && $3 != id)) no("the file is not of this run of " sha); id = $3; next }
    ends { no("a line after the end of the run") }
    $1 == "expect" && NF == 3 && ($3 == "build" || $3 == "tests" || $3 == "run") { kind[$2] = $3; next }
    $1 == "suite" && NF == 2 && $2 != "" { suite[$2] = 1; next }
    $1 == "done" && NF == 5 {
      if ($5 != id) no($2 " has a result of another run")
      if ($2 in rc) no($2 " has two result lines")
      rc[$2] = $3; tests[$2] = $4; next }
    $1 == "pass" && NF == 2 { passed[$2] = 1; next }
    $1 == "ran" && NF == 2 { counts++; ran = $2; next }
    $1 == "fail" && NF == 3 { failed[$2 FS $3] = 1; failures[$2]++; next }
    $1 == "again" && NF == 3 { proven[$2 FS $3] = 1; next }
    $1 == "end" && NF == 2 && $2 == id { ends++; next }
    { no("a line that is not understood: " $0) }
    END {
      n = split("build packages bash-suites hook-contract-judge hook-contract-sindri format binaries gate-checks lane-cap aot-smokes cutover-prove scaffold-e2e tla", fixed, " ")
      for (i = 1; i <= n; i++) if (!(fixed[i] in kind)) no("the part " fixed[i] " is not in the list")
      for (p in kind) {
        if (kind[p] == "tests") projects++
        if (!(p in rc)) { no(p " has no result"); continue }
        if (rc[p] != "0" && !((p in failures) && rc[p] ~ (kind[p] == "tests" ? "^[12]$" : "^1$"))) no(p " ended with " rc[p])
        if (kind[p] == "tests" && tests[p] !~ /^[1-9][0-9]*$/) no(p " passed no test that can be counted")
      }
      for (p in rc) if (!(p in kind)) no(p " was not expected")
      if (!projects) no("no test project is in the list")
      for (s in suite) { suites++; if (!(s in passed) && !(("bash-suites" FS s) in proven)) no("no pass of the suite " s) }
      if (!suites) no("no bash suite is in the list")
      else if (counts != 1 || ran != suites) no("the bash suites did not say that they ran all " suites)
      for (k in failed) { w = k; sub(FS, " ", w); if (!(k in proven) || w ~ /^[^ ]+ \(/) no("failed: " w) }
      if (ends != 1) no("the run has no end line")
      exit bad
    }' "$1"
}

MODE=pass
while [ $# -gt 0 ]; do
  case "$1" in
    --full | --tick | --install-timer | --uninstall-timer) MODE=${1#--}; shift; continue ;;
    --verdict) [ $# = 3 ] || usage; verdict "$2" "$3"; exit ;;
    -h | --help) sed -n '2,/^# The whole script/{/^# The whole script/d;s/^# \{0,1\}//;p;}' "${BASH_SOURCE[0]}"; exit 0 ;;
    --repo | --github | --state-issue) [ $# -ge 2 ] || usage ;;
    *) usage ;;
  esac
  case "$1" in --repo) REPO=$2 ;; --github) GITHUB=$2 ;; --state-issue) STATE_ISSUE=$2 ;; esac
  shift 2
done
if [ "$MODE" = uninstall-timer ]; then
  systemctl --user disable --now "$UNIT.timer" > /dev/null 2>&1
  # a run that is on its way could still push a tag
  systemctl --user stop "$UNIT.service" "$UNIT-full.service" > /dev/null 2>&1
  rm -f "$UNITS/$UNIT.service" "$UNITS/$UNIT.timer"
  systemctl --user daemon-reload || die "systemctl --user daemon-reload failed"
  say "the timer is gone"; exit 0
fi
# the timer's runs are heavy sessions of their own, however they were started. The jobs they start don't inherit it.
case "$MODE" in tick | full) export AW_HEAVY_SESSION_PID=$$ ;; esac
JOB=(env -u AW_HEAVY_SESSION_PID)
# "${LIMITED[@]}" <minutes>m <command>: the time limit of a step, inside its heavy entry so that waiting doesn't count.
# 124: it ran into the limit; timeout alone answers 137 when it had to KILL. The step has a process group of its own, so
# that all of it can be stopped without stopping this shell (set -m, which also keeps the step open to interrupts).
# The whole group goes at the limit, and when heavy ends the job: heavy signals only its own group, and it KILLs that
# 5 s after TERM, so end() has less than that.
# shellcheck disable=SC2016
LIMITED=(bash -c 'set -m; timeout -k 30 "$0" "$@" & p=$!; set +m
end() { trap "" TERM INT HUP; kill -TERM -- -$p; for i in {1..15}; do kill -0 -- -$p || break; sleep 0.1; done; kill -KILL -- -$p; exit 143; }
trap "end 2> /dev/null" TERM INT HUP
wait $p; rc=$?
[ $rc != 137 ] || ! awk -v s=$SECONDS -v m="${0%m}" "BEGIN { exit !(s >= m * 60) }" || rc=124
[ $rc != 124 ] || kill -KILL -- -$p 2> /dev/null
exit $rc')
for c in git jq gh flock; do command -v "$c" > /dev/null || die "$c is missing"; done

# Neither git nor gh, nor anything they leave running, keeps the lock; a call over the network has a time limit.
git() {
  case " $* " in
    *" fetch "* | *" push "* | *" ls-remote "*) timeout 300 git "$@" 9>&- ;;
    *) command git "$@" 9>&- ;;
  esac
}
gh() { timeout 120 gh "$@" 9>&-; }

if [ -z "$GITHUB" ]; then
  GITHUB=$(git -C "$REPO" remote get-url origin 2> /dev/null | sed -nE 's#.*github\.com[:/]([^/]+/[^/]+)$#\1#p' | sed 's/\.git$//')
  [ -n "$GITHUB" ] || die "origin is no GitHub address: pass --github"
fi
HEAVY=$STATE_DIR/bin-r1b/heavy
[ -x "$HEAVY" ] || HEAVY=$HERE/heavy.sh
# tests must not reach the owner's terminal, display or Sindri
unset TMUX TMUX_PANE TMUX_TMPDIR DISPLAY WAYLAND_DISPLAY REX_BLOCK AW_SINDRI_HOME AW_SINDRI_PORT AW_SINDRI_CHILD \
  AW_SINDRI_LAUNCH AW_LAUNCHER_CONFIG
for v in $(env | sed -n 's/^\(AW_META[A-Za-z0-9_]*\)=.*/\1/p'); do unset "$v"; done
# A test that forgets its own Sindri home or port must not reach the real one: an empty scratch home, and a port where
# nothing listens.
export AW_SINDRI_HOME=$W/sindri-home
[ "$MODE" != full ] || AW_SINDRI_HOME=$W/sindri-home-full
# nothing of the caller narrows the bash suites
unset BASH_TESTS_ROOT BASH_TESTS_EXCLUDED BASH_TESTS_SERIAL
port=7499
while (exec 3<> "/dev/tcp/127.0.0.1/$port") 2> /dev/null; do port=$((port - 1)); done
export AW_SINDRI_PORT=$port

mkdir -p "$W/stubs" "$W/outbox" || die "can't make $W"
# the clone's main folder, also when --repo is a worktree of it: only git's own commands run there, never a checkout
REPO=$(dirname "$(git -C "$REPO" rev-parse --path-format=absolute --git-common-dir)") || die "$REPO is no git repository"
# no model and no GitHub call can come from a test: these names fail at once
real_claude=$(command -v claude) || real_claude=
for c in claude codex cursor-agent agy gh; do
  printf '#!/bin/sh\necho "main-watch stub: %s is off" >&2\nexit 97\n' "$c" > "$W/stubs/$c" && chmod +x "$W/stubs/$c"
done
# why: mods.test.sh checks the mods with "claude plugin validate|test", which call no model. Only these two go through, and
# only with a HOME that exists and isn't the owner's, also not through a link
if [ -n "$real_claude" ] && [ "$real_claude" != "$W/stubs/claude" ]; then
  # shellcheck disable=SC2016  # the stub reads its own arguments
  printf '#!/bin/sh\ncase "$1 $2" in\n  "plugin validate" | "plugin test") [ ! -d "$HOME" ] || [ "$HOME" -ef %s ] || exec env -u CLAUDE_CONFIG_DIR -u ANTHROPIC_API_KEY -u ANTHROPIC_AUTH_TOKEN -u CLAUDE_CODE_OAUTH_TOKEN %s "$@" ;;\nesac\necho "main-watch stub: claude is off" >&2\nexit 97\n' \
    "$(printf %q "$HOME")" "$(printf %q "$real_claude")" > "$W/stubs/claude"
fi

# --- what is posted: it waits in the outbox until both steps went through ---
# the repo is public: no path of this computer in anything posted
scrub() {
  local text host
  text=$(cat) host=$(hostname)
  text=${text//"$TREE"/<tree>}
  text=${text//"$W"/<watch>}
  text=${text//"$HOME"/<home>}
  printf '%s\n' "${text//"$host"/<host>}"
}

# queue <title or empty> <body file>: with a title it is an issue (or a comment on the open one) and a comment on State of
# main, without one only the comment.
queue() {
  local entry=$W/outbox.new.$$ name
  name=$(date -u +%Y%m%dT%H%M%S%N)
  mkdir -p "$entry" || die "can't make $entry"
  scrub < "$2" > "$entry/body"
  [ -z "$1" ] || echo "$1" | tr -d '@' | scrub | cut -c1-200 > "$entry/title"
  [ -z "${3:-}" ] || echo "$3" > "$entry/reasons"
  mv "$entry" "$W/outbox/$name" || die "can't queue the post"
}

send() { # entry folder
  local issue
  if [ -f "$1/pr" ]; then
    gh pr comment "$(cat "$1/pr")" -R "$GITHUB" --body-file "$1/body" > /dev/null
    return
  fi
  if [ -f "$1/title" ] && [ ! -f "$1/issue.done" ]; then
    issue=$(gh issue list -R "$GITHUB" --label main:red --state open --json number --jq '.[0].number // empty') || return 1
    if [ -n "$issue" ]; then
      gh issue comment "$issue" -R "$GITHUB" --body-file "$1/body" > /dev/null || return 1
    else
      gh issue create -R "$GITHUB" --title "$(cat "$1/title")" --label main:red --label team:linux --body-file "$1/body" \
        > /dev/null || return 1
    fi
    : > "$1/issue.done"
  fi
  if [ -f "$1/reasons" ]; then send_reasons "$1"; return; fi
  gh issue comment "$STATE_ISSUE" -R "$GITHUB" --body-file "$1/body" > /dev/null
}
# the same reasons on another commit edit the comment that says them already
send_reasons() { # entry folder
  local hash="" id="" url
  read -r hash id < "$W/nogood" 2> /dev/null
  if [ "$hash" = "$(cat "$1/reasons")" ] && [ -n "$id" ] \
    && gh api -X PATCH "repos/$GITHUB/issues/comments/$id" -F "body=@$1/body" > /dev/null; then return 0; fi
  url=$(gh issue comment "$STATE_ISSUE" -R "$GITHUB" --body-file "$1/body") || return 1
  echo "$(cat "$1/reasons") $(sed -n 's/.*#issuecomment-\([0-9]*\).*/\1/p' <<< "$url")" > "$W/nogood"
}

flush_outbox() { # oldest first. A post about main that doesn't go through stops the rest; a note doesn't. One sender at a time.
  (
    flock 6
    local entry tries bad=0
    for entry in "$W/outbox"/*; do
      [ -d "$entry" ] || continue
      if ! send "$entry"; then
        say "could not post to GitHub: it waits for the next pass" >&2
        [ -f "$entry/pr" ] || exit 1
        # a locked or deleted pull request never takes its note
        tries=$(($(cat "$entry/tries" 2> /dev/null || echo 0) + 1))
        echo "$tries" > "$entry/tries"
        if [ "$tries" -ge 3 ]; then
          { mkdir -p "$W/aside" && mv "$entry" "$W/aside/"; } || die "can't put a note aside"
          say "the note on #$(cat "$W/aside/${entry##*/}/pr") failed 3 times: put aside in $W/aside" >&2
        else bad=1; fi
        continue
      fi
      rm -f -- "$entry/body" "$entry/title" "$entry/issue.done" "$entry/pr" "$entry/tries" "$entry/reasons"
      rmdir -- "$entry"
    done
    exit "$bad"
  ) 6> "$W/outbox.lock"
}

# A note on a pull request, once. The check can be wrong for a stacked one, so it is a question: nothing is red.
note_view_version() { # pr, sha, what the check said
  local entry=$W/outbox.new.$$ name
  [ ! -f "$W/noted/$1" ] || return 0
  name=$(date -u +%Y%m%dT%H%M%S%N)
  mkdir -p "$entry" "$W/noted" || die "can't make $entry"
  {
    printf 'Team: linux | news\n\nA note from the loop on main, about the view version after the merge of this pull request (%s):\n\n' "${2:0:12}"
    echo "$3" | block
    printf '\nDo you change view rows? Then this needs a number of its own. A stacked pull request can show this wrongly: then nothing is to do.\n'
  } | scrub > "$entry/body"
  echo "$1" > "$entry/pr"
  mv "$entry" "$W/outbox/$name" || die "can't queue the note"
  : > "$W/noted/$1"
}


# a fault of the computer: no result, try again, and say so once when it keeps happening. Passes and full runs count apart.
fault() {
  note_fault "$1"
  exit 75
}
note_fault() {
  local n
  local n kind=pass
  [ "$MODE" != full ] || kind=full
  say "can't run: $1" >&2
  n=$(($(cat "$W/faults.$kind" 2> /dev/null || echo 0) + 1))
  echo "$n" > "$W/faults.$kind"
  if [ "$n" -ge 3 ] && [ ! -f "$W/faults.$kind.told" ]; then
    {
      printf "Team: linux | news\n\nThe loop on linux can't run: %s times in a row a %s ended with a fault of the computer. The last one:\n\n" \
        "$n" "$([ $kind = full ] && echo 'full run' || echo pass)"
      echo "$1" | block
    } > "$W/fault.$kind.md"
    queue "" "$W/fault.$kind.md"
    : > "$W/faults.$kind.told"
    flush_outbox
  fi
  # a full run that faulted is due again at once, the first two times
  [ "$kind" != full ] || [ "$n" -ge 3 ] || rm -f "$W/full.started"
}
no_fault() { rm -f "$W/faults.$1" "$W/faults.$1.told"; }
machine_fault() { # exit code, log
  case "$1" in 3 | 75 | 124 | 127 | 130 | 137 | 143) return 0 ;; esac
  grep -qE 'NU1301|Unable to load the service index' "$2" 2> /dev/null || out_of_space "$2"
}
# the text alone proves nothing, a test can print it: the disk or /dev/shm has to be nearly full right now
out_of_space() { # log
  grep -q 'No space left on device' "$1" 2> /dev/null \
    && df -Pm "$W" /dev/shm 2> /dev/null | awk 'NR > 1 && $4 < 512 { full = 1 } END { exit !full }'
}

free_gb() { df -Pk "$W" | awk 'NR == 2 { print int($4 / 1048576) }'; }
need_disk() {
  [ "$(free_gb)" -ge "$MIN_FREE_GB" ] && return 0
  [ ! -d "$TREE" ] || { say "low disk: cleaning the loop's own build" >&2; (cd "$TREE" && AW_HEAVY_STATUS_FD=3 "$HEAVY" --light "${LIMITED[@]}" 15m dotnet clean AgenticWorkflow.slnx -c Release 3>&2 > /dev/null 2>&1 9>&-); }
  local free; free=$(free_gb)
  [ "$free" -ge "$MIN_FREE_GB" ] || fault "$free GB free on the disk, $MIN_FREE_GB needed"
}
# A short TMPDIR of the run's own: a unix socket path has about 107 bytes, and the suites and tmux add their folders to it.
# The name is none of those that the leak checks of other runs watch in /tmp. It is removed when the run ends.
# a killed run leaves its folder in memory: remove one only when the run that made it is gone
sweep_shm() {
  local d pid
  for d in /dev/shm/mw.????; do
    [ -O "$d" ] && [ ! -L "$d" ] && pid=$(cat "$d/.owner" 2> /dev/null) && [[ $pid =~ ^[0-9]+$ ]] || continue
    [ -d "/proc/$pid" ] || find "$d" -delete 2> /dev/null
  done
}
own_tmp() {
  RUN_TMP=$(mktemp -d "${AW_MAIN_WATCH_TMP:-/tmp}/mw.XXXX") || die "can't make a TMPDIR"
  TEST_TMP=$RUN_TMP
  # test runs make thousands of small files: in memory when there is room, with a path as short
  sweep_shm # before the look at the free room: what dead runs left takes some of it
  if [ -z "${AW_MAIN_WATCH_TMP:-}" ] && [ "$(df -Pm /dev/shm 2> /dev/null | awk 'NR == 2 { print $4 }')" -ge 4096 ] 2> /dev/null; then
    if TEST_TMP=$(mktemp -d /dev/shm/mw.XXXX); then echo $$ > "$TEST_TMP/.owner"; else TEST_TMP=$RUN_TMP; fi
  fi
  trap 'find "$RUN_TMP" "$TEST_TMP" -delete 2> /dev/null' EXIT
  [ ${#RUN_TMP} -le 20 ] || die "the TMPDIR $RUN_TMP is longer than 20 characters: a socket under it would not fit"
  export TMPDIR=$RUN_TMP
}
scratch_home() {
  mkdir -p "$AW_SINDRI_HOME" && [ ! -L "$AW_SINDRI_HOME" ] || die "can't use $AW_SINDRI_HOME"
  find "$AW_SINDRI_HOME" -mindepth 1 -delete
}
own_worktree() { # dir sha: a worktree of the script's own, clean at that commit
  if [ ! -e "$1/.git" ]; then
    git -C "$REPO" worktree prune
    git -C "$REPO" worktree add -q --detach "$1" "$2" || die "can't make the worktree $1"
  fi
  { git -C "$1" checkout -qf --detach "$2" && git -C "$1" clean -qfd; } || die "can't check out $2 in $1"
}
checkout() { own_worktree "$TREE" "$1"; }

install_timer() {
  git -C "$REPO" fetch -q origin main || die "could not fetch main"
  git -C "$REPO" cat-file -e origin/main:scripts/main-watch.sh 2> /dev/null || die "main has no scripts/main-watch.sh yet: merge it first"
  own_worktree "$W/self" "$(git -C "$REPO" rev-parse origin/main)"
  mkdir -p "$UNITS" || die "can't make $UNITS"
  cat > "$UNITS/$UNIT.service" << UNIT_END
[Unit]
Description=Sindri: keep watch on main

[Service]
Type=oneshot
Environment="PATH=$PATH" "AW_STATE_DIR=$STATE_DIR"
ExecStart=/usr/bin/env bash "$W/self/scripts/main-watch.sh" --tick --repo "$REPO" --github "$GITHUB" --state-issue $STATE_ISSUE
UNIT_END
  cat > "$UNITS/$UNIT.timer" << UNIT_END
[Unit]
Description=Sindri: keep watch on main, every 5 minutes

[Timer]
OnActiveSec=1min
OnUnitInactiveSec=5min

[Install]
WantedBy=timers.target
UNIT_END
  { systemctl --user daemon-reload && systemctl --user enable --now "$UNIT.timer"; } || die "could not start $UNIT.timer"
  say "installed $UNIT.timer. Remove it with: scripts/main-watch.sh --uninstall-timer"
  [ "$(loginctl show-user "$(id -un)" -p Linger --value 2> /dev/null)" = yes ] \
    || say "linger is off or unknown: the timer stops when you log out. Turn it on with: loginctl enable-linger" >&2
}
if [ "$MODE" = install-timer ]; then install_timer; exit 0; fi

# run <log> <command...>: in the tree, with the stubs on PATH
run() {
  local log=$1; shift
  need_disk
  (cd "$TREE" && PATH="$W/stubs:$PATH" "$@") > "$log" 2>&1 < /dev/null 9>&-
}
BUILD_LIMIT=45m # of a build, of the whole solution or of one project
LOCKED=-p:RestoreLockedMode=true # else a stale packages.lock.json is rewritten and the build passes
# build <log> [more arguments]: 0 built, 1 it did not build (BUILD_RC)
build() {
  local rc
  run "$1" "$HEAVY" --expensive "${JOB[@]}" "${LIMITED[@]}" "$BUILD_LIMIT" dotnet build AgenticWorkflow.slnx -c Release -warnaserror "$LOCKED" "${@:2}" && return 0
  rc=$?
  BUILD_RC=$rc
  ! machine_fault "$rc" "$1" || fault "the build of main ended with $rc"
  return 1
}

# the scratch Sindri home stays empty: a file in it names a test that forgot its own
forgot() { # what ran
  local left
  left=$(ls -A "$AW_SINDRI_HOME") || return 0
  [ -n "$left" ] || return 0
  say "a test wrote into the scratch Sindri home ($1): ${left//$'\n'/ }" >&2
  printf '%s %s %s\n' "$(date -u +%FT%TZ)" "$1" "${left//$'\n'/ }" >> "$W/forgot.log"
  find "$AW_SINDRI_HOME" -mindepth 1 -delete
}
ran_tests() { # dir of a test run: how many tests passed or failed in it, or "unknown"
  local files=("$1"/ctrf/*.ctrf)
  [ -f "${files[0]}" ] || { echo 0; return; }
  jq -es 'map(.results.summary | .passed + .failed) | add' "${files[@]}" 2> /dev/null || echo unknown
}
# test_project <tests/dir> <outdir>: prints the names that failed, one a line. Nothing printed means green.
# Call it with a redirect, never in a pipe: a fault has to end the pass.
test_project() {
  local dir=$1 out=$2 rc wrap=()
  mkdir -p "$out/ctrf"
  # not through shm-tmp.sh: it sets a long TMPDIR of its own over ours
  [ ! -f "$TREE/scripts/ci/tmp-leak-check.sh" ] || wrap=(env "TMPDIR=$TEST_TMP" bash scripts/ci/tmp-leak-check.sh --)
  run "$out/test.log" "$HEAVY" --light "${JOB[@]}" "${LIMITED[@]}" 45m "${wrap[@]}" dotnet test --project "$dir" -c Release "$LOCKED" \
    --filter-not-trait Lane=heavy --ignore-exit-code 8 --results-directory "$out/ctrf" --report-xunit-ctrf
  rc=$?
  echo "$rc" > "$out/rc"
  forgot "$dir"
  local names
  names=$(jq -r '.results.tests[] | select(.status == "failed") | .name' "$out"/ctrf/*.ctrf 2> /dev/null)
  # a test that hangs is a failed test like any other; the "(" makes a rerun run the whole project
  [ "$rc" != 124 ] || names="${names:+$names$'\n'}(ran into the time limit)"
  # a full disk fails tests by name too, and that says nothing about them
  if [ "$rc" != 0 ] && out_of_space "$out/test.log"; then fault "no space left in the tests of $dir"; fi
  if [ -z "$names" ] && [ "$rc" != 0 ]; then
    ! machine_fault "$rc" "$out/test.log" || fault "the tests of $dir ended with $rc"
  fi
  # 1 and 2 are failed tests; anything else with a failed test may have left tests unrun
  [ -z "$names" ] || case "$rc" in 0 | 1 | 2 | 124) ;; *) names="$names"$'\n'"(crashed with $rc)" ;; esac
  [ "$rc" = 0 ] || ! grep -q '^tmp-leak-check:' "$out/test.log" || names="${names:+$names$'\n'}(left temp files)"
  if [ -n "$names" ]; then printf '%s\n' "$names"; elif [ "$rc" != 0 ]; then echo "(the run ended with $rc)"; fi
}

# a field of a part of the tree's full-run.json, empty when it isn't set
part_field() { jq -r --arg n "$1" --arg f "$2" '.parts[] | select(.name == $n) | .[$f] // empty' "$TREE/scripts/ci/full-run.json" 2> /dev/null; }

# script_part <name> <outdir> [item...]: a part that is a command. Prints what failed, one a line. Call it with a redirect.
# names of failed suites on stdin; one that did not end with 1 crashed, and gets a "(" so it is never excused
name_crashes() { # log of the bash suites
  local s code
  while IFS= read -r s || [ -n "$s" ]; do
    code=$(awk -v s="$s" '$1 == "FAIL" && $3 == s && $5 == "exit" { print $6; exit }' "$1")
    if [ -z "$s" ] || [ "${s:0:1}" = "(" ] || [ -z "$code" ] || [ "$code" = 1 ]; then echo "$s"
    else echo "($s ended with $code)"; fi
  done
}
# each_item <name> <outdir> <slot> <minutes> <command> <list command>: a part with "each" (#6254). Its command runs once
# per line that the list command prints, as "$1", and every time in a heavy entry of its own: the slot is free in between,
# so no other job waits for the whole part. One log, with a "  failed: <item>" line per item that did not pass. The answer
# is 0, 1 when an item failed, or the code of the item that ended with a fault of the computer (no item starts after it).
each_item() {
  local name=$1 out=$2 slot=$3 limit=$4 cmd=$5 items item one rc=0 n=0
  : > "$out/$name.log"
  items=$(cd "$TREE" && bash -c "$6" 2>> "$out/$name.log" < /dev/null) || { echo "the list of $name could not be made" >> "$out/$name.log"; return 2; }
  while IFS= read -r item; do
    [ -n "$item" ] || continue
    n=$((n + 1))
    run "$out/$name.item" "$HEAVY" "--$slot" "${JOB[@]}" "${LIMITED[@]}" "${limit}m" bash -c "$cmd" "$name" "$item"; one=$?
    { echo "== $item"; cat "$out/$name.item"; } >> "$out/$name.log"
    # a format run that printed errors and left with 0 has happened
    if [ "$name" = format ] && [ "$one" = 0 ]; then ! grep -q ' error ' "$out/$name.item" || one=log; fi
    [ "$one" != 0 ] || continue
    if [ "$one" != log ] && machine_fault "$one" "$out/$name.item"; then return "$one"; fi
    echo "  failed: $item" >> "$out/$name.log"; rc=1
  done <<< "$items"
  [ "$n" -gt 0 ] || { echo "the list of $name is empty" >> "$out/$name.log"; return 2; }
  return "$rc"
}
script_part() {
  local name=$1 out=$2 rc cmd slot limit failed each s i=0; shift 2
  mkdir -p "$out"
  cmd=$(part_field "$name" run) slot=$(part_field "$name" slot)
  if [ "$name" = bash-suites ] && [ $# -gt 0 ] && ! grep -q '^(' <<< "$(printf '%s\n' "$@")"; then
    for s in "$@"; do # only the suites that failed, each in the runner's own sandbox
      i=$((i + 1))
      run "$out/$i.run" "$HEAVY" --light "${JOB[@]}" "${LIMITED[@]}" 45m bash scripts/ci/bash-tests.sh --run-one ser "$s" "$out" "$i"
      rc=$(cat "$out/$i.rc" 2> /dev/null)
      [ "$rc" != 0 ] || { echo "$s" >> "$out/suites-passed"; continue; }
      ! machine_fault "${rc:-137}" "$out/$i.log" || fault "the suite $s ended with ${rc:-no result}"
      echo "$s"
    done
    return
  fi
  [ -n "$cmd" ] || { echo "(no such part in full-run.json)"; return; }
  limit=$(part_field "$name" minutes) each=$(part_field "$name" each)
  if [ -n "$each" ]; then each_item "$name" "$out" "${slot:-light}" "${limit:-45}" "$cmd" "$each"
  else run "$out/$name.log" "$HEAVY" "--${slot:-light}" "${JOB[@]}" "${LIMITED[@]}" "${limit:-45}m" bash -c "$cmd"; fi
  rc=$?
  # out of time says nothing about main: neither a failure nor a pass
  [ "$rc" != 124 ] || fault "the part $name ran into its time limit of ${limit:-45} minutes"
  forgot "$name"
  # a format run that printed errors and left with 0 has happened
  if [ "$name" = format ] && [ "$rc" = 0 ] && grep -q ' error ' "$out/$name.log"; then rc=log; fi
  echo "$rc" > "$out/rc"
  [ "$rc" != 0 ] || return 0
  failed=$(sed -n 's/^  failed: //p' "$out/$name.log")
  [ "$name" != bash-suites ] || failed=$(printf '%s' "$failed" | name_crashes "$out/$name.log")
  [ -n "$failed" ] || ! machine_fault "$rc" "$out/$name.log" || fault "the part $name ended with $rc"
  [ -n "$failed" ] || ! grep -q '^tmp-leak-check:' "$out/$name.log" || return 0
  echo "${failed:-(the run ended with $rc)}"
  # the leak check only prints its finding when a suite failed too: it must not pass with that suite's second run
  ! grep -q '^tmp-leak-check:' "$out/$name.log" || echo "(left temp files)"
}

# rerun <sha> <part> <items file> <outdir>: runs only that part at that commit, and sorts the items into <outdir>/failed,
# /passed (it really ran and passed) and /absent (all tests ran and it is none of them). An item in no list was not run.
# 1: the part doesn't build there.
rerun() {
  local out=$4 item rc=0
  mkdir -p "$out"
  : > "$out/failed"; : > "$out/passed"; : > "$out/absent"
  checkout "$1"
  if [ "$2" = build ]; then
    if build "$out/build.log"; then cp "$3" "$out/passed"; else cp "$3" "$out/failed"; fi
    return 0
  fi
  if [[ $2 != tests/* ]]; then
    local wanted=()
    while IFS= read -r item; do
      # a suite that this commit doesn't have
      if [ "$2" = bash-suites ] && [ "${item:0:1}" != "(" ] && [ ! -e "$TREE/$item" ]; then echo "$item" >> "$out/absent"
      else wanted+=("$item"); fi
    done < "$3"
    [ ${#wanted[@]} -gt 0 ] || return 0
    : > "$out/suites-passed"
    # the whole part, as at first; only the search for the cause runs single suites
    if [ -n "${search:-}" ]; then script_part "$2" "$out" "${wanted[@]}" > "$out/all"; else script_part "$2" "$out" > "$out/all"; fi
    grep -xFf "$3" "$out/all" > "$out/failed" || true
    pass_lines "$out/$2.log" | cut -f2 >> "$out/suites-passed"
    for item in "${wanted[@]}"; do
      ! grep -qxF -- "$item" "$out/failed" || continue
      if grep -qxF -- "$item" "$out/suites-passed" || [ "$(cat "$out/rc" 2> /dev/null)" = 0 ]; then echo "$item" >> "$out/passed"; fi
    done
    return 0
  fi
  # a project that a commit before the head doesn't have has none of the items; at the head that proves nothing
  [ -d "$TREE/$2" ] || { [ "$1" = "$HEAD_SHA" ] || cp "$3" "$out/absent"; return 0; }
  run "$out/build.log" "$HEAVY" --light "${JOB[@]}" "${LIMITED[@]}" "$BUILD_LIMIT" dotnet build "$2" -c Release -warnaserror "$LOCKED" || rc=$?
  if [ "$rc" != 0 ]; then
    ! machine_fault "$rc" "$out/build.log" || fault "the build of $2 ended with $rc"
    return 1
  fi
  # the whole project, never single tests: some checks only run when all of it runs
  test_project "$2" "$out" > "$out/all"
  grep -xFf "$3" "$out/all" > "$out/failed" || true
  local whole=0
  rc=$(cat "$out/rc")
  case "$rc" in 0 | 1 | 2) [[ $(ran_tests "$out") =~ ^[1-9][0-9]*$ ]] && whole=1 ;; esac
  while IFS= read -r item; do
    ! grep -qxF -- "$item" "$out/failed" || continue
    if [ "${item:0:1}" = "(" ]; then
      [ "$rc" != 0 ] || [ "$whole" != 1 ] || echo "$item" >> "$out/passed"
    elif jq -es --arg n "$item" '[.[].results.tests[] | select(.name == $n) | .status] | length > 0 and all(. == "passed")' \
      "$out"/ctrf/*.ctrf > /dev/null 2>&1; then
      echo "$item" >> "$out/passed"
    elif [ "$whole" = 1 ] && jq -es --arg n "$item" 'any(.[].results.tests[]; .name == $n) | not' "$out"/ctrf/*.ctrf > /dev/null 2>&1; then
      echo "$item" >> "$out/absent"
    fi
  done < "$3"
}
not_built() { NOTES+=("${1:0:12} did not build $2, so the cause can be older than what is named here"); }

# culprit <part> <items file>: sets CULPRIT to the first commit of the batch where the part fails, by halves.
culprit() {
  local lo=-1 hi=$((${#BATCH[@]} - 1)) mid out search=1
  while [ $((hi - lo)) -gt 1 ]; do
    mid=$(((lo + hi) / 2))
    out=$LOGS/look-${BATCH[$mid]:0:12}-$(basename "$2")
    LOOKS=$((LOOKS + 1))
    rerun "${BATCH[$mid]}" "$1" "$2" "$out" || not_built "${BATCH[$mid]}" "$1"
    if [ -s "$out/failed" ]; then hi=$mid; else lo=$mid; fi
  done
  CULPRIT=${BATCH[$hi]}
}

# prove <part> <items file>: the proof, taken after the search. Sets RED to a file of the items that main is proven to fail,
# and WHO to the words for who did it.
prove() {
  local part=$1 items=$2 tag parent
  tag=$(basename "$part")
  RED=$LOGS/red-$tag WHO="with the cause not found yet" CULPRIT=""
  [ ${#BATCH[@]} -eq 0 ] || culprit "$part" "$items"
  rerun "$HEAD_SHA" "$part" "$items" "$LOGS/proof-head-$tag" || return
  rerun "$BASE" "$part" "$items" "$LOGS/proof-base-$tag" || return
  grep -xFf "$LOGS/proof-head-$tag/failed" "$items" | grep -xFf <(cat "$LOGS/proof-base-$tag/passed" "$LOGS/proof-base-$tag/absent") > "$RED" || true
  [ -n "$CULPRIT" ] && [ -s "$RED" ] || return 0
  parent=$(git -C "$REPO" rev-parse "$CULPRIT^") || return 0
  rerun "$CULPRIT" "$part" "$RED" "$LOGS/proof-at-$tag" || return 0
  rerun "$parent" "$part" "$RED" "$LOGS/proof-before-$tag" || return 0
  # named only when every line that is posted holds: it fails there and passed one commit before
  if grep -qvxFf "$LOGS/proof-at-$tag/failed" "$RED" || grep -qvxFf "$LOGS/proof-before-$tag/passed" "$RED"; then return 0; fi
  WHO="since $(name_of "$CULPRIT")"
}
# no post for these: they leave this pass's failures
unproven() { # part, file of items, why
  local item
  while IFS= read -r item; do
    printf '%s\t%s\n' "$1" "$item" >> "$LOGS/unproven"
    grep -vxF "$1"$'\t'"$item" "$LOGS/failed.now" > "$LOGS/kept" || true
    cp "$LOGS/kept" "$LOGS/failed.now"
    say "not proven, so not posted: $1 $item${3:+ ($3)}" >&2
  done < "$2"
}

name_of() { # sha: "#12 (abc123def456)", or the sha alone
  local pr; pr=$(git -C "$REPO" log -1 --format=%s "$1" | sed -nE 's/.*\(#([0-9]+)\)$/\1/p')
  if [ -n "$pr" ]; then echo "#$pr (${1:0:12})"; else echo "${1:0:12}"; fi
}

# keep the 10 newest log folders of a kind. Only folders this script made, only inside its own state folder.
prune_logs() { # kind
  local dir=$W/logs/$1 entry old=() i
  [ -n "$1" ] && [ -d "$dir" ] && [ ! -L "$W/logs" ] && [ ! -L "$dir" ] \
    && [[ $(realpath -- "$dir") == "$(realpath -- "$W")"/logs/* ]] || { say "logs not pruned: $dir is not my own folder"; return 0; }
  for entry in "$dir"/*; do # sorted by name, so by time
    [[ ${entry##*/} =~ ^[0-9]{8}T[0-9]{6}Z-[0-9a-f]{12}$ ]] && [ -d "$entry" ] && [ ! -L "$entry" ] && old+=("$entry")
  done
  for ((i = 0; i < ${#old[@]} - 10; i++)); do find "${old[$i]}" -delete; done
}

push_builds() { # sha: main-builds forward to it, never backwards and never forced
  local now; now=$(git -C "$REPO" ls-remote origin refs/heads/main-builds | cut -f1) || return 1
  if [ -n "$now" ]; then
    git -C "$REPO" fetch -q origin main-builds || return 1
    ! git -C "$REPO" merge-base --is-ancestor "$1" "$now" || return 0
    git -C "$REPO" merge-base --is-ancestor "$now" "$1" || { say "main-builds is not behind ${1:0:12}: left alone"; return 0; }
  fi
  git -C "$REPO" push -q origin "$1:refs/heads/main-builds"
}
publish() { # sha: push_builds, and remember a push that didn't go through
  if push_builds "$1"; then rm -f "$W/unpushed"; else say "could not push main-builds" >&2; echo "$1" > "$W/unpushed"; return 1; fi
}

first_error() { # build log: the first of its error lines in sorted order, without the project in brackets
  grep -E '(^|: |:)[[:space:]]*error( [A-Za-z]+[0-9]+)?[[:space:]]*:' "$1" | sed -E 's/ \[[^]]*\]$//' | LC_ALL=C sort -u | head -1
}
computer_error() { # exit code of a build, its log: the computer is the likelier cause
  local line
  case "$1" in 145) return 0 ;; esac
  [ "$1" -lt 128 ] || return 0
  line=$(first_error "$2")
  [ -n "$line" ] || return 0
  # NETSDK by full code: target framework too new, targeting pack, SDK of global.json, workload, workload pack
  out_of_space "$2" && return 0
  grep -qiE 'compatible( \.NET)? SDK (was )?not found' "$2" \
    || grep -qE 'NU1101|NU1102|NU1301|MSB6006|MSB3073.*code 127|NETSDK(1045|1127|1141|1147|1178)([^0-9]|$)' <<< "$line"
}
# a note, once per commit, when nothing can be said about main but main-builds stands still
note_no_build() { # words, the line that shows why
  local cause
  cause=$(sha256sum <<< "$1 $2" | cut -c1-16) # once for each cause, until a build works again
  [ "$(cat "$W/no-build.told" 2> /dev/null)" != "$cause" ] || return 0
  { printf 'Team: linux | news\n\n%s %s\n\n' "$1" "$HEAD_SHA"; echo "${2:-no error line}" | block; } > "$W/no-build.md"
  queue "" "$W/no-build.md"
  echo "$cause" > "$W/no-build.told"
  flush_outbox
}

# names are data: in a code block no @name notifies anyone
block() { echo '```'; sed "s/\`\`\`/'''/g"; echo '```'; }

# --- shared by the pass and the full run ---
newest_main() {
  git -C "$REPO" fetch -q --prune origin main || die "could not fetch main"
  git -C "$REPO" fetch -q --prune origin '+refs/tags/good/*:refs/tags/good/*' || die "could not fetch the good tags"
  HEAD_SHA=$(git -C "$REPO" rev-parse origin/main) || die "no origin/main"
}
newest_good() { git -C "$REPO" tag --list 'good/*' --merged "$HEAD_SHA" | sort | tail -1; }
good_here() { git -C "$REPO" tag --list 'good/*' --points-at "$HEAD_SHA" | head -1; }

# start_run <log folder>: needs HEAD_SHA and BASE (empty: nothing to compare with, so nobody is named)
start_run() {
  [ -z "$BASE" ] || git -C "$REPO" merge-base --is-ancestor "$BASE" "$HEAD_SHA" || BASE=""
  BATCH=()
  [ -z "$BASE" ] || mapfile -t BATCH < <(git -C "$REPO" rev-list --reverse --first-parent "$BASE..$HEAD_SHA")
  LOGS=$W/logs/$1/$(date -u +%Y%m%dT%H%M%S)Z-${HEAD_SHA:0:12}
  mkdir -p "$LOGS" || die "can't make $LOGS"
  prune_logs "$1"
  touch "$W/failed.tsv"
  cp "$W/failed.tsv" "$LOGS/failed.before"
  FIRST="" LOOKS=0 NOTES=()
  : > "$LOGS/body.md"; : > "$LOGS/failed.now"; : > "$LOGS/flaky"; : > "$LOGS/unproven"
  RUN_ID=${LOGS##*/}.$$
  printf 'run\t%s\t%s\n' "$HEAD_SHA" "$RUN_ID" > "$LOGS/result.tsv"
}

passed_tests() { # dir of a test run: how many passed, or "unknown"
  local files=("$1"/ctrf/*.ctrf) f
  [ -f "${files[0]}" ] || { echo 0; return; }
  for f in "${files[@]}"; do # each file has to be a whole report: counts, and a row for every failure it counts
    jq -e '(.results.summary | .passed + 0 > -1) and .results.summary.failed == ([.results.tests[] | select(.status == "failed")] | length)' \
      "$f" > /dev/null 2>&1 || { echo unknown; return; }
  done
  jq -es 'map(.results.summary.passed) | add' "${files[@]}" 2> /dev/null || echo unknown
}
pass_lines() { sed -nE 's/^(PASS|SKIP)  (par|ser)  ([^ ]+)  .*/pass\t\3/p' "$1" 2> /dev/null; } # log of the bash suites; SKIP: not for this box
# Only a test or a check with a name, that failed with the usual exit code and passed on the second run, is flaky. A crash, a
# signal or an unknown exit code of the first run is never excused, whatever the second run says.
excused() { # part, item, folder of the second run
  [ "${2:0:1}" != "(" ] || return 1
  local first
  first=$(awk -F'\t' -v p="$1" '$1 == "done" && $2 == p { print $3 }' "$LOGS/result.tsv")
  # a suite is flaky only when the whole shell part passes the second time
  [ "$1" != bash-suites ] || [ "$(cat "$3/rc" 2> /dev/null)" = 0 ] || return 1
  if [[ $1 != tests/* ]]; then [ "$first" = 1 ]; return; fi
  [[ $first =~ ^[12]$ ]] && [ "$(cat "$3/rc" 2> /dev/null)" = 0 ]
}

# confirm <lines of part and item>: run them once more at the newest commit. What passes now is flaky and leaves failed.now,
# what was not run is not posted. The build was already built twice, and files left in the tree can't be run again.
confirm() {
  local part tag items again item
  # shellcheck disable=SC2013  # a part is one word
  for part in $(cut -f1 "$1" | sort -u); do
    [ "$part" != build ] && [ "$part" != tree ] || continue
    tag=$(basename "$part")
    items=$LOGS/items-$tag again=$LOGS/again-$tag
    awk -F'\t' -v p="$part" '$1 == p { print $2 }' "$1" > "$items"
    rerun "$HEAD_SHA" "$part" "$items" "$again" || true
    : > "$LOGS/flaky-$tag"
    while IFS= read -r item; do
      excused "$part" "$item" "$again" || continue
      echo "$item" >> "$LOGS/flaky-$tag"
      printf 'again\t%s\t%s\n' "$part" "$item" >> "$LOGS/result.tsv"
      say "flaky: $part $item"
      printf '%s\t%s\n' "$part" "$item" >> "$LOGS/flaky"
      printf '%s %s %s %s\n' "$(date -u +%FT%TZ)" "$HEAD_SHA" "$part" "$item" >> "$W/flaky.log"
      grep -vxF "$part"$'\t'"$item" "$LOGS/failed.now" > "$LOGS/kept" || true
      cp "$LOGS/kept" "$LOGS/failed.now"
    done < "$again/passed"
    grep -vxFf <(cat "$LOGS/flaky-$tag" "$again/failed") "$items" > "$LOGS/notrun-$tag" || true
    unproven "$part" "$LOGS/notrun-$tag"
  done
}

# what is new and still fails is searched for in the batch, proven and written into body.md
blame() {
  local part tag items new old body=$LOGS/body.md
  grep -vxFf "$LOGS/failed.before" "$LOGS/failed.now" > "$LOGS/failed.new" || true
  # shellcheck disable=SC2013
  for part in $(cut -f1 "$LOGS/failed.new" | sort -u); do
    tag=$(basename "$part")
    items=$LOGS/items-$tag
    awk -F'\t' -v p="$part" '$1 == p { print $2 }' "$LOGS/failed.new" > "$items"
    [ -s "$items" ] || continue
    if [ -z "$BASE" ] || [ "$part" = tree ]; then unproven "$part" "$items"; continue; fi

    # what fails at the base already is older than the batch, or the computer: neither is a post
    old=$LOGS/base-$tag new=$LOGS/new-$tag
    rerun "$BASE" "$part" "$items" "$old" || not_built "$BASE" "$part"
    grep -xFf <(cat "$old/passed" "$old/absent" 2> /dev/null) "$items" > "$new" || true
    grep -vxFf "$new" "$items" > "$LOGS/old-$tag" || true
    unproven "$part" "$LOGS/old-$tag" "no pass of it at the base ${BASE:0:12} either"
    [ -s "$new" ] || continue

    prove "$part" "$new"
    grep -vxFf "$RED" "$new" > "$LOGS/late-$tag" 2> /dev/null || true
    unproven "$part" "$LOGS/late-$tag"
    [ -s "$RED" ] || continue
    [ -n "$FIRST" ] || FIRST="$(head -1 "$RED") $WHO"
    {
      echo "**$part** fails $WHO:"
      head -30 "$RED" | sed 's/^/- /' | block
      if [ "$part" = build ]; then grep -E ': error ' "$LOGS/build.log" | sort -u | head -10 | block; fi
    } >> "$body"
  done
}

# A pass only. Nothing proven and something failed: a fault of the computer. A test that was so in the two passes before this
# one too is taken as known, so it doesn't stop the loop for good. A build never is.
settle_unproven() {
  local why
  if [ -s "$LOGS/unproven" ] && [ ! -s "$LOGS/body.md" ]; then
    why="no proof that main fails: $(head -1 "$LOGS/unproven" | tr '\t' ' ') (base ${BASE:0:12})"
    awk -F'\t' 'NR == FNR { seen[$1 FS $2] = $3; next } { print $1 FS $2 FS seen[$1 FS $2] + 1 }' \
      <(cat "$W/unproven.tsv" 2> /dev/null; printf '\n') "$LOGS/unproven" > "$LOGS/counted"
    cp "$LOGS/counted" "$W/unproven.tsv"
    if [ -z "$BASE" ] || awk -F'\t' '$1 == "build" || $3 < 3 { young = 1 } END { exit !young }' "$LOGS/counted"; then
      fault "$why"
    fi
    note_fault "$why, taken as known"
    cat "$LOGS/unproven" >> "$LOGS/failed.now"
  fi
  rm -f "$W/unproven.tsv"
}

# both builds of the head failed: ends the run when the computer is the likelier cause
judge_build() { # exit code of the first build
  local line
  line=$(first_error "$LOGS/build.log")
  if computer_error "$1" "$LOGS/build.log" || computer_error "$BUILD_RC" "$LOGS/build-again.log" \
    || [ "$line" != "$(first_error "$LOGS/build-again.log")" ]; then
    say "this computer can't build ${HEAD_SHA:0:12}: ${line:-no error line}" >&2
    note_no_build "This computer can't build" "$line"
    exit 75
  fi
}

builds_base() { # main-builds, when it is behind the head
  local sha
  git -C "$REPO" fetch -q origin main-builds 2> /dev/null || return 0
  sha=$(git -C "$REPO" rev-parse FETCH_HEAD)
  [ "$sha" = "$HEAD_SHA" ] || echo "$sha"
}

report_new() { # broken|red
  if [ -s "$LOGS/body.md" ]; then
    {
      printf 'Team: linux | %s\n\nMain at %s.\n\n' "$1" "$HEAD_SHA"
      cat "$LOGS/body.md"
      [ ${#NOTES[@]} = 0 ] || printf '%s\n' "${NOTES[@]}"
    } > "$LOGS/post.md"
    queue "[main] $1: $FIRST" "$LOGS/post.md"
    say "$1 at ${HEAD_SHA:0:12}: reported ($LOOKS looks)"
  else
    say "${HEAD_SHA:0:12}: nothing new ($(wc -l < "$LOGS/failed.now") known failures)"
  fi
}

# failed.tsv is what fails on main as far as known. A pass replaces the lines of the projects it ran, a full run all of them.
save_failed() { # broken|red|all [project...]
  local kind=$1; shift
  (
    flock 7
    case "$kind" in
      broken) grep -q '^build	' "$W/failed.tsv" || cat "$LOGS/failed.now" >> "$W/failed.tsv" ;;
      all) cp "$LOGS/failed.now" "$W/failed.tsv" ;;
      *)
        awk -F'\t' -v ran="$*" 'BEGIN { n = split(ran, a, " "); for (i = 1; i <= n; i++) done[a[i]] = 1 } !($1 in done) && $1 != "build"' \
          "$W/failed.tsv" > "$LOGS/kept"
        cat "$LOGS/kept" "$LOGS/failed.now" > "$W/failed.tsv" ;;
    esac
  ) 7> "$W/failed.lock"
}

# a tag that origin refused waits here; `good` is only said once it is there
publish_tag() {
  local tag sha
  [ -f "$W/untagged" ] || return 0
  read -r tag sha < "$W/untagged"
  git -C "$REPO" tag -f "$tag" "$sha" > /dev/null || return 1
  local answer
  if ! answer=$(git -C "$REPO" push --porcelain -q origin "refs/tags/$tag"); then
    say "could not push $tag" >&2
    if ! grep -q '^!' <<< "$answer"; then # no refusal: it stays owed, however long, and is told once
      local away=$(($(cat "$W/untagged.away" 2> /dev/null || echo 0) + 1))
      echo "$away" > "$W/untagged.away"
      if [ "$away" = 3 ]; then
        printf 'Team: linux | news\n\nThe tag %s of a good version could not be pushed 3 times in a row, with no refusal. It is tried again each time.\n' \
          "$tag" > "$W/away.md"
        queue "" "$W/away.md"
        flush_outbox
      fi
      return 1
    fi
    local tries=$(($(cat "$W/untagged.tries" 2> /dev/null || echo 0) + 1))
    echo "$tries" > "$W/untagged.tries"
    [ "$tries" -ge 3 ] || return 1
    # refused for good, such as a taken name: the next full run makes a tag of its own
    say "gave up on $tag after $tries tries" >&2
    git -C "$REPO" tag -d "$tag" > /dev/null
    rm -f "$W/untagged" "$W/untagged.tries"
    return 0
  fi
  rm -f "$W/untagged.tries" "$W/untagged.away"
  queue "" "$W/good.md"
  rm -f "$W/untagged"
  say "good: $tag on ${sha:0:12}"
}

# Open issues without a row in docs/teams/ownership.tsv: their numbers, never their titles (text from strangers), go to State
# of main, each number once. It reports on the issues, not on main: nothing here is red, and a failure says nothing and is
# tried again on the next pass.
ownerless_note() {
  local dir=$W/ownership told=$W/ownerless.told new
  mkdir -p "$dir" || return 0
  # main's own script and table, so a row merged since this clone's checkout counts
  git -C "$REPO" show "$HEAD_SHA:docs/teams/check-ownership.py" > "$dir/check-ownership.py" 2> /dev/null || return 0
  git -C "$REPO" show "$HEAD_SHA:docs/teams/ownership.tsv" > "$dir/ownership.tsv" 2> /dev/null || return 0
  new=$(timeout 150 python3 -I "$dir/check-ownership.py" 2> /dev/null 9>&- | sed -n 's/^error: open issue without an owner: #\([0-9]*\) .*/\1/p' \
    | grep -vxF -f <(cat "$told" 2> /dev/null; echo none))
  [ -n "$new" ] || return 0
  printf 'Team: linux | news\n\nOpen issues without a row in docs/teams/ownership.tsv: %s\n' "$(sed 's/^/#/' <<< "$new" | paste -sd ' ')" > "$dir/note.md"
  ! gh issue comment "$STATE_ISSUE" -R "$GITHUB" --body-file "$dir/note.md" > /dev/null 2>&1 || echo "$new" >> "$told"
}

# --- one pass ---
pass() {
  local unsent=0
  exec 9> "$W/loop.lock"
  flock -n 9 || { say "a pass is running"; exit 0; }
  own_tmp
  scratch_home
  publish_tag || unsent=2
  flush_outbox || unsent=2
  newest_main
  if [ "$HEAD_SHA" = "$(cat "$W/seen" 2> /dev/null)" ]; then
    [ ! -f "$W/unpushed" ] || publish "$(cat "$W/unpushed")" || unsent=2
    ownerless_note
    exit "$unsent"
  fi

  # BASE is the last tested commit; without one (or after a rewritten main) there is no batch and nobody to name
  BASE=$(cat "$W/tested" 2> /dev/null)
  [ -n "$BASE" ] || BASE=$(newest_good)
  [ -n "$BASE" ] || BASE=$(builds_base)
  start_run loop
  local kind=red ran=() dir sha pr said viewed
  checkout "$HEAD_SHA"

  local built=0 rc1 line
  if build "$LOGS/build.log"; then built=1
  else
    rc1=$BUILD_RC
    if build "$LOGS/build-again.log" --no-incremental; then
      built=1
      echo "$(date -u +%FT%TZ) $HEAD_SHA build the whole solution" >> "$W/flaky.log"
    else
      judge_build "$rc1"
    fi
  fi
  if [ "$built" = 1 ]; then
    line=$(git -C "$TREE" status --porcelain)
    [ -n "$line" ] || rm -f "$W/no-build.told"
    if [ -n "$line" ]; then
      say "the build changed files, so main-builds stays: $line" >&2
      note_no_build "The build changed files of the tree, so main-builds stays behind" "$line"
      git -C "$TREE" checkout -qf && git -C "$TREE" clean -qfd
    else publish "$HEAD_SHA" || unsent=2; fi
    [ -z "$BASE" ] || mapfile -t ran < <(affected "$BASE" "$HEAD_SHA")
    for dir in "${ran[@]}"; do
      say "test $dir"
      test_project "$dir" "$LOGS/$(basename "$dir")" > "$LOGS/one"
      sed "s#^#$dir\t#" "$LOGS/one" >> "$LOGS/failed.now"
      done_line "$dir" "$(cat "$LOGS/$(basename "$dir")/rc" 2> /dev/null || echo missing)" - # what excused() reads
    done
  else
    kind=broken
    printf 'build\tAgenticWorkflow.slnx does not build\n' > "$LOGS/failed.now"
  fi

  # what fails now and did not in the last pass
  grep -vxFf "$LOGS/failed.before" "$LOGS/failed.now" > "$LOGS/failed.new" || true
  confirm "$LOGS/failed.new"
  blame
  settle_unproven

  # a raised view version must have been free on main before its merge; each merge is asked once
  viewed=$(cat "$W/viewed" 2> /dev/null)
  [ -n "$viewed" ] && git -C "$REPO" merge-base --is-ancestor "$viewed" "$HEAD_SHA" || viewed=$BASE
  while IFS= read -r sha; do
    pr=$(git -C "$REPO" log -1 --format=%s "$sha" | sed -nE 's/.*\(#([0-9]+)\)$/\1/p')
    [ -n "$pr" ] || continue
    git -C "$REPO" fetch -q origin "refs/pull/$pr/head" 2> /dev/null || { say "no head of #$pr: view version not checked"; continue; }
    said=$(cd "$REPO" && bash "$HERE/check-view-version.sh" --head FETCH_HEAD --against "$sha^" 2>&1 9>&-)
    case $? in
      0) continue ;;
      1) ;;
      *) say "view version of #$pr not checked: $said" >&2; continue ;;
    esac
    note_view_version "$pr" "$sha" "$said"
  done < <([ -z "$viewed" ] || git -C "$REPO" rev-list --reverse --first-parent "$viewed..$HEAD_SHA")

  report_new "$kind"

  # Saved before anything is sent: what is in the outbox is sent again, never found again.
  save_failed "$kind" "${ran[@]}"
  [ "$kind" = broken ] || echo "$HEAD_SHA" > "$W/tested"
  echo "$HEAD_SHA" > "$W/viewed"
  echo "$HEAD_SHA" > "$W/seen"
  no_fault pass
  flush_outbox || unsent=2
  ownerless_note
  exit "$unsent"
}

# --- the full run ---
total() { jq -s "map(.results.summary | $1) | add // 0" "$LOGS"/tests.*/ctrf/*.ctrf 2> /dev/null || echo 0; }

good() { # one tag on HEAD_SHA, then `good` on State of main
  local tag counts flaky
  tag=good/$(date -u +%Y%m%dT%H%MZ)
  flaky=$(wc -l < "$LOGS/flaky")
  # a test that passed on the second run counts as passed, and is named
  counts="passed $(($(total .passed) + flaky)), skipped $(total '(.skipped // 0) + (.pending // 0)'), failed 0"
  {
    printf 'Team: linux | good\n\nMain at %s passed the full run: %s.\nTag: %s\n' "$HEAD_SHA" "$counts" "$tag"
    if [ "$flaky" -gt 0 ]; then
      printf '\nFlaky, failed once and passed on a second run:\n'
      sed 's/^/- /; s/\t/ /' "$LOGS/flaky" | block
    fi
  } > "$W/good.md"
  echo "$tag $HEAD_SHA" > "$W/untagged"
  publish_tag
}

# what a full run of this commit has to show, into result.tsv: every part of full-run.json, every test project, every suite
expect_parts() {
  local json=$TREE/scripts/ci/full-run.json part dir t listed suites
  unreadable() { printf 'unreadable\t%s\n' "$1"; }
  listed=$(jq -er '.parts[] | [.name, .project // ""] | @tsv' "$json") || { unreadable full-run.json; listed=""; }
  PARTS=()
  while IFS=$'\t' read -r part dir; do
    [ -n "$part" ] || continue
    PARTS+=("${dir:-$part}")
  done <<< "$listed"
  # a test project that nobody listed still runs, and the commit is not good until it is listed
  while IFS= read -r t; do
    dir=$(dirname "${t#"$TREE"/}")
    grep -qxF -- "$dir" <<< "$(printf '%s\n' "${PARTS[@]}")" || { PARTS+=("$dir"); unreadable "$dir is not in full-run.json"; }
  done < <(find "$TREE/tests" -name '*.Tests.csproj' 2> /dev/null | sort)
  for part in "${PARTS[@]}"; do
    case "$part" in build) t=build ;; tests/*) t=tests ;; *) t=run ;; esac
    printf 'expect\t%s\t%s\n' "$part" "$t"
  done
  [[ $(part_field bash-suites run) == *scripts/ci/bash-tests.sh* ]] || unreadable "the part bash-suites does not run bash-tests.sh"
  suites=$(cd "$TREE" && bash scripts/ci/bash-tests.sh --list) || { unreadable "the list of bash suites"; return; }
  while IFS= read -r t; do [ -z "$t" ] || printf 'suite\t%s\n' "$t"; done <<< "$suites"
}
# part, exit code, passed tests
done_line() { printf 'done\t%s\t%s\t%s\t%s\n' "$1" "$2" "$3" "$RUN_ID" >> "$LOGS/result.tsv"; }

# a full run without a tag that posted nothing else says why, in one comment
say_no_good() { # file of reasons
  local hash
  hash=$(sed "s/$HEAD_SHA/<sha>/g" "$1" | sort | sha256sum | cut -c1-16)
  {
    printf 'Team: linux | news\n\nNo good version: the full run of %s ended without a tag.\n\n' "$HEAD_SHA"
    head -10 "$1" | block
  } > "$LOGS/nogood.md"
  queue "" "$LOGS/nogood.md" "$hash"
}
full_run() {
  local unsent=0 part out kind=red why
  TREE=$W/full
  exec 9> "$W/full.lock"
  flock -n 9 || { say "a full run is running"; exit 0; }
  own_tmp
  scratch_home
  publish_tag || exit 2
  flush_outbox || unsent=2
  newest_main
  if [ -n "$(good_here)" ]; then say "${HEAD_SHA:0:12} is good already"; exit "$unsent"; fi
  date +%s > "$W/full.started"
  BASE=$(newest_good)
  [ -n "$BASE" ] || BASE=$(builds_base)
  start_run full
  export AW_FULL_RESULTS=$LOGS # for a part that reads the reports of the test parts
  checkout "$HEAD_SHA"
  [ -f "$TREE/scripts/ci/full-run.json" ] || die "no scripts/ci/full-run.json at ${HEAD_SHA:0:12}"
  expect_parts >> "$LOGS/result.tsv" # not in a subshell: it sets PARTS
  for part in "${PARTS[@]}"; do
    say "full run: $part"
    if [ "$part" = build ]; then
      if ! build "$LOGS/build.log"; then
        local rc1=$BUILD_RC
        if ! build "$LOGS/build-again.log" --no-incremental; then
          judge_build "$rc1"
          kind=broken
          printf 'build\tAgenticWorkflow.slnx does not build\n' > "$LOGS/failed.now"
          done_line build 1 -
          break
        fi
        printf 'build\tthe whole solution\n' >> "$LOGS/flaky"
      fi
      done_line build 0 -
    elif [[ $part == tests/* ]]; then
      out=$LOGS/tests.$(basename "$part")
      test_project "$part" "$out" > "$LOGS/one"
      sed "s#^#$part\t#" "$LOGS/one" >> "$LOGS/failed.now"
      done_line "$part" "$(cat "$out/rc" 2> /dev/null || echo missing)" "$(passed_tests "$out")"
    else
      out=$LOGS/$part
      script_part "$part" "$out" > "$LOGS/one"
      sed "s#^#$part\t#" "$LOGS/one" >> "$LOGS/failed.now"
      if [ "$part" = bash-suites ]; then
        pass_lines "$out/$part.log" >> "$LOGS/result.tsv"
        sed -nE 's/^bash suites: ([0-9]+) run,.*/ran\t\1/p' "$out/$part.log" >> "$LOGS/result.tsv" 2> /dev/null
      fi
      done_line "$part" "$(cat "$out/rc" 2> /dev/null || echo missing)" -
    fi
  done
  [ -z "$(git -C "$TREE" status --porcelain || echo unknown)" ] || printf 'tree\tthe run left files in the tree\n' >> "$LOGS/failed.now"
  [ "$(git -C "$TREE" rev-parse HEAD)" = "$HEAD_SHA" ] || printf 'tree\tthe tested tree is no longer at the commit\n' >> "$LOGS/failed.now"
  sed 's/^/fail\t/' "$LOGS/failed.now" >> "$LOGS/result.tsv"

  # everything that failed is run again, known or new: a good version must not hang on a flaky test
  cp "$LOGS/failed.now" "$LOGS/failed.all"
  confirm "$LOGS/failed.all"
  printf 'end\t%s\n' "$RUN_ID" >> "$LOGS/result.tsv"
  # the tag hangs on the proof alone
  if why=$(verdict "$LOGS/result.tsv" "$HEAD_SHA" "$RUN_ID"); then
    save_failed all
    good || unsent=2
  else
    echo "$why" > "$LOGS/verdict"
    say "not good: $(head -1 "$LOGS/verdict") (all reasons in $LOGS/verdict)" >&2
    blame
    report_new "$kind"
    [ -s "$LOGS/body.md" ] || say_no_good "$LOGS/verdict"
    if [ "$kind" = broken ]; then save_failed broken; else save_failed all; fi
  fi
  echo "$HEAD_SHA" > "$W/full.sha"
  no_fault full
  flush_outbox || unsent=2
  checkout "$HEAD_SHA"
  (cd "$TREE" && AW_HEAVY_STATUS_FD=3 "$HEAVY" --light "${LIMITED[@]}" 15m dotnet clean AgenticWorkflow.slnx -c Release 3>&2 > "$LOGS/clean.log" 2>&1 9>&-)
  exit "$unsent"
}

# --- the timer's tick ---
full_due() {
  [ $(($(date +%s) - $(cat "$W/full.started" 2> /dev/null || echo 0))) -ge $FULL_EVERY ] || return 1
  [ ! -f "$W/untagged" ] && [ -z "$(good_here)" ] && [ "$HEAD_SHA" != "$(cat "$W/full.sha" 2> /dev/null)" ]
}

no_good_version() { # one issue when the newest good version is over 24 hours old
  local tag last hours open
  [ -f "$W/since" ] || date +%s > "$W/since"
  tag=$(git -C "$REPO" tag --list 'good/*' | sort | tail -1)
  last=$(cat "$W/since")
  if [[ $tag =~ ^good/([0-9]{8})T([0-9]{2})([0-9]{2})Z$ ]]; then
    last=$(date -u -d "${BASH_REMATCH[1]} ${BASH_REMATCH[2]}:${BASH_REMATCH[3]}" +%s)
  fi
  hours=$((($(date +%s) - last) / 3600))
  [ "$hours" -ge 24 ] && [ "$(cat "$W/no-good.told" 2> /dev/null)" != "${tag:-none}" ] || return 0
  open=$(gh issue list -R "$GITHUB" --label team:linux --state open --search "no good version in:title" --json number --jq '.[0].number // empty') || return 0
  [ -z "$open" ] || return 0
  printf 'Team: linux | news\n\nNo full run passed for %s hours.\n' "$hours" > "$W/no-good.md"
  gh issue create -R "$GITHUB" --title "[main] no good version for $hours h" --label team:linux --body-file "$W/no-good.md" > /dev/null && echo "${tag:-none}" > "$W/no-good.told"
}

tick() {
  newest_main
  # the timer's own worktree follows main; bash has read the whole script already
  [ "$HERE" != "$W/self/scripts" ] || own_worktree "$W/self" "$HEAD_SHA"
  no_good_version
  if full_due; then
    # its own unit: the timer's service ends with this pass and would take a child with it
    if systemd-run --user --quiet --collect --unit="$UNIT-full" --setenv=PATH="$PATH" --setenv=AW_STATE_DIR="$STATE_DIR" \
      bash "$HERE/main-watch.sh" --full --repo "$REPO" --github "$GITHUB" --state-issue "$STATE_ISSUE"; then
      say "full run started"
    else
      say "no full run started (one may still run)"
    fi
  fi
  pass
}

case "$MODE" in
  pass) pass ;;
  full) full_run ;;
  tick) tick ;;
esac
exit 0
}
