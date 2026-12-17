#!/usr/bin/env bash
# gate-items.sh: the proof gate items of a review file (skills/_shared/review-file.md), one per line (issue #5180).
#
#   gate-items.sh <reviews/N.json>
#
# Prints `<id><TAB><gate>` for each finding that is a gate item, addressed or not. A gate item is a finding with a
# `gate` field (proof | regression | sprawl | performance), which /review writes. Nothing in the id, the summary or
# the body makes a finding a gate item: an ordinary finding titled "Regression: parse() drops the default" is not one.
#
# An older file has no `gate` field. There, three kinds of finding are gate items:
#   - A code-index duplicate (`from_index: true`), under any lens: its gate is sprawl.
#   - A finding under the `proof-and-performance` lens. Its gate is read from the words of its summary and body
#     (performance or baseline, then regression, else proof), because that file has nothing better.
#   - A finding /review carried under `earlier-runs`, where the lens name is gone. The same words decide it
#     (performance or baseline, then regression, then proof). With none of them it is no gate item: an ordinary
#     carried finding must not become a proof item.
# Exit: 0 ok (also with no gate item), 2 usage or the file is not a review file. Needs jq.
set -u

if [ "$#" -ne 1 ] || [ ! -f "$1" ]; then
  echo "usage: gate-items.sh <reviews/N.json>" >&2
  exit 2
fi

jq -r '
  .reviewers[]? | .agent as $lens | .issues[]?
  | if (.gate // "") != "" then [.id, .gate]
    elif .from_index == true then [.id, "sprawl"]
    elif $lens == "proof-and-performance" or $lens == "earlier-runs" then
      ((.summary // "") + " " + (.body // "") | ascii_downcase) as $text
      | if ($text | test("performance|baseline")) then [.id, "performance"]
        elif ($text | test("regression")) then [.id, "regression"]
        elif $lens == "proof-and-performance" or ($text | test("proof")) then [.id, "proof"]
        else empty end
    else empty end
  | @tsv' "$1" || { echo "gate-items: $1 is not a review file" >&2; exit 2; }
