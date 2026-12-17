#!/usr/bin/env bash
# Makes <root>/proof-main (the repo's worktree root, see below) a locked worktree and prints its path. A proof-main git
# already lists is used as it is, whoever made it. Else Sindri makes it in a Sindri-profiled repo (`sindri worktree
# create proof-main`, a tracked tree on the branch proof-main at origin/main, #5154), and anywhere else this script adds
# it with `git worktree add`. Takes run <n>'s lease on it first. It moves to the latest origin/main only when no other run holds a live lease,
# so a run in progress keeps its build. The lock keeps worktree cleanup from removing it. Its reason also marks the tree
# as this script's own build tree: in a tree without that mark, uncommitted work stops the script and is never dropped.
#
#   main-worktree.sh <repo> <n>
set -eu

HERE="$(cd "$(dirname "$0")" && pwd)"
. "$HERE/lease.sh"
LOCK_REASON="ui-before-after main build"

real_dir() { (cd "$1" 2>/dev/null && pwd -P); }

# Whether git lists a worktree of $repo at <path>, links resolved, with its folder there.
listed_at() {
  local real line listed
  real="$(real_dir "$1")" || return 1
  while IFS= read -r line; do
    case "$line" in "worktree "*) ;; *) continue ;; esac
    listed="$(real_dir "${line#worktree }")" || continue
    [ "$listed" != "$real" ] || return 0
  done <<<"$(git -C "$repo" worktree list --porcelain)"
  return 1
}

# Prints the path of the proof-main that carries this script's lock; fails when there is none.
own_build_tree() {
  local line tree=""
  while IFS= read -r line; do
    case "$line" in
      "worktree "*) tree="${line#worktree }" ;;
      "locked $LOCK_REASON") [ "$(basename "$tree")" = proof-main ] && [ -d "$tree" ] && { echo "$tree"; return 0; } ;;
    esac
  done <<<"$(git -C "$repo" worktree list --porcelain)"
  return 1
}

# Whether <path> is a tree only this script's builds write to.
is_own_build_tree() {
  local own
  own="$(own_build_tree)" && [ "$(real_dir "$own")" = "$(real_dir "$1")" ]
}

repo="$1"
n="$2"
git -C "$repo" fetch -q origin main
# Forget a proof-main whose folder was deleted, so it can be added again.
git -C "$repo" worktree prune

# One worktree root per repo (AW_WORKTREE_ROOT, <repo>/.agentic-workflow/worktrees.json, else ~/repos/aw-wt/<repo>).
path="$(cd "$repo" && bash "$HERE/../../_shared/worktree-path.sh" proof-main)" || exit 1
# proof-main is shared by every run, but Sindri gives a session only the trees it made itself, and refuses a detached
# one it has no record of (an older version of this script made those). So Sindri is asked only when there is no tree yet.
if ! listed_at "$path"; then
  made="$(cd "$repo" && bash "$HERE/../../_shared/sindri-worktree.sh" create proof-main)" && rc=0 || rc=$?
  if [ "$rc" -eq 0 ]; then
    path="$made"
  elif [ "$rc" -ne 3 ]; then
    # Sindri's root can be another folder than the one above (the profile's worktrees.root): the tree may be there.
    path="$(own_build_tree)" || exit 1
    echo "using the proof-main this script locked before: $path" >&2
  fi
fi

lease_lock
lease_take "$n"
others=$(lease_others "$n")
if [ ! -d "$path" ]; then
  git -C "$repo" worktree add -q --detach "$path" origin/main
elif [ "$others" -eq 0 ]; then
  if ! is_own_build_tree "$path" && [ -n "$(git -C "$path" status --porcelain)" ]; then
    lease_release "$n"
    lease_unlock
    echo "proof-main has uncommitted work that no build of this script made, so it was left as it is: $path (commit it or move it away, then run again)" >&2
    exit 1
  fi
  # Only builds run here. -f drops what a build left in tracked files, such as a bun.lock rewrite.
  git -C "$path" checkout -q -f --detach origin/main
  echo "proof-main refreshed to origin/main" >&2
else
  echo "proof-main kept at $(git -C "$path" rev-parse --short=7 HEAD): $others other run(s) hold it" >&2
fi
lease_unlock
git -C "$repo" worktree lock --reason "$LOCK_REASON" "$path" 2>/dev/null || true
echo "$path"
