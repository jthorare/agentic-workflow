#!/usr/bin/env bash
# gate-items.sh: the proof gate items of a review file (skills/_shared/review-file.md), one per line (issue #5180).
#
#   gate-items.sh <reviews/N.json>            `<id><TAB><gate>` for each gate item, addressed or not
#   gate-items.sh --closed <reviews/N.json>   one line for each gate item with `addressed: true` (issue #5286):
#                                             `<id> <gate> <outcome> <path> <evidence> <closed_head_sha> <fix_commit> <line>`,
#                                             tab-separated; a field the entry does not have prints `-`, and the line
#                                             of an entry with `line_gone` prints `gone`.
#                                             skills/review/scripts/gate-reopen.sh reads it
#   gate-items.sh --evidence-only <reviews/N.json>   the id of each gate item that closed as `fixed` on its evidence, with
#                                             no commit: `fix_commit` is null and `closed_head_sha` is set. A
#                                             `readonly` run saves no `closed_head_sha`, so a fix it left uncommitted is
#                                             not on this list, and neither is an ordinary finding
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

closed=false
evidence_only=0
if [ "${1:-}" = --closed ]; then closed=true; shift; fi
if [ "${1:-}" = --evidence-only ]; then closed=true evidence_only=1; shift; fi
if [ "$#" -ne 1 ] || [ ! -f "$1" ]; then
  echo "usage: gate-items.sh [--closed | --evidence-only] <reviews/N.json>" >&2
  exit 2
fi

rows="$(jq -r --argjson closed "$closed" '
  def field: if (. // "") == "" then "-" else . end;   # never empty: a reader that splits on tabs joins two in a row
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
  | if $closed then (select(.addressed == true)
      | [(.id | field), $gate, (.outcome // "fixed"), (.path | field), (.evidence | field), (.closed_head_sha | field), (.fix_commit | field), (if .line_gone then "gone" else (.line | field) end)])
    else [.id, $gate] end
  | @tsv' "$1")" || { echo "gate-items: $1 is not a review file" >&2; exit 2; }
if [ "$evidence_only" -eq 1 ]; then
  rows="$(awk -F'\t' '$3 == "fixed" && $6 != "-" && $7 == "-" { print $1 }' <<< "$rows")"
fi
if [ -n "$rows" ]; then printf '%s\n' "$rows"; fi
