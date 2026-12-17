#!/usr/bin/env bash
# Sourced by main-worktree.sh and release.sh: the lock that marks proof-main as ui-before-after's own build tree.
LOCK_REASON="ui-before-after main build"

# own_build_tree <repo>: prints the path of the proof-main that carries the lock; fails when there is none.
own_build_tree() {
  local line tree=""
  while IFS= read -r line; do
    case "$line" in
      "worktree "*) tree="${line#worktree }" ;;
      "locked $LOCK_REASON") [ "$(basename "$tree")" = proof-main ] && [ -d "$tree" ] && { echo "$tree"; return 0; } ;;
    esac
  done <<<"$(git -C "$1" worktree list --porcelain)"
  return 1
}
