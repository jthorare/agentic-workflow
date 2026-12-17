#!/usr/bin/env bash
# gate-items.sh: the proof gate items of a review file (skills/_shared/review-file.md), one per line (issue #5180).
#
#   gate-items.sh <reviews/N.json>
#
# Prints `<id><TAB><gate>` for each finding that is a gate item, addressed or not. A gate item is a finding with a
# `gate` field (proof | regression | sprawl | performance), which /review writes. Nothing in the id, the summary or
# the body makes a finding a gate item: an ordinary finding titled "Regression: parse() drops the default" is not one.
#
# An older file has no `gate` field. There, a finding under the `proof-and-performance` lens is a gate item. Its gate
# is read from the words of its summary and body (performance or baseline, then regression, else proof), because that
# file has nothing better.
# Exit: 0 ok (also with no gate item), 2 usage or the file is not a review file. Needs jq.
set -u

if [ "$#" -ne 1 ] || [ ! -f "$1" ]; then
  echo "usage: gate-items.sh <reviews/N.json>" >&2
  exit 2
fi

jq -r '
  .reviewers[]? | .agent as $lens | .issues[]?
  | if (.gate // "") != "" then [.id, .gate]
    elif $lens == "proof-and-performance" then
      ((.summary // "") + " " + (.body // "") | ascii_downcase) as $text
      | [.id, (if ($text | test("performance|baseline")) then "performance"
               elif ($text | test("regression")) then "regression"
               else "proof" end)]
    else empty end
  | @tsv' "$1" || { echo "gate-items: $1 is not a review file" >&2; exit 2; }
