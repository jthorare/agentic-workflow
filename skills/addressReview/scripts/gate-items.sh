#!/usr/bin/env bash
# gate-items.sh: the proof gate items of a review file (skills/_shared/review-file.md), one per line (issue #5180).
#
#   gate-items.sh <reviews/N.json>            `<id><TAB><gate>` for each gate item, addressed or not
#   gate-items.sh --closed <reviews/N.json>   `<id><TAB><gate><TAB><outcome><TAB><path>` for each gate item with
#                                             `addressed: true`; a finding with no path prints `-` (issue #5286).
#                                             /review gives this list to its lenses, so a closed gate finding is
#                                             known by id and not only through the last lines of learnings.md
#   gate-items.sh --closed-lines <reviews/N.json>   the same list as lines for a lens to read:
#                                             `- CLOSED_GATE <id> <path> — <gate> gate, closed as <outcome> on this PR`
#
# A gate item is a finding with a `gate` field (proof | regression | sprawl | performance), which /review writes.
# Nothing in the id, the summary or the body makes a finding a gate item: an ordinary finding titled
# "Regression: parse() drops the default" is not one.
#
# An older file has no `gate` field. There, a finding under the `proof-and-performance` lens is a gate item. Its gate
# is read from the words of its summary and body (performance or baseline, then regression, else proof), because that
# file has nothing better.
# Two more kinds count there (#5296): a code-index duplicate (`from_index: true`) is a sprawl item under any lens, and
# a finding /review carried under `earlier-runs` is read by the same words plus `proof`. With none of them it is no
# gate item: an ordinary carried finding must not become a proof item.
# Exit: 0 ok (also with no gate item), 2 usage or the file is not a review file. Needs jq.
set -u

closed=false lines=false
if [ "${1:-}" = --closed ]; then closed=true; shift; fi
if [ "${1:-}" = --closed-lines ]; then closed=true; lines=true; shift; fi
if [ "$#" -ne 1 ] || [ ! -f "$1" ]; then
  echo "usage: gate-items.sh [--closed | --closed-lines] <reviews/N.json>" >&2
  exit 2
fi

jq -r --argjson closed "$closed" --argjson lines "$lines" '
  .reviewers[]? | .agent as $lens | .issues[]?
  | (if (.gate // "") != "" then .gate
     elif .from_index == true then "sprawl"
     elif $lens == "proof-and-performance" or $lens == "earlier-runs" then
       ((.summary // "") + " " + (.body // "") | ascii_downcase) as $text
       | (if ($text | test("performance|baseline")) then "performance"
          elif ($text | test("regression")) then "regression"
          elif $lens == "proof-and-performance" or ($text | test("proof")) then "proof"
          else empty end)
     else empty end) as $gate
  | if $closed then (select(.addressed == true) | [.id, $gate, (.outcome // "fixed"), (.path // "-")])
    else [.id, $gate] end
  | if $lines then "- CLOSED_GATE \(.[0]) \(.[3]) — \(.[1]) gate, closed as \(.[2]) on this PR" else @tsv end' "$1" || { echo "gate-items: $1 is not a review file" >&2; exit 2; }
