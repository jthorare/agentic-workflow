#!/usr/bin/env bash
# The send queue (judge/outbox/<session id>.jsonl), shared by send-gate.sh and outbox-flush.sh.

# aw_queue_repair <queue file>: lines that aren't a JSON object move to <file>.bad, the others stay. One broken line (a
# write cut off by a full disk) would otherwise stop every later read of the queue. The caller holds the queue's lock.
# Returns 1 when the repair couldn't be written. Sets AW_QUEUE_BROKEN=1 when it moved a line.
aw_queue_repair() {
  local f="$1" bad
  AW_QUEUE_BROKEN=""
  [ -s "$f" ] || return 0
  bad="$(jq -R -r 'select(. != "" and ((fromjson? | type) // "") != "object")' "$f" 2> /dev/null)" || return 0
  [ -n "$bad" ] || return 0
  { printf '%s\n' "$bad" >> "$f.bad" && jq -R -r 'select(((fromjson? | type) // "") == "object")' "$f" > "$f.tmp" && mv "$f.tmp" "$f"; } 2> /dev/null || return 1
  AW_QUEUE_BROKEN=1
}
