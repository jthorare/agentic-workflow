#!/usr/bin/env bash
# scripts/main-watch.sh — keeps watch on main (docs/teams/protocol.md section 6). The linux computer only (Linux: it needs
# flock). It needs no agent: plain git, dotnet, jq and gh.
#
#   scripts/main-watch.sh [--repo DIR]     one pass of the loop over the merges since the last pass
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
exec 9> "$W/loop.lock"
flock -n 9 || { say "a pass is running"; exit 0; }
# no model and no GitHub call can come from a test: these names fail at once
for c in claude codex cursor-agent agy gh; do
  printf '#!/bin/sh\necho "main-watch stub: %s is off" >&2\nexit 97\n' "$c" > "$W/stubs/$c" && chmod +x "$W/stubs/$c"
done

free_gb() { df -Pk "$W" | awk 'NR == 2 { print int($4 / 1048576) }'; }
need_disk() {
  [ "$(free_gb)" -ge "$MIN_FREE_GB" ] && return 0
  [ ! -d "$TREE" ] || { say "low disk: cleaning the loop's own build"; (cd "$TREE" && "$HEAVY" --light dotnet clean AgenticWorkflow.slnx -c Release > /dev/null 2>&1 9>&-); }
  local free; free=$(free_gb)
  [ "$free" -ge "$MIN_FREE_GB" ] || die "stopped: $free GB free on the disk, $MIN_FREE_GB needed" 75
}
checkout() { # sha: the loop's own worktree, clean at that commit
  if [ ! -e "$TREE/.git" ]; then
    git -C "$REPO" worktree add -q --detach "$TREE" "$1" 9>&- || die "can't make the worktree $TREE"
  fi
  { git -C "$TREE" checkout -qf --detach "$1" 9>&- && git -C "$TREE" clean -qfd 9>&-; } || die "can't check out $1"
}

# run <log> <command...>: in the tree, with the stubs on PATH. A heavy wait that ran out is no test result.
run() {
  local log=$1 rc; shift
  need_disk
  (cd "$TREE" && PATH="$W/stubs:$PATH" "$@") > "$log" 2>&1 < /dev/null 9>&-
  rc=$?
  [ "$rc" != 75 ] || die "heavy gave up waiting for a slot" 75
  return "$rc"
}
build() { run "$1" "$HEAVY" --expensive dotnet build AgenticWorkflow.slnx -c Release -warnaserror; }

# test_project <tests/dir> <outdir> [method...]: prints the names that failed, one a line. Nothing printed means green.
test_project() {
  local dir=$1 out=$2 rc wrap=() filter=(); shift 2
  mkdir -p "$out/ctrf"
  [ $# = 0 ] || filter=(--filter-method "$@")
  if [ -f "$TREE/scripts/ci/shm-tmp.sh" ]; then
    wrap=(bash scripts/ci/shm-tmp.sh -- bash scripts/ci/tmp-leak-check.sh --)
  fi
  run "$out/test.log" "$HEAVY" --light timeout 45m "${wrap[@]}" dotnet test --project "$dir" -c Release \
    --filter-not-trait Lane=heavy "${filter[@]}" --ignore-exit-code 8 --results-directory "$out/ctrf" --report-xunit-ctrf
  rc=$?
  [ $# = 0 ] || [ "$(jq -s 'map(.results.summary.tests) | add // 0' "$out"/ctrf/*.json 2> /dev/null)" != 0 ] \
    || { rm -rf "$out/ctrf"; test_project "$dir" "$out"; return; } # the filter matched nothing: run the whole project
  local names
  names=$(jq -r '.results.tests[] | select(.status == "failed") | .name' "$out"/ctrf/*.json 2> /dev/null)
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

# look <sha> <part> <items file>: 0 the part fails there as it does at the newest commit, 1 it doesn't. Runs only that part.
look() {
  local out
  out=$LOGS/look-${1:0:12}-$(basename "$2")
  mkdir -p "$out"
  checkout "$1"
  LOOKS=$((LOOKS + 1))
  if [ "$2" = build ]; then ! build "$out/build.log"; return; fi
  if ! run "$out/build.log" "$HEAVY" --light dotnet build "$2" -c Release -warnaserror; then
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

# --- one pass ---
git -C "$REPO" fetch -q --prune origin main || die "could not fetch main"
git -C "$REPO" fetch -q --prune origin '+refs/tags/good/*:refs/tags/good/*' || die "could not fetch the good tags"
HEAD_SHA=$(git -C "$REPO" rev-parse origin/main) || die "no origin/main"
[ "$HEAD_SHA" != "$(cat "$W/seen" 2> /dev/null)" ] || exit 0
BASE=$(cat "$W/tested" 2> /dev/null)
[ -n "$BASE" ] || BASE=$(git -C "$REPO" tag --list 'good/*' --merged "$HEAD_SHA" | sort | tail -1)
[ -n "$BASE" ] && git -C "$REPO" merge-base --is-ancestor "$BASE" "$HEAD_SHA" || BASE=$HEAD_SHA
mapfile -t BATCH < <(git -C "$REPO" rev-list --reverse --first-parent "$BASE..$HEAD_SHA")
[ ${#BATCH[@]} -gt 0 ] || BATCH=("$HEAD_SHA")
LOGS=$W/logs/$(date -u +%Y%m%dT%H%M%S)Z-${HEAD_SHA:0:12}
mkdir -p "$LOGS" || die "can't make $LOGS"
find "$W/logs" -mindepth 1 -maxdepth 1 -type d | sort | head -n -10 | xargs -r rm -rf

touch "$W/failed.tsv"
cp "$W/failed.tsv" "$LOGS/failed.before"
BODY=$LOGS/body.md FIRST="" LOOKS=0 NOTES=() pushed=0 ran=()
: > "$BODY"; : > "$LOGS/failed.now"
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

# what fails now and did not in the last pass
grep -vxFf "$LOGS/failed.before" "$LOGS/failed.now" > "$LOGS/failed.new" || true
# shellcheck disable=SC2013  # a part is one word
for part in $(cut -f1 "$LOGS/failed.new" | sort -u); do
  items=$LOGS/items-$(basename "$part")
  awk -F'\t' -v p="$part" '$1 == p { print $2 }' "$LOGS/failed.new" > "$items"
  culprit "$part" "$items"
  who=$(name_of "$CULPRIT")
  [ -n "$FIRST" ] || FIRST="$(head -1 "$items") from $who"
  {
    echo "**$part** fails since $who:"
    sed 's/^/- /' "$items" | head -30
    if [ "$part" = build ]; then echo; echo '```'; grep -E ': error ' "$LOGS/build.log" | sort -u | head -10; echo '```'; fi
    echo
  } >> "$BODY"
done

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

if [ -s "$BODY" ]; then
  for note in "${NOTES[@]}"; do echo "$note" >> "$BODY"; done
  report "$kind" "$HEAD_SHA" "$BODY" "[main] $kind: $FIRST"
  say "$kind at ${HEAD_SHA:0:12}: reported ($LOOKS looks)"
else
  say "${HEAD_SHA:0:12}: nothing new ($(wc -l < "$LOGS/failed.now") known failures)"
fi

# Save only now: a pass that could not report or push runs again. A broken main keeps what it knew about the tests.
[ "$pushed" = 0 ] || exit 2
if [ "$kind" = broken ]; then
  grep -q '^build	' "$W/failed.tsv" || cat "$LOGS/failed.now" >> "$W/failed.tsv"
else
  { awk -F'\t' -v ran="${ran[*]}" 'BEGIN { n = split(ran, a, " "); for (i = 1; i <= n; i++) done[a[i]] = 1 } !($1 in done) && $1 != "build"' "$LOGS/failed.before"
    cat "$LOGS/failed.now"; } > "$W/failed.tsv"
  echo "$HEAD_SHA" > "$W/tested"
fi
echo "$HEAD_SHA" > "$W/seen"
exit 0
}
