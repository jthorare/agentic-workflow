#!/usr/bin/env bash
# scripts/main-watch.sh — keeps watch on main (docs/teams/protocol.md section 6). The linux computer only (Linux: it needs
# flock). It needs no agent: plain git, dotnet, jq and gh.
#
#   scripts/main-watch.sh [--repo DIR]     one pass of the loop over the merges since the last pass
#
# One pass builds the newest origin/main. It built: main-builds moves to it, forward only and never forced. Then it runs the
# tests of the projects that changed (with all that reference them; a change to a shared build file runs all). A change in
# docs/, scripts/ or skills/ runs no test here: the full run covers those.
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
MIN_FREE_GB=10
STATE_DIR=${AW_STATE_DIR:-$HOME/.agentic-workflow}
W=$STATE_DIR/main-watch
TREE=$W/loop

say() { echo "main-watch: $*"; }
die() { say "$1" >&2; exit "${2:-2}"; }
usage() { echo "usage: scripts/main-watch.sh [--repo DIR] [--github OWNER/REPO] [--state-issue N]" >&2; exit 2; }
while [ $# -gt 0 ]; do
  case "$1" in
    --repo | --github | --state-issue) [ $# -ge 2 ] || usage ;;
    *) usage ;;
  esac
  case "$1" in --repo) REPO=$2 ;; --github) GITHUB=$2 ;; --state-issue) STATE_ISSUE=$2 ;; esac
  shift 2
done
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
port=7499
while (exec 3<> "/dev/tcp/127.0.0.1/$port") 2> /dev/null; do port=$((port - 1)); done
export AW_SINDRI_PORT=$port

mkdir -p "$W/stubs" "$W/outbox" || die "can't make $W"
exec 9> "$W/loop.lock"
flock -n 9 || { say "a pass is running"; exit 0; }
mkdir -p "$AW_SINDRI_HOME" && [ ! -L "$AW_SINDRI_HOME" ] || die "can't use $AW_SINDRI_HOME"
find "$AW_SINDRI_HOME" -mindepth 1 -delete
# A short TMPDIR of the run's own: a unix socket path has about 107 bytes, and the suites and tmux add their folders to it.
# The name is none of those that the leak checks of other runs watch in /tmp.
RUN_TMP=$(mktemp -d "${AW_MAIN_WATCH_TMP:-/tmp}/mw.XXXX") || die "can't make a TMPDIR"
trap 'find "$RUN_TMP" -delete 2> /dev/null' EXIT
[ ${#RUN_TMP} -le 20 ] || die "the TMPDIR $RUN_TMP is longer than 20 characters: a socket under it would not fit"
export TMPDIR=$RUN_TMP
# no model and no GitHub call can come from a test: these names fail at once
for c in claude codex cursor-agent agy gh; do
  printf '#!/bin/sh\necho "main-watch stub: %s is off" >&2\nexit 97\n' "$c" > "$W/stubs/$c" && chmod +x "$W/stubs/$c"
done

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
  local entry=$W/outbox.new name
  name=$(date -u +%Y%m%dT%H%M%S%N)
  mkdir -p "$entry" || die "can't make $entry"
  scrub < "$2" > "$entry/body"
  [ -z "$1" ] || echo "$1" | tr -d '@' | scrub | cut -c1-200 > "$entry/title"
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
  gh issue comment "$STATE_ISSUE" -R "$GITHUB" --body-file "$1/body" > /dev/null
}

flush_outbox() { # oldest first. A post about main that doesn't go through stops the rest; a note doesn't.
  local entry tries bad=0
  for entry in "$W/outbox"/*; do
    [ -d "$entry" ] || continue
    if ! send "$entry"; then
      say "could not post to GitHub: it waits for the next pass" >&2
      [ -f "$entry/pr" ] || return 1
      # a locked or deleted pull request never takes its note
      tries=$(($(cat "$entry/tries" 2> /dev/null || echo 0) + 1))
      echo "$tries" > "$entry/tries"
      if [ "$tries" -ge 3 ]; then
        { mkdir -p "$W/aside" && mv "$entry" "$W/aside/"; } || die "can't put a note aside"
        say "the note on #$(cat "$W/aside/${entry##*/}/pr") failed 3 times: put aside in $W/aside" >&2
      else bad=1; fi
      continue
    fi
    rm -f -- "$entry/body" "$entry/title" "$entry/issue.done" "$entry/pr" "$entry/tries"
    rmdir -- "$entry"
  done
  return "$bad"
}

# A note on a pull request, once. The check can be wrong for a stacked one, so it is a question: nothing is red.
note_view_version() { # pr, sha, what the check said
  local entry=$W/outbox.new name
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

# a fault of the computer: no result, try again next pass, and say so once when it keeps happening
fault() {
  note_fault "$1"
  exit 75
}
note_fault() {
  local n
  say "can't run: $1" >&2
  n=$(($(cat "$W/faults" 2> /dev/null || echo 0) + 1))
  echo "$n" > "$W/faults"
  if [ "$n" -ge 3 ] && [ ! -f "$W/faults.told" ]; then
    {
      printf "Team: linux | news\n\nThe loop on linux can't run: %s passes in a row ended with a fault of the computer. The last one:\n\n" "$n"
      echo "$1" | block
    } > "$W/fault.md"
    queue "" "$W/fault.md"
    : > "$W/faults.told"
    flush_outbox
  fi
}
machine_fault() { # exit code, log
  case "$1" in 3 | 75 | 124 | 127 | 130 | 137 | 143) return 0 ;; esac
  grep -qE 'NU1301|Unable to load the service index|No space left on device' "$2" 2> /dev/null
}

free_gb() { df -Pk "$W" | awk 'NR == 2 { print int($4 / 1048576) }'; }
need_disk() {
  [ "$(free_gb)" -ge "$MIN_FREE_GB" ] && return 0
  [ ! -d "$TREE" ] || { say "low disk: cleaning the loop's own build" >&2; (cd "$TREE" && "$HEAVY" --light dotnet clean AgenticWorkflow.slnx -c Release > /dev/null 2>&1 9>&-); }
  local free; free=$(free_gb)
  [ "$free" -ge "$MIN_FREE_GB" ] || fault "$free GB free on the disk, $MIN_FREE_GB needed"
}
checkout() { # sha: the loop's own worktree, clean at that commit
  if [ ! -e "$TREE/.git" ]; then
    git -C "$REPO" worktree prune
    git -C "$REPO" worktree add -q --detach "$TREE" "$1" || die "can't make the worktree $TREE"
  fi
  { git -C "$TREE" checkout -qf --detach "$1" && git -C "$TREE" clean -qfd; } || die "can't check out $1"
}

# run <log> <command...>: in the tree, with the stubs on PATH
run() {
  local log=$1; shift
  need_disk
  (cd "$TREE" && PATH="$W/stubs:$PATH" "$@") > "$log" 2>&1 < /dev/null 9>&-
}
LOCKED=-p:RestoreLockedMode=true # else a stale packages.lock.json is rewritten and the build passes
# build <log>: 0 built, 1 it did not build (BUILD_RC)
build() {
  local rc
  run "$1" "$HEAVY" --expensive dotnet build AgenticWorkflow.slnx -c Release -warnaserror "$LOCKED" && return 0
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
# test_project <tests/dir> <outdir> [method...]: prints the names that failed, one a line. Nothing printed means green.
# Call it with a redirect, never in a pipe: a fault has to end the pass.
test_project() {
  local dir=$1 out=$2 rc wrap=() filter=(); shift 2
  mkdir -p "$out/ctrf"
  [ $# = 0 ] || filter=(--filter-method "$@")
  if [ -f "$TREE/scripts/ci/shm-tmp.sh" ]; then
    wrap=(bash scripts/ci/shm-tmp.sh -- bash scripts/ci/tmp-leak-check.sh --)
  fi
  run "$out/test.log" "$HEAVY" --light timeout 45m "${wrap[@]}" dotnet test --project "$dir" -c Release "$LOCKED" \
    --filter-not-trait Lane=heavy "${filter[@]}" --ignore-exit-code 8 --results-directory "$out/ctrf" --report-xunit-ctrf
  rc=$?
  echo "$rc" > "$out/rc"
  forgot "$dir"
  local names
  names=$(jq -r '.results.tests[] | select(.status == "failed") | .name' "$out"/ctrf/*.ctrf 2> /dev/null)
  # a test that hangs is a failed test like any other; the "(" makes a rerun run the whole project
  [ "$rc" != 124 ] || names="${names:+$names$'\n'}(ran into the time limit)"
  if [ -z "$names" ] && [ "$rc" != 0 ]; then
    ! machine_fault "$rc" "$out/test.log" || fault "the tests of $dir ended with $rc"
  fi
  [ $# = 0 ] || [ "$(jq -s 'map(.results.summary.tests) | add // 0' "$out"/ctrf/*.ctrf 2> /dev/null)" != 0 ] \
    || { find "$out/ctrf" -delete; test_project "$dir" "$out"; return; } # the filter matched nothing: run the whole project
  if [ -n "$names" ]; then printf '%s\n' "$names"; elif [ "$rc" != 0 ]; then echo "(the run ended with $rc)"; fi
}

# The test projects that the changes between two commits can reach, one directory a line. The tree stands at the newer one.
affected() { # base head
  local file all="" changed=" " d
  while IFS= read -r file; do
    case "$file" in
      Directory.* | global.json | nuget.config | .editorconfig | BannedSymbols* | *.slnx | tests/fixtures/* | tests/*.props | src/*.props) all=1 ;;
      src/* | tests/*)
        d=$(dirname "$file")
        while [ "$d" != . ] && ! compgen -G "$TREE/$d/*.csproj" > /dev/null; do d=$(dirname "$d"); done
        if [ "$d" = . ]; then all=1; else changed="$changed$d "; fi ;;
    esac
  done < <(git -C "$TREE" diff --name-only "$1" "$2")
  local t
  for t in "$TREE"/tests/*.Tests; do
    [ -d "$t" ] || continue
    t=${t#"$TREE"/}
    if [ -n "$all" ] || reaches "$t" "$changed"; then echo "$t"; fi
  done
}
reaches() { # project dir, " changed dirs ": it, or one it references, changed
  local queue=("$1") seen=" " d proj ref
  while [ ${#queue[@]} -gt 0 ]; do
    d=${queue[0]} queue=("${queue[@]:1}")
    case "$seen" in *" $d "*) continue ;; esac
    seen="$seen$d "
    case "$2" in *" $d "*) return 0 ;; esac
    for proj in "$TREE/$d"/*.csproj; do
      [ -f "$proj" ] || continue
      while IFS= read -r ref; do
        ref=$(realpath -m "$TREE/$d/${ref//\\//}")
        queue+=("$(dirname "${ref#"$(realpath -m "$TREE")"/}")")
      done < <(sed -n 's/.*<ProjectReference Include="\([^"]*\)".*/\1/p' "$proj")
    done
  done
  return 1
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
  # a project that a commit before the head doesn't have has none of the items; at the head that proves nothing
  [ -d "$TREE/$2" ] || { [ "$1" = "$HEAD_SHA" ] || cp "$3" "$out/absent"; return 0; }
  run "$out/build.log" "$HEAVY" --light dotnet build "$2" -c Release -warnaserror "$LOCKED" || rc=$?
  if [ "$rc" != 0 ]; then
    ! machine_fault "$rc" "$out/build.log" || fault "the build of $2 ended with $rc"
    return 1
  fi
  local methods=() m
  if ! grep -q '^(' "$3"; then
    while IFS= read -r m; do methods+=("$m"); done < <(sed 's/(.*//' "$3" | sort -u)
  fi
  test_project "$2" "$out" "${methods[@]}" > "$out/all"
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
  local lo=-1 hi=$((${#BATCH[@]} - 1)) mid out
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
unproven() { # part, file of items
  local item
  while IFS= read -r item; do
    printf '%s\t%s\n' "$1" "$item" >> "$LOGS/unproven"
    grep -vxF "$1"$'\t'"$item" "$LOGS/failed.now" > "$LOGS/kept" || true
    cp "$LOGS/kept" "$LOGS/failed.now"
    say "not proven, so not posted: $1 $item" >&2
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

first_error() { # build log: the first error line, without the project in brackets
  grep -m1 -E '(^|: |:)[[:space:]]*error( [A-Za-z]+[0-9]+)?[[:space:]]*:' "$1" | sed -E 's/ \[[^]]*\]$//'
}
computer_error() { # exit code of a build, its log: the computer is the likelier cause
  local line
  case "$1" in 145) return 0 ;; esac
  [ "$1" -lt 128 ] || return 0
  line=$(first_error "$2")
  [ -n "$line" ] || return 0
  grep -qiE 'compatible( \.NET)? SDK (was )?not found|No space left on device' "$2" \
    || grep -qE 'NU1101|NU1102|NU1301|MSB6006|MSB3073.*code 127|NETSDK(1045|1147|1141|1004)|NETSDK[0-9]+.*(SDK|workload)' <<< "$line"
}
# a note, once per commit, when nothing can be said about main but main-builds stands still
note_no_build() { # words, the line that shows why
  [ "$(cat "$W/no-build.told" 2> /dev/null)" != "$HEAD_SHA" ] || return 0
  { printf 'Team: linux | news\n\n%s %s\n\n' "$1" "$HEAD_SHA"; echo "${2:-no error line}" | block; } > "$W/no-build.md"
  queue "" "$W/no-build.md"
  echo "$HEAD_SHA" > "$W/no-build.told"
  flush_outbox
}

# names are data: in a code block no @name notifies anyone
block() { echo '```'; sed "s/\`\`\`/'''/g"; echo '```'; }

# --- one pass ---
pass() {
  local unsent=0
  flush_outbox || unsent=2
  git -C "$REPO" fetch -q --prune origin main || die "could not fetch main"
  git -C "$REPO" fetch -q --prune origin '+refs/tags/good/*:refs/tags/good/*' || die "could not fetch the good tags"
  HEAD_SHA=$(git -C "$REPO" rev-parse origin/main) || die "no origin/main"
  if [ "$HEAD_SHA" = "$(cat "$W/seen" 2> /dev/null)" ]; then
    [ ! -f "$W/unpushed" ] || publish "$(cat "$W/unpushed")" || unsent=2
    exit "$unsent"
  fi

  # BASE is the last tested commit; without one (or after a rewritten main) there is no batch and nobody to name
  BASE=$(cat "$W/tested" 2> /dev/null)
  [ -n "$BASE" ] || BASE=$(git -C "$REPO" tag --list 'good/*' --merged "$HEAD_SHA" | sort | tail -1)
  if [ -z "$BASE" ]; then
    git -C "$REPO" fetch -q origin main-builds 2> /dev/null && BASE=$(git -C "$REPO" rev-parse FETCH_HEAD)
    [ "$BASE" != "$HEAD_SHA" ] || BASE=""
  fi
  [ -n "$BASE" ] && git -C "$REPO" merge-base --is-ancestor "$BASE" "$HEAD_SHA" || BASE=""
  BATCH=()
  [ -z "$BASE" ] || mapfile -t BATCH < <(git -C "$REPO" rev-list --reverse --first-parent "$BASE..$HEAD_SHA")

  LOGS=$W/logs/loop/$(date -u +%Y%m%dT%H%M%S)Z-${HEAD_SHA:0:12}
  mkdir -p "$LOGS" || die "can't make $LOGS"
  prune_logs loop
  touch "$W/failed.tsv"
  cp "$W/failed.tsv" "$LOGS/failed.before"
  local item
  local body=$LOGS/body.md first="" kind=red ran=() dir part items new old tag sha pr said viewed
  LOOKS=0 NOTES=()
  : > "$body"; : > "$LOGS/failed.now"; : > "$LOGS/unproven"
  checkout "$HEAD_SHA"

  local built=0 rc1 line
  if build "$LOGS/build.log"; then built=1
  else
    rc1=$BUILD_RC
    if build "$LOGS/build-again.log"; then
      built=1
      echo "$(date -u +%FT%TZ) $HEAD_SHA build the whole solution" >> "$W/flaky.log"
    else
      line=$(first_error "$LOGS/build.log")
      if computer_error "$rc1" "$LOGS/build.log" || computer_error "$BUILD_RC" "$LOGS/build-again.log" \
        || [ "$line" != "$(first_error "$LOGS/build-again.log")" ]; then
        say "this computer can't build ${HEAD_SHA:0:12}: ${line:-no error line}" >&2
        note_no_build "This computer can't build" "$line"
        exit 75
      fi
    fi
  fi
  if [ "$built" = 1 ]; then
    line=$(git -C "$TREE" status --porcelain)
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
    done
  else
    kind=broken
    printf 'build\tAgenticWorkflow.slnx does not build\n' > "$LOGS/failed.now"
  fi

  # what fails now and did not in the last pass
  grep -vxFf "$LOGS/failed.before" "$LOGS/failed.now" > "$LOGS/failed.new" || true
  # shellcheck disable=SC2013  # a part is one word
  for part in $(cut -f1 "$LOGS/failed.new" | sort -u); do
    tag=$(basename "$part")
    items=$LOGS/items-$tag
    awk -F'\t' -v p="$part" '$1 == p { print $2 }' "$LOGS/failed.new" > "$items"

    # once more at the newest commit (the build was already built twice)
    if [ "$part" != build ]; then
      rerun "$HEAD_SHA" "$part" "$items" "$LOGS/again-$tag" || true
      while IFS= read -r item; do
        say "flaky: $part $item"
        printf '%s %s %s %s\n' "$(date -u +%FT%TZ)" "$HEAD_SHA" "$part" "$item" >> "$W/flaky.log"
        grep -vxF "$part"$'\t'"$item" "$LOGS/failed.now" > "$LOGS/kept" || true
        cp "$LOGS/kept" "$LOGS/failed.now"
      done < "$LOGS/again-$tag/passed"
      grep -vxFf <(cat "$LOGS/again-$tag/passed" "$LOGS/again-$tag/failed") "$items" > "$LOGS/notrun-$tag" || true
      unproven "$part" "$LOGS/notrun-$tag"
      cp "$LOGS/again-$tag/failed" "$items"
    fi
    [ -s "$items" ] || continue
    if [ -z "$BASE" ]; then unproven "$part" "$items"; continue; fi

    # what fails at the base already is older than the batch, or the computer: neither is a post
    old=$LOGS/base-$tag new=$LOGS/new-$tag
    rerun "$BASE" "$part" "$items" "$old" || not_built "$BASE" "$part"
    grep -xFf <(cat "$old/passed" "$old/absent" 2> /dev/null) "$items" > "$new" || true
    grep -vxFf "$new" "$items" > "$LOGS/old-$tag" || true
    unproven "$part" "$LOGS/old-$tag"
    [ -s "$new" ] || continue

    prove "$part" "$new"
    grep -vxFf "$RED" "$new" > "$LOGS/late-$tag" 2> /dev/null || true
    unproven "$part" "$LOGS/late-$tag"
    [ -s "$RED" ] || continue
    [ -n "$first" ] || first="$(head -1 "$RED") $WHO"
    {
      echo "**$part** fails $WHO:"
      head -30 "$RED" | sed 's/^/- /' | block
      if [ "$part" = build ]; then grep -E ': error ' "$LOGS/build.log" | sort -u | head -10 | block; fi
    } >> "$body"
  done

  # nothing proven and something failed: a fault of the computer. A test that was so in the two passes before this one too is
  # taken as known, so it doesn't stop the loop for good. A build never is.
  if [ -s "$LOGS/unproven" ] && [ ! -s "$body" ]; then
    local why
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

  if [ -s "$body" ]; then
    {
      printf 'Team: linux | %s\n\nMain at %s.\n\n' "$kind" "$HEAD_SHA"
      cat "$body"
      [ ${#NOTES[@]} = 0 ] || printf '%s\n' "${NOTES[@]}"
    } > "$LOGS/post.md"
    queue "[main] $kind: $first" "$LOGS/post.md"
    say "$kind at ${HEAD_SHA:0:12}: reported ($LOOKS looks)"
  else
    say "${HEAD_SHA:0:12}: nothing new ($(wc -l < "$LOGS/failed.now") known failures)"
  fi

  # Saved before anything is sent: what is in the outbox is sent again, never found again.
  if [ "$kind" = broken ]; then
    grep -q '^build	' "$W/failed.tsv" || cat "$LOGS/failed.now" >> "$W/failed.tsv"
  else
    awk -F'\t' -v ran="${ran[*]}" 'BEGIN { n = split(ran, a, " "); for (i = 1; i <= n; i++) done[a[i]] = 1 } !($1 in done) && $1 != "build"' \
      "$LOGS/failed.before" > "$LOGS/kept"
    cat "$LOGS/kept" "$LOGS/failed.now" > "$W/failed.tsv"
    echo "$HEAD_SHA" > "$W/tested"
  fi
  echo "$HEAD_SHA" > "$W/viewed"
  echo "$HEAD_SHA" > "$W/seen"
  rm -f "$W/faults" "$W/faults.told"
  flush_outbox || unsent=2
  exit "$unsent"
}
pass
}
