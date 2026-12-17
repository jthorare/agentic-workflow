#!/usr/bin/env bash
# gate-reopen.sh: may a closed proof gate finding of a review file reopen at this head
# (skills/_shared/review-proof-gates.md, "Closed gate findings"; #5327 review round 1).
#
#   gate-reopen.sh <reviews/N.json> <head sha>           `<id><TAB>keep|reopen<TAB><reason>` per closed gate finding
#   gate-reopen.sh --lines <reviews/N.json> <head sha>   the same decision as a line for a lens to read:
#       `- CLOSED_GATE <id> <path>:<line> — <gate> gate, closed as <outcome> on this PR; evidence: <file|none>; keep|reopen: <reason>`
#       <line> is where the closed finding sits at the head: its line, or `9-14` for the lines that replaced it. Also
#       `<path> (its line is gone)`, `<path> (line 9 at the last review)` when it can't be moved to the head, and the
#       path alone for a finding with no line.
#   gate-reopen.sh --ids <reviews/N.json> <head sha> <path> <gate> <slug> <id>@<line>...   the final ids of this run's findings
#
# --ids gives a closed finding its id back. A fix often edits the flagged line, and finding-id.sh then gives the finding a
# new id (`db-no-baseline-2`), which has no closed entry to keep or reopen. Pass the ids finding-id.sh printed for this
# run's findings of one gate and one slug on one path, each with its line (`<id>@` for none), in line order. An id the
# file already holds stays as it is. A new one can take a closed entry of the same path, gate and lens id that no other
# finding of the call has:
#   - On `keep` the entry stays closed, so only a finding on the same spot may take it: one inside the hunk that replaced
#     the entry's own line. The entry's `line` is a line at the file's `commit_sha` (/review Step 8), so the hunks are
#     those of `git diff -U0 <commit_sha> <head>`. When that can't be told, the finding keeps its new id: a finding
#     raised twice costs one more close, and a live one behind a closed id is lost. So it does when the line was deleted
#     or not changed, with `line_gone`, with no line, with no `commit_sha` in this clone, when a hunk holds more new
#     findings than closed entries, and when an open entry of the same path, gate and lens id that no finding of the call
#     has sits in that hunk: the finding can be that one, still live (#5412).
#   - On `reopen` the finding is live either way. What is left over takes the next such entry, whatever its line.
# One id per line, in the order given.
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
# Two more things count as a source change here: a changed binary that is no image, and a `requirements*.txt` or a
# .txt in a `requirements/` folder. A change of the file mode alone does not, except on a binary.
#
# Reads git and the file, no network. Writes one temp dir and removes it.
# Exit: 0 ok (also with no closed gate finding), 2 usage, not a review file, or a head this clone does not hold.
# Needs jq. Bash 3.2 safe.
set -u

die() { echo "gate-reopen: $*" >&2; exit 2; }

usage() {
  echo "usage: gate-reopen.sh [--lines] <reviews/N.json> <head sha> | --ids <reviews/N.json> <head sha> <path> <gate> <slug> <id>@<line>..." >&2
  exit 2
}
mode=decide
case "${1:-}" in
  --lines) mode=lines; shift ;;
  --ids) mode=ids; shift ;;
esac
if [ "$mode" = ids ]; then
  [ "$#" -ge 6 ] || usage
  for arg in "${@:6}"; do [[ "$arg" =~ ^[^@]+@[0-9]*$ ]] || usage; done
else
  [ "$#" -eq 2 ] || usage
fi
[ -f "$1" ] || usage
file="$1"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ITEMS="$HERE/../../addressReview/scripts/gate-items.sh"
[ -f "$ITEMS" ] || die "missing $ITEMS"

# 0 when $1 looks like a sha and is a commit of this clone. The pattern keeps a field value from being a git option.
have() { [[ "$1" =~ ^[0-9a-f]{7,64}$ ]] && git cat-file -e "$1^{commit}" 2> /dev/null; }
have "$2" || die "the head is not a commit of this clone: $2"
head="$2"

closed="$(bash "$ITEMS" --closed "$file")" || exit 2
[ -n "$closed" ] || [ "$mode" = ids ] || exit 0
reviewed="$(jq -r '.last_reviewed_sha // "-"' "$file")"
commit="$(jq -r '.commit_sha // "-"' "$file")"
tmp="$(mktemp -d "${TMPDIR:-/tmp}/aw-gate-reopen.XXXXXX")" || die "no temp dir"
trap 'rm -f -- "$tmp/stat" "$tmp/counted" "$tmp/patch" "$tmp/spots"; rmdir "$tmp"' EXIT
: > "$tmp/patch"
: > "$tmp/spots"
want=""
if [ "$mode" = ids ]; then
  # The closed entries a finding of this call can take, a line each, and every id the file holds for the path.
  want="$(jq -r --arg p "$3" --arg g "$4" --arg s "$5" '.reviewers[]?.issues[]?
    | select(.path == $p and .addressed == true and .gate == $g and .lens_id == $s) | .id' "$file")" || die "$file is not a review file"
  known="$(jq -r --arg p "$3" '.reviewers[]?.issues[]? | select(.path == $p) | .id' "$file")"
fi

# Where line $2 of path $1 at the file's commit_sha sits at the head. Sets spot to `same N` (the line only moved),
# `hunk A B` (lines A to B replaced it), `gone` (deleted) or `unknown`.
locate() {
  local hunks
  spot=unknown
  if [ "$2" = gone ]; then spot=gone; return 0; fi
  if [ "$1" = - ] || [[ ! "$2" =~ ^[0-9]+$ ]] || ! have "$commit"; then return 0; fi
  # --inter-hunk-context: a user's diff.interHunkContext would join the hunk with a change below it.
  # --text: a file with -diff in .gitattributes has hunks too, not only "Binary files differ".
  # tr: bash warns on stderr about a NUL byte in $( ).
  hunks="$(set -o pipefail; git diff --text --no-ext-diff --no-textconv --no-color --inter-hunk-context=0 -U0 "$commit" "$head" -- ":(top,literal)$1" < /dev/null 2> /dev/null | LC_ALL=C tr -d '\000')" || return 0
  spot="$(awk -v l="$2" '
    # @@ -a,b +c,d @@: old lines a..a+b-1 became new lines c..c+d-1. A missing count is 1; b=0 adds lines after line a.
    /^@@ -/ {
      split($2, o, ","); split($3, n, ",")
      a = substr(o[1], 2) + 0; b = (2 in o) ? o[2] + 0 : 1
      c = substr(n[1], 2) + 0; d = (2 in n) ? n[2] + 0 : 1
      if (b > 0 && l >= a && l < a + b) { hit = d > 0 ? "hunk " c " " (c + d - 1) : "gone"; exit }
      if (l > (b == 0 ? a : a + b - 1)) net += d - b
    }
    END { if (hit == "") hit = "same " (l + net); print hit }' <<< "$hunks")"
}

tab="$(printf '\t')"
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
      0)
        decision=keep reason="$1 is the same since $since"
        if ! git cat-file -e "$head:$1" 2> /dev/null; then reason="$1 is at neither commit (the fix deleted or renamed it), $since"; fi
        ;;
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
  # numstat has `-` for the lines of a binary and quotes a path with a `"`, and size-gate.sh takes every .txt for a doc.
  LC_ALL=C sed -E -e "s/^-$tab-$tab/1${tab}0$tab/" -e "s/$tab\"(.*)\"\$/$tab\1/" \
    -e "s#([/$tab]requirements(/[^/]+|[^/]*))\.txt\$#\1.in#" "$tmp/stat" > "$tmp/counted"
  n="$(bash "$HERE/size-gate.sh" --diffstat "$tmp/counted" --patch "$tmp/patch" < /dev/null 2> /dev/null | sed -n 's/^source_lines=//p')"
  case "$n" in
    0) decision=keep reason="no path, and no source line changed since $since" ;;
    "") decision=reopen reason="could not count the source lines since $since: size-gate.sh failed" ;;
    *) decision=reopen reason="no path, and $n source lines changed since $since" ;;
  esac
}

while IFS=$'\t' read -r id gate outcome path evidence closed_head fix line; do
  [ -n "$id" ] || continue # no closed gate finding: the here-string still has one empty line
  # @tsv writes a tab, a newline and a backslash as \t, \n and \\. printf %b reads exactly those back.
  printf -v path '%b' "$path"
  if [ "$mode" = ids ] && ! grep -qxF -- "$id" <<< "$want"; then continue; fi
  from="" from_name="" missing="" decision="" reason=""
  start_at closed_head_sha "$closed_head"
  if [ "$outcome" = fixed ]; then start_at fix_commit "$fix"; fi
  start_at last_reviewed_sha "$reviewed"
  start_at commit_sha "$commit"
  if [ -n "$from" ]; then compare "$path"; else decision=reopen reason="no commit to compare with"; fi
  reason="$missing$reason"
  if [ "$mode" != decide ]; then locate "$path" "$line"; fi
  if [ "$mode" = ids ]; then
    printf '%s %s %s\n' "$id" "$decision" "$spot" >> "$tmp/spots"
  elif [ "$mode" = lines ]; then
    if [ "$evidence" = - ]; then evidence=none; fi
    if [ "$path" != - ]; then
      case "$spot:$line" in
        same*) path="$path:${spot#same }" ;;
        hunk*) spot="${spot#hunk }"; path="$path:${spot% *}"; if [ "${spot% *}" != "${spot#* }" ]; then path="$path-${spot#* }"; fi ;;
        gone*) path="$path (its line is gone)" ;;
        unknown:-) ;;
        *) path="$path (line $line at the last review)" ;;
      esac
    fi
    printf -- '- CLOSED_GATE %s %s — %s gate, closed as %s on this PR; evidence: %s; %s: %s\n' \
      "$id" "$path" "$gate" "$outcome" "$evidence" "$decision" "$reason"
  else
    printf '%s\t%s\t%s\n' "$id" "$decision" "$reason"
  fi
done <<< "$closed"

[ "$mode" = ids ] || exit 0
# The open entries a new finding can be, with their spot. Only a closed entry that keeps and sits in a hunk needs them.
if grep -q ' keep hunk ' "$tmp/spots"; then
  while IFS=$'\t' read -r id line; do
    [ -n "$id" ] || continue
    locate "$3" "$line"
    printf '%s open %s\n' "$id" "$spot" >> "$tmp/spots"
  done <<< "$(jq -r --arg p "$3" --arg g "$4" --arg s "$5" '.reviewers[]?.issues[]?
    | select(.path == $p and .addressed != true and .gate == $g and .lens_id == $s)
    | [.id, (if .line_gone == true then "gone" else (.line // "-") end)] | @tsv' "$file")"
fi
# First the closed entries that keep, each to a new finding in its own hunk, then the reopened ones to what is left.
{
  printf '%s\n' "$known" | sed 's/^/known /'
  sed 's/^/entry /' "$tmp/spots"
  printf 'find %s\n' "${@:6}"
} | awk '
  $1 == "known" { known[$2] = 1; next }
  $1 == "entry" && $3 == "open" { if ($4 == "hunk") { no++; live[no] = $2; spot[no] = $5 " " $6 }; next }
  $1 == "entry" { if (!($2 in row)) { row[$2] = 1; ne++; id[ne] = $2; keep[ne] = $3 == "keep"; hunk[ne] = $4 == "hunk" ? $5 " " $6 : "" }; next }
  { nf++; at = $2; sub(/.*@/, "", at); sub(/@[^@]*$/, "", $2); out[nf] = $2; line[nf] = at; used[$2] = 1 }
  END {
    for (f = 1; f <= nf; f++) fresh[f] = !(out[f] in known)
    for (e = 1; e <= ne; e++) {
      if (!keep[e] || hunk[e] == "" || (id[e] in used) || (hunk[e] in seen)) continue
      seen[hunk[e]] = 1; split(hunk[e], h, " "); nw = 0; free = 0
      for (f = 1; f <= nf; f++) if (fresh[f] && line[f] != "" && line[f] + 0 >= h[1] + 0 && line[f] + 0 <= h[2] + 0) new[++nw] = f
      for (k = e; k <= ne; k++) if (keep[k] && hunk[k] == hunk[e] && !(id[k] in used)) entry[++free] = id[k]
      for (k = 1; k <= no; k++) if (spot[k] == hunk[e] && !(live[k] in used)) free = 0
      if (nw > free) continue
      for (k = 1; k <= nw; k++) { out[new[k]] = entry[k]; fresh[new[k]] = 0; used[entry[k]] = 1 }
    }
    e = 1
    for (f = 1; f <= nf; f++) {
      if (!fresh[f]) continue
      while (e <= ne && (keep[e] || (id[e] in used))) e++
      if (e <= ne) { out[f] = id[e]; used[id[e]] = 1 }
    }
    for (f = 1; f <= nf; f++) print out[f]
  }'
