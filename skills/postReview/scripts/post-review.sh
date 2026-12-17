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
#       A finding with `reopened_at` (a gate finding /review reopened) goes up again when neither a review with its id
#       nor the local `posted_at` is newer.
#       --body-only puts every finding in the review body (the retry after an HTTP 422).
#       --evidence goes under "### Evidence" without its front matter. When its `head:` is a sha that does not start
#       the PR's headRefOid, the section opens with "Proved at <sha>; the PR head is now <sha>." (7 characters each).
#
#   The evidence.md to pass to --evidence comes from the shared
#   `skills/_shared/scripts/evidence-select.sh pick --record evidence.md` (issue 5001).
#
#   post-review.sh backfill --state <reviews/N.json> --plan <plan.json> --comments <N.post-comments.json> --threads <N.post-threads.json>
#       Write posted_comment_id and thread_id into every issue of the plan's inline findings, set posted and posted_at, and
#       print {matched, unmatched:[ids], no_thread:[ids]} (no_thread: matched to a comment with no review thread). <N.post-comments.json> is `gh api .../reviews/<id>/comments --paginate` (one or more
#       arrays); <N.post-threads.json> is the reviewThreads GraphQL query with --paginate (one or more pages).
#       A comment is a finding's by its `aw-finding` marker, else by path and line, else (a finding with only
#       diff_position) by path and position. A REST `reviews/{id}/comments` answer has no line or side key, so the
#       line is read from the comment's diff_hunk, and the position is original_position, where the comment was posted.
#
# Exit 0 ok, 1 bad input, 2 usage.
set -euo pipefail

die() { echo "post-review: $*" >&2; exit "${2:-1}"; }
usage() { sed -n '2,/^# Exit 0 ok/p' "$0" >&2; exit 2; }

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
      # id -> when the last /postReview review body that lists it went up: never post an id twice
      | (reduce (($pr.reviews // [])[] | (.submittedAt // "") as $at | (.body // "")
          | scan("<!-- aw-review [^>]*ids=([^ >]*)") | .[0] | split(",")[] | select(length > 0) | {id: ., at: $at}) as $e
          ({}; .[$e.id] = ([.[$e.id] // "", $e.at] | max))) as $seen
      | [ $st.reviewers[]? as $r | $r.issues[]? | . + {lens: $r.agent}
          | .type = (if .type == "top-level" then "general" else (.type // "inline") end)
          | .key = (.id // "\(.path // "general"):\(.line // .diff_position // "-"):\(.summary // "")") ]
      | (reduce .[] as $i ({order: [], by: {}};
          if .by[$i.key] then .by[$i.key].lenses += [$i.lens]
            | .by[$i.key].addressed = (.by[$i.key].addressed or ($i.addressed == true))
            | .by[$i.key].posted_comment_id = (.by[$i.key].posted_comment_id // $i.posted_comment_id)
            | .by[$i.key].reopened_at = (.by[$i.key].reopened_at // $i.reopened_at)
          else .order += [$i.key] | .by[$i.key] = ($i + {lenses: [$i.lens], addressed: ($i.addressed == true)}) end)
         | [.order[] as $k | .by[$k]]) as $all
      | [ $all[]
          # /review reopened it after it last went up: its old comment sits in a resolved thread, so it goes up again
          | (.reopened_at != null and .reopened_at > ([$seen[.id // ""] // "", $st.posted_at // ""] | max)) as $again
          | .skip = (if .addressed then "addressed"
                     elif $again then null
                     elif .posted_comment_id != null then "already posted"
                     elif (.id != null and $seen[.id] != null) then "in an earlier review body"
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
      # The new-file line a comment sits on, at the sha it was posted on. original_line comes first: line is the line
      # in the current diff, which moves after a push. A REST reviews/{id}/comments answer has no line or side key,
      # so the line then comes from diff_hunk, which ends on the commented line: the hunk start plus the lines that
      # are not removals. A comment on the old file (side LEFT, or a hunk that ends on a removed line) has no new-file
      # line: null. So does a hunk that is only its header.
      def at: if .side == "LEFT" then null else .original_line // .line
        // ((.diff_hunk // "") | sub("\n$"; "") | split("\n") as $h
            | [$h[1:][] | select(startswith("\\") | not)] as $b
            | if ($b | length) == 0 or ((($b | last) // "") | startswith("-")) then null
              else (($h[0] // "") | capture("^@@ -[0-9]+(,[0-9]+)? \\+(?<s>[0-9]+)") | .s | tonumber)
                + ([$b[] | select(startswith("-") | not)] | length) - 1 end)
        // null end;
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
