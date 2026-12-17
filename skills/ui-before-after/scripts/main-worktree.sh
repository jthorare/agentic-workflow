#!/usr/bin/env bash
# Makes <root>/proof-main (the repo's worktree root, see below) a locked worktree and prints its path. In a
# Sindri-profiled repo Sindri makes it (`sindri worktree create proof-main`, a tracked tree on the branch proof-main at
# origin/main, #5154); anywhere else this script adds it with `git worktree add`. Takes run <n>'s lease on it first. It moves to the latest origin/main only when no other run holds a live lease,
# so a run in progress keeps its build. The lock keeps worktree cleanup from removing it.
#
#   main-worktree.sh <repo> <n>
set -eu

HERE="$(cd "$(dirname "$0")" && pwd)"
. "$HERE/lease.sh"

repo="$1"
n="$2"
git -C "$repo" fetch -q origin main
# Forget a proof-main whose folder was deleted, so it can be added again.
git -C "$repo" worktree prune

# A Sindri-profiled repo: Sindri makes proof-main at origin/main, or prints the one it already tracks as it is (no
# base is named, so a tree that moved on is still the same tree). Exit 3 = not profiled: the path comes from the shared
# helper, one worktree root per repo (AW_WORKTREE_ROOT, <repo>/.agentic-workflow/worktrees.json, else
# ~/repos/aw-wt/<repo>), and git adds the tree below.
path="$(cd "$repo" && bash "$HERE/../../_shared/sindri-worktree.sh" create proof-main)" && rc=0 || rc=$?
if [ "$rc" -eq 3 ]; then
  path="$(cd "$repo" && bash "$HERE/../../_shared/worktree-path.sh" proof-main)" || exit 1
elif [ "$rc" -ne 0 ]; then
  exit 1
fi

lease_lock
lease_take "$n"
others=$(lease_others "$n")
if [ ! -d "$path" ]; then
  git -C "$repo" worktree add -q --detach "$path" origin/main
elif [ "$others" -eq 0 ]; then
  # Only builds run here. -f drops what a build left in tracked files, such as a bun.lock rewrite.
  git -C "$path" checkout -q -f --detach origin/main
  echo "proof-main refreshed to origin/main" >&2
else
  echo "proof-main kept at $(git -C "$path" rev-parse --short=7 HEAD): $others other run(s) hold it" >&2
fi
lease_unlock
git -C "$repo" worktree lock --reason "ui-before-after main build" "$path" 2>/dev/null || true
echo "$path"
