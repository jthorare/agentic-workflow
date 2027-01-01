#!/usr/bin/env bash
# scripts/check-docs-assets.sh — refuse large pictures, videos, PDFs and HTML pages that a change adds or edits, anywhere in the
# repo. Every clone and every agent's worktree carries them for good.
#
# Usage: scripts/check-docs-assets.sh --base <ref> [--head <ref>] [--root <dir>] [--json]
#   Looks at the files added or changed between the merge base of <base> and <head> (default HEAD), at their size in the working
#   tree. A renamed file counts as added. A large file that is there already and doesn't change is left alone, and so is a symlink.
#   Endings, in any case: png jpg jpeg webp gif pdf mp4 html tldraw svg
#   Limits, 1 KB = 1000 bytes: 256 KB for one file, 1000 KB for all of them together.
# Output: one line per problem. --json: {limitBytes, prLimitBytes, totalBytes, violations: [{path, bytes, reason}]}, with reason
#   "file" or "total" (path is then null).
# Exit: 0 within the limits, 1 over one, 2 a usage error or git failed. Bash 3.2 compatible; --json needs jq.
set -euo pipefail

FILE_LIMIT=256000
PR_LIMIT=1000000
usage() { echo "usage: check-docs-assets.sh --base <ref> [--head <ref>] [--root <dir>] [--json]" >&2; exit 2; }
die() { echo "check-docs-assets: $*" >&2; exit 2; }

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)" base="" head=HEAD json=""
while [ $# -gt 0 ]; do
  case "$1" in
    --base) [ $# -ge 2 ] && [ -n "$2" ] || usage; base="$2"; shift 2 ;;
    --head) [ $# -ge 2 ] && [ -n "$2" ] || usage; head="$2"; shift 2 ;;
    --root) [ $# -ge 2 ] && [ -d "$2" ] || usage; root="$2"; shift 2 ;;
    --json) json=1; shift ;;
    *) usage ;;
  esac
done
[ -n "$base" ] || usage
cd "$root"
for ref in "$base" "$head"; do git rev-parse --verify --quiet "$ref^{commit}" > /dev/null || die "$ref is not a commit"; done
from="$(git merge-base "$base" "$head" 2> /dev/null || git rev-parse --verify "$base^{commit}")"

list="$(mktemp "${TMPDIR:-/tmp}/aw-docs-assets.XXXXXX")"
trap 'rm -f "$list"' EXIT
git diff -z --name-only --no-renames --diff-filter=AM "$from" "$head" -- > "$list" || die "git diff failed"

kb() { echo $((($1 + 999) / 1000)); }
paths=() sizes=() total=0
shopt -s nocasematch
while IFS= read -r -d '' path; do
  case "$path" in *.png | *.jpg | *.jpeg | *.webp | *.gif | *.pdf | *.mp4 | *.html | *.tldraw | *.svg) ;; *) continue ;; esac
  f="./$path"
  [ -f "$f" ] && [ ! -L "$f" ] || continue
  bytes="$(wc -c < "$f" | tr -d '[:space:]')"
  total=$((total + bytes))
  [ "$bytes" -le "$FILE_LIMIT" ] || { paths+=("$path"); sizes+=("$bytes"); }
done < "$list"

over=""
[ "$total" -le "$PR_LIMIT" ] || over=1
if [ -n "$json" ]; then
  command -v jq > /dev/null 2>&1 || die "--json needs jq"
  {
    for ((i = 0; i < ${#paths[@]}; i++)); do jq -n --arg path "${paths[$i]}" --argjson bytes "${sizes[$i]}" '{$path, $bytes, reason: "file"}'; done
    [ -z "$over" ] || jq -n --argjson bytes "$total" '{path: null, $bytes, reason: "total"}'
  } | jq -s --argjson f "$FILE_LIMIT" --argjson p "$PR_LIMIT" --argjson t "$total" '{limitBytes: $f, prLimitBytes: $p, totalBytes: $t, violations: .}'
else
  for ((i = 0; i < ${#paths[@]}; i++)); do
    echo "${paths[$i]} ($(kb "${sizes[$i]}") KB > 256 KB file limit) — attach to the PR description/comment or use /attach-diagram-to-pr; reserve sindri artifact attach for human/workflow runs with serve running"
  done
  [ -z "$over" ] || echo "total added/modified assets ($(kb "$total") KB > 1000 KB PR limit) — attach large assets to the PR description/comment or use /attach-diagram-to-pr"
fi
[ "${#paths[@]}" -eq 0 ] && [ -z "$over" ] || exit 1
[ -n "$json" ] || echo "check-docs-assets: $(kb "$total") KB of pictures and pages added or changed"
