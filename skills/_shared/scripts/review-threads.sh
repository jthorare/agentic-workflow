#!/usr/bin/env bash
# Every review thread of a GitHub pull request, all pages (issue 5222, position 04).
# prChampion and addressReview read reviewThreads(first:100) with no cursor, so a thread past the 100th was never seen
# and an open one there let the PR look clean. This reads every page through gh's cursor paging.
#
#   review-threads.sh <owner/name> <number>
#
# Prints one JSON array of thread nodes: id, isResolved, isOutdated, path, line, originalLine and comments (totalCount and
# the first 100 nodes: databaseId, body, createdAt, author {__typename, login}). GraphQL drops a bot's [bot] suffix;
# callers add it back from __typename.
# A failed read prints nothing on stdout and exits 1: a caller never mistakes a failed read for zero threads.
# Exit: 0 read, 1 a read failed, 2 usage. Bash 3.2 safe. Read-only.
set -uo pipefail
case "${1:-}" in */*) ;; *) echo "usage: review-threads.sh <owner/name> <number>" >&2; exit 2 ;; esac
case "${2:-}" in ''|*[!0-9]*) echo "usage: review-threads.sh <owner/name> <number>" >&2; exit 2 ;; esac
repo="$1"; number="$2"
query='query($owner:String!,$name:String!,$number:Int!,$endCursor:String){repository(owner:$owner,name:$name){pullRequest(number:$number){reviewThreads(first:100,after:$endCursor){pageInfo{hasNextPage endCursor} nodes{id isResolved isOutdated path line originalLine comments(first:100){totalCount nodes{databaseId body createdAt author{__typename login}}}}}}}}'
pages="$(gh api graphql --paginate --slurp -f query="$query" -F owner="${repo%%/*}" -F name="${repo#*/}" -F number="$number")" || {
  echo "review-threads: the GitHub read failed for $repo#$number" >&2
  exit 1
}
printf '%s' "$pages" | jq -c '[.[].data.repository.pullRequest.reviewThreads.nodes[]]' || {
  echo "review-threads: GitHub's answer for $repo#$number isn't the expected shape" >&2
  exit 1
}
