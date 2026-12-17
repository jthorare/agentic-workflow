#!/usr/bin/env bash
# Decides whether a proof gate item of /addressReview may close (skills/_shared/review-proof-gates.md).
# One item per call: the gate, what the implementer reported and the two file paths.
#
#   gate-close.sh --gate proof|regression|sprawl|performance --status fixed|answered|rejected|unresolved|n/a
#                 [--reason TEXT] [--evidence PATH] [--baseline PATH]
#
#   --reason     the result's `reason` (a rejection or an n/a), one line
#   --evidence   the result's `evidence` path: the file the implementer wrote, <evidence dir>/<id>.md
#   --baseline   the performance baseline the orchestrator wrote, <evidence dir>/<id>-baseline.md
#
# Prints `decision=close` or `decision=open`, then `reason=<one line>`.
# Exit: 0 a decision was printed, 2 usage. Bash 3.2 safe; reads the two files, writes nothing.
#
# STUB (issues #5268, #5269, #5270): this is the rule SKILL.md Step 7 states today, unchanged: an item with a file at
# its evidence path closes, an item without one stays open, whatever was reported. The reason and the baseline are
# not read yet.
set -u

usage() {
  echo "usage: gate-close.sh --gate proof|regression|sprawl|performance --status fixed|answered|rejected|unresolved|n/a [--reason TEXT] [--evidence PATH] [--baseline PATH]" >&2
  exit 2
}

gate="" status="" reason="" evidence="" baseline=""
while [ "$#" -gt 0 ]; do
  [ "$#" -ge 2 ] || usage
  case "$1" in
    --gate) gate="$2" ;;
    --status) status="$2" ;;
    --reason) reason="$2" ;;
    --evidence) evidence="$2" ;;
    --baseline) baseline="$2" ;;
    *) usage ;;
  esac
  shift 2
done

case "$gate" in
  proof | regression | sprawl | performance) ;;
  *) usage ;;
esac
case "$status" in
  fixed | answered | rejected | unresolved | n/a) ;;
  *) usage ;;
esac

decide() { # decision, reason
  printf 'decision=%s\nreason=%s\n' "$1" "$2"
  exit 0
}

[ "$status" = unresolved ] && decide open "the implementer reported the item unresolved"
if [ -n "$evidence" ] && [ -f "$evidence" ]; then
  decide close "an evidence file is at $evidence"
fi
decide open "no evidence file at the item's path"
