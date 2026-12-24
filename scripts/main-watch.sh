#!/usr/bin/env bash
# scripts/main-watch.sh — keeps watch on main (docs/teams/protocol.md section 6). The linux computer only (Linux: it needs
# flock). It needs no agent: plain git, dotnet, jq and gh.
#
#   scripts/main-watch.sh [--repo DIR]     one pass of the loop over the merges since the last pass
#   scripts/main-watch.sh --full           the full run on the newest main: every part of scripts/ci/full-run.json
#   scripts/main-watch.sh --tick           what the timer runs: starts the full run when it is due, then a pass
#   scripts/main-watch.sh --install-timer      a systemd timer of the user, every 5 minutes, running in its own worktree
#   scripts/main-watch.sh --uninstall-timer    stops the timer and deletes its two files
#
# The full run is due every 6 hours when main moved. Green: it pushes the tag good/<yyyymmdd>T<hhmm>Z (seam 6) and writes
# `good` with the full sha and the counts on State of main. Red: no tag; what is new is searched for since the last tag.
# After 24 hours without a good version --tick opens the issue `[main] no good version for <n> h`. The full run has its own
# worktree and lock, so it doesn't stop the passes.
#
# How it waits: every build and test goes through heavy. The timer's tick and each full run are a heavy session of their
# own, so they don't queue behind the builds of an agent session. A pass run by hand in a session does: one heavy job at a
# time per session. All still share the computer's slots (one for the whole-solution build, the light ones for a test
# project). heavy gives up after 90 minutes, then this ends with exit 75 and the next run tries again.
#
# One pass builds the newest origin/main. It built: main-builds moves to it, forward only and never forced. Then it runs the
# tests of the projects that changed (with all that reference them; a change to a shared build file runs all). What fails now
# and did not in the last pass is searched for in the batch by halves, running only what failed, and reported: one open issue
# with the label main:red, and a `broken` or `red` comment on State of main. A change in docs/, scripts/ or skills/ runs no
# test here: the full run covers those.
#
#   --repo DIR          the clone to work from (default: this script's). Its main folder is never checked out or written
#   --github OWNER/REPO where issues and comments go (default: from origin's address)
#   --state-issue N     the State of main issue (default 6031)
#
# State, logs and the worktree live in $AW_STATE_DIR/main-watch. Builds go through heavy. Under 10 GB free disk it stops
# before it starts a build. Passes run one at a time; a second one leaves at once.
# Exit: 0 done (also a red main, once reported) or nothing to do, 2 usage or something it could not do (it tries again at the
# next pass), 75 the disk is too full or heavy gave up waiting.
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
FULL_EVERY=$((6 * 3600))
UNITS=${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user
UNIT=sindri-main-watch

say() { echo "main-watch: $*"; }
die() { say "$1" >&2; exit "${2:-2}"; }
usage() { echo "usage: scripts/main-watch.sh [--full|--tick|--install-timer|--uninstall-timer] [--repo DIR] [--github OWNER/REPO] [--state-issue N]" >&2; exit 2; }
MODE=pass
while [ $# -gt 0 ]; do
  case "$1" in
    --full | --tick | --install-timer | --uninstall-timer) MODE=${1#--}; shift; continue ;;
    -h | --help) sed -n '2,/^# The whole script/{/^# The whole script/d;s/^# \{0,1\}//;p;}' "${BASH_SOURCE[0]}"; exit 0 ;;
    --repo | --github | --state-issue) [ $# -ge 2 ] || usage ;;
    *) usage ;;
  esac
  case "$1" in --repo) REPO=$2 ;; --github) GITHUB=$2 ;; --state-issue) STATE_ISSUE=$2 ;; esac
  shift 2
done
if [ "$MODE" = uninstall-timer ]; then
  systemctl --user disable --now "$UNIT.timer" > /dev/null 2>&1
  rm -f "$UNITS/$UNIT.service" "$UNITS/$UNIT.timer"
  systemctl --user daemon-reload || die "systemctl --user daemon-reload failed"
  say "the timer is gone"; exit 0
fi
# the timer's runs are heavy sessions of their own, however they were started. The jobs they start don't inherit it.
case "$MODE" in tick | full) export AW_HEAVY_SESSION_PID=$$ ;; esac
JOB=(env -u AW_HEAVY_SESSION_PID)
for c in git jq gh flock; do command -v "$c" > /dev/null || die "$c is missing"; done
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

mkdir -p "$W/stubs" || die "can't make $W"
# the clone's main folder, also when --repo is a worktree of it: only git's own commands run there, never a checkout
REPO=$(dirname "$(git -C "$REPO" rev-parse --path-format=absolute --git-common-dir)") || die "$REPO is no git repository"
# no model and no GitHub call can come from a test: these names fail at once
for c in claude codex cursor-agent agy gh; do
  printf '#!/bin/sh\necho "main-watch stub: %s is off" >&2\nexit 97\n' "$c" > "$W/stubs/$c" && chmod +x "$W/stubs/$c"
done

own_worktree() { # dir sha: a worktree of the script's own, clean at that commit
  if [ ! -e "$1/.git" ]; then
    git -C "$REPO" worktree add -q --detach "$1" "$2" 9>&- || die "can't make the worktree $1"
  fi
  { git -C "$1" checkout -qf --detach "$2" 9>&- && git -C "$1" clean -qfd 9>&-; } || die "can't check out $2 in $1"
}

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
}
if [ "$MODE" = install-timer ]; then install_timer; exit 0; fi

free_gb() { df -Pk "$W"| awk 'NR == 2 { print int($4 / 1048576) }'; }
need_disk() {
  [ "$(free_gb)" -ge "$MIN_FREE_GB" ] && return 0
  [ ! -d "$TREE" ] || { say "low disk: cleaning the loop's own build"; (cd "$TREE" && "$HEAVY" --light dotnet clean AgenticWorkflow.slnx -c Release > /dev/null 2>&1 9>&-); }
  local free; free=$(free_gb)
  [ "$free" -ge "$MIN_FREE_GB" ] || die "stopped: $free GB free on the disk, $MIN_FREE_GB needed" 75
}
checkout() { own_worktree "$TREE" "$1"; }

# run <log> <command...>: in the tree, with the stubs on PATH. A heavy wait that ran out is no test result.
run() {
  local log=$1 rc; shift
  need_disk
  (cd "$TREE" && PATH="$W/stubs:$PATH" "$@") > "$log" 2>&1 < /dev/null 9>&-
  rc=$?
  [ "$rc" != 75 ] || die "heavy gave up waiting for a slot" 75
  return "$rc"
}
build() { run "$1" "$HEAVY" --expensive "${JOB[@]}" dotnet build AgenticWorkflow.slnx -c Release -warnaserror; }

# test_project <tests/dir> <outdir> [method...]: prints the names that failed, one a line. Nothing printed means green.
test_project() {
  local dir=$1 out=$2 rc wrap=() filter=(); shift 2
  mkdir -p "$out/ctrf"
  [ $# = 0 ] || filter=(--filter-method "$@")
  if [ -f "$TREE/scripts/ci/shm-tmp.sh" ]; then
    wrap=(bash scripts/ci/shm-tmp.sh -- bash scripts/ci/tmp-leak-check.sh --)
  fi
  run "$out/test.log" "$HEAVY" --light "${JOB[@]}" timeout 45m "${wrap[@]}" dotnet test --project "$dir" -c Release \
    --filter-not-trait Lane=heavy "${filter[@]}" --ignore-exit-code 8 --results-directory "$out/ctrf" --report-xunit-ctrf
  rc=$?
  [ $# = 0 ] || [ "$(jq -s 'map(.results.summary.tests) | add // 0' "$out"/ctrf/*.json 2> /dev/null)" != 0 ] \
    || { rm -rf "$out/ctrf"; test_project "$dir" "$out"; return; } # the filter matched nothing: run the whole project
  local names
  names=$(jq -r '.results.tests[] | select(.status == "failed") | .name' "$out"/ctrf/*.json 2> /dev/null)
  if [ -n "$names" ]; then printf '%s\n' "$names"; elif [ "$rc" != 0 ]; then echo "(the run ended with $rc)"; fi
}

# a field of a part of the tree's full-run.json, empty when it isn't set
part_field() { jq -r --arg n "$1" --arg f "$2" '.parts[] | select(.name == $n) | .[$f] // empty' "$TREE/scripts/ci/full-run.json" 2> /dev/null; }

# script_part <name> <outdir> [item...]: a part that is a command. Prints what failed, one a line.
script_part() {
  local name=$1 out=$2 rc cmd slot failed s i=0; shift 2
  mkdir -p "$out"
  cmd=$(part_field "$name" run) slot=$(part_field "$name" slot)
  if [ "$name" = bash-suites ] && [ $# -gt 0 ] && [ "${1:0:1}" != "(" ]; then
    for s in "$@"; do # only the suites that failed, each in the runner's own sandbox
      i=$((i + 1))
      run "$out/$i.run" "$HEAVY" --light "${JOB[@]}" bash scripts/ci/bash-tests.sh --run-one ser "$s" "$out" "$i"
      [ "$(cat "$out/$i.rc" 2> /dev/null)" = 0 ] || echo "$s"
    done
    return
  fi
  [ -n "$cmd" ] || { echo "(no such part in full-run.json)"; return; }
  run "$out/$name.log" "$HEAVY" "--${slot:-light}" "${JOB[@]}" bash -c "$cmd"
  rc=$?
  # a format run that printed errors and left with 0 has happened
  if [ "$name" = format ] && [ "$rc" = 0 ] && grep -q ' error ' "$out/$name.log"; then rc=log; fi
  [ "$rc" != 0 ] || return 0
  failed=$(sed -n 's/^  failed: //p' "$out/$name.log")
  echo "${failed:-(the run ended with $rc)}"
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

# look <sha> <part> <items file>: 0 the part fails there as it does at the newest commit, 1 it doesn't. Runs only that part.
look() {
  local out
  out=$LOGS/look-${1:0:12}-$(basename "$2")
  mkdir -p "$out"
  checkout "$1"
  LOOKS=$((LOOKS + 1))
  if [ "$2" = build ]; then ! build "$out/build.log"; return; fi
  if [[ $2 != tests/* ]]; then
    local wanted
    mapfile -t wanted < "$3"
    script_part "$2" "$out" "${wanted[@]}" > "$out/failed"
    grep -qxFf "$3" "$out/failed"; return
  fi
  if ! run "$out/build.log" "$HEAVY" --light "${JOB[@]}" dotnet build "$2" -c Release -warnaserror; then
    NOTES+=("${1:0:12} did not build $2, so the cause can be older than the pull request named here")
    return 1
  fi
  local methods=() m
  if ! grep -q '^(' "$3"; then
    while IFS= read -r m; do methods+=("$m"); done < <(sed 's/(.*//' "$3" | sort -u)
  fi
  test_project "$2" "$out" "${methods[@]}" > "$out/failed"
  grep -qxFf "$3" "$out/failed"
}

# culprit <part> <items file>: sets CULPRIT to the first commit of the batch where the part fails, by halves.
culprit() {
  local lo=-1 hi=$((${#BATCH[@]} - 1)) mid
  while [ $((hi - lo)) -gt 1 ]; do
    mid=$(((lo + hi) / 2))
    if look "${BATCH[$mid]}" "$1" "$2"; then hi=$mid; else lo=$mid; fi
  done
  CULPRIT=${BATCH[$hi]}
}

name_of() { # sha: "#12 (abc123def456)", or the sha alone
  local pr; pr=$(git -C "$REPO" log -1 --format=%s "$1" | sed -nE 's/.*\(#([0-9]+)\)$/\1/p')
  if [ -n "$pr" ]; then echo "#$pr (${1:0:12})"; else echo "${1:0:12}"; fi
}
# the repo is public: no path of this computer in anything posted
scrub() { sed -e "s#$TREE#<tree>#g" -e "s#$W#<watch>#g" -e "s#$HOME#<home>#g" -e "s#$(hostname)#<host>#g"; }

report() { # kind(broken|red) head body-file title
  local body=$LOGS/post.md issue
  { echo "Team: linux | $1"; echo; echo "Main at $2."; echo; cat "$3"; } | scrub > "$body"
  issue=$(gh issue list -R "$GITHUB" --label main:red --state open --json number --jq '.[0].number // empty') \
    || die "gh could not list the issues"
  if [ -n "$issue" ]; then
    gh issue comment "$issue" -R "$GITHUB" --body-file "$body" > /dev/null || die "gh could not comment on #$issue"
  else
    gh issue create -R "$GITHUB" --title "$(echo "$4" | scrub | cut -c1-200)" --label main:red --label team:linux \
      --body-file "$body" > /dev/null || die "gh could not open the issue"
  fi
  gh issue comment "$STATE_ISSUE" -R "$GITHUB" --body-file "$body" > /dev/null || die "gh could not comment on State of main"
}

push_builds() { # sha: main-builds forward to it, never backwards and never forced
  local now; now=$(git -C "$REPO" ls-remote origin refs/heads/main-builds | cut -f1)
  if [ -n "$now" ]; then
    git -C "$REPO" fetch -q origin main-builds || return 1
    ! git -C "$REPO" merge-base --is-ancestor "$1" "$now" || return 0
    git -C "$REPO" merge-base --is-ancestor "$now" "$1" || { say "main-builds is not behind ${1:0:12}: left alone"; return 0; }
  fi
  git -C "$REPO" push -q origin "$1:refs/heads/main-builds" 9>&-
}

# --- shared by the pass and the full run ---
newest_main() {
  git -C "$REPO" fetch -q --prune origin main || die "could not fetch main"
  git -C "$REPO" fetch -q --prune origin '+refs/tags/good/*:refs/tags/good/*' || die "could not fetch the good tags"
  HEAD_SHA=$(git -C "$REPO" rev-parse origin/main) || die "no origin/main"
}
newest_good() { git -C "$REPO" tag --list 'good/*' --merged "$HEAD_SHA" | sort | tail -1; }
good_here() { git -C "$REPO" tag --list 'good/*' --points-at "$HEAD_SHA" | head -1; }

# start_run <log folder>: needs HEAD_SHA and BASE (empty: no commit known to be good, so nothing is searched)
start_run() {
  BATCH=()
  [ -z "$BASE" ] || mapfile -t BATCH < <(git -C "$REPO" rev-list --reverse --first-parent "$BASE..$HEAD_SHA")
  LOGS=$W/logs/$1/$(date -u +%Y%m%dT%H%M%S)Z-${HEAD_SHA:0:12}
  mkdir -p "$LOGS" || die "can't make $LOGS"
  find "$W/logs/$1" -mindepth 1 -maxdepth 1 -type d | sort | head -n -10 | xargs -r rm -rf
  touch "$W/failed.tsv"
  cp "$W/failed.tsv" "$LOGS/failed.before"
  BODY=$LOGS/body.md FIRST="" LOOKS=0 NOTES=()
  : > "$BODY"; : > "$LOGS/failed.now"
}

# what fails now and did not in the last run: each part is searched for in the batch and written into the report
search_new() {
  local part items who
  grep -vxFf "$LOGS/failed.before" "$LOGS/failed.now" > "$LOGS/failed.new" || true
  # shellcheck disable=SC2013  # a part is one word
  for part in $(cut -f1 "$LOGS/failed.new" | sort -u); do
    items=$LOGS/items-$(basename "$part")
    awk -F'\t' -v p="$part" '$1 == p { print $2 }' "$LOGS/failed.new" > "$items"
    who="at ${HEAD_SHA:0:12}"
    if [ ${#BATCH[@]} -gt 0 ]; then culprit "$part" "$items"; who="since $(name_of "$CULPRIT")"; fi
    [ -n "$FIRST" ] || FIRST="$(head -1 "$items") $who"
    {
      echo "**$part** fails $who:"
      sed 's/^/- /' "$items" | head -30
      if [ "$part" = build ]; then echo; echo '```'; grep -E ': error ' "$LOGS/build.log" | sort -u | head -10; echo '```'; fi
      echo
    } >> "$BODY"
  done
}

report_new() { # broken|red
  local note
  if [ -s "$BODY" ]; then
    for note in "${NOTES[@]}"; do echo "$note" >> "$BODY"; done
    report "$1" "$HEAD_SHA" "$BODY" "[main] $1: $FIRST"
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

# --- one pass ---
pass() {
  exec 9> "$W/loop.lock"
  flock -n 9 || { say "a pass is running"; exit 0; }
  newest_main
  [ "$HEAD_SHA" != "$(cat "$W/seen" 2> /dev/null)" ] || exit 0
  BASE=$(cat "$W/tested" 2> /dev/null)
  [ -n "$BASE" ] || BASE=$(newest_good)
  [ -n "$BASE" ] && git -C "$REPO" merge-base --is-ancestor "$BASE" "$HEAD_SHA" || BASE=$HEAD_SHA
  start_run loop
  [ ${#BATCH[@]} -gt 0 ] || BATCH=("$HEAD_SHA")
  local pushed=0 ran=() dir sha pr said kind
  checkout "$HEAD_SHA"

  if build "$LOGS/build.log"; then
    kind=red
    push_builds "$HEAD_SHA" || { say "could not push main-builds"; pushed=2; }
    mapfile -t ran < <(affected "$BASE" "$HEAD_SHA")
    for dir in "${ran[@]}"; do
      say "test $dir"
      test_project "$dir" "$LOGS/$(basename "$dir")" | sed "s#^#$dir\t#" >> "$LOGS/failed.now" || exit $? # a stop inside the pipe must stop the run
    done
  else
    kind=broken
    printf 'build\tAgenticWorkflow.slnx does not build\n' > "$LOGS/failed.now"
  fi
  search_new

  # a raised view version must have been free on main before its merge
  for sha in "${BATCH[@]}"; do
    pr=$(git -C "$REPO" log -1 --format=%s "$sha" | sed -nE 's/.*\(#([0-9]+)\)$/\1/p')
    [ -n "$pr" ] && [ "$sha" != "$BASE" ] || continue
    git -C "$REPO" fetch -q origin "refs/pull/$pr/head" 2> /dev/null || { say "no head of #$pr: view version not checked"; continue; }
    said=$(cd "$REPO" && bash "$HERE/check-view-version.sh" --head FETCH_HEAD --against "$sha^" 2>&1)
    [ $? = 1 ] || continue
    [ -n "$FIRST" ] || FIRST="view version taken twice by #$pr"
    { echo "**view version**, #$pr (${sha:0:12}):"; echo "$said"; echo; } >> "$BODY"
  done
  report_new "$kind"

  # Save only now: a pass that could not report or push runs again.
  [ "$pushed" = 0 ] || exit 2
  save_failed "$kind" "${ran[@]}"
  [ "$kind" = broken ] || echo "$HEAD_SHA" > "$W/tested"
  echo "$HEAD_SHA" > "$W/seen"
}

# --- the full run ---
total() { jq -s "map(.results.summary | $1) | add // 0" "$LOGS"/tests.*/ctrf/*.json 2> /dev/null || echo 0; }

good() { # one tag on HEAD_SHA, then `good` on State of main. $W/unsaid stays while the comment is still owed.
  local tag counts
  : > "$W/unsaid"
  tag=$(good_here)
  if [ -z "$tag" ]; then
    tag=good/$(date -u +%Y%m%dT%H%MZ)
    git -C "$REPO" tag "$tag" "$HEAD_SHA" || die "can't make the tag $tag"
    git -C "$REPO" push -q origin "refs/tags/$tag" 9>&- || { git -C "$REPO" tag -d "$tag" > /dev/null; die "could not push $tag"; }
  fi
  counts="passed $(total .passed), skipped $(total '(.skipped // 0) + (.pending // 0)'), failed 0"
  printf 'Team: linux | good\n\nMain at %s passed the full run: %s.\nTag: %s\n' "$HEAD_SHA" "$counts" "$tag" > "$LOGS/good.md"
  gh issue comment "$STATE_ISSUE" -R "$GITHUB" --body-file "$LOGS/good.md" > /dev/null || die "gh could not comment on State of main"
  rm -f "$W/unsaid"
  say "good: $tag on ${HEAD_SHA:0:12}, $counts"
}

full_run() {
  TREE=$W/full
  exec 9> "$W/full.lock"
  flock -n 9 || { say "a full run is running"; exit 0; }
  newest_main
  if [ ! -f "$W/unsaid" ] && [ -n "$(good_here)" ]; then say "${HEAD_SHA:0:12} is good already"; exit 0; fi
  date +%s > "$W/full.started"
  BASE=$(newest_good)
  start_run full
  checkout "$HEAD_SHA"
  [ -f "$TREE/scripts/ci/full-run.json" ] || die "no scripts/ci/full-run.json at ${HEAD_SHA:0:12}"
  local parts part dir t kind=red
  mapfile -t parts < <(jq -r '.parts[].name' "$TREE/scripts/ci/full-run.json")
  # a test project that nobody listed still runs
  for t in "$TREE"/tests/*.Tests; do
    dir=${t#"$TREE"/}
    jq -e --arg d "$dir" 'any(.parts[]; .project == $d)' "$TREE/scripts/ci/full-run.json" > /dev/null || parts+=("$dir")
  done
  for part in "${parts[@]}"; do
    say "full run: $part"
    dir=$(part_field "$part" project)
    [[ $part != tests/* ]] || dir=$part
    if [ "$part" = build ]; then
      build "$LOGS/build.log" && continue
      kind=broken
      printf 'build\tAgenticWorkflow.slnx does not build\n' > "$LOGS/failed.now"
      break
    elif [ -n "$dir" ]; then
      test_project "$dir" "$LOGS/tests.$(basename "$dir")" | sed "s#^#$dir\t#" >> "$LOGS/failed.now" || exit $? # a stop inside the pipe must stop the run
    else
      script_part "$part" "$LOGS/$part" | sed "s#^#$part\t#" >> "$LOGS/failed.now"
    fi
  done
  [ -z "$(git -C "$TREE" status --porcelain)" ] || printf 'tree\tthe run left files in the tree\n' >> "$LOGS/failed.now"

  if [ -s "$LOGS/failed.now" ]; then
    search_new
    report_new "$kind"
    rm -f "$W/unsaid"
  else
    good
  fi
  if [ "$kind" = broken ]; then save_failed broken; else save_failed all; fi
  echo "$HEAD_SHA" > "$W/full.sha"
  checkout "$HEAD_SHA"
  (cd "$TREE" && "$HEAVY" --light dotnet clean AgenticWorkflow.slnx -c Release > "$LOGS/clean.log" 2>&1 9>&-)
}

# --- the timer's tick ---
full_due() {
  [ $(($(date +%s) - $(cat "$W/full.started" 2> /dev/null || echo 0))) -ge $FULL_EVERY ] || return 1
  [ ! -f "$W/unsaid" ] || return 0
  [ -z "$(good_here)" ] && [ "$HEAD_SHA" != "$(cat "$W/full.sha" 2> /dev/null)" ]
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
  [ "$hours" -ge 24 ] || return 0
  open=$(gh issue list -R "$GITHUB" --label team:linux --state open --search "no good version in:title" --json number --jq '.[0].number // empty') || return 0
  [ -z "$open" ] || return 0
  printf 'Team: linux | news\n\nNo full run passed for %s hours.\n' "$hours" > "$W/no-good.md"
  gh issue create -R "$GITHUB" --title "[main] no good version for $hours h" --label team:linux --body-file "$W/no-good.md" > /dev/null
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
