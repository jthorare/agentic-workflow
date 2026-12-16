#!/usr/bin/env bash
# The verification pack that goes with a PR (issue 5000). Read-only: both commands write nothing.
#
#   evidence-select.sh pick --root <dir> [--pr <number>] [--branch <head branch>] [--head <head sha>] [--cwd <dir>]
#                           [--record evidence.md]
#       Print the newest run folder under <dir> whose record belongs to this PR, or nothing. <dir> is
#       "$AW_DIR/verification" or "$AW_DIR/design/verify"; the record is the folder's pack.json, or its
#       comparison-report.json when it has no pack.json. A record belongs to the PR by three top-level fields, the
#       match rule /postReview used for evidence.md since issue 4990:
#         "pr": <number | "#number" | PR link>   decides alone when present (not null): it must name this PR
#         "branch": "<name>"                     equals --branch
#         "head": "<sha>"                        7 or more hex characters that start --head
#       A record with none of these fields, one that is not a JSON object, and a folder with no record belong to no
#       PR. Give what you know of the PR: at least one of --pr, --branch, --head; an empty value counts as not known
#       and matches nothing. --cwd <dir> is for a caller that stands in the PR's checkout: it fills each of the three
#       that is not given with what `stamp` prints there, so the caller asks with the fields a run of that checkout
#       recorded. With --cwd and nothing known (no repository), pick prints nothing.
#       --record evidence.md is for "$AW_DIR/proof" (/postReview, issue 5001): the record is the folder's evidence.md,
#       its fields are the lines of its front matter (a first line "---" up to the next "---"), and the newest file
#       wins, not the newest folder. A field name matches in any case and may be indented; quotes and backticks
#       around a value are dropped; `head:` ends at the first space, comma, semicolon or "(". An empty `pr:` is null.
#       The first line of a repeated field wins. A file with no front matter, or front matter that never closes,
#       belongs to no PR.
#
#   evidence-select.sh stamp [--cwd <dir>]
#       Print the three fields for a record written from this checkout, one JSON object on one line:
#       {"pr":12,"branch":"feat/x","head":"<full sha>"}. "pr" is the open PR of the current branch as `gh` reports it,
#       else null; "branch" is null on a detached HEAD; "head" is null outside a repository.
#
# Exit 0 ok (pick: also when nothing matched), 1 jq is missing (pick only; stamp needs none), 2 usage.
set -uo pipefail

usage() {
  echo "usage: evidence-select.sh pick --root <dir> [--pr <number>] [--branch <name>] [--head <sha>] [--cwd <dir>]" >&2
  echo "                                [--record evidence.md]" >&2
  echo "       evidence-select.sh stamp [--cwd <dir>]" >&2
  exit 2
}
need_jq() { command -v jq > /dev/null 2>&1 || { echo "evidence-select: jq not found" >&2; exit 1; }; }

# checkout DIR: set co_pr, co_branch and co_head for the checkout at DIR; each is empty when not known.
checkout() {
  co_pr=""
  co_head="$(git -C "$1" rev-parse --verify -q HEAD 2> /dev/null)" || co_head=""
  co_branch="$(git -C "$1" symbolic-ref -q --short HEAD 2> /dev/null)" || co_branch=""
  [ -n "$co_head" ] || co_branch=""
  if [ -n "$co_branch" ] && command -v gh > /dev/null 2>&1; then
    co_pr="$(cd "$1" && gh pr view --json number,state --jq 'select(.state == "OPEN") | .number' 2> /dev/null)" || co_pr=""
    case "$co_pr" in '' | *[!0-9]*) co_pr="" ;; esac
  fi
}

# front_matter FILE: print the pr, branch and head fields of FILE's front matter as one JSON object; fail when FILE has
# no front matter or it never closes. A field that is not there stays out of the object.
front_matter() {
  awk '
    function value(line) {
      sub(/^[ \t]*[A-Za-z]+:[ \t]*/, "", line); sub(/[ \t\r]+$/, "", line)
      gsub(/^["\047`]|["\047`]$/, "", line)
      return line
    }
    NR == 1 { if ($0 !~ /^---[ \t\r]*$/) exit; next }
    /^---[ \t\r]*$/ { closed = 1; exit }
    { key = tolower($0); sub(/^[ \t]+/, "", key) }
    key ~ /^pr:/ && !("pr" in f) { f["pr"] = value($0) }
    key ~ /^branch:/ && !("branch" in f) { f["branch"] = value($0) }
    key ~ /^head:/ && !("head" in f) { v = value($0); sub(/[ \t,;(].*$/, "", v); gsub(/["\047`]/, "", v); f["head"] = v }
    END {
      if (!closed) exit 1
      for (k in f) printf "%s\t%s\n", k, f[k]
    }' "$1" | jq -R -s '
      split("\n") | map(select(. != "") | capture("^(?<k>[^\t]*)\t(?<v>.*)$"))
      | map({(.k): (if .k == "pr" and .v == "" then null else .v end)}) | add // {}'
}

# belongs PR BRANCH HEAD: read one record (a JSON document) on stdin; succeed when it belongs to the PR.
belongs() {
  jq -e --arg num "$1" --arg branch "$2" --arg head "$3" '
    def text: if type == "string" then . elif type == "number" then tostring else "" end;
    def trimmed: text | gsub("^\\s+|\\s+$"; "");
    if type != "object" then false
    elif has("pr") and .pr != null then
      (.pr | trimmed | sub("/+$"; "")
        | if test("/pull/[0-9]+$") then sub("^.*/pull/"; "") else sub("^#"; "") end) as $n
      | $num != "" and $n == $num
    else
      (.branch | trimmed) as $b
      | (.head | trimmed | ascii_downcase) as $h
      | ($branch != "" and $b == $branch)
        or (($h | test("^[0-9a-f]{7,}$")) and ($head | ascii_downcase | startswith($h)))
    end' > /dev/null 2>&1
}

cmd="${1:-}"
[ $# -eq 0 ] || shift
case "$cmd" in
  pick)
    root="" pr="" branch="" head="" cwd="" record="" has_pr=0 has_branch=0 has_head=0
    while [ $# -gt 0 ]; do
      case "$1" in
        --root) root="${2:-}" ;;
        --pr) pr="${2:-}"; has_pr=1 ;;
        --branch) branch="${2:-}"; has_branch=1 ;;
        --head) head="${2:-}"; has_head=1 ;;
        --cwd) cwd="${2:-}"; [ -d "$cwd" ] || usage ;;
        --record) record="${2:-}"; [ "$record" = evidence.md ] || usage ;;
        *) usage ;;
      esac
      shift
      [ $# -eq 0 ] || shift
    done
    [ -n "$root" ] || usage
    pr="${pr#\#}"
    case "$pr" in *[!0-9]*) usage ;; esac
    if [ -n "$cwd" ]; then
      checkout "$cwd"
      [ "$has_pr" -eq 1 ] || pr="$co_pr"
      [ "$has_branch" -eq 1 ] || branch="$co_branch"
      [ "$has_head" -eq 1 ] || head="$co_head"
      [ -n "$pr$branch$head" ] || exit 0
    fi
    [ -n "$pr$branch$head" ] || usage
    need_jq
    [ -d "$root" ] || exit 0
    # Newest first. `ls` fails when the root holds no folder: that is "nothing to attach".
    if [ -n "$record" ]; then
      found="$(ls -1t "$root"/*/"$record" 2> /dev/null || true)"
    else
      found="$(ls -1dt "$root"/*/ 2> /dev/null || true)"
    fi
    while IFS= read -r d; do
      [ -n "$d" ] || continue
      if [ -n "$record" ]; then
        [ -f "$d" ] || continue
        f="$d"; d="${d%/*}"
        # On a pipe, so pick writes no file. A file with no front matter gives no fields, which belongs to no PR.
        front_matter "$f" | belongs "$pr" "$branch" "$head" || continue
      else
        d="${d%/}"
        f="$d/pack.json"
        [ -f "$f" ] || f="$d/comparison-report.json"
        [ -f "$f" ] || continue
        belongs "$pr" "$branch" "$head" < "$f" || continue
      fi
      printf '%s\n' "$d"
      exit 0
    done <<< "$found"
    ;;

  stamp)
    dir="."
    while [ $# -gt 0 ]; do
      case "$1" in
        --cwd) dir="${2:-}" ;;
        *) usage ;;
      esac
      shift
      [ $# -eq 0 ] || shift
    done
    [ -n "$dir" ] && [ -d "$dir" ] || usage
    checkout "$dir"
    # No jq here, so a producer needs none: a ref name can hold a double quote but no backslash or control character.
    q() { if [ -n "$1" ]; then printf '"%s"' "$(printf '%s' "$1" | sed 's/"/\\"/g')"; else printf 'null'; fi; }
    printf '{"pr":%s,"branch":%s,"head":%s}\n' "${co_pr:-null}" "$(q "$co_branch")" "$(q "$co_head")"
    ;;

  *) usage ;;
esac
