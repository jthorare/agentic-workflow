#!/usr/bin/env bash
set -euo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$DIR/../../hooks/outbox-flush.sh"
# The hook logs fail-open events under $AW_STATE_DIR: this suite gets its own, never an inherited one.
AW_STATE_DIR="$(mktemp -d)" || exit 2; export AW_STATE_DIR

test_exits_2_when_this_teammates_own_item_is_queued() {
  local outbox; outbox="$(mktemp -d)"
  echo '{"ts":"2026-09-27T00:00:00Z","agentType":"builder-a","text":"still on task 2"}' > "$outbox/s1.jsonl"
  set +e
  AW_OUTBOX_DIR="$outbox" bash "$HOOK" <<< '{"session_id":"s1","teammate_name":"builder-a"}' > /dev/null 2>&1
  local rc=$?
  set -e
  [ "$rc" -eq 2 ] || { echo "FAIL: expected exit 2 for this teammate's own queued item, got $rc"; exit 1; }
  echo "PASS: test_exits_2_when_this_teammates_own_item_is_queued"
}

test_exits_0_when_only_another_teammates_item_is_queued() {
  local outbox; outbox="$(mktemp -d)"
  echo '{"ts":"2026-09-27T00:00:00Z","agentType":"builder-b","text":"still on task 5"}' > "$outbox/s1.jsonl"
  set +e
  AW_OUTBOX_DIR="$outbox" bash "$HOOK" <<< '{"session_id":"s1","teammate_name":"builder-a"}' > /dev/null 2>&1
  local rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: expected exit 0 when the only queued item belongs to a different teammate, got $rc"; exit 1; }
  echo "PASS: test_exits_0_when_only_another_teammates_item_is_queued"
}

test_exits_0_when_nothing_is_queued_rf2() {
  local outbox; outbox="$(mktemp -d)"
  set +e
  bash "$HOOK" <<< '{"session_id":"s1","teammate_name":"builder-a"}' > /dev/null 2>&1
  local rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: expected exit 0 with no outbox file (RF-2), got $rc"; exit 1; }
  echo "PASS: test_exits_0_when_nothing_is_queued_rf2"
}

test_aw_judge_child_guard_exits_0() {
  local outbox; outbox="$(mktemp -d)"
  echo '{"ts":"x","agentType":"builder-a","text":"x"}' > "$outbox/s1.jsonl"
  set +e
  AW_OUTBOX_DIR="$outbox" AW_JUDGE_CHILD=1 bash "$HOOK" <<< '{"session_id":"s1","teammate_name":"builder-a"}' > /dev/null 2>&1
  local rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: recursion guard must exit 0, got $rc"; exit 1; }
  echo "PASS: test_aw_judge_child_guard_exits_0"
}

test_a_null_agent_type_item_is_the_leads_and_does_not_block_a_teammate() {
  local outbox; outbox="$(mktemp -d)"
  echo '{"ts":"2026-09-27T00:00:00Z","agentType":null,"text":"lead progress"}' > "$outbox/s1.jsonl"
  set +e
  AW_OUTBOX_DIR="$outbox" bash "$HOOK" <<< '{"session_id":"s1","teammate_name":"builder-a"}' > /dev/null 2>&1
  local rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: a null-agentType item must not block a teammate, got $rc"; exit 1; }
  set +e
  AW_OUTBOX_DIR="$outbox" bash "$HOOK" <<< '{"session_id":"s1"}' > /dev/null 2>&1
  rc=$?
  set -e
  [ "$rc" -eq 2 ] || { echo "FAIL: the lead (no teammate_name) must still be told to flush, got $rc"; exit 1; }
  echo "PASS: test_a_null_agent_type_item_is_the_leads_and_does_not_block_a_teammate"
}

test_exits_2_when_this_teammates_own_item_is_queued
test_a_null_agent_type_item_is_the_leads_and_does_not_block_a_teammate
test_exits_0_when_only_another_teammates_item_is_queued
test_exits_0_when_nothing_is_queued_rf2
test_aw_judge_child_guard_exits_0
# Real hook input (Claude Code): a main session's Stop, and a teammate's TeammateIdle.
stop_input() { jq -nc --argjson active "$1" '{session_id:"s1", transcript_path:"/nonexistent/s1.jsonl", cwd:"/tmp", permission_mode:"default", hook_event_name:"Stop", stop_hook_active:$active, last_assistant_message:"done"}'; }
idle_input() { jq -nc --arg n "$1" '{session_id:"s1", transcript_path:"/nonexistent/s1.jsonl", cwd:"/tmp", permission_mode:"default", hook_event_name:"TeammateIdle", teammate_name:$n, team_name:"session-s1"}'; }
item() { jq -nc --arg a "$1" --arg to "$2" --arg t "$3" '{ts:"2026-12-24T04:00:00Z", agentType:(if $a == "" then null else $a end), to:$to, text:$t}'; }
flush() { # <outbox dir> <input>: sets RC and ERR
  local err; err="$(mktemp)"
  set +e
  AW_OUTBOX_DIR="$1" bash "$HOOK" <<< "$2" > /dev/null 2> "$err"
  RC=$?
  set -e
  ERR="$(cat "$err")"
}

test_the_leads_queued_message_holds_the_turn_once_and_names_the_recipient() {
  local outbox; outbox="$(mktemp -d)"
  item "" build-l4 "merge main first" > "$outbox/s1.jsonl"
  item build-l1 main "helper progress" >> "$outbox/s1.jsonl"
  flush "$outbox" "$(stop_input false)"
  [ "$RC" -eq 2 ] || { echo "FAIL: the lead's Stop must be held, got $RC"; exit 1; }
  case "$ERR" in *"to build-l4: merge main first"*) ;; *) echo "FAIL: stderr must name the recipient and the text, got: $ERR"; exit 1 ;; esac
  case "$ERR" in *"helper progress"*) echo "FAIL: a helper's text must not reach the lead's prompt: $ERR"; exit 1 ;; esac
  [ "$(wc -l < "$outbox/s1.jsonl" | tr -d ' ')" -eq 2 ] || { echo "FAIL: holding must not change the number of queued items"; exit 1; }
  flush "$outbox" "$(stop_input true)"
  [ "$RC" -eq 0 ] || { echo "FAIL: the same queue must hold the lead only once, got $RC"; exit 1; }
  flush "$outbox" "$(stop_input false)"
  [ "$RC" -eq 0 ] || { echo "FAIL: the same queue must not hold the next turn either, got $RC"; exit 1; }
  echo "PASS: test_the_leads_queued_message_holds_the_turn_once_and_names_the_recipient"
}

test_a_message_queued_during_the_held_round_holds_once_more() {
  local outbox; outbox="$(mktemp -d)"
  item "" build-l4 "first" > "$outbox/s1.jsonl"
  flush "$outbox" "$(stop_input false)"
  item "" build-l6 "second" >> "$outbox/s1.jsonl"
  flush "$outbox" "$(stop_input true)"
  [ "$RC" -eq 2 ] || { echo "FAIL: a new queued message must not wait for another turn, got $RC"; exit 1; }
  case "$ERR" in *"to build-l6: second"*) ;; *) echo "FAIL: expected the new item, got: $ERR"; exit 1 ;; esac
  case "$ERR" in *"first"*) echo "FAIL: an item is listed once only: $ERR"; exit 1 ;; esac
  echo "PASS: test_a_message_queued_during_the_held_round_holds_once_more"
}

test_an_idle_teammate_is_held_once_for_its_own_message() {
  local outbox; outbox="$(mktemp -d)"
  item build-l1 main "my progress" > "$outbox/s1.jsonl"
  item build-l4 main "other progress" >> "$outbox/s1.jsonl"
  flush "$outbox" "$(idle_input build-l1)"
  [ "$RC" -eq 2 ] || { echo "FAIL: expected exit 2, got $RC"; exit 1; }
  case "$ERR" in *"other progress"*) echo "FAIL: another helper's text listed: $ERR"; exit 1 ;; esac
  flush "$outbox" "$(idle_input build-l1)"
  [ "$RC" -eq 0 ] || { echo "FAIL: a teammate is held once for the same queue, got $RC"; exit 1; }
  echo "PASS: test_an_idle_teammate_is_held_once_for_its_own_message"
}

test_a_broken_line_does_not_hide_the_good_ones() {
  local outbox; outbox="$(mktemp -d)"
  { printf 'not json\n'; item "" build-l4 "merge main first"; } > "$outbox/s1.jsonl"
  flush "$outbox" "$(stop_input false)"
  [ "$RC" -eq 2 ] || { echo "FAIL: the good item must still hold the lead, got $RC"; exit 1; }
  case "$ERR" in *"to build-l4: merge main first"*) ;; *) echo "FAIL: expected the good item, got: $ERR"; exit 1 ;; esac
  [ "$(cat "$outbox/s1.jsonl.bad")" = "not json" ] || { echo "FAIL: the broken line must be set aside"; exit 1; }
  echo "PASS: test_a_broken_line_does_not_hide_the_good_ones"
}

test_a_broken_queue_or_missing_lock_lib_lets_the_lead_stop() {
  local outbox d err; outbox="$(mktemp -d)"
  printf 'not json\n' > "$outbox/s1.jsonl"
  flush "$outbox" "$(stop_input false)"
  [ "$RC" -eq 0 ] || { echo "FAIL: a malformed queue must not hold the lead, got $RC"; exit 1; }
  item "" build-l4 "x y z" > "$outbox/s1.jsonl"
  d="$(mktemp -d)"; mkdir -p "$d/hooks"; cp "$HOOK" "$d/hooks/outbox-flush.sh"
  set +e
  AW_OUTBOX_DIR="$outbox" bash "$d/hooks/outbox-flush.sh" <<< "$(stop_input false)" > /dev/null 2>&1; RC=$?
  set -e
  [ "$RC" -eq 0 ] || { echo "FAIL: without locks.sh the hold can't be recorded, so the hook must let go, got $RC"; exit 1; }
  echo "PASS: test_a_broken_queue_or_missing_lock_lib_lets_the_lead_stop"
}

test_the_leads_queued_message_holds_the_turn_once_and_names_the_recipient
test_a_broken_line_does_not_hide_the_good_ones
test_a_message_queued_during_the_held_round_holds_once_more
test_an_idle_teammate_is_held_once_for_its_own_message
test_a_broken_queue_or_missing_lock_lib_lets_the_lead_stop
echo "All outbox-flush tests passed."
