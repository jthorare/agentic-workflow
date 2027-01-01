#!/usr/bin/env bash
set -euo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT
. "$(dirname "${BASH_SOURCE[0]}")/../../../scripts/lib/test-grep.sh"
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$DIR/../../hooks/done-gate.sh"
# The hook logs fail-open events under $AW_STATE_DIR (default ~/.agentic-workflow): this suite gets its own, never an inherited one.
AW_STATE_DIR="$(mktemp -d)" || exit 2; export AW_STATE_DIR
# A case that brings no judge of its own gets this one, which answers as a missing command does (127). The box's installed
# judge must never run here: it makes real model calls through claude and codex.
NO_JUDGE="$(mktemp -d)" || exit 2
printf '#!/bin/sh\nexit 127\n' > "$NO_JUDGE/judge"; chmod +x "$NO_JUDGE/judge"
export PATH="$NO_JUDGE:$PATH"

write_transcript_with_assistant_text() {
  local file="$1" text="$2"
  jq -nc --arg t "$text" '{type:"assistant", message:{content:[{type:"text", text:$t}]}}' > "$file"
}

write_transcript_with_string_content() {
  local file="$1" text="$2"
  jq -nc --arg t "$text" '{type:"assistant", message:{content: $t}}' > "$file"
}

setup_fake_judge() {
  local bin_dir brief_json; bin_dir="$(mktemp -d)"; brief_json="${1:-}"
  cat > "$bin_dir/judge" <<EOF
#!/usr/bin/env bash
if [ "\$1" = "ask-check" ]; then cat >/dev/null; exit 0; fi  # drain stdin like the real judge: else the hook's printf can die of SIGPIPE (141)
if [ "\$1" = "brief" ] && [ "\$2" = "get" ]; then
  if [ -n '$brief_json' ]; then
    printf '%s' '$brief_json'
    exit 0
  fi
  exit 1
fi
EOF
  chmod +x "$bin_dir/judge"
  echo "$bin_dir"
}

# RF-3, checked first, literally: stop_hook_active means exit 0 always,
# before even reading the transcript.
test_stop_hook_active_always_exits_0_rf3() {
  local out rc
  set +e
  out="$(bash "$HOOK" <<< '{"stop_hook_active": true, "transcript_path": "/nonexistent-should-never-be-read"}')"
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: RF-3 expected exit 0 for stop_hook_active, got $rc"; exit 1; }
  echo "PASS: test_stop_hook_active_always_exits_0_rf3"
}

test_not_a_done_claim_exits_0() {
  local transcript rc
  transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "still working on the next step"
  set +e
  bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')"
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: expected exit 0 for a non-done claim, got $rc"; exit 1; }
  echo "PASS: test_not_a_done_claim_exits_0"
}

test_no_brief_found_falls_back_to_any_evidence_check_rf2() {
  local bin_dir transcript rc
  bin_dir="$(setup_fake_judge)"
  transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "Done — ran npm test and everything passed."
  set +e
  PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')"
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: expected exit 0 (evidence present, no brief - RF-2), got $rc"; exit 1; }
  echo "PASS: test_no_brief_found_falls_back_to_any_evidence_check_rf2"
}

test_done_claim_with_no_evidence_at_all_exits_2() {
  local bin_dir transcript rc
  bin_dir="$(setup_fake_judge)"
  transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "Done, all good."
  set +e
  PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')"
  rc=$?
  set -e
  [ "$rc" -eq 2 ] || { echo "FAIL: expected exit 2 for a done claim with zero evidence, got $rc"; exit 1; }
  echo "PASS: test_done_claim_with_no_evidence_at_all_exits_2"
}

test_done_claim_with_matching_brief_and_evidence_exits_0() {
  local bin_dir transcript rc
  bin_dir="$(setup_fake_judge '{"acceptanceCriteria":"tests pass"}')"
  transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "Done — tests pass, ran npm test."
  set +e
  PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')"
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: expected exit 0 for a claim matching the brief's acceptance criteria, got $rc"; exit 1; }
  echo "PASS: test_done_claim_with_matching_brief_and_evidence_exits_0"
}

test_a_paraphrased_claim_with_evidence_passes_whatever_the_brief_says() {
  local bin_dir transcript rc
  bin_dir="$(setup_fake_judge '{"acceptanceCriteria":"the migration runs cleanly on staging"}')"
  transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "Done, ran npm test."
  set +e
  PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')"
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: JG-05: a claim need not repeat the brief's criteria, got $rc"; exit 1; }
  echo "PASS: test_a_paraphrased_claim_with_evidence_passes_whatever_the_brief_says"
}

test_dotnet_cargo_and_go_runs_count_as_evidence() {
  local c
  for c in 'Done: dotnet test passed, 12 tests.' 'Done. cargo test is green.' 'Done: go test ./... ok.' 'Done: Passed! - Failed: 0, Passed: 40.'; do
    [ "$(claim_rc "$c")" -eq 0 ] || { echo "FAIL: JG-04: '$c' should count as evidence"; exit 1; }
  done
  echo "PASS: test_dotnet_cargo_and_go_runs_count_as_evidence"
}

test_string_shaped_message_content_is_read_too() {
  local bin_dir transcript rc
  bin_dir="$(setup_fake_judge)"
  transcript="$(mktemp)"
  write_transcript_with_string_content "$transcript" "Done, all good."
  set +e
  PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')"
  rc=$?
  set -e
  [ "$rc" -eq 2 ] || { echo "FAIL: expected exit 2 — string-shaped message.content must be gated too, got $rc"; exit 1; }
  echo "PASS: test_string_shaped_message_content_is_read_too"
}

test_done_claim_survives_over_1mb_of_trailing_hook_attachments() {
  # 2026-09-27 real-session finding: a headless claude -p session's Stop
  # event can carry well over 1MB of trailing hook-attachment JSON
  # (deferred-tool listings, full skill text, etc.) appended AFTER the last
  # assistant line — the old fixed 64KB tail window missed the assistant
  # line entirely, so the hook silently allowed a bare "Done." through with
  # no evidence, unevaluated. Reproduce with >1MB of padding.
  local transcript rc
  transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "Done."
  head -c 1200000 /dev/zero | tr '\0' 'x' | jq -Rsc '{type:"attachment", attachment:{type:"padding", content:.}}' >> "$transcript"
  set +e
  bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')"
  rc=$?
  set -e
  [ "$rc" -eq 2 ] || { echo "FAIL: expected exit 2 (no evidence) past >1MB of trailing padding, got $rc"; exit 1; }
  echo "PASS: test_done_claim_survives_over_1mb_of_trailing_hook_attachments"
}

claim_rc() {
  # Runs the hook on one assistant message with a fake judge (no brief), prints the exit code.
  local text="$1" bin transcript rc
  bin="$(setup_fake_judge)"; transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "$text"
  set +e
  PATH="$bin:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" > /dev/null 2>&1
  rc=$?
  set -e
  echo "$rc"
}

test_question_with_claim_word_is_not_a_claim() {
  [ "$(claim_rc 'Should I mark it ready for review now?')" -eq 0 ] || { echo "FAIL: question treated as claim"; exit 1; }
  echo "PASS: test_question_with_claim_word_is_not_a_claim"
}

test_negated_claim_is_not_a_claim() {
  [ "$(claim_rc "I'm not claiming anything is finished; four reviews are still running.")" -eq 0 ] || { echo "FAIL: negation treated as claim"; exit 1; }
  [ "$(claim_rc 'Nothing is done yet.')" -eq 0 ] || { echo "FAIL: 'Nothing is done yet' treated as claim"; exit 1; }
  [ "$(claim_rc "It isn't complete.")" -eq 0 ] || { echo "FAIL: isn't complete treated as claim"; exit 1; }
  echo "PASS: test_negated_claim_is_not_a_claim"
}

test_claim_word_in_table_or_code_is_not_a_claim() {
  local table code
  table=$'| Step | Status |\n|---|---|\n| undraft | ready for review |'
  code=$'Example:\n```\necho done\n```\nWhich option do you want?'
  [ "$(claim_rc "$table")" -eq 0 ] || { echo "FAIL: table cell treated as claim"; exit 1; }
  [ "$(claim_rc "$code")" -eq 0 ] || { echo "FAIL: code fence treated as claim"; exit 1; }
  echo "PASS: test_claim_word_in_table_or_code_is_not_a_claim"
}

test_real_claims_without_evidence_still_block() {
  [ "$(claim_rc 'Done. The refactor is complete.')" -eq 2 ] || { echo "FAIL: real claim not blocked"; exit 1; }
  [ "$(claim_rc "I've finished the migration.")" -eq 2 ] || { echo "FAIL: I've finished not blocked"; exit 1; }
  [ "$(claim_rc 'The PR is ready for review.')" -eq 2 ] || { echo "FAIL: 'is ready for review' not blocked"; exit 1; }
  echo "PASS: test_real_claims_without_evidence_still_block"
}

test_real_claim_with_evidence_passes() {
  [ "$(claim_rc 'Done — ran npm test and all 42 tests passed.')" -eq 0 ] || { echo "FAIL: evidenced claim blocked"; exit 1; }
  echo "PASS: test_real_claim_with_evidence_passes"
}

test_claim_before_a_question_still_blocks() {
  [ "$(claim_rc 'All done. Should I open the PR?')" -eq 2 ] || { echo "FAIL: claim followed by a question not blocked"; exit 1; }
  echo "PASS: test_claim_before_a_question_still_blocks"
}

test_negation_after_claim_word_still_blocks() {
  [ "$(claim_rc 'Done, no issues found.')" -eq 2 ] || { echo "FAIL: 'Done, no issues found.' not blocked"; exit 1; }
  [ "$(claim_rc 'Done — all tests pass, no failures.')" -eq 2 ] || { echo "FAIL: trailing 'no failures' not blocked"; exit 1; }
  [ "$(claim_rc 'The work is finished, not merged.')" -eq 2 ] || { echo "FAIL: 'finished, not merged' not blocked"; exit 1; }
  echo "PASS: test_negation_after_claim_word_still_blocks"
}

test_noun_plus_complete_and_bullet_forms_still_block() {
  [ "$(claim_rc 'Task complete.')" -eq 2 ] || { echo "FAIL: 'Task complete.' not blocked"; exit 1; }
  [ "$(claim_rc 'Implementation complete; tests pass.')" -eq 2 ] || { echo "FAIL: 'Implementation complete; tests pass.' not blocked"; exit 1; }
  [ "$(claim_rc '- Ready for review')" -eq 2 ] || { echo "FAIL: bullet 'Ready for review' not blocked"; exit 1; }
  echo "PASS: test_noun_plus_complete_and_bullet_forms_still_block"
}

test_question_plus_trailing_negation_is_not_a_claim() {
  [ "$(claim_rc 'Should I mark it done? Nothing is finished yet.')" -eq 0 ] || { echo "FAIL: question + negated claim treated as claim"; exit 1; }
  echo "PASS: test_question_plus_trailing_negation_is_not_a_claim"
}

test_negated_predicate_is_not_a_claim() {
  local s
  for s in 'It is not finished.' 'The migration is not complete.' 'This is not complete.' \
           'The task was never finished.' 'Still not finished.' 'No, it is not finished.' \
           'Nothing, in short, is done.' "It's not finished."; do
    [ "$(claim_rc "$s")" -eq 0 ] || { echo "FAIL: negated predicate treated as claim: $s"; exit 1; }
  done
  echo "PASS: test_negated_predicate_is_not_a_claim"
}

test_terse_noun_complete_with_tail_is_a_claim() {
  local s
  for s in 'Refactor complete, tests pass.' 'Task complete, all tests pass.' \
           'Implementation complete, tests pass' 'Refactor finished, 12 tests pass.' \
           'Migration complete, not merged.'; do
    [ "$(claim_rc "$s")" -eq 2 ] || { echo "FAIL: terse noun-complete claim not blocked: $s"; exit 1; }
  done
  echo "PASS: test_terse_noun_complete_with_tail_is_a_claim"
}

test_markdown_decorated_claims_still_block() {
  local c
  while IFS= read -r c; do
    [ "$(claim_rc "$c")" -eq 2 ] || { echo "FAIL: markdown-decorated claim not blocked: $c"; exit 1; }
  done <<'CLAIMS'
**Done.** Tests pass.
**Done** — all three tasks landed.
- **Done**: migration
**Finished.**
**Shipped.**
✅ Done
## Done
> Done.
PR merged.
The fix has been merged.
The migration has been completed.
CLAIMS
  echo "PASS: test_markdown_decorated_claims_still_block"
}

test_decorated_non_claims_stay_inert() {
  [ "$(claim_rc '**Not done yet.**')" -eq 0 ] || { echo "FAIL: '**Not done yet.**' treated as claim"; exit 1; }
  [ "$(claim_rc '`done`')" -eq 0 ] || { echo "FAIL: inline-code done treated as claim"; exit 1; }
  [ "$(claim_rc 'The fix has not been merged.')" -eq 0 ] || { echo "FAIL: 'has not been merged' treated as claim"; exit 1; }
  echo "PASS: test_decorated_non_claims_stay_inert"
}

# Guard tests: each text below is a real claim the moment its guard is removed
# (verified by deleting the guard), so it fails if the guard goes.
test_question_guard_is_load_bearing() {
  local s
  for s in 'Is everything complete?' 'Is it all done?' 'Are we all finished? Tell me.'; do
    [ "$(claim_rc "$s")" -eq 0 ] || { echo "FAIL: question treated as claim: $s"; exit 1; }
  done
  echo "PASS: test_question_guard_is_load_bearing"
}

test_table_guard_is_load_bearing() {
  local table
  table=$'| Step | Status |\n|---|---|\n| lint | all done |\n| tests | everything finished |'
  [ "$(claim_rc "$table")" -eq 0 ] || { echo "FAIL: table row claim word treated as claim"; exit 1; }
  [ "$(claim_rc $'| status | all done |\nThe refactor is complete.')" -eq 2 ] || { echo "FAIL: claim after a table not blocked"; exit 1; }
  echo "PASS: test_table_guard_is_load_bearing"
}

test_fence_guard_is_load_bearing() {
  local s
  s=$'Sample output:\n```\nThe refactor is complete.\n```\nWhich option do you want?'
  [ "$(claim_rc "$s")" -eq 0 ] || { echo "FAIL: claim inside a code fence treated as claim"; exit 1; }
  s=$'Still working on it.\n```\nDone.\n```'
  [ "$(claim_rc "$s")" -eq 0 ] || { echo "FAIL: 'Done.' inside a code fence treated as claim"; exit 1; }
  s=$'```\necho hi\n```\nThe refactor is complete.'
  [ "$(claim_rc "$s")" -eq 2 ] || { echo "FAIL: claim after a closed code fence not blocked"; exit 1; }
  echo "PASS: test_fence_guard_is_load_bearing"
}

test_mid_sentence_markdown_decoration_is_stripped() {
  local s
  for s in 'The fix is _done_.' 'The fix is **done**.' 'The migration is *finished*.'; do
    [ "$(claim_rc "$s")" -eq 2 ] || { echo "FAIL: decorated mid-sentence claim not blocked: $s"; exit 1; }
  done
  [ "$(claim_rc 'It is **not** finished.')" -eq 0 ] || { echo "FAIL: decorated negation treated as claim"; exit 1; }
  echo "PASS: test_mid_sentence_markdown_decoration_is_stripped"
}

test_negation_is_scoped_to_the_claims_clause() {
  local s
  for s in 'I did not finish the tests, but the refactor is complete.' \
           'All tests pass, no failures, and the work is done.' \
           'The old API is not used anymore, and the migration is complete.' \
           'There are no blockers, and everything is finished.' \
           'Nothing is broken, and it is done.' \
           'I did not touch the schema - the refactor is complete.' \
           $'I did not touch the schema \xe2\x80\x94 the refactor is complete.' \
           'Nothing failed, so the work is done.'; do
    [ "$(claim_rc "$s")" -eq 2 ] || { echo "FAIL: independent claim after a negated clause not blocked: $s"; exit 1; }
  done
  echo "PASS: test_negation_is_scoped_to_the_claims_clause"
}

test_negation_in_the_claims_own_clause_still_cancels() {
  local s
  for s in 'Nothing, in short, is done.' 'No, it is not finished.' \
           "I'm not claiming anything is finished; four reviews are still running." \
           'Tests pass, but the refactor is not complete.' \
           'The tests pass, and the migration is not finished.' \
           'Reviews are running - nothing is done.'; do
    [ "$(claim_rc "$s")" -eq 0 ] || { echo "FAIL: negated claim treated as claim: $s"; exit 1; }
  done
  echo "PASS: test_negation_in_the_claims_own_clause_still_cancels"
}

test_first_person_done_forms_are_claims() {
  local s
  for s in "I'm done." "I am done." "We're done." "We are done" "I'm finished." "I am finished with the migration." "We're all done."; do
    [ "$(claim_rc "$s")" -eq 2 ] || { echo "FAIL: first-person completion not blocked: $s"; exit 1; }
  done
  for s in "I'm not done." "I'm done?" "I'm not done yet." "We're not finished." "I am not finished yet."; do
    [ "$(claim_rc "$s")" -eq 0 ] || { echo "FAIL: first-person non-claim treated as claim: $s"; exit 1; }
  done
  echo "PASS: test_first_person_done_forms_are_claims"
}

test_stop_hook_active_always_exits_0_rf3
test_not_a_done_claim_exits_0
test_no_brief_found_falls_back_to_any_evidence_check_rf2
test_done_claim_with_no_evidence_at_all_exits_2
test_done_claim_with_matching_brief_and_evidence_exits_0
test_a_paraphrased_claim_with_evidence_passes_whatever_the_brief_says
test_dotnet_cargo_and_go_runs_count_as_evidence
test_string_shaped_message_content_is_read_too
test_done_claim_survives_over_1mb_of_trailing_hook_attachments
test_question_with_claim_word_is_not_a_claim
test_negated_claim_is_not_a_claim
test_claim_word_in_table_or_code_is_not_a_claim
test_real_claims_without_evidence_still_block
test_real_claim_with_evidence_passes
test_claim_before_a_question_still_blocks
test_negation_after_claim_word_still_blocks
test_noun_plus_complete_and_bullet_forms_still_block
test_question_plus_trailing_negation_is_not_a_claim
test_negated_predicate_is_not_a_claim
test_terse_noun_complete_with_tail_is_a_claim
test_question_guard_is_load_bearing
test_table_guard_is_load_bearing
test_fence_guard_is_load_bearing
test_mid_sentence_markdown_decoration_is_stripped
test_negation_is_scoped_to_the_claims_clause
test_negation_in_the_claims_own_clause_still_cancels
test_first_person_done_forms_are_claims
echo "All done-gate tests passed."

setup_fake_judge_ask_check() {
  local bin_dir rc; bin_dir="$(mktemp -d)"; rc="$1"
  cat > "$bin_dir/judge" <<EOF
#!/usr/bin/env bash
if [ "\$1" = "ask-check" ]; then
  cat > /dev/null
  printf '%s' "\${AW_SESSION_ID:-}" > "$bin_dir/session-id"
  exit $rc
fi
if [ "\$1" = "brief" ] && [ "\$2" = "get" ]; then
  exit 1
fi
EOF
  chmod +x "$bin_dir/judge"
  echo "$bin_dir"
}

test_ask_check_continue_exits_2_and_writes_auto_continued_at() {
  local bin_dir transcript rc sessions_dir
  bin_dir="$(setup_fake_judge_ask_check 2)"
  sessions_dir="$(mktemp -d)"
  transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "still working on the next step"
  set +e
  local err_file
  err_file="$(mktemp)"
  PATH="$bin_dir:$PATH" AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" 2> "$err_file"
  rc=$?
  set -e
  [ "$rc" -eq 2 ] || { echo "FAIL: expected exit 2 when ask-check says continue, got $rc"; exit 1; }
  [ "$(cat "$err_file")" = "Next step already authorized by the brief or plan — continuing without asking." ] || { echo "FAIL: expected continue reason on stderr, got '$(cat "$err_file")'"; exit 1; }
  jq -e '.auto_continued_at' "$sessions_dir/s1.json" > /dev/null || { echo "FAIL: expected auto_continued_at to be written"; exit 1; }
  [ "$(cat "$bin_dir/session-id")" = "s1" ] || { echo "FAIL: ask-check must see AW_SESSION_ID=s1, got '$(cat "$bin_dir/session-id")'"; exit 1; }
  echo "PASS: test_ask_check_continue_exits_2_and_writes_auto_continued_at"
}

test_ask_check_ask_exits_0() {
  local bin_dir transcript rc sessions_dir
  bin_dir="$(setup_fake_judge_ask_check 0)"
  sessions_dir="$(mktemp -d)"
  transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "still working on the next step"
  set +e
  PATH="$bin_dir:$PATH" AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')"
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: expected exit 0 when ask-check says ask, got $rc"; exit 1; }
  echo "PASS: test_ask_check_ask_exits_0"
}

test_ask_check_continue_exits_2_and_writes_auto_continued_at
test_ask_check_ask_exits_0

test_judge_missing_from_path_on_done_claim_still_fails_open() {
  local transcript rc empty_path
  transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "Done, all good."
  empty_path="/usr/bin:/bin"  # keeps jq/coreutils, excludes judge
  set +e
  PATH="$empty_path" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')"
  rc=$?
  set -e
  [ "$rc" -eq 2 ] || { echo "FAIL: expected exit 2 (RF-2, no evidence) — must never crash or exit >2 when judge is missing entirely, got $rc"; exit 1; }
  echo "PASS: test_judge_missing_from_path_on_done_claim_still_fails_open"
}

test_judge_nonzero_garbage_stdout_on_done_claim_still_fails_open() {
  local bin_dir transcript rc
  bin_dir="$(mktemp -d)"
  cat > "$bin_dir/judge" <<'EOF'
#!/usr/bin/env bash
echo 'not valid json {{{'
exit 1
EOF
  chmod +x "$bin_dir/judge"
  transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "Done — tests pass, ran npm test."
  set +e
  PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')"
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: garbage/nonzero judge output must not block the stop (evidence is present in the claim itself), got $rc"; exit 1; }
  echo "PASS: test_judge_nonzero_garbage_stdout_on_done_claim_still_fails_open"
}

test_judge_missing_from_path_on_non_done_claim_still_fails_open() {
  local transcript rc empty_path
  transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "still working on the next step"
  empty_path="/usr/bin:/bin"
  set +e
  PATH="$empty_path" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')"
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: expected exit 0 (ask-check unreachable -> fail safe to a real stop, never auto-continue), got $rc"; exit 1; }
  echo "PASS: test_judge_missing_from_path_on_non_done_claim_still_fails_open"
}

write_ui_requirement() { # write_ui_requirement <sessions-dir> <sid> <json>
  mkdir -p "$1"; printf '%s' "$3" > "$1/$2.sort.json"
}

test_ui_requirement_blocks_a_done_claim_without_ui_evidence() {
  local bin transcript sessions rc err
  bin="$(setup_fake_judge)"; transcript="$(mktemp)"; sessions="$(mktemp -d)"
  write_transcript_with_assistant_text "$transcript" "Done — ran npm test, everything passed."
  write_ui_requirement "$sessions" s1 '{"prompts":1,"lastFired":{},"requirements":{"uiEvidence":true}}'
  set +e
  err="$(PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$sessions" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" 2>&1 >/dev/null)"
  rc=$?
  set -e
  [ "$rc" -eq 2 ] || { echo "FAIL: expected exit 2 without UI evidence, got $rc"; exit 1; }
  echo "$err" | has -i "UI evidence" || { echo "FAIL: stderr must say UI evidence is required, got: $err"; exit 1; }
  jq -e '.requirements.uiEvidence' "$sessions/s1.sort.json" > /dev/null || { echo "FAIL: the requirement must stay until evidence is shown"; exit 1; }
  echo "PASS: test_ui_requirement_blocks_a_done_claim_without_ui_evidence"
}

test_ui_requirement_is_satisfied_once_and_then_cleared() {
  local bin transcript sessions rc
  bin="$(setup_fake_judge)"; transcript="$(mktemp)"; sessions="$(mktemp -d)"
  write_transcript_with_assistant_text "$transcript" "Done — screenshot saved at /tmp/after.png, and npm test passed."
  write_ui_requirement "$sessions" s1 '{"prompts":1,"lastFired":{},"requirements":{"uiEvidence":true}}'
  set +e
  PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$sessions" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" > /dev/null 2>&1
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: expected exit 0 when a screenshot is mentioned, got $rc"; exit 1; }
  [ "$(jq -r '.requirements.uiEvidence // "gone"' "$sessions/s1.sort.json")" = "gone" ] || { echo "FAIL: a satisfied requirement must be cleared"; exit 1; }
  echo "PASS: test_ui_requirement_is_satisfied_once_and_then_cleared"
}

test_ui_requirement_accepts_verify_app_and_design_verify() {
  local bin transcript sessions rc claim
  bin="$(setup_fake_judge)"; transcript="$(mktemp)"; sessions="$(mktemp -d)"
  for claim in \
    "Done — ran /verify-app --platform desktop (verdict: PASS, evidence_path: /tmp/verification/run1/) and npm test passed." \
    "Done — ran /design-verify --platform web (verdict: PASS, evidence_path: /tmp/design/run1/) and npm test passed."; do
    write_transcript_with_assistant_text "$transcript" "$claim"
    write_ui_requirement "$sessions" s1 '{"prompts":1,"lastFired":{},"requirements":{"uiEvidence":true}}'
    set +e
    PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$sessions" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" > /dev/null 2>&1
    rc=$?
    set -e
    [ "$rc" -eq 0 ] || { echo "FAIL: expected exit 0 for claim '$claim', got $rc"; exit 1; }
    [ "$(jq -r '.requirements.uiEvidence // "gone"' "$sessions/s1.sort.json")" = "gone" ] || { echo "FAIL: uiEvidence must be cleared for '$claim'"; exit 1; }
  done
  echo "PASS: test_ui_requirement_accepts_verify_app_and_design_verify"
}

test_ui_requirement_never_affects_a_non_done_claim_or_a_stop_hook_active_rerun() {
  local bin transcript sessions rc
  bin="$(setup_fake_judge)"; transcript="$(mktemp)"; sessions="$(mktemp -d)"
  write_ui_requirement "$sessions" s1 '{"prompts":1,"lastFired":{},"requirements":{"uiEvidence":true}}'
  write_transcript_with_assistant_text "$transcript" "still working on the layout"
  set +e
  PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$sessions" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" > /dev/null 2>&1
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: a non-done claim must not be blocked by the UI requirement, got $rc"; exit 1; }
  write_transcript_with_assistant_text "$transcript" "Done — all green."
  set +e
  PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$sessions" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1", stop_hook_active:true}')" > /dev/null 2>&1
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: stop_hook_active must always exit 0 (no loop), got $rc"; exit 1; }
  echo "PASS: test_ui_requirement_never_affects_a_non_done_claim_or_a_stop_hook_active_rerun"
}

test_hostile_session_id_never_reads_outside_the_sessions_dir_rf4() {
  local bin transcript sessions rc outer
  bin="$(setup_fake_judge)"; transcript="$(mktemp)"; outer="$(mktemp -d)"; sessions="$outer/sessions"
  mkdir -p "$sessions"
  printf '%s' '{"requirements":{"uiEvidence":true}}' > "$outer/evil.sort.json"
  write_transcript_with_assistant_text "$transcript" "Done — ran npm test, everything passed."
  set +e
  PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$sessions" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"../evil"}')" > /dev/null 2>&1
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: RF-4 a path-traversal session id must be ignored by the UI check, got exit $rc"; exit 1; }
  echo "PASS: test_hostile_session_id_never_reads_outside_the_sessions_dir_rf4"
}

test_absent_or_corrupt_sort_file_changes_nothing() {
  local bin transcript sessions rc
  bin="$(setup_fake_judge)"; transcript="$(mktemp)"; sessions="$(mktemp -d)"
  write_transcript_with_assistant_text "$transcript" "Done — ran npm test, everything passed."
  set +e
  PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$sessions" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" > /dev/null 2>&1
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: no sort file must leave done-gate unchanged, got $rc"; exit 1; }
  write_ui_requirement "$sessions" s1 'not json'
  set +e
  PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$sessions" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" > /dev/null 2>&1
  rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: a corrupt sort file must be ignored, got $rc"; exit 1; }
  echo "PASS: test_absent_or_corrupt_sort_file_changes_nothing"
}

test_markdown_decorated_claims_still_block
test_decorated_non_claims_stay_inert
test_judge_missing_from_path_on_done_claim_still_fails_open
test_judge_nonzero_garbage_stdout_on_done_claim_still_fails_open
test_judge_missing_from_path_on_non_done_claim_still_fails_open
test_ui_requirement_blocks_a_done_claim_without_ui_evidence
test_ui_requirement_is_satisfied_once_and_then_cleared
test_ui_requirement_accepts_verify_app_and_design_verify
test_ui_requirement_never_affects_a_non_done_claim_or_a_stop_hook_active_rerun
test_hostile_session_id_never_reads_outside_the_sessions_dir_rf4
test_absent_or_corrupt_sort_file_changes_nothing

# --- judge images (spec 5.2): a turn that read a PNG/JPEG sends it to ask-check as `images` ---
# A fake judge that keeps what ask-check was sent on stdin.
setup_recording_judge() {
  local bin_dir; bin_dir="$(mktemp -d)"
  cat > "$bin_dir/judge" <<EOF
#!/usr/bin/env bash
if [ "\$1" = "ask-check" ]; then cat > "$bin_dir/ask-input.json"; exit 0; fi
if [ "\$1" = "brief" ]; then exit 1; fi
EOF
  chmod +x "$bin_dir/judge"
  echo "$bin_dir"
}

# A transcript of one turn: the prompt, a Read of each given file (an assistant line and its tool result), then the closing text.
write_transcript_with_reads() {
  local file="$1" text="$2"; shift 2
  jq -nc '{type:"user", message:{role:"user", content:"check the page"}}' > "$file"
  local f
  for f in "$@"; do
    jq -nc --arg f "$f" '{type:"assistant", message:{content:[{type:"tool_use", id:"tu", name:"Read", input:{file_path:$f}}]}}' >> "$file"
    jq -nc '{type:"user", message:{role:"user", content:[{type:"tool_result", tool_use_id:"tu", content:"ok"}]}}' >> "$file"
  done
  jq -nc --arg t "$text" '{type:"assistant", message:{content:[{type:"text", text:$t}]}}' >> "$file"
}

test_a_turn_that_read_a_png_sends_images_to_ask_check() {
  local bin_dir transcript dir png
  bin_dir="$(setup_recording_judge)"; transcript="$(mktemp)"; dir="$(mktemp -d)"; git -C "$dir" init -q; png="$dir/home.png"
  printf '\211PNG\r\n\032\n' > "$png"
  write_transcript_with_reads "$transcript" "still working on the next step" "$png"
  ( cd "$dir" && PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" ) || true
  jq -e --arg p "$png" '.images == [$p] and .imagesBestEffort == true and .transcriptTail == "still working on the next step"' "$bin_dir/ask-input.json" > /dev/null \
    || { echo "FAIL: expected ask-check to be sent images [$png] with imagesBestEffort, got $(cat "$bin_dir/ask-input.json")"; exit 1; }
  echo "PASS: test_a_turn_that_read_a_png_sends_images_to_ask_check"
}

test_only_the_newest_four_images_are_sent_newest_first() {
  local bin_dir transcript dir expected n
  bin_dir="$(setup_recording_judge)"; transcript="$(mktemp)"; dir="$(mktemp -d)"; git -C "$dir" init -q
  for n in 1 2 3 4 5; do printf '\211PNG\r\n\032\n' > "$dir/f$n.png"; done
  write_transcript_with_reads "$transcript" "still working on the next step" "$dir/f1.png" "$dir/f2.png" "$dir/f3.png" "$dir/f4.png" "$dir/f5.png"
  ( cd "$dir" && PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" ) || true
  expected="$(jq -nc --arg d "$dir" '[$d+"/f5.png", $d+"/f4.png", $d+"/f3.png", $d+"/f2.png"]')"
  [ "$(jq -c '.images' "$bin_dir/ask-input.json")" = "$expected" ] || { echo "FAIL: expected the newest four first, $expected, got $(cat "$bin_dir/ask-input.json")"; exit 1; }
  echo "PASS: test_only_the_newest_four_images_are_sent_newest_first"
}

# Green today and must stay so: a call without images is today's input, byte for byte.
test_a_turn_that_read_no_image_keeps_the_ask_check_input_byte_identical() {
  local bin_dir transcript dir
  bin_dir="$(setup_recording_judge)"; transcript="$(mktemp)"; dir="$(mktemp -d)"; git -C "$dir" init -q
  printf 'export const a = 1;\n' > "$dir/a.ts"
  write_transcript_with_reads "$transcript" "still working on the next step" "$dir/a.ts"
  ( cd "$dir" && PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" ) || true
  [ "$(cat "$bin_dir/ask-input.json")" = '{"transcriptTail":"still working on the next step"}' ] \
    || { echo "FAIL: a call without images must be today's input, got $(cat "$bin_dir/ask-input.json")"; exit 1; }
  echo "PASS: test_a_turn_that_read_no_image_keeps_the_ask_check_input_byte_identical"
}

test_a_turn_that_read_no_image_keeps_the_ask_check_input_byte_identical
test_a_turn_that_read_a_png_sends_images_to_ask_check

# #4308: a last reply over 128 KiB must still reach ask-check whole. As one jq argv string it failed exec: the ask-check
# input was empty.
test_a_200kb_last_reply_still_reaches_ask_check() {
  local bin_dir transcript dir
  bin_dir="$(setup_recording_judge)"; transcript="$(mktemp)"; dir="$(mktemp -d)"; git -C "$dir" init -q
  jq -nc '{type:"user", message:{role:"user", content:"check the page"}}' > "$transcript"
  jq -nc --rawfile t <({ printf 'still working on the next step '; head -c 204800 /dev/zero | tr '\0' x; }) \
    '{type:"assistant", message:{content:[{type:"text", text:$t}]}}' >> "$transcript"
  ( cd "$dir" && PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" ) || true
  [ "$(jq -r '.transcriptTail | length' "$bin_dir/ask-input.json" 2>/dev/null)" = "204831" ] \
    || { echo "FAIL: ask-check must get the whole 200 KB reply, got $(head -c 200 "$bin_dir/ask-input.json" 2>/dev/null)"; exit 1; }
  echo "PASS: test_a_200kb_last_reply_still_reaches_ask_check"
}
test_a_200kb_last_reply_still_reaches_ask_check
test_only_the_newest_four_images_are_sent_newest_first

# More than 4 images read: the newest 4 go, and one probe-log line says how many were left out.
test_images_past_four_leave_a_probe_log_line_with_the_dropped_count() {
  local bin_dir transcript dir probe n
  bin_dir="$(setup_recording_judge)"; transcript="$(mktemp)"; dir="$(mktemp -d)"; git -C "$dir" init -q; probe="$(mktemp -d)"
  for n in 1 2 3 4 5; do printf '\211PNG\r\n\032\n' > "$dir/f$n.png"; done
  write_transcript_with_reads "$transcript" "still working on the next step" "$dir/f1.png" "$dir/f2.png" "$dir/f3.png" "$dir/f4.png" "$dir/f5.png"
  ( cd "$dir" && PATH="$bin_dir:$PATH" AW_PROBE_DIR="$probe" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" ) || true
  [ "$(jq -c 'select(.event == "image-paths") | .input' "$probe/image-paths.jsonl" 2> /dev/null)" = '{"hook":"done-gate","sent":4,"dropped":1}' ] \
    || { echo "FAIL: expected one probe line with sent 4 and dropped 1, got $(cat "$probe/image-paths.jsonl" 2> /dev/null)"; exit 1; }
  echo "PASS: test_images_past_four_leave_a_probe_log_line_with_the_dropped_count"
}
test_images_past_four_leave_a_probe_log_line_with_the_dropped_count

# The checkout rule: a PNG the turn read outside the checkout of the hook's cwd is never sent (a receipt in ~/Downloads), and is counted on the probe line.
test_a_png_read_outside_the_checkout_is_not_sent_and_is_counted_dropped() {
  local bin_dir transcript repo outside probe
  bin_dir="$(setup_recording_judge)"; transcript="$(mktemp)"; repo="$(mktemp -d)"; outside="$(mktemp -d)"; probe="$(mktemp -d)"
  git -C "$repo" init -q; printf '\211PNG\r\n\032\n' > "$outside/receipt.png"
  write_transcript_with_reads "$transcript" "still working on the next step" "$outside/receipt.png"
  ( cd "$repo" && PATH="$bin_dir:$PATH" AW_PROBE_DIR="$probe" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" ) || true
  [ "$(cat "$bin_dir/ask-input.json")" = '{"transcriptTail":"still working on the next step"}' ] \
    || { echo "FAIL: a PNG outside the checkout must not be sent, got $(cat "$bin_dir/ask-input.json")"; exit 1; }
  [ "$(jq -c 'select(.event == "image-paths") | .input' "$probe/image-paths.jsonl" 2> /dev/null)" = '{"hook":"done-gate","sent":0,"dropped":1}' ] \
    || { echo "FAIL: expected a probe line counting the outside PNG as dropped, got $(cat "$probe/image-paths.jsonl" 2> /dev/null)"; exit 1; }
  echo "PASS: test_a_png_read_outside_the_checkout_is_not_sent_and_is_counted_dropped"
}
test_a_png_read_outside_the_checkout_is_not_sent_and_is_counted_dropped

# A judge built before the `images` field existed: the hook still works. Lenient (ignores unknown fields) it answers as always; strict (rejects them,
# exit 64) the hook fails open like any judge error. This is a fake that behaves the way the old one would, not an old build.
test_images_sent_to_a_judge_that_predates_the_field_still_work() {
  local bin_dir transcript dir rc
  dir="$(mktemp -d)"; git -C "$dir" init -q; printf '\211PNG\r\n\032\n' > "$dir/home.png"
  transcript="$(mktemp)"; write_transcript_with_reads "$transcript" "still working on the next step" "$dir/home.png"
  bin_dir="$(mktemp -d)"
  printf '#!/usr/bin/env bash\nif [ "$1" = "ask-check" ]; then jq -e .transcriptTail > /dev/null || exit 64; exit 2; fi\nif [ "$1" = "brief" ]; then exit 1; fi\n' > "$bin_dir/judge"
  chmod +x "$bin_dir/judge"
  rc=0; ( cd "$dir" && PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" ) > /dev/null 2>&1 || rc=$?
  [ "$rc" = 2 ] || { echo "FAIL: a judge that ignores the new fields must still answer 'continue' (exit 2), got $rc"; exit 1; }
  printf '#!/usr/bin/env bash\nif [ "$1" = "ask-check" ]; then [ "$(jq -r "keys | join(\",\")")" = "transcriptTail" ] || exit 64; exit 2; fi\nif [ "$1" = "brief" ]; then exit 1; fi\n' > "$bin_dir/judge"
  rc=0; ( cd "$dir" && PATH="$bin_dir:$PATH" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" ) > /dev/null 2>&1 || rc=$?
  [ "$rc" = 0 ] || { echo "FAIL: a judge that rejects the new fields must fail the hook open (exit 0), got $rc"; exit 1; }
  echo "PASS: test_images_sent_to_a_judge_that_predates_the_field_still_work"
}
test_images_sent_to_a_judge_that_predates_the_field_still_work

# #3778: judge ask-check hangs (a stalled box). The hook ends within AW_DONE_GATE_BUDGET_MS, prints nothing, exits 0 and writes ONE
# failopen timeout row, instead of running into the host timeout with no trace.
test_a_hanging_judge_ends_the_hook_within_its_budget_with_one_timeout_row() {
  local bin transcript out rc t0 t1 rows
  bin="$(mktemp -d)"; transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "still working on the next step"
  printf '#!/usr/bin/env bash\ncat > /dev/null\n/bin/sleep 20\n' > "$bin/judge"; chmod +x "$bin/judge"
  find "$AW_STATE_DIR/logs" -delete 2> /dev/null
  t0=$(date +%s%3N 2> /dev/null); case "$t0" in *[!0-9]* | '') echo "SKIP: no millisecond clock"; return 0 ;; esac
  set +e
  out="$(PATH="$bin:$PATH" AW_DONE_GATE_BUDGET_MS=800 bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" 2>&1)"; rc=$?
  set -e
  t1=$(date +%s%3N)
  [ "$rc" -eq 0 ] || { echo "FAIL: expected exit 0, got $rc"; exit 1; }
  [ -z "$out" ] || { echo "FAIL: expected no output, got: $out"; exit 1; }
  [ $((t1 - t0)) -lt 3000 ] || { echo "FAIL: the hook ran $((t1 - t0)) ms against an 800 ms budget"; exit 1; }
  rows="$(grep -c '"hook":"done-gate","cause":"timeout"' "$AW_STATE_DIR/logs/failopen.log" 2> /dev/null || true)"
  [ "$rows" = "1" ] || { echo "FAIL: expected one failopen timeout row, got $rows"; exit 1; }
  echo "PASS: test_a_hanging_judge_ends_the_hook_within_its_budget_with_one_timeout_row"
}
test_a_hanging_judge_ends_the_hook_within_its_budget_with_one_timeout_row

# #3778: a timeout must not leave the judge it started running. `judge brief get` hangs on a done claim; the fake writes its own
# pid and then becomes the sleep (exec), so that pid is the hanging process. After the hook returns it must be gone within 1 s
# (10 checks, 0.1 s apart). Checked by the recorded pid only, never by process name.
test_a_hanging_brief_get_is_killed_with_the_hook() {
  local bin transcript out rc pid n
  bin="$(mktemp -d)"; transcript="$(mktemp)"
  write_transcript_with_assistant_text "$transcript" "Done, all good."
  printf '#!/usr/bin/env bash\necho "$$" > "%s/judge.pid"\nexec /bin/sleep 20\n' "$bin" > "$bin/judge"; chmod +x "$bin/judge"
  set +e
  out="$(PATH="$bin:$PATH" AW_DONE_GATE_BUDGET_MS=800 bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" 2>&1)"; rc=$?
  set -e
  [ "$rc" -eq 0 ] || { echo "FAIL: expected exit 0 on a spent budget, got $rc"; exit 1; }
  [ -z "$out" ] || { echo "FAIL: expected no output, got: $out"; exit 1; }
  pid="$(cat "$bin/judge.pid" 2> /dev/null)"
  [ -n "$pid" ] || { echo "FAIL: the hanging fake judge never wrote its pid"; exit 1; }
  for n in 1 2 3 4 5 6 7 8 9 10; do kill -0 "$pid" 2> /dev/null || break; sleep 0.1; done
  if kill -0 "$pid" 2> /dev/null; then kill -9 "$pid" 2> /dev/null; echo "FAIL: #3778: judge brief get (pid $pid) still runs after the hook timed out"; exit 1; fi
  echo "PASS: test_a_hanging_brief_get_is_killed_with_the_hook"
}
test_a_hanging_brief_get_is_killed_with_the_hook

# Packet judge-gate-calibration PR 3: ask-check gets the saved brief and the working tree's changed lines.
test_ask_check_is_sent_the_saved_brief_and_the_diff_line_count() {
  local bin transcript repo
  bin="$(mktemp -d)"; transcript="$(mktemp)"; repo="$(mktemp -d)"
  git -C "$repo" init -q; printf 'a\nb\n' > "$repo/f.txt"; git -C "$repo" add f.txt
  git -C "$repo" -c user.name=t -c user.email=t@example.com -c commit.gpgsign=false commit -q -m init
  printf 'a\nb\nc\nd\n' > "$repo/f.txt"   # 2 added lines
  cat > "$bin/judge" <<JEOF
#!/usr/bin/env bash
if [ "\$1" = "ask-check" ]; then cat > "$bin/ask-input.json"; exit 0; fi
if [ "\$1" = "brief" ] && [ "\$2" = "get" ]; then printf '%s' '{"brief":{"goal":"Rename the helper","acceptanceCriteria":"tests pass","proofCommand":"npm test"}}'; exit 0; fi
JEOF
  chmod +x "$bin/judge"
  write_transcript_with_assistant_text "$transcript" "still working on the next step"
  set +e
  PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$(mktemp -d)" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" --arg c "$repo" '{transcript_path:$t, session_id:"s1", cwd:$c}')" > /dev/null 2>&1
  set -e
  jq -e '.diffLines == 2 and (.brief | contains("Goal: Rename the helper") and contains("Acceptance criteria: tests pass")) and (.transcriptTail | contains("still working"))' "$bin/ask-input.json" > /dev/null \
    || { echo "FAIL: ask-check must get the brief and diffLines 2, got $(cat "$bin/ask-input.json" 2>/dev/null)"; exit 1; }
  echo "PASS: test_ask_check_is_sent_the_saved_brief_and_the_diff_line_count"
}
test_ask_check_is_sent_the_saved_brief_and_the_diff_line_count

test_ask_check_input_has_no_brief_or_diff_when_there_is_neither() {
  local bin transcript
  bin="$(mktemp -d)"; transcript="$(mktemp)"
  cat > "$bin/judge" <<JEOF
#!/usr/bin/env bash
if [ "\$1" = "ask-check" ]; then cat > "$bin/ask-input.json"; exit 0; fi
if [ "\$1" = "brief" ]; then exit 1; fi
JEOF
  chmod +x "$bin/judge"
  write_transcript_with_assistant_text "$transcript" "still working on the next step"
  set +e
  PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$(mktemp -d)" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" '{transcript_path:$t, session_id:"s1"}')" > /dev/null 2>&1
  set -e
  jq -e 'keys == ["transcriptTail"]' "$bin/ask-input.json" > /dev/null || { echo "FAIL: input must stay today's shape, got $(cat "$bin/ask-input.json" 2>/dev/null)"; exit 1; }
  echo "PASS: test_ask_check_input_has_no_brief_or_diff_when_there_is_neither"
}
test_ask_check_input_has_no_brief_or_diff_when_there_is_neither

test_ask_check_diff_lines_count_untracked_files_and_a_non_git_cwd_sends_none() {
  local bin transcript repo plain
  bin="$(mktemp -d)"; transcript="$(mktemp)"; repo="$(mktemp -d)"; plain="$(mktemp -d)"
  git -C "$repo" init -q; printf 'a\n' > "$repo/f.txt"; git -C "$repo" add f.txt
  git -C "$repo" -c user.name=t -c user.email=t@example.com -c commit.gpgsign=false commit -q -m init
  printf '1\n2\n3\n' > "$repo/new.txt"   # untracked, 3 lines
  cat > "$bin/judge" <<JEOF
#!/usr/bin/env bash
if [ "\$1" = "ask-check" ]; then cat > "$bin/ask-input.json"; exit 0; fi
if [ "\$1" = "brief" ]; then exit 1; fi
JEOF
  chmod +x "$bin/judge"
  write_transcript_with_assistant_text "$transcript" "still working on the next step"
  set +e
  PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$(mktemp -d)" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" --arg c "$repo" '{transcript_path:$t, session_id:"s1", cwd:$c}')" > /dev/null 2>&1
  set -e
  jq -e '.diffLines == 3' "$bin/ask-input.json" > /dev/null || { echo "FAIL: untracked lines must count, got $(cat "$bin/ask-input.json" 2>/dev/null)"; exit 1; }
  rm -f "$bin/ask-input.json"
  set +e
  PATH="$bin:$PATH" AW_JUDGE_SESSIONS_DIR="$(mktemp -d)" bash "$HOOK" <<< "$(jq -nc --arg t "$transcript" --arg c "$plain" '{transcript_path:$t, session_id:"s2", cwd:$c}')" > /dev/null 2>&1
  set -e
  jq -e 'has("diffLines") | not' "$bin/ask-input.json" > /dev/null || { echo "FAIL: a non-git cwd must send no diffLines, got $(cat "$bin/ask-input.json" 2>/dev/null)"; exit 1; }
  echo "PASS: test_ask_check_diff_lines_count_untracked_files_and_a_non_git_cwd_sends_none"
}
test_ask_check_diff_lines_count_untracked_files_and_a_non_git_cwd_sends_none

# #6550: Claude Code lists the session's own running work in the Stop input as background_tasks. Its end wakes the session, so a
# session that only waits for it is never pushed on. Sets RC, ERR, BIN and SESS from one Stop with the given reply and task list;
# the fake judge always answers "continue" and writes $BIN/session-id when ask-check runs.
stop_with_background_tasks() {
  local transcript err_file; transcript="$(mktemp)"; err_file="$(mktemp)"
  BIN="$(setup_fake_judge_ask_check 2)"; SESS="$(mktemp -d)"; RC=0
  write_transcript_with_assistant_text "$transcript" "$1"
  jq -c --arg t "$transcript" '{transcript_path:$t, session_id:"s1", background_tasks:.}' <<< "$2" \
    | PATH="$BIN:$PATH" AW_JUDGE_SESSIONS_DIR="$SESS" bash "$HOOK" 2> "$err_file" || RC=$?
  ERR="$(cat "$err_file")"
}

test_an_empty_background_task_list_still_auto_continues() {
  stop_with_background_tasks "still waiting for the build" '[]'
  [ "$RC" -eq 2 ] && [[ "$ERR" == "Next step already authorized"* ]] || { echo "FAIL: an empty list must auto-continue as before, got exit $RC, '$ERR'"; exit 1; }
  echo "PASS: test_an_empty_background_task_list_still_auto_continues"
}

test_a_done_claim_is_still_checked_while_a_background_task_runs() {
  stop_with_background_tasks "Done, all good." '[{"id":"b1","type":"shell","status":"running"}]'
  [ "$RC" -eq 2 ] && [[ "$ERR" == *"Show the proof"* ]] || { echo "FAIL: a bare done claim must stay blocked, got exit $RC, '$ERR'"; exit 1; }
  echo "PASS: test_a_done_claim_is_still_checked_while_a_background_task_runs"
}

# Returns 1 instead of ending the suite, so one run shows both rows.
check_waiting_session_is_left_alone() {
  local name="$1" problem=""
  stop_with_background_tasks "still waiting for the build" "$2"
  [ "$RC" -eq 0 ] || problem="exit $RC, want 0"
  [ -z "$ERR" ] || problem="$problem; stderr '$ERR'"
  [ ! -e "$BIN/session-id" ] || problem="$problem; ask-check was called"
  [ ! -e "$SESS/s1.json" ] || problem="$problem; auto_continued_at was written"
  [ -z "$problem" ] || { echo "FAIL: $name: $problem"; return 1; }
  echo "PASS: $name"
}

test_an_empty_background_task_list_still_auto_continues
test_a_done_claim_is_still_checked_while_a_background_task_runs
waiting_rc=0
check_waiting_session_is_left_alone test_a_running_background_task_stops_the_auto_continue \
  '[{"id":"b1","type":"shell","status":"running","description":"dotnet build"}]' || waiting_rc=1
# 200 KB: past Linux's 128 KiB limit for one argument.
check_waiting_session_is_left_alone test_a_200kb_background_task_list_stops_the_auto_continue \
  "$(jq -nc --rawfile d <(head -c 204800 /dev/zero | tr '\0' x) '[{id:"b1", type:"shell", status:"running", description:$d}]')" || waiting_rc=1
[ "$waiting_rc" -eq 0 ] || exit 1
