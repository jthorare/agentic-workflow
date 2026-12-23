#!/usr/bin/env bash
# prior-work.sh TICKET: what already works on a ticket, so a fix continues from it instead of starting over (#5816).
# TICKET is a GitHub issue (5230, #5230, gh-5230, its URL) or a tracker key (ENG-5). Prints one line per open pull
# request ("pull request #N (branch B) URL") and per pushed branch ("branch B") of the current repo, or "none".
# Only gh reads, so it works in a read-only sandbox. Titles and bodies are searched, never printed (they are
# untrusted text). Exit 0 looked; 1 gh failed, so it is unknown whether work exists; 2 usage.
set -uo pipefail
ticket="${1:-}"
ticket="${ticket##*/issues/}"
ticket="${ticket#\#}"
case "$ticket" in
  gh-*|GH-*) ticket="${ticket:3}" ;;
esac
if [[ "$ticket" =~ ^[0-9]+$ ]]; then
  in_branch="(^|[/_-])(gh-|issue-)?${ticket}(\$|[/_-])"
  in_text="(#|gh-|issues/)${ticket}(\$|[^0-9])"
elif [[ "$ticket" =~ ^[A-Za-z][A-Za-z0-9]*-[0-9]+$ ]]; then
  in_branch="(^|[/_-])${ticket}(\$|[/_-])"
  in_text="(^|[^A-Za-z0-9])${ticket}(\$|[^0-9])"
else
  echo "usage: prior-work.sh <issue number | #n | gh-n | issue URL | KEY-n>" >&2
  exit 2
fi

pulls="$(gh pr list --state open --limit 200 --json number,headRefName,url,title,body \
  --jq '.[] | [.number, .headRefName, .url, (.title + " " + (.body // "") | gsub("[\r\n\t]"; " "))] | @tsv')" ||
  { echo "prior-work: could not list pull requests" >&2; exit 1; }
branches="$(gh api --paginate 'repos/{owner}/{repo}/branches?per_page=100' --jq '.[].name')" ||
  { echo "prior-work: could not list branches" >&2; exit 1; }

shopt -s nocasematch
found=0
while IFS=$'\t' read -r number head url text; do
  [ -n "$number" ] || continue
  if [[ "$head" =~ $in_branch || "$text" =~ $in_text ]]; then
    echo "pull request #$number (branch $head) $url"
    found=1
  fi
done <<<"$pulls"
while read -r branch; do
  if [[ -n "$branch" && "$branch" =~ $in_branch ]]; then
    echo "branch $branch"
    found=1
  fi
done <<<"$branches"
[ "$found" = 1 ] || echo none
