#!/usr/bin/env bash
# Worktrees of a Sindri-profiled repo for skills (issue #5154). In a profiled repo the worktree hook denies every
# `git worktree add`, so a skill asks Sindri for the tree; anywhere else this script does nothing and says so with
# exit 3, and the skill runs its own `git worktree add` on the path skills/_shared/worktree-path.sh prints.
#
#   sindri-worktree.sh create <branch> [<base>]   run inside the repo or any of its worktrees
#       Prints the tree's path. <base> is where a new branch starts: a commit, a branch or origin/<branch>
#       (`sindri worktree create --base`); never HEAD, which Sindri would read in the main checkout: pass its sha. A branch that exists is checked out as it is when <base> is its own tip.
#       Without <base> a new branch starts at the repo's main branch, and a tree this caller already made is printed
#       again as it is.
#   sindri-worktree.sh forget <path>
#       Drops Sindri's record of a tree whose folder is gone (after `git -c status.showUntrackedFiles=all worktree remove <path>`), so `sindri worktree
#       list` stops showing it as missing. Such a record takes no room in the quota (3 per session, 12 per repo). A
#       folder that is still there is removed by Sindri first, never forced. A path Sindri doesn't track is fine.
#
# A repo is profiled when `sindri repo status` exits 0 in it. AW_SINDRI_DISABLE=1, or no `sindri` on PATH, is "not
# profiled" too.
# Exit: 0 done (create: the path is on stdout), 1 Sindri refused (its message is on stderr; nothing was made, except by a
# `sindri serve` of an older build, which ignores the base: the message then names the tree to remove, and no path is printed),
# 2 usage, 3 not a profiled repo (nothing was done). Bash 3.2 safe; jq is used when present, sed otherwise.
set -u

usage() {
  echo "usage: sindri-worktree.sh create <branch> [<base>] | forget <path>" >&2
  exit 2
}

verb="${1:-}"
case "$verb" in
  create) { [ "$#" -ge 2 ] && [ "$#" -le 3 ] && [ -n "$2" ]; } || usage ;;
  forget) { [ "$#" -eq 2 ] && [ -n "$2" ]; } || usage ;;
  *) usage ;;
esac

[ "${AW_SINDRI_DISABLE:-0}" = "1" ] && exit 3
command -v sindri >/dev/null 2>&1 || exit 3
sindri repo status >/dev/null 2>&1 || exit 3

# Prints the string value of a top-level key of a one-object JSON document.
field() {
  if command -v jq >/dev/null 2>&1; then
    jq -er --arg k "$1" '.[$k] | select(type == "string" and length > 0)' 2>/dev/null
  else
    tr -d '\n\r' | sed -n 's/.*"'"$1"'"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p'
  fi
}

if [ "$verb" = create ]; then
  branch="$2"
  base="${3:-}"
  # A leading '-' would be read as an option by sindri's own parser; Sindri refuses such names anyway (SND-WT-001).
  case "$branch" in -*) echo "sindri-worktree: a branch may not start with '-': $branch" >&2; exit 1 ;; esac
  case "$base" in -*) echo "sindri-worktree: a base may not start with '-': $base" >&2; exit 1 ;; esac
  if [ -n "$base" ]; then
    out="$(sindri worktree create "$branch" --base "$base" --json)" || exit 1
  else
    out="$(sindri worktree create "$branch" --json)" || exit 1
  fi
  path="$(printf '%s\n' "$out" | field path)" || path=""
  if [ -z "$path" ]; then
    echo "sindri-worktree: sindri worktree create printed no path: $out" >&2
    exit 1
  fi
  printf '%s\n' "$path"
  exit 0
fi

# forget <path>
target="$2"
if ! command -v jq >/dev/null 2>&1; then
  echo "sindri-worktree: jq is missing, so Sindri's record of $target stays (fix: sindri worktree list, then sindri worktree remove <worktreeId>)" >&2
  exit 0
fi
listed="$(sindri worktree list --json)" || exit 1
real="$(cd "$target" 2>/dev/null && pwd -P)" || real=""
id="$(printf '%s\n' "$listed" | jq -r --arg p "${target%/}" --arg r "$real" \
  '[.worktrees[]? | select(.tracked == true and (.path == $p or ($r != "" and .path == $r))) | .worktreeId // empty][0] // empty' 2>/dev/null)" || id=""
[ -n "$id" ] || exit 0
sindri worktree remove "$id" --json >/dev/null || exit 1
exit 0
