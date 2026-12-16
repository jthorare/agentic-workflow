#!/usr/bin/env bash
# post-review.sh: the deterministic parts of /postReview (issue 4931). It reads and writes local files only; the skill runs
# every gh call itself, so AW_GIT_MODE=readonly needs nothing here.
#
#   post-review.sh hunks <pr.diff>
#       Print one "path<TAB>first<TAB>last" line per diff hunk: the new-file (side RIGHT) lines a comment can sit on.
#
#   post-review.sh build --state <reviews/N.json> --pr <pr.json> --hunks <hunks.tsv|none> --out <post.json>
#                        [--viewer <login>] [--request-changes] [--body-only] [--evidence <evidence.md>]
#       Write the one review to POST to --out and print the plan on stdout:
#       {event, commit_id, head_moved, blocking, inline:[...], body:[...], skipped:[...]}.
#       <pr.json> is `gh pr view N --json number,title,url,headRefOid,baseRefName,author,reviews`; a missing field reads as empty.
#       --body-only puts every finding in the review body (the retry after an HTTP 422).
#       --evidence goes under "### Evidence" without its front matter. When its `head:` is a sha that does not start
#       the PR's headRefOid, the section opens with "Proved at <sha>; the PR head is now <sha>." (7 characters each).
#
#   post-review.sh evidence --proof-dir <proof dir> --pr <pr.json>
#       Print the path of the newest <proof dir>/*/evidence.md that belongs to this PR, or nothing (issue 4990). A file
#       belongs to the PR by its front matter (the lines between a first line "---" and the next "---"):
#         pr: <number | #number | PR link>   decides alone when present: it must name this PR
#         branch: <name>                     equals the PR's headRefName
#         head: <sha>                        7 or more hex characters that start the PR's headRefOid
#       A field name matches in any case and may be indented; quotes and backticks around a value are dropped.
#       A file with no front matter, or with none of these fields, belongs to no PR. <pr.json> needs number, headRefOid
#       and headRefName; a missing field matches nothing. A file that belongs by `pr:` or `branch:` is printed even when
#       its `head:` is an older sha: the PR moved on after the proof, and `build` says so in the review body.
#
#   post-review.sh backfill --state <reviews/N.json> --plan <plan.json> --comments <N.post-comments.json> --threads <N.post-threads.json>
#       Write posted_comment_id and thread_id into every issue of the plan's inline findings, set posted and posted_at, and
#       print {matched, unmatched:[ids]}. <N.post-comments.json> is `gh api .../reviews/<id>/comments --paginate` (one or more
#       arrays); <N.post-threads.json> is the reviewThreads GraphQL query with --paginate (one or more pages).
#       A comment is a finding's by its `aw-finding` marker, else by path and line, else (a finding with only
#       diff_position) by path and position. REST answers `line: null, side: null`, so the line is read from the
#       comment's diff_hunk, and the position is original_position, where the comment was posted.
#
# Exit 0 ok, 1 bad input, 2 usage.
set -euo pipefail

die() { echo "post-review: $*" >&2; exit "${2:-1}"; }
usage() { sed -n '2,36p' "$0" >&2; exit 2; }

[ $# -ge 1 ] || usage
cmd="$1"; shift

case "$cmd" in
  hunks)
    [ $# -eq 1 ] || usage
    [ -f "$1" ] || die "no diff file: $1"
    awk '
      /^\+\+\+ / { p = substr($0, 5); sub(/\t.*$/, "", p); sub(/^b\//, "", p); next }
      /^@@ / {
        split($3, a, ","); s = substr(a[1], 2) + 0; n = (a[2] == "" ? 1 : a[2] + 0)
        if (n > 0 && p != "/dev/null") printf "%s\t%d\t%d\n", p, s, s + n - 1
      }' "$1"
    ;;

  build)
    state="" pr="" hunks="" out="" viewer="" rc=false bodyonly=false evidence=""
    while [ $# -gt 0 ]; do
      case "$1" in
        --state) state="${2:-}"; shift 2 ;;
        --pr) pr="${2:-}"; shift 2 ;;
        --hunks) hunks="${2:-}"; shift 2 ;;
        --out) out="${2:-}"; shift 2 ;;
        --viewer) viewer="${2:-}"; shift 2 ;;
        --request-changes) rc=true; shift ;;
        --body-only) bodyonly=true; shift ;;
        --evidence) evidence="${2:-}"; shift 2 ;;
        *) usage ;;
      esac
    done
    [ -n "$state" ] && [ -n "$pr" ] && [ -n "$hunks" ] && [ -n "$out" ] || usage
    [ -f "$state" ] || die "no state file: $state"
    [ -f "$pr" ] || die "no PR file: $pr"
    if [ "$hunks" = none ]; then hunks_json='null'
    else
      [ -f "$hunks" ] || die "no hunks file: $hunks"
      hunks_json="$(jq -R -s 'split("\n") | map(select(length > 0) | split("\t") | {path: .[0], first: (.[1] | tonumber), last: (.[2] | tonumber)})' "$hunks")"
    fi
    # The evidence text without its front matter; front matter that never closes is text, and stays.
    ev=""
    if [ -n "$evidence" ] && [ -f "$evidence" ]; then
      ev="$(awk '
        NR == 1 && /^---[ \t\r]*$/ { fm = 1; held = $0; next }
        fm == 1 { if ($0 ~ /^---[ \t\r]*$/) { fm = 2 } else { held = held "\n" $0 }; next }
        { print }
        END { if (fm == 1) print held }' "$evidence")"
      # The proof ran on an older head: say so first, so the reader does not take it for proof of this head.
      pr_head="$(jq -r '.headRefOid // ""' "$pr" | tr 'A-F' 'a-f')"
      ev_head="$(awk '
        NR == 1 { if ($0 !~ /^---[ \t\r]*$/) exit; next }
        /^---[ \t\r]*$/ { closed = 1; exit }
        tolower($0) ~ /^[ \t]*head:/ && v == "" {
          v = $0; sub(/^[ \t]*[A-Za-z]+:[ \t]*/, "", v); sub(/[ \t\r]+$/, "", v)
          gsub(/^["\047`]|["\047`]$/, "", v); sub(/[ \t,;(].*$/, "", v); gsub(/["\047`]/, "", v); v = tolower(v)
        }
        END { if (closed && length(v) >= 7 && v ~ /^[0-9a-f]+$/) print v }' "$evidence")"
      if [ -n "$ev_head" ] && [ -n "$pr_head" ] && [ "${pr_head#"$ev_head"}" = "$pr_head" ]; then
        ev="Proved at $(printf '%.7s' "$ev_head"); the PR head is now $(printf '%.7s' "$pr_head").

$ev"
      fi
    fi
    plan="$(jq -n --slurpfile s "$state" --slurpfile p "$pr" --argjson hunks "$hunks_json" \
      --arg viewer "$viewer" --argjson rc "$rc" --argjson bodyonly "$bodyonly" --arg evidence "$ev" '
      def rank: {"blocking": 0, "issue": 1, "suggestion": 2, "nit": 3}[.] // 4;
      def where: if .path == null then "general" elif .line != null then "\(.path):\(.line)"
                 elif .diff_position != null then "\(.path) (diff position \(.diff_position))" else .path end;
      def cell: tostring | gsub("\\|"; "\\|") | gsub("\n"; " ");
      ($s[0]) as $st | ($p[0] // {}) as $pr
      | ($st.last_reviewed_sha // $st.commit_sha) as $sha
      # ids already in an earlier /postReview review body: never post them twice
      | ([($pr.reviews // [])[] | (.body // "") | scan("<!-- aw-review [^>]*ids=([^ >]*)") | .[0] | split(",")[]]
         | map(select(length > 0))) as $seen
      | [ $st.reviewers[]? as $r | $r.issues[]? | . + {lens: $r.agent}
          | .type = (if .type == "top-level" then "general" else (.type // "inline") end)
          | .key = (.id // "\(.path // "general"):\(.line // .diff_position // "-"):\(.summary // "")") ]
      | (reduce .[] as $i ({order: [], by: {}};
          if .by[$i.key] then .by[$i.key].lenses += [$i.lens]
            | .by[$i.key].addressed = (.by[$i.key].addressed or ($i.addressed == true))
            | .by[$i.key].posted_comment_id = (.by[$i.key].posted_comment_id // $i.posted_comment_id)
          else .order += [$i.key] | .by[$i.key] = ($i + {lenses: [$i.lens], addressed: ($i.addressed == true)}) end)
         | [.order[] as $k | .by[$k]]) as $all
      | [ $all[]
          | .skip = (if .addressed then "addressed"
                     elif .posted_comment_id != null then "already posted"
                     elif (.id != null and (.id as $id | $seen | index($id))) then "in an earlier review body"
                     else null end) ] as $marked
      | [ $marked[] | select(.skip == null) ] as $todo
      | [ $todo[]
          | .place = (if $bodyonly or .type == "general" or .path == null then "body"
                      elif .line != null then
                        (if $hunks == null then "inline"
                         else (. as $f | if any($hunks[]; .path == $f.path and .first <= $f.line and $f.line <= .last)
                                         then "inline" else "body" end) end)
                      elif .diff_position != null then "inline-legacy"
                      else "body" end)
          | .reason = (if .place != "body" then null
                       elif .type == "general" or .path == null then "general"
                       elif $bodyonly then "GitHub refused the inline comments"
                       elif .line == null then "no line"
                       else "not on a changed line" end) ]
        | sort_by((.severity | rank), .key) as $placed
      | ([ $placed[] | select(.severity == "blocking") ] | length) as $blocking
      | (($pr.author.login // "") != "" and ($pr.author.login // "") == $viewer) as $self
      | (if $rc and $blocking > 0 and ($self | not) then "REQUEST_CHANGES" else "COMMENT" end) as $event
      | ($placed | map(select(.place != "body"))) as $inline
      | ($placed | map(select(.place == "body"))) as $body
      | ( ["## Review", "",
           "\($placed | length) findings: \($inline | length) on the diff, \($body | length) below. \($blocking) blocking.", "",
           "| Severity | Id | Lens | Where |", "|---|---|---|---|"]
          + [ $placed[] | "| \(.severity // "-" | cell) | `\(.id // .key | cell)` | \(.lenses | unique | join(", ") | cell) | \(where | cell) |" ]
          + (if ($body | length) > 0 then ["", "### Findings not on a diff line", ""]
               + [ $body[] | "**`\(.id // .key)`** (\(where)\(if .reason == "general" then "" else ", \(.reason)" end))\n\n\(.body // .summary // "")\n" ] else [] end)
          + (if $evidence != "" then ["", "### Evidence", "", $evidence] else [] end)
          + ["", "<!-- aw-review sha=\($sha) ids=\([$placed[] | .id // empty] | join(",")) -->"]
          | join("\n") ) as $text
      | { plan: { event: $event, commit_id: $sha,
                  head_moved: (($pr.headRefOid // $sha) != $sha), self_review: $self, blocking: $blocking,
                  inline: [ $inline[] | {key, id, path, line, diff_position, severity, lenses: (.lenses | unique)} ],
                  body: [ $body[] | {key, id, path, line, severity, reason} ],
                  skipped: [ $marked[] | select(.skip != null) | {key, id, reason: .skip} ] },
          payload: { commit_id: $sha, event: $event, body: $text,
                     comments: [ $inline[]
                       | (if .place == "inline" then {path, line, side: "RIGHT"} else {path, position: .diff_position} end)
                         + {body: "\(.body // .summary // "")\n\n<!-- aw-finding: \(.id // .key) -->"} ] } }')"
    printf '%s\n' "$plan" | jq '.payload' > "$out"
    printf '%s\n' "$plan" | jq '.plan'
    ;;

  evidence)
    proof="" pr=""
    while [ $# -gt 0 ]; do
      case "$1" in
        --proof-dir) proof="${2:-}"; shift; [ $# -eq 0 ] || shift ;;
        --pr) pr="${2:-}"; shift; [ $# -eq 0 ] || shift ;;
        *) usage ;;
      esac
    done
    [ -n "$proof" ] && [ -n "$pr" ] || usage
    [ -f "$pr" ] || die "no PR file: $pr"
    pr_number="$(jq -r '.number // "" | tostring' "$pr")" || die "unreadable PR file: $pr"
    pr_branch="$(jq -r '.headRefName // ""' "$pr")"
    pr_head="$(jq -r '.headRefOid // ""' "$pr")"
    [ -d "$proof" ] || exit 0
    # Newest first. `ls` fails when no stage folder holds an evidence.md: that is "nothing to attach".
    found="$(ls -1t "$proof"/*/evidence.md 2>/dev/null || true)"
    while IFS= read -r f; do
      [ -n "$f" ] && [ -f "$f" ] || continue
      if awk -v num="$pr_number" -v branch="$pr_branch" -v head="$pr_head" '
        function value(line) {
          sub(/^[ \t]*[A-Za-z]+:[ \t]*/, "", line); sub(/[ \t\r]+$/, "", line)
          gsub(/^["\047`]|["\047`]$/, "", line)
          return line
        }
        NR == 1 { if ($0 !~ /^---[ \t\r]*$/) { nofm = 1; exit }; next }
        /^---[ \t\r]*$/ { closed = 1; exit }
        { key = tolower($0); sub(/^[ \t]+/, "", key) }
        key ~ /^pr:/ {
          haspr = 1; v = value($0); sub(/\/+$/, "", v)
          if (v ~ /\/pull\/[0-9]+$/) sub(/^.*\/pull\//, "", v); else sub(/^#/, "", v)
          if (num != "" && v == num) prok = 1
        }
        key ~ /^branch:/ { v = value($0); if (branch != "" && v == branch) brok = 1 }
        key ~ /^head:/ {
          v = value($0); sub(/[ \t,;(].*$/, "", v); gsub(/["\047`]/, "", v); v = tolower(v)
          if (length(v) >= 7 && v ~ /^[0-9a-f]+$/ && index(tolower(head), v) == 1) hdok = 1
        }
        END {
          if (nofm || !closed) exit 1
          if (haspr) exit (prok ? 0 : 1)
          exit ((brok || hdok) ? 0 : 1)
        }' "$f"; then
        printf '%s\n' "$f"
        exit 0
      fi
    done <<<"$found"
    ;;

  backfill)
    state="" plan="" comments="" threads=""
    while [ $# -gt 0 ]; do
      case "$1" in
        --state) state="${2:-}"; shift 2 ;;
        --plan) plan="${2:-}"; shift 2 ;;
        --comments) comments="${2:-}"; shift 2 ;;
        --threads) threads="${2:-}"; shift 2 ;;
        *) usage ;;
      esac
    done
    [ -n "$state" ] && [ -n "$plan" ] && [ -n "$comments" ] && [ -n "$threads" ] || usage
    for f in "$state" "$plan" "$comments" "$threads"; do [ -f "$f" ] || die "no file: $f"; done
    now="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
    tmp="$state.tmp.$$"
    result="$(jq -n --slurpfile s "$state" --slurpfile pl "$plan" --slurpfile c "$comments" --slurpfile t "$threads" \
      --arg now "$now" '
      # The new-file line a comment sits on. REST reviews/{id}/comments answers line: null, side: null, so the line
      # comes from diff_hunk, which ends on the commented line: the hunk start plus the lines that are not removals.
      def at: .line // .original_line
        // ((.diff_hunk // "") | split("\n") as $h
            | (($h[0] // "") | capture("^@@ -[0-9]+(,[0-9]+)? \\+(?<s>[0-9]+)") | .s | tonumber)
              + ([$h[1:][] | select((startswith("-") or startswith("\\")) | not)] | length) - 1)
        // null;
      ([$c[] | if type == "array" then .[] else . end]) as $cs
      | ([$t[] | .data.repository.pullRequest.reviewThreads.nodes[]?
          | {id, db: (.comments.nodes[0].databaseId // null)}]) as $ths
      | [ $pl[0].inline[] as $f
          | ([$cs[] | select((.body // "") | contains("<!-- aw-finding: \($f.id // $f.key) -->"))][0]
             // [$cs[] | select(.path == $f.path and (if $f.line != null then at == $f.line
                                                    else (.original_position // .position) == $f.diff_position end))][0]) as $m
          | {key: $f.key, cid: ($m.id // null),
             tid: (if $m == null then null else ([$ths[] | select(.db == $m.id) | .id][0] // null) end)} ] as $hits
      | ($hits | map({(.key): .}) | add // {}) as $by
      | { state: ($s[0]
            | .posted = true | .posted_at = $now
            | .reviewers |= map(.issues |= map(
                (.id // "\(.path // "general"):\(.line // .diff_position // "-"):\(.summary // "")") as $k
                | if $by[$k].cid != null then .posted_comment_id = $by[$k].cid | .thread_id = $by[$k].tid else . end))),
          report: { matched: ([$hits[] | select(.cid != null)] | length),
                    unmatched: [$hits[] | select(.cid == null) | .key],
                    no_thread: [$hits[] | select(.cid != null and .tid == null) | .key] } }')"
    printf '%s\n' "$result" | jq '.state' > "$tmp"
    mv "$tmp" "$state"
    printf '%s\n' "$result" | jq '.report'
    ;;

  *) usage ;;
esac
