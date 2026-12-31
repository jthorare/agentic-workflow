#!/usr/bin/env bash
# scripts/ci/ws2-card-lock.sh — one writer per board card, the recovery counter, and the head check of a pull request.
# The ws-guardrails-build board's workflows call it (design af-ws2-guardrails-build, Ph0).
#
#   acquire <cardId> <owner> [ttl_sec] [run_id]                         prints the lock's meta.json
#   acquire-recovery <cardId> <owner> <max_rounds> [ttl_sec] [run_id]   the same, refused after max_rounds recoveries
#   record-recovery <cardId>                                            adds one recovery and prints the count
#   release <cardId> <owner> <run_id>                                   does nothing when another owner or run holds the lock
#   force-release <cardId>                                              removes the lock, whoever holds it
#   pr-head <owner/repo#number>                                         prints {"sha":"<40 hex>"}
#   assert-head <owner/repo#number> <expected_sha>                      exit 1 when the head is another commit
#
# The lock is the folder $AW_STATE_DIR/ws2-board/locks/<cardId>.lock with meta.json {owner, runId, acquiredAt, ttl}. No pid is
# kept: the shell that takes the lock ends at once, and the workflow run holds it. When the lock exists:
#   - its run is asked first (`sindri wf run-show`, 5 s). A run that is not over keeps the lock, also past the ttl. A run that
#     succeeded, failed or was cancelled loses it.
#   - the ttl counts only when the lock names no run or sindri gives no answer.
#   - a lock with no readable meta.json is busy until it is 9 h old (the longest ttl), since its owner is unknown.
# Default ttl: 32400 s for the owner build, 300 s for move-merge-gate, 7800 s for the rest.
# Taking over, releasing and counting run under a second folder, <cardId>.reclaim.lock, which is itself stale after 30 s.
# The count is the file $AW_STATE_DIR/ws2-board/attempts/<cardId>.count.
# Exit: 0 ok, 1 the head differs or the state can't be read or written, 2 usage, 10 busy, 20 the recovery rounds are used up.
set -uo pipefail

BOARD="${AW_STATE_DIR:-$HOME/.agentic-workflow}/ws2-board"
PROBE_SECS=5 MUTEX_TTL=30 NO_META_TTL=32400
TOKEN="$$-$RANDOM$RANDOM" HAVE_MUTEX=0

say() { echo "ws2-card-lock: $*" >&2; }
fail() { say "$1"; exit 1; }
usage() { [ $# -eq 0 ] || say "$*"; sed -n '5,11s/^#   /  /p' "${BASH_SOURCE[0]}" >&2; exit 2; }
args() { [ "$1" -ge "$2" ] && [ "$1" -le "$3" ] || usage "wrong number of arguments"; } # given, least, most

use_card() {
  [[ "$1" =~ ^[A-Za-z0-9_-]+$ ]] || usage "not a card id: $1"
  CARD="$1" LOCK="$BOARD/locks/$1.lock" MUTEX="$BOARD/locks/$1.reclaim.lock" COUNT="$BOARD/attempts/$1.count"
  mkdir -p "$BOARD/locks" "$BOARD/attempts" || fail "can't write $BOARD"
}
age_of() { local at; at="$(stat -c %Y "$1" 2> /dev/null || stat -f %m "$1" 2> /dev/null)" || return 1; echo $(($(date +%s) - at)); }
# Renamed first, so nobody sees a half removed lock.
discard() { local gone="$1.gone.$TOKEN"; mv "$1" "$gone" 2> /dev/null && rm -rf "$gone"; }

# --- the short mutex around every change of an existing lock ---
mutex_token() { cat "$MUTEX/token" 2> /dev/null; }
mutex_mine() { [ "$(mutex_token)" = "$TOKEN" ]; }
mutex_drop() { [ "$HAVE_MUTEX" = 0 ] || { ! mutex_mine || discard "$MUTEX"; HAVE_MUTEX=0; }; }
trap mutex_drop EXIT
trap 'exit 130' INT
trap 'exit 143' TERM HUP
mutex_take() { # seconds to wait
  local until=$((SECONDS + $1)) seen age
  while ! mkdir "$MUTEX" 2> /dev/null; do
    seen="$(mutex_token)"
    if age="$(age_of "$MUTEX")" && [ "$age" -ge "$MUTEX_TTL" ] && [ "$(mutex_token)" = "$seen" ]; then
      discard "$MUTEX"; continue
    fi
    [ "$SECONDS" -lt "$until" ] || return 1
    sleep 0.2
  done
  HAVE_MUTEX=1
  echo "$TOKEN" > "$MUTEX/token" || fail "can't write $MUTEX"
}

# --- the lock ---
meta() { # the lock's meta.json on one line; fails when it is missing or not whole
  jq -ce 'select((.owner | type) == "string" and (.runId | type | . == "string" or . == "null")
    and (.acquiredAt | type) == "number" and (.ttl | type) == "number")' "$LOCK/meta.json" 2> /dev/null
}
take_new() { # owner, ttl, run: 1 when somebody else has it
  mkdir "$LOCK" 2> /dev/null || return 1
  local tmp="$LOCK/meta.json.$TOKEN"
  if jq -cn --arg owner "$1" --argjson ttl "$2" --arg run "$3" --argjson at "$(date +%s)" \
    '{owner: $owner, runId: (if $run == "" then null else $run end), acquiredAt: $at, ttl: $ttl}' > "$tmp" && mv "$tmp" "$LOCK/meta.json"; then
    cat "$LOCK/meta.json"
    return 0
  fi
  discard "$LOCK"
  fail "can't write $LOCK/meta.json"
}
run_status() { # run id: its status word, or nothing when sindri gives none within the time
  local out="$MUTEX/run.json"
  # A file, not a pipe: a child that outlives the alarm would hold a pipe open.
  perl -e 'alarm shift; exec @ARGV or exit 127' "$PROBE_SECS" sindri wf run-show "$1" --json > "$out" 2> /dev/null < /dev/null || return 0
  jq -r '.status // empty' "$out" 2> /dev/null
}
busy() { say "busy: card $CARD, $1"; exit 10; }
over_ttl() { # meta
  local at ttl; at="$(jq '.acquiredAt | floor' <<< "$1")" ttl="$(jq '.ttl | floor' <<< "$1")"
  [ $(($(date +%s) - at)) -ge "$ttl" ]
}
acquire() { # owner, ttl, run
  take_new "$@" && return 0
  mutex_take 10 || busy "another call is looking at its lock"
  take_new "$@" && return 0
  local seen run status age holder
  if seen="$(meta)"; then
    run="$(jq -r '.runId // empty' <<< "$seen")"
    holder="held by $(jq -r '"\(.owner), run \(.runId // "none"), since \(.acquiredAt | floor | todate)"' <<< "$seen")"
    status=""
    [ -z "$run" ] || status="$(run_status "$run")"
    case "$status" in
      succeeded | failed | cancelled) say "taking over: $holder, which $status" ;;
      "") over_ttl "$seen" || busy "$holder"
        say "taking over: $holder, past its ttl" ;;
      *) busy "$holder ($status)" ;;
    esac
    [ "$(meta)" = "$seen" ] || busy "its lock just changed hands"
  else
    age="$(age_of "$LOCK")" || busy "its lock just changed hands"
    [ "$age" -ge "$NO_META_TTL" ] || busy "its lock has no readable meta.json (force-release removes it)"
    ! meta > /dev/null || busy "its lock just changed hands"
    say "taking over a lock with no readable meta.json, $age s old"
  fi
  mutex_mine || busy "another call took over"
  discard "$LOCK"
  take_new "$@" || busy "another call took it first"
}
check_acquire() { # owner, ttl or "", run or "": sets TTL
  [[ "$1" =~ ^[A-Za-z0-9_-]+$ ]] || usage "not an owner: $1"
  TTL="$2"
  [ -n "$TTL" ] || case "$1" in build) TTL=32400 ;; move-merge-gate) TTL=300 ;; *) TTL=7800 ;; esac
  [[ "$TTL" =~ ^[1-9][0-9]{0,8}$ ]] || usage "not a number of seconds: $TTL"
  [[ "$3" =~ ^([A-Za-z0-9_][A-Za-z0-9_.@:/-]*)?$ ]] || usage "not a run id: $3"
}

rounds() { # the recoveries so far
  [ -e "$COUNT" ] || { echo 0; return; }
  local n; n="$(cat "$COUNT")"
  [[ "$n" =~ ^(0|[1-9][0-9]{0,5})$ ]] || { say "not a count: $COUNT"; return 1; }
  echo "$n"
}
check_rounds() { # most
  local n; n="$(rounds)" || return 1
  [ "$n" -lt "$1" ] || { say "card $CARD used its $1 recovery rounds ($n)"; return 20; }
}

release() { # owner, run
  local seen
  [ -d "$LOCK" ] || { say "card $CARD has no lock"; return 0; }
  mutex_take 35 || busy "another call is looking at its lock"
  seen="$(meta)" || { say "card $CARD: no readable meta.json, nothing released"; return 0; }
  if ! jq -e --arg owner "$1" --arg run "$2" '.owner == $owner and (.runId // "") == $run' <<< "$seen" > /dev/null; then
    say "card $CARD: another owner or run holds the lock, nothing released: $seen"
    return 0
  fi
  mutex_mine || busy "another call took over"
  discard "$LOCK" || fail "can't remove $LOCK"
}

pr_head() { # owner/repo#number: the head's sha
  [[ "$1" =~ ^([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)#([1-9][0-9]*)$ ]] || usage "not a pull request (owner/repo#number): $1"
  local sha
  sha="$(gh api "repos/${BASH_REMATCH[1]}/pulls/${BASH_REMATCH[2]}" --jq .head.sha)" || fail "can't read $1"
  [[ "$sha" =~ ^[0-9a-f]{40}$ ]] || fail "no head sha for $1: $sha"
  echo "$sha"
}

command -v jq > /dev/null || fail "jq is missing"
[ $# -ge 1 ] || usage
verb="$1"; shift
case "$verb" in
  acquire)
    args $# 2 4; use_card "$1"; check_acquire "$2" "${3:-}" "${4:-}"
    acquire "$2" "$TTL" "${4:-}" ;;
  acquire-recovery)
    args $# 3 5; use_card "$1"; check_acquire "$2" "${4:-}" "${5:-}"
    [[ "$3" =~ ^[1-9][0-9]{0,5}$ ]] || usage "not a number of rounds: $3"
    check_rounds "$3" || exit $?
    acquire "$2" "$TTL" "${5:-}"
    # Again under the lock: the holder before us may have counted one more.
    check_rounds "$3" || { rc=$?; mutex_drop; release "$2" "${5:-}"; exit "$rc"; } ;;
  record-recovery)
    args $# 1 1; use_card "$1"
    mutex_take 35 || busy "another call is looking at its lock"
    n="$(rounds)" || exit 1
    echo $((n + 1)) > "$COUNT.$TOKEN" && mv "$COUNT.$TOKEN" "$COUNT" || fail "can't write $COUNT"
    echo $((n + 1)) ;;
  release) args $# 3 3; use_card "$1"; release "$2" "$3" ;;
  force-release)
    args $# 1 1; use_card "$1"
    mutex_take 35 || busy "another call is looking at its lock"
    [ ! -d "$LOCK" ] || { say "removing the lock of card $CARD: $(meta || echo 'no readable meta.json')"; discard "$LOCK" || fail "can't remove $LOCK"; } ;;
  pr-head) args $# 1 1; sha="$(pr_head "$1")" || exit $?; printf '{"sha":"%s"}\n' "$sha" ;;
  assert-head)
    args $# 2 2
    [[ "$2" =~ ^[0-9a-f]{40}$ ]] || usage "not a full sha: $2"
    sha="$(pr_head "$1")" || exit $?
    [ "$sha" = "$2" ] || fail "the head of $1 moved: expected $2, it is $sha" ;;
  *) usage "unknown command: $verb" ;;
esac
