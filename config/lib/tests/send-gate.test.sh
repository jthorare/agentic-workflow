#!/usr/bin/env bash
set -euo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$DIR/../../hooks/send-gate.sh"
# The hook logs fail-open events under $AW_STATE_DIR (default ~/.agentic-workflow): this suite gets its own, never an inherited one.
AW_STATE_DIR="$(mktemp -d)" || exit 2; export AW_STATE_DIR

# Every fake judge reads all of stdin before it answers, like the real one. The hook runs under pipefail, so a stub that
# exits without reading lets the hook's `printf | judge` die of SIGPIPE (141) when the stub wins the race, which a loaded
# box makes common: a spurious fail-open allow where the test expects deny or a queued item.
setup_fake_judge() {
  local bin_dir decision reason; bin_dir="$(mktemp -d)"; decision="$1"; reason="${2:-model}"
  cat > "$bin_dir/judge" <<EOF
#!/usr/bin/env bash
cat > /dev/null
printf '%s' "\${AW_SESSION_ID:-}" > "$bin_dir/session-id"
echo '{"decision":"$decision","confidence":0.9,"model":"claude-cli","reason_code":"$reason","id":"fixed-id"}'
EOF
  chmod +x "$bin_dir/judge"
  echo "$bin_dir"
}

run_hook() {
  local input="$1" bin_dir="$2" outbox_dir="$3"
  PATH="$bin_dir:$PATH" AW_OUTBOX_DIR="$outbox_dir" bash "$HOOK" <<< "$input"
}

# An allow prints nothing (a printed allow would pass dontAsk), or JSON that doesn't deny.
allowed() { [ -z "$1" ] || printf '%s' "$1" | jq -e '(.hookSpecificOutput.permissionDecision // "allow") == "allow"' > /dev/null; }

test_send_is_allowed_unmodified() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"done: PR #100 merged"}}' "$bin_dir" "$outbox")"
  allowed "$out" || { echo "FAIL: expected allow, got $out"; exit 1; }
  [ "$(cat "$bin_dir/session-id")" = "s1" ] || { echo "FAIL: wake-gate must see AW_SESSION_ID=s1, got '$(cat "$bin_dir/session-id")'"; exit 1; }
  echo "PASS: test_send_is_allowed_unmodified"
}

test_drop_denies_with_no_ack_reason() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge drop)"; outbox="$(mktemp -d)"
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"ok"}}' "$bin_dir" "$outbox")"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null || { echo "FAIL: expected deny for drop, got $out"; exit 1; }
  echo "PASS: test_drop_denies_with_no_ack_reason"
}

test_batch_denies_and_queues_tagged_by_agent_type() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge batch)"; outbox="$(mktemp -d)"
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"still working on task 2"}}' "$bin_dir" "$outbox")"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null || { echo "FAIL: expected deny for batch, got $out"; exit 1; }
  [ -f "$outbox/s1.jsonl" ] || { echo "FAIL: expected an outbox file for session s1"; exit 1; }
  grep -q '"agentType":"builder-a"' "$outbox/s1.jsonl" || { echo "FAIL: queued item must be tagged by sender agent_type"; exit 1; }
  echo "PASS: test_batch_denies_and_queues_tagged_by_agent_type"
}

test_batch_from_main_session_queues_with_null_agent_type() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge batch)"; outbox="$(mktemp -d)"
  out="$(run_hook '{"session_id":"s1","tool_name":"SendMessage","tool_input":{"to":"main","message":"progress"}}' "$bin_dir" "$outbox")"
  grep -q '"agentType":null' "$outbox/s1.jsonl" || { echo "FAIL: expected a null agentType for a main-session sender"; exit 1; }
  echo "PASS: test_batch_from_main_session_queues_with_null_agent_type"
}

test_a_judge_failure_fails_open_to_allow_rf1() {
  local bin_dir out outbox; bin_dir="$(mktemp -d)"; outbox="$(mktemp -d)"
  cat > "$bin_dir/judge" <<'EOF'
#!/usr/bin/env bash
cat > /dev/null
exit 1
EOF
  chmod +x "$bin_dir/judge"
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"x"}}' "$bin_dir" "$outbox")"
  allowed "$out" || { echo "FAIL: expected fail-open allow when judge fails (RF-1), got $out"; exit 1; }
  echo "PASS: test_a_judge_failure_fails_open_to_allow_rf1"
}

test_send_with_a_pending_digest_rewrites_updated_input_and_clears_the_queue() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  # deviation from plan draft (2026-09-27, this build): the plan's literal
  # fixture timestamp "2026-09-27T00:00:00Z" is more than 2h before this
  # machine's real wall clock on the same date, so it fails the send-gate's
  # own expiry filter and this test spuriously fails. Use "now" instead so the
  # item is always fresh regardless of when this test runs.
  jq -nc --arg ts "$(date -u +%Y-%m-%dT%H:%M:%SZ)" '{ts:$ts, agentType:"builder-a", text:"still on task 2"}' > "$outbox/s1.jsonl"
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"done: task 3 too"}}' "$bin_dir" "$outbox")"
  echo "$out" | jq -e '.hookSpecificOutput.updatedInput.message | contains("still on task 2")' > /dev/null \
    || { echo "FAIL: expected the queued digest to ride along in updatedInput.message, got $out"; exit 1; }
  [ -s "$outbox/s1.jsonl" ] && { echo "FAIL: expected the outbox to be cleared after riding along"; exit 1; }
  echo "PASS: test_send_with_a_pending_digest_rewrites_updated_input_and_clears_the_queue"
}

test_the_rewrite_keeps_to_and_the_other_fields() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  jq -nc --arg ts "$(date -u +%Y-%m-%dT%H:%M:%SZ)" '{ts:$ts, agentType:"builder-a", to:"main", text:"queued one"}' > "$outbox/s1.jsonl"
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","summary":"s","message":"done"}}' "$bin_dir" "$outbox")"
  echo "$out" | jq -e '.hookSpecificOutput.updatedInput | .to == "main" and .summary == "s" and (.message | contains("queued one"))' > /dev/null \
    || { echo "FAIL: same recipient: expected updatedInput with to, summary and the merged message, got $out"; exit 1; }
  echo "PASS: test_the_rewrite_keeps_to_and_the_other_fields"
}

test_a_queued_item_for_another_recipient_is_not_merged_and_is_kept() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  jq -nc --arg ts "$(date -u +%Y-%m-%dT%H:%M:%SZ)" '{ts:$ts, agentType:"builder-a", to:"alice", text:"for alice"}' > "$outbox/s1.jsonl"
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"bob","message":"hello bob"}}' "$bin_dir" "$outbox")"
  allowed "$out" && printf '%s' "${out:-null}" | jq -e '.hookSpecificOutput.updatedInput == null' > /dev/null \
    || { echo "FAIL: different recipient: expected a plain allow with no rewrite, got $out"; exit 1; }
  jq -e 'select(.to == "alice" and .text == "for alice")' "$outbox/s1.jsonl" > /dev/null \
    || { echo "FAIL: the alice item must stay queued for alice"; exit 1; }
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"alice","message":"hello alice"}}' "$bin_dir" "$outbox")"
  echo "$out" | jq -e '.hookSpecificOutput.updatedInput | .to == "alice" and (.message | contains("for alice"))' > /dev/null \
    || { echo "FAIL: the next send to alice should carry the item, got $out"; exit 1; }
  [ -s "$outbox/s1.jsonl" ] && { echo "FAIL: the outbox should be empty after delivery"; exit 1; }
  echo "PASS: test_a_queued_item_for_another_recipient_is_not_merged_and_is_kept"
}

test_batch_records_the_recipient() {
  local bin_dir outbox; bin_dir="$(setup_fake_judge batch)"; outbox="$(mktemp -d)"
  run_hook '{"session_id":"s1","tool_name":"SendMessage","tool_input":{"to":"alice","message":"p"}}' "$bin_dir" "$outbox" > /dev/null
  jq -e 'select(.to == "alice")' "$outbox/s1.jsonl" > /dev/null || { echo "FAIL: the queued item must record its recipient"; exit 1; }
  echo "PASS: test_batch_records_the_recipient"
}

test_a_malformed_queue_fails_open_and_the_broken_line_is_set_aside() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  printf 'not json\n' > "$outbox/s1.jsonl"
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"done"}}' "$bin_dir" "$outbox")"
  allowed "$out" && printf '%s' "${out:-null}" | jq -e '.hookSpecificOutput.updatedInput == null' > /dev/null \
    || { echo "FAIL: malformed queue: expected the original send allowed unchanged, got $out"; exit 1; }
  [ "$(cat "$outbox/s1.jsonl.bad")" = "not json" ] || { echo "FAIL: the broken line must be set aside, not lost"; exit 1; }
  echo "PASS: test_a_malformed_queue_fails_open_and_the_broken_line_is_set_aside"
}

test_concurrent_batch_appends_dont_lose_an_item_rf4() {
  local bin_dir outbox; bin_dir="$(setup_fake_judge batch)"; outbox="$(mktemp -d)"
  run_hook '{"session_id":"s1","agent_type":"a","tool_name":"SendMessage","tool_input":{"to":"main","message":"first"}}' "$bin_dir" "$outbox" > /dev/null &
  run_hook '{"session_id":"s1","agent_type":"b","tool_name":"SendMessage","tool_input":{"to":"main","message":"second"}}' "$bin_dir" "$outbox" > /dev/null &
  wait
  local n; n="$(wc -l < "$outbox/s1.jsonl" | tr -d ' ')"
  [ "$n" -eq 2 ] || { echo "FAIL: expected 2 queued items after concurrent batches, got $n (RF-4)"; exit 1; }
  echo "PASS: test_concurrent_batch_appends_dont_lose_an_item_rf4"
}

test_aw_judge_child_guard() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  out="$(PATH="$bin_dir:$PATH" AW_OUTBOX_DIR="$outbox" AW_JUDGE_CHILD=1 bash "$HOOK" <<< '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"x"}}')"
  allowed "$out" || { echo "FAIL: guard must still produce an explicit allow, got $out"; exit 1; }
  echo "PASS: test_aw_judge_child_guard"
}

test_control_messages_bypass_the_classifier_entirely_f6() {
  local bin_dir out outbox; bin_dir="$(mktemp -d)"; outbox="$(mktemp -d)"
  cat > "$bin_dir/judge" <<'EOF'
#!/usr/bin/env bash
cat > /dev/null
echo "FAIL: judge must never be called for a control message" >&2
exit 1
EOF
  chmod +x "$bin_dir/judge"
  out="$(PATH="$bin_dir:$PATH" AW_OUTBOX_DIR="$outbox" bash "$HOOK" <<< '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","type":"shutdown_request","message":{"type":"shutdown_request","reason":"context full"}}}')"
  allowed "$out" || { echo "FAIL: expected an unconditional allow for a shutdown_request, got $out"; exit 1; }
  echo "PASS: test_control_messages_bypass_the_classifier_entirely_f6"
}

test_an_old_queued_item_is_never_expired() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  jq -nc '{ts:"2026-01-01T00:00:00Z", agentType:"builder-a", text:"ancient progress"}' > "$outbox/s1.jsonl"
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"done"}}' "$bin_dir" "$outbox")"
  echo "$out" | jq -e '.hookSpecificOutput.updatedInput.message | contains("ancient progress")' > /dev/null \
    || { echo "FAIL: a queued item older than 2 h must still ride along, got $out"; exit 1; }
  [ ! -e "$outbox/expired.jsonl" ] || { echo "FAIL: nothing expires any more"; exit 1; }
  echo "PASS: test_an_old_queued_item_is_never_expired"
}

test_a_lane_message_to_meta_or_the_lead_skips_wake_gating() {
  local bin_dir out outbox to; bin_dir="$(setup_fake_judge drop)"; outbox="$(mktemp -d)"
  for to in main team-lead meta; do
    out="$(AW_META_LANE=lane-a run_hook "{\"session_id\":\"s1\",\"agent_type\":\"builder-a\",\"tool_name\":\"SendMessage\",\"tool_input\":{\"to\":\"$to\",\"message\":\"ok\"}}" "$bin_dir" "$outbox")"
    allowed "$out" \
      || { echo "FAIL: a lane's message to $to must skip the wake gate (judge says drop), got $out"; exit 1; }
  done
  out="$(AW_META_LANE=lane-a run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"lane-b","message":"ok"}}' "$bin_dir" "$outbox")"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null \
    || { echo "FAIL: a lane's message to another lane is still gated, got $out"; exit 1; }
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"meta","message":"ok"}}' "$bin_dir" "$outbox")"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null \
    || { echo "FAIL: an ordinary session is still gated, got $out"; exit 1; }
  echo "PASS: test_a_lane_message_to_meta_or_the_lead_skips_wake_gating"
}

test_send_is_allowed_unmodified
test_drop_denies_with_no_ack_reason
test_batch_denies_and_queues_tagged_by_agent_type
test_batch_from_main_session_queues_with_null_agent_type
test_a_judge_failure_fails_open_to_allow_rf1
test_send_with_a_pending_digest_rewrites_updated_input_and_clears_the_queue
test_the_rewrite_keeps_to_and_the_other_fields
test_a_queued_item_for_another_recipient_is_not_merged_and_is_kept
test_batch_records_the_recipient
test_a_malformed_queue_fails_open_and_the_broken_line_is_set_aside
test_concurrent_batch_appends_dont_lose_an_item_rf4
test_aw_judge_child_guard
test_control_messages_bypass_the_classifier_entirely_f6
test_an_old_queued_item_is_never_expired
test_a_lane_message_to_meta_or_the_lead_skips_wake_gating
# A throwaway git checkout with a screenshot in it (the hooks only attach images under the checkout they run in).
make_checkout_with_png() {
  local d; d="$(mktemp -d)"; git -C "$d" init -q; printf '\211PNG\r\n\032\n' > "$d/shot.png"; echo "$d"
}

# --- judge images (spec 5.2): an existing screenshot named in the message goes to wake-gate as `images` ---
setup_recording_wake_judge() {
  local bin_dir; bin_dir="$(mktemp -d)"
  cat > "$bin_dir/judge" <<EOF
#!/usr/bin/env bash
cat > "$bin_dir/wake-input.json"
echo '{"decision":"send","confidence":0.9,"model":"claude-cli","reason_code":"model","id":"fixed-id"}'
EOF
  chmod +x "$bin_dir/judge"
  echo "$bin_dir"
}

test_a_screenshot_named_in_the_message_is_sent_to_wake_gate_as_an_image() {
  local bin_dir repo outbox input
  bin_dir="$(setup_recording_wake_judge)"; repo="$(make_checkout_with_png)"; outbox="$(mktemp -d)"
  input="$(jq -nc --arg m "see $repo/shot.png" '{session_id:"s1",agent_type:"builder-a",tool_name:"SendMessage",tool_input:{to:"main",message:$m}}')"
  ( cd "$repo" && PATH="$bin_dir:$PATH" AW_OUTBOX_DIR="$outbox" bash "$HOOK" <<< "$input" > /dev/null )
  jq -e --arg p "$repo/shot.png" '.images == [$p] and .imagesBestEffort == true' "$bin_dir/wake-input.json" > /dev/null \
    || { echo "FAIL: expected wake-gate to be sent images [$repo/shot.png] with imagesBestEffort, got $(cat "$bin_dir/wake-input.json")"; exit 1; }
  echo "PASS: test_a_screenshot_named_in_the_message_is_sent_to_wake_gate_as_an_image"
}

# Green today and must stay so: a message that names no image is today's input, byte for byte.
test_a_message_naming_no_image_keeps_the_wake_gate_input_byte_identical() {
  local bin_dir outbox
  bin_dir="$(setup_recording_wake_judge)"; outbox="$(mktemp -d)"
  PATH="$bin_dir:$PATH" AW_OUTBOX_DIR="$outbox" bash "$HOOK" <<< '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"done: PR #100 merged"}}' > /dev/null
  [ "$(cat "$bin_dir/wake-input.json")" = '{"text":"done: PR #100 merged","senderKind":"subagent"}' ] \
    || { echo "FAIL: a call without images must be today's input, got $(cat "$bin_dir/wake-input.json")"; exit 1; }
  echo "PASS: test_a_message_naming_no_image_keeps_the_wake_gate_input_byte_identical"
}

test_a_message_naming_no_image_keeps_the_wake_gate_input_byte_identical
test_a_screenshot_named_in_the_message_is_sent_to_wake_gate_as_an_image
# #4308: a message over 128 KiB must still be judged, queued and merged. As one jq argv string it failed exec (Linux caps
# one argument at 128 KiB): the wake-gate input was empty and the send went through unjudged.
big_message_input() { # <file>: a SendMessage payload whose message is 200 KB, built without putting it on argv
  jq -nc --rawfile m <(head -c 204800 /dev/zero | tr '\0' x) '{session_id:"s1",agent_type:"builder-a",tool_name:"SendMessage",tool_input:{to:"main",message:$m}}' > "$1"
}

test_a_200kb_message_still_reaches_wake_gate() {
  local bin_dir outbox in; bin_dir="$(setup_recording_wake_judge)"; outbox="$(mktemp -d)"; in="$(mktemp)"
  big_message_input "$in"
  PATH="$bin_dir:$PATH" AW_OUTBOX_DIR="$outbox" bash "$HOOK" < "$in" > /dev/null
  [ "$(jq -r '.text | length' "$bin_dir/wake-input.json" 2>/dev/null)" = "204800" ] \
    || { echo "FAIL: wake-gate must get the whole 200 KB message, got $(head -c 200 "$bin_dir/wake-input.json" 2>/dev/null)"; exit 1; }
  echo "PASS: test_a_200kb_message_still_reaches_wake_gate"
}

test_a_200kb_batched_message_is_queued_whole() {
  local bin_dir out outbox in; bin_dir="$(setup_fake_judge batch)"; outbox="$(mktemp -d)"; in="$(mktemp)"
  big_message_input "$in"
  out="$(PATH="$bin_dir:$PATH" AW_OUTBOX_DIR="$outbox" bash "$HOOK" < "$in")"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null || { echo "FAIL: expected deny for batch, got $(printf '%s' "$out" | head -c 200)"; exit 1; }
  [ "$(jq -r '.text | length' "$outbox/s1.jsonl" 2>/dev/null)" = "204800" ] || { echo "FAIL: the queued item must hold the whole 200 KB message"; exit 1; }
  echo "PASS: test_a_200kb_batched_message_is_queued_whole"
}

test_a_200kb_send_with_a_pending_digest_is_still_rewritten() {
  local bin_dir out outbox in; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"; in="$(mktemp)"
  jq -nc --arg ts "$(date -u +%Y-%m-%dT%H:%M:%SZ)" '{ts:$ts, agentType:"builder-a", to:"main", text:"queued one"}' > "$outbox/s1.jsonl"
  big_message_input "$in"
  out="$(PATH="$bin_dir:$PATH" AW_OUTBOX_DIR="$outbox" bash "$HOOK" < "$in")"
  echo "$out" | jq -e '.hookSpecificOutput.updatedInput | .to == "main" and (.message | length > 204800) and (.message | endswith("queued one"))' > /dev/null \
    || { echo "FAIL: expected updatedInput with the 200 KB message and the digest, got $(printf '%s' "$out" | head -c 200)"; exit 1; }
  echo "PASS: test_a_200kb_send_with_a_pending_digest_is_still_rewritten"
}

# Burst debounce (packet judge-gate-calibration PR 2).
SEND_A='{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"progress A"}}'
SEND_B='{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"progress B"}}'
SEND_OTHER='{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"lead2","message":"progress C"}}'

test_a_second_model_send_within_the_window_is_queued() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  out="$(run_hook "$SEND_A" "$bin_dir" "$outbox")"
  allowed "$out" || { echo "FAIL: first send must be allowed, got $out"; exit 1; }
  out="$(run_hook "$SEND_B" "$bin_dir" "$outbox")"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null || { echo "FAIL: second send inside 90s must be queued, got $out"; exit 1; }
  grep -q 'progress B' "$outbox/s1.jsonl" || { echo "FAIL: the debounced message must be in the outbox"; exit 1; }
  echo "PASS: test_a_second_model_send_within_the_window_is_queued"
}

test_the_debounce_is_per_recipient() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  run_hook "$SEND_A" "$bin_dir" "$outbox" > /dev/null
  out="$(run_hook "$SEND_OTHER" "$bin_dir" "$outbox")"
  allowed "$out" || { echo "FAIL: a send to another recipient must not be debounced, got $out"; exit 1; }
  echo "PASS: test_the_debounce_is_per_recipient"
}

test_a_pre_rule_send_bypasses_the_debounce_and_flushes_the_queue() {
  local bin_dir urgent_dir out outbox; bin_dir="$(setup_fake_judge send)"; urgent_dir="$(setup_fake_judge send pre-rule)"; outbox="$(mktemp -d)"
  run_hook "$SEND_A" "$bin_dir" "$outbox" > /dev/null
  run_hook "$SEND_B" "$bin_dir" "$outbox" > /dev/null
  out="$(run_hook '{"session_id":"s1","agent_type":"builder-a","tool_name":"SendMessage","tool_input":{"to":"main","message":"Blocked on credentials"}}' "$urgent_dir" "$outbox")"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "allow" and (.hookSpecificOutput.updatedInput.message | contains("[queued progress, now attached] from builder-a:") and contains("progress B"))' > /dev/null \
    || { echo "FAIL: an urgent pre-rule send must go through with the queued progress attached, got $out"; exit 1; }
  echo "PASS: test_a_pre_rule_send_bypasses_the_debounce_and_flushes_the_queue"
}

test_the_debounce_expires_after_the_window() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  printf '{"builder-a/>main":%s}' "$(( $(date +%s) - 100 ))" > "$outbox/s1.debounce.json"
  out="$(run_hook "$SEND_B" "$bin_dir" "$outbox")"
  allowed "$out" || { echo "FAIL: a send 100s after the last one must be allowed, got $out"; exit 1; }
  echo "PASS: test_the_debounce_expires_after_the_window"
}

test_debounce_zero_turns_it_off() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  AW_SEND_GATE_DEBOUNCE_SEC=0 run_hook "$SEND_A" "$bin_dir" "$outbox" > /dev/null
  out="$(AW_SEND_GATE_DEBOUNCE_SEC=0 run_hook "$SEND_B" "$bin_dir" "$outbox")"
  allowed "$out" || { echo "FAIL: AW_SEND_GATE_DEBOUNCE_SEC=0 must allow back-to-back sends, got $out"; exit 1; }
  echo "PASS: test_debounce_zero_turns_it_off"
}

test_an_unreadable_debounce_file_fails_open() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  echo 'not json' > "$outbox/s1.debounce.json"
  out="$(run_hook "$SEND_A" "$bin_dir" "$outbox")"
  allowed "$out" || { echo "FAIL: a broken debounce file must not block a send, got $out"; exit 1; }
  echo "PASS: test_an_unreadable_debounce_file_fails_open"
}

test_a_second_model_send_within_the_window_is_queued
test_the_debounce_is_per_recipient
test_a_pre_rule_send_bypasses_the_debounce_and_flushes_the_queue
test_the_debounce_expires_after_the_window
test_debounce_zero_turns_it_off
test_an_unreadable_debounce_file_fails_open

test_a_200kb_message_still_reaches_wake_gate
test_a_200kb_batched_message_is_queued_whole
test_a_200kb_send_with_a_pending_digest_is_still_rewritten
# --- #6139: what is queued gets out, under its own sender's name ---
# Real PreToolUse input. <agent_type> <agent_id> <to> <message>; an empty agent_type is the main session.
send_input() {
  jq -nc --arg a "$1" --arg id "$2" --arg to "$3" --arg m "$4" '{session_id:"s1", transcript_path:"/nonexistent/s1.jsonl", cwd:"/tmp", permission_mode:"default",
    hook_event_name:"PreToolUse", tool_name:"SendMessage", tool_use_id:"toolu_1", tool_input:{to:$to, summary:"s", message:$m}}
    + (if $a == "" then {} else {agent_type:$a} end) + (if $id == "" then {} else {agent_id:$id} end)'
}
queued() { jq -nc --arg a "$1" --arg id "$2" --arg to "$3" --arg t "$4" '{ts:"2026-12-24T04:00:00Z", agentType:(if $a == "" then null else $a end), to:$to, text:$t} + (if $id == "" then {} else {agentId:$id} end)'; }
# A judge that says batch and counts its calls.
setup_counting_judge() {
  local bin_dir; bin_dir="$(mktemp -d)"
  cat > "$bin_dir/judge" <<EOF
#!/usr/bin/env bash
cat > /dev/null
echo x >> "$bin_dir/calls"
echo '{"decision":"batch","confidence":0.9,"model":"claude-cli","reason_code":"model","id":"fixed-id"}'
EOF
  chmod +x "$bin_dir/judge"
  : > "$bin_dir/calls"
  echo "$bin_dir"
}
calls() { wc -l < "$1/calls" | tr -d ' '; }
decision() { jq -r '.hookSpecificOutput.permissionDecision // "allow"' <<< "${1:-null}"; }
sent_text() { jq -r '.hookSpecificOutput.updatedInput.message // empty' <<< "$1"; }

test_one_helpers_text_never_travels_under_another_name() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send pre-rule)"; outbox="$(mktemp -d)"
  { queued build-l1 "" main "from l1"; queued build-l4 "" main "from l4"; queued "" "" main "from the lead"; } > "$outbox/s1.jsonl"
  out="$(run_hook "$(send_input build-l1 a1 main "l1 reports")" "$bin_dir" "$outbox")"
  case "$(sent_text "$out")" in *"from build-l1"*"from l1"*) ;; *) echo "FAIL: the attached text must name build-l1, got $out"; exit 1 ;; esac
  case "$(sent_text "$out")" in *"from l4"* | *"from the lead"*) echo "FAIL: another sender's text attached: $out"; exit 1 ;; esac
  [ "$(jq -s length "$outbox/s1.jsonl")" -eq 2 ] || { echo "FAIL: the two other items must stay queued"; exit 1; }
  out="$(run_hook "$(send_input "" "" main "lead speaks")" "$bin_dir" "$outbox")"
  case "$(sent_text "$out")" in *"from the main session"*"from the lead"*) ;; *) echo "FAIL: the lead's item must be named, got $out"; exit 1 ;; esac
  case "$(sent_text "$out")" in *"from l4"*) echo "FAIL: a helper's text in the lead's message: $out"; exit 1 ;; esac
  echo "PASS: test_one_helpers_text_never_travels_under_another_name"
}

test_two_unnamed_helpers_of_one_type_do_not_share_a_queue() {
  local bin_dir out outbox; bin_dir="$(setup_counting_judge)"; outbox="$(mktemp -d)"
  run_hook "$(send_input general-purpose a1 main "a1 still reading files")" "$bin_dir" "$outbox" > /dev/null
  jq -e '.agentId == "a1"' "$outbox/s1.jsonl" > /dev/null || { echo "FAIL: the item must record the unnamed helper's id"; exit 1; }
  bin_dir="$(setup_fake_judge send pre-rule)"
  out="$(run_hook "$(send_input general-purpose a2 main "a2 reports")" "$bin_dir" "$outbox")"
  [ -z "$(sent_text "$out")" ] || { echo "FAIL: a2 must not carry a1's text, got $out"; exit 1; }
  echo "PASS: test_two_unnamed_helpers_of_one_type_do_not_share_a_queue"
}

test_the_same_message_again_goes_out_and_is_not_judged_again() {
  local bin_dir out outbox in; bin_dir="$(setup_counting_judge)"; outbox="$(mktemp -d)"
  in="$(send_input "" "" build-l4 "waiting on the build now")"
  out="$(run_hook "$in" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = deny ] || { echo "FAIL: first try is queued, got $out"; exit 1; }
  out="$(run_hook "$in" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = allow ] || { echo "FAIL: the second try must go out, got $out"; exit 1; }
  [ "$(calls "$bin_dir")" -eq 1 ] || { echo "FAIL: the same message must not be judged twice, judge calls: $(calls "$bin_dir")"; exit 1; }
  [ -z "$(sent_text "$out")" ] || { echo "FAIL: the message must not carry itself twice, got $out"; exit 1; }
  [ -s "$outbox/s1.jsonl" ] && { echo "FAIL: the queue must be empty"; exit 1; }
  echo "PASS: test_the_same_message_again_goes_out_and_is_not_judged_again"
}

test_after_a_hold_the_next_send_goes_out_with_the_queued_text() {
  local bin_dir out outbox; bin_dir="$(setup_counting_judge)"; outbox="$(mktemp -d)"
  queued build-l1 "" main "half the tests are written" | jq -c '.held = true' > "$outbox/s1.jsonl"
  out="$(run_hook "$(send_input build-l1 a1 main "here it is")" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = allow ] || { echo "FAIL: a held sender's next send must go out, got $out"; exit 1; }
  case "$(sent_text "$out")" in *"half the tests are written"*) ;; *) echo "FAIL: the held text must be attached, got $out"; exit 1 ;; esac
  [ "$(calls "$bin_dir")" -eq 0 ] || { echo "FAIL: no judge call for a held queue"; exit 1; }
  [ -s "$outbox/s1.jsonl" ] && { echo "FAIL: the queue must be empty"; exit 1; }
  out="$(run_hook "$(send_input build-l4 a4 main "unrelated progress of l4")" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = deny ] || { echo "FAIL: another helper is still gated, got $out"; exit 1; }
  echo "PASS: test_after_a_hold_the_next_send_goes_out_with_the_queued_text"
}

test_a_message_that_asks_for_something_is_never_queued() {
  local bin_dir out outbox m
  for m in "ACTION: rebase on main before you push" "Review of the head: verdict is changes requested" "one blocking finding in the parser" \
           "Should I take the next card as well" "Do not merge that pull request yet" "That is pushed. Stop the second build"; do
    case "$m" in "Should I"*) m="$m?" ;; esac
    bin_dir="$(setup_counting_judge)"; outbox="$(mktemp -d)"
    out="$(run_hook "$(send_input "" "" build-l4 "$m")" "$bin_dir" "$outbox")"
    [ "$(decision "$out")" = allow ] || { echo "FAIL: '$m' must go out, got $out"; exit 1; }
    out="$(run_hook "$(send_input "" "" build-l4 "$m (again, inside the debounce window)")" "$bin_dir" "$outbox")"
    [ "$(decision "$out")" = allow ] || { echo "FAIL: '$m' must not be debounced, got $out"; exit 1; }
    [ "$(calls "$bin_dir")" -eq 0 ] || { echo "FAIL: '$m' needs no judge"; exit 1; }
  done
  bin_dir="$(setup_counting_judge)"; outbox="$(mktemp -d)"
  out="$(run_hook "$(send_input "" "" build-l4 "reading the files at https://example.test/a?b=1 now")" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = deny ] || { echo "FAIL: plain progress with a query string is still judged, got $out"; exit 1; }
  echo "PASS: test_a_message_that_asks_for_something_is_never_queued"
}

test_another_senders_send_does_not_start_my_debounce() {
  local bin_dir out outbox; bin_dir="$(setup_fake_judge send)"; outbox="$(mktemp -d)"
  run_hook "$(send_input build-l1 a1 review-6128 "the diff is ready to read")" "$bin_dir" "$outbox" > /dev/null
  out="$(run_hook "$(send_input "" "" review-6128 "main is red until this merges")" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = allow ] || { echo "FAIL: another sender's send must not delay the lead's, got $out"; exit 1; }
  run_hook "$(send_input general-purpose a1 review-6128 "the first unnamed one is done")" "$bin_dir" "$outbox" > /dev/null
  out="$(run_hook "$(send_input general-purpose a2 review-6128 "the second unnamed one is done")" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = allow ] || { echo "FAIL: unnamed helpers must not share a debounce, got $out"; exit 1; }
  out="$(run_hook "$(send_input build-l1 a1 review-6128 "a second note from the same sender")" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = deny ] || { echo "FAIL: the same sender to the same receiver is still debounced, got $out"; exit 1; }
  echo "PASS: test_another_senders_send_does_not_start_my_debounce"
}

test_a_queue_that_cannot_be_written_lets_the_message_through() {
  local bin_dir out outbox; bin_dir="$(setup_counting_judge)"; outbox="$(mktemp -d)"
  if [ "$(id -u)" = 0 ]; then echo "SKIP: test_a_queue_that_cannot_be_written_lets_the_message_through (root writes anywhere)"; return 0; fi
  : > "$outbox/s1.jsonl"; chmod 444 "$outbox/s1.jsonl"
  out="$(run_hook "$(send_input "" "" build-l4 "reading the files of the parser")" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = allow ] || { echo "FAIL: nothing was queued, so the message must go out, got $out"; exit 1; }
  jq -e 'select(.cause == "outbox-unwritable")' "$AW_STATE_DIR/logs/failopen.log" > /dev/null || { echo "FAIL: the failed write must be logged"; exit 1; }
  echo "PASS: test_a_queue_that_cannot_be_written_lets_the_message_through"
}

test_a_broken_queue_line_does_not_block_the_resend() {
  local bin_dir out outbox in; bin_dir="$(setup_counting_judge)"; outbox="$(mktemp -d)"
  { queued build-l1 "" main "kept progress of l1"; printf '{"ts":"2026-12-24T04:00:00Z","agentTy\n'; } > "$outbox/s1.jsonl"
  in="$(send_input "" "" build-l4 "waiting on the build now")"
  out="$(run_hook "$in" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = deny ] || { echo "FAIL: first try is queued, got $out"; exit 1; }
  out="$(run_hook "$in" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = allow ] || { echo "FAIL: the resend must go out past a broken line, got $out"; exit 1; }
  jq -e 'select(.text == "kept progress of l1")' "$outbox/s1.jsonl" > /dev/null || { echo "FAIL: the good line must stay queued"; exit 1; }
  grep -q agentTy "$outbox/s1.jsonl.bad" || { echo "FAIL: the broken line must be set aside"; exit 1; }
  echo "PASS: test_a_broken_queue_line_does_not_block_the_resend"
}

test_a_blocked_review_at_a_head_is_never_queued() {
  local bin_dir out outbox word
  for word in blocked BLOCKED; do
    bin_dir="$(setup_counting_judge)"; outbox="$(mktemp -d)"
    out="$(run_hook "$(send_input review-6121 a1 main "PR 6164 review: $word at c14251524a364f5a6f599735ccfb5d8e925cc25c")" "$bin_dir" "$outbox")"
    [ "$(decision "$out")" = allow ] || { echo "FAIL: a '$word' result must go out, got $out"; exit 1; }
    [ "$(calls "$bin_dir")" -eq 0 ] || { echo "FAIL: a review result needs no judge"; exit 1; }
  done
  echo "PASS: test_a_blocked_review_at_a_head_is_never_queued"
}

test_a_review_ok_at_a_head_is_never_queued() {
  local bin_dir out outbox; bin_dir="$(setup_counting_judge)"; outbox="$(mktemp -d)"
  out="$(run_hook "$(send_input review-6121 a1 main "PR 6142 review: OK at f9dbb383e283c117a2971fb6bbae0be30ca12e15")" "$bin_dir" "$outbox")"
  [ "$(decision "$out")" = allow ] || { echo "FAIL: a review result must go out, got $out"; exit 1; }
  [ "$(calls "$bin_dir")" -eq 0 ] || { echo "FAIL: a review result needs no judge"; exit 1; }
  echo "PASS: test_a_review_ok_at_a_head_is_never_queued"
}

test_the_queued_answer_tells_each_sender_the_truth() {
  local bin_dir outbox names r
  bin_dir="$(setup_counting_judge)"; outbox="$(mktemp -d)"; names="$(mktemp)"
  echo '{"name":"build-l1"}' > "$names"
  reason() { AW_TEAMMATE_NAMES_FILE="$names" run_hook "$(send_input "$1" "$2" "$3" "$4")" "$bin_dir" "$outbox" | jq -r '.hookSpecificOutput.permissionDecisionReason'; }
  r="$(reason "" "" build-l4 "the lead is reading files")"
  case "$r" in *"send the same message again"*"when your turn ends"*) ;; *) echo "FAIL: lead: $r"; exit 1 ;; esac
  r="$(reason build-l1 a1 main "the helper is reading files")"
  case "$r" in *"send the same message again"*"before you go idle"*) ;; *) echo "FAIL: teammate: $r"; exit 1 ;; esac
  r="$(reason general-purpose a2 main "an unnamed helper reads files")"
  case "$r" in *"before you go idle"* | *"turn ends"*) echo "FAIL: nothing flushes an unnamed helper: $r"; exit 1 ;; esac
  case "$r" in *"send the same message again"*) ;; *) echo "FAIL: unnamed helper: $r"; exit 1 ;; esac
  echo "PASS: test_the_queued_answer_tells_each_sender_the_truth"
}

test_one_helpers_text_never_travels_under_another_name
test_another_senders_send_does_not_start_my_debounce
test_two_unnamed_helpers_of_one_type_do_not_share_a_queue
test_the_same_message_again_goes_out_and_is_not_judged_again
test_after_a_hold_the_next_send_goes_out_with_the_queued_text
test_a_message_that_asks_for_something_is_never_queued
test_the_queued_answer_tells_each_sender_the_truth
test_a_queue_that_cannot_be_written_lets_the_message_through
test_a_broken_queue_line_does_not_block_the_resend
test_a_review_ok_at_a_head_is_never_queued
test_a_blocked_review_at_a_head_is_never_queued
echo "All send-gate tests passed."
