#!/usr/bin/env bash
# gate-reopen.sh: may a closed proof gate finding of a review file reopen at this head
# (skills/_shared/review-proof-gates.md, "Closed gate findings"; #5327 review round 1).
#
#   gate-reopen.sh <reviews/N.json> <head sha>           `<id><TAB>keep|reopen<TAB><reason>` per closed gate finding
#   gate-reopen.sh --lines <reviews/N.json> <head sha>   the same decision as a line for a lens to read:
#       `- CLOSED_GATE <id> <path> — <gate> gate, closed as <outcome> on this PR; evidence: <file|none>; keep|reopen: <reason>`
#   gate-reopen.sh --ids <reviews/N.json> <path> <gate> <slug> <id>...   the final ids of this run's findings
#
# --ids gives a closed finding its id back. A fix often edits the flagged line, and finding-id.sh then gives the finding a
# new id (`db-no-baseline-2`), which has no closed entry to keep or reopen. Pass the ids finding-id.sh printed for this
# run's findings of one gate and one slug on one path, in line order. An id the file already holds stays as it is. Each
# new one takes the next closed entry of the same path, gate and lens id that no other finding of the call has, also one
# with `line_gone`. With none left it keeps its new id. One id per line, in the order given.
#
# keep    the code is the same since the close: /review never raises or reopens the finding.
# reopen  the code changed, or the script could not compare it: the finding reopens if a lens raises it again.
#
# The start of the comparison is the first of these shas that the entry has and this clone holds:
#   1. `closed_head_sha`, what /addressReview pushed when it closed the finding (gate-close.sh head). The fix commit is
#      part of it, so a fix never reopens its own finding. A commit somebody else pushed first is not part of it.
#   2. `fix_commit`, for an entry closed as `fixed` before `closed_head_sha` existed.
#   3. `last_reviewed_sha`, then `commit_sha` of the file. A review that ran before the close makes this reopen a finding
#      once too often. One that ran after it already looked at what had changed by then.
# With none of them the answer is `reopen`. The reason names each sha that is not in the clone (a force-push), and an
# exit of `git diff` other than 0 or 1. Neither is ever read as "unchanged".
#
# A finding with a path compares that file. A finding with no path compares the source lines of the whole tree: files
# that are neither a test nor a doc by the rule of size-gate.sh. Such a finding is about what the PR does when it runs,
# and the proof-and-performance lens itself only runs on a source change. So a README-only commit keeps it closed.
#
# Reads git and the file, no network. Writes one temp dir and removes it.
# Exit: 0 ok (also with no closed gate finding), 2 usage, not a review file, or a head this clone does not hold.
# Needs jq. Bash 3.2 safe.
set -u

die() { echo "gate-reopen: $*" >&2; exit 2; }

if [ "${1:-}" = --ids ]; then
  if [ "$#" -lt 6 ] || [ ! -f "$2" ]; then
    echo "usage: gate-reopen.sh --ids <reviews/N.json> <path> <gate> <slug> <id>..." >&2
    exit 2
  fi
  file="$2" path="$3" gate="$4" slug="$5"
  shift 5
  jq -r --arg p "$path" --arg g "$gate" --arg s "$slug" --arg ids "$(printf '%s\n' "$@")" '
    ($ids | split("\n")) as $run
    | [.reviewers[]?.issues[]? | select(.path == $p)] as $old
    | ($old | map(.id)) as $known
    | ($old | map(select(.addressed == true and .gate == $g and .lens_id == $s) | .id) | unique - $run) as $closed
    | reduce $run[] as $id ({left: $closed, out: []};
        if ($known | index([$id])) != null or .left == [] then .out += [$id]
        else .out += [.left[0]] | .left |= .[1:] end)
    | .out[]' "$file" || die "$file is not a review file"
  exit 0
fi

lines=0
if [ "${1:-}" = --lines ]; then lines=1; shift; fi
if [ "$#" -ne 2 ] || [ ! -f "$1" ]; then
  echo "usage: gate-reopen.sh [--lines] <reviews/N.json> <head sha> | --ids <reviews/N.json> <path> <gate> <slug> <id>..." >&2
  exit 2
fi
file="$1"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ITEMS="$HERE/../../addressReview/scripts/gate-items.sh"
[ -f "$ITEMS" ] || die "missing $ITEMS"

# 0 when $1 looks like a sha and is a commit of this clone. The pattern keeps a field value from being a git option.
have() { [[ "$1" =~ ^[0-9a-f]{7,64}$ ]] && git cat-file -e "$1^{commit}" 2> /dev/null; }
have "$2" || die "the head is not a commit of this clone: $2"
head="$2"

closed="$(bash "$ITEMS" --closed "$file")" || exit 2
[ -n "$closed" ] || exit 0
reviewed="$(jq -r '.last_reviewed_sha // "-"' "$file")"
commit="$(jq -r '.commit_sha // "-"' "$file")"
tmp="$(mktemp -d "${TMPDIR:-/tmp}/aw-gate-reopen.XXXXXX")" || die "no temp dir"
trap 'rm -f -- "$tmp/stat" "$tmp/patch"; rmdir "$tmp"' EXIT
: > "$tmp/patch"

from="" missing=""
start_at() { # name, sha: take it as the start when nothing earlier fits
  if [ -n "$from" ] || [ "$2" = - ]; then return 0; fi
  if have "$2"; then from="$2" from_name="$1"; else missing="$missing$1 ${2:0:10} is not in this clone; "; fi
}

# Sets decision and reason for the path (or -) since $from.
compare() {
  local rc=0 n since="$from_name ${from:0:10}"
  if [ "$1" != - ]; then
    git diff --quiet --no-ext-diff "$from" "$head" -- ":(top,literal)$1" < /dev/null 2> /dev/null || rc=$?
    case "$rc" in
      0) decision=keep reason="$1 is the same since $since" ;;
      1) decision=reopen reason="$1 changed since $since" ;;
      *) decision=reopen reason="could not compare $1 since $since: git diff exit $rc" ;;
    esac
    return 0
  fi
  git -c core.quotePath=false diff --numstat --no-renames --no-ext-diff "$from" "$head" < /dev/null > "$tmp/stat" 2> /dev/null || rc=$?
  if [ "$rc" -ne 0 ]; then
    decision=reopen reason="could not compare the source files since $since: git diff exit $rc"
    return 0
  fi
  n="$(bash "$HERE/size-gate.sh" --diffstat "$tmp/stat" --patch "$tmp/patch" < /dev/null 2> /dev/null | sed -n 's/^source_lines=//p')"
  case "$n" in
    0) decision=keep reason="no path, and no source line changed since $since" ;;
    "") decision=reopen reason="could not count the source lines since $since: size-gate.sh failed" ;;
    *) decision=reopen reason="no path, and $n source lines changed since $since" ;;
  esac
}

while IFS=$'\t' read -r id gate outcome path evidence closed_head fix; do
  # @tsv writes a tab, a newline and a backslash as \t, \n and \\. printf %b reads exactly those back.
  printf -v path '%b' "$path"
  from="" from_name="" missing="" decision="" reason=""
  start_at closed_head_sha "$closed_head"
  if [ "$outcome" = fixed ]; then start_at fix_commit "$fix"; fi
  start_at last_reviewed_sha "$reviewed"
  start_at commit_sha "$commit"
  if [ -n "$from" ]; then compare "$path"; else decision=reopen reason="no commit to compare with"; fi
  reason="$missing$reason"
  if [ "$lines" -eq 1 ]; then
    if [ "$evidence" = - ]; then evidence=none; fi
    printf -- '- CLOSED_GATE %s %s — %s gate, closed as %s on this PR; evidence: %s; %s: %s\n' \
      "$id" "$path" "$gate" "$outcome" "$evidence" "$decision" "$reason"
  else
    printf '%s\t%s\t%s\n' "$id" "$decision" "$reason"
  fi
done <<< "$closed"
