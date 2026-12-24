#!/usr/bin/env bash
# scripts/check-view-version.sh — a pull request that raises ViewSchema.Version must raise it above the number on main
# before its merge. Two pull requests that both take the same number don't always conflict in git.
#
#   scripts/check-view-version.sh                                before a merge: HEAD against origin/main (fetched first)
#   scripts/check-view-version.sh --head <ref> --against <ref>   after it: the pull request's head against <merge>^
#
# "Raises" means: the number at --head differs from the number where --head left --against. --against must not already hold
# --head, or there is nothing to compare: that is exit 2, never a pass. Run it inside the repo.
# Exit: 0 not raised, or raised above; 1 the number is taken (the message names the one to take); 2 usage or it can't read.
set -uo pipefail
FILE=src/Sindri/Aw.Sindri.Core/Views/ViewSchema.cs
die() { echo "check-view-version: $1" >&2; exit 2; }
head=HEAD against=""
while [ $# -gt 0 ]; do
  case "$1" in
    --head) [ $# -ge 2 ] || die "--head needs a ref"; head=$2; shift 2 ;;
    --against) [ $# -ge 2 ] || die "--against needs a ref"; against=$2; shift 2 ;;
    *) die "usage: scripts/check-view-version.sh [--head <ref>] [--against <ref>]" ;;
  esac
done
if [ -z "$against" ]; then
  git fetch -q origin main || die "could not fetch main from origin"
  against=origin/main
fi
git rev-parse -q --verify "$head^{commit}" > /dev/null || die "no such commit: $head"
git rev-parse -q --verify "$against^{commit}" > /dev/null || die "no such commit: $against"
! git merge-base --is-ancestor "$head" "$against" \
  || die "$head is already in $against: compare it with the commit before its merge"
base=$(git merge-base "$head" "$against") || die "$head and $against share no history"
version_at() { git show "$1:$FILE" 2> /dev/null | sed -n 's/.*public const int Version = \([0-9]*\);.*/\1/p'; }
new=$(version_at "$head") old=$(version_at "$base") main=$(version_at "$against")
[ -n "$new" ] && [ -n "$old" ] && [ -n "$main" ] || die "no 'public const int Version = <n>;' in $FILE at one of the commits"
if [ "$new" = "$old" ]; then echo "check-view-version: not raised"; exit 0; fi
if [ "$new" -gt "$main" ]; then echo "check-view-version: $new is above $main"; exit 0; fi
name=$against; [ "$against" != origin/main ] || name=main
echo "check-view-version: $head raises the view version to $new, but $name has $main already. Take $((main + 1))."
exit 1
