#!/usr/bin/env bash
# Releases run <n>'s lease on proof-main. The last live lease out stops proof-main, and only when
# ui-before-after started it.
#
#   release.sh <n> [<main-worktree>]
set -u

HERE="$(cd "$(dirname "$0")" && pwd)"
WEB_APP_ROOT="${WEB_APP_ROOT:-$HOME/work/web-app}"
STACK="${UI_BEFORE_AFTER_STACK:-bash $HERE/stack.sh}"
LEASE="${UI_BEFORE_AFTER_LEASE:-bash $HERE/lease.sh}"

[ $# -ge 1 ] || { echo "usage: release.sh <n> [<main-worktree>]" >&2; exit 64; }
. "$HERE/lib/build-tree.sh"
# Without a path, proof-main is the tree that carries main-worktree.sh's lock: Sindri's root (the profile's
# worktrees.root) can be another folder than worktree-path.sh's. Else it is in the repo's one worktree root (#2765).
main_worktree="${2:-}"
[ -n "$main_worktree" ] || main_worktree="$(own_build_tree "$WEB_APP_ROOT")" || main_worktree=""
[ -n "$main_worktree" ] || main_worktree="$(cd "$WEB_APP_ROOT" 2>/dev/null && bash "$HERE/../../_shared/worktree-path.sh" proof-main)" || main_worktree=""

remaining=$($LEASE release "$1") || exit $?
if [ "$remaining" -gt 0 ]; then
  echo "proof-main still in use by $remaining other run(s); leaving it running"
elif [ -d "$main_worktree" ]; then
  echo "no other run holds proof-main; stopping it"
  $STACK down "$main_worktree"
fi
