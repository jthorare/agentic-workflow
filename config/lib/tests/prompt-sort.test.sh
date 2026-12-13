#!/usr/bin/env bash
# Tests for config/hooks/prompt-sort.sh. Run: bash config/lib/tests/prompt-sort.test.sh
set -euo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$DIR/../../hooks/prompt-sort.sh"
BASH_BIN="$(command -v bash)"
AW_STATE_DIR="$(mktemp -d)" || exit 2; export AW_STATE_DIR

# A fake `judge` on PATH. FAKE_MODE: context | silent | slow | garbage. Logs argv + stdin.
make_fake_judge() {
  local bin log; bin="$(mktemp -d)"; log="$bin/calls.log"
  cat > "$bin/judge" <<'EOF'
#!/usr/bin/env bash
{ echo "ARGS: $*"; echo "ENV_SESSION: ${AW_SESSION_ID:-}"; echo "STDIN: $(cat)"; } >> "$FAKE_LOG"
case "${FAKE_MODE:-context}" in
  context) echo '{"id":"d1","fired":["brief"],"context":"Prompt sorter note: state Goal and Verify."}' ;;
  helper) echo '{"context":"Project helper: aw-commands show bulk-read"}' ;;
  silent) echo '{"id":"d1","fired":[],"context":""}' ;;
  slow) echo "$$" > "${FAKE_LOG%/*}/judge.pid"; sleep 5; echo '{"context":"too late"}' ;;
  crash) echo '{"context":"partial"}'; exit 3 ;;
  garbage) echo 'not json at all' ;;
esac
EOF
  chmod +x "$bin/judge"
  echo "$bin"
}

# The hook kills the judge after AW_PROMPT_SORT_BUDGET_MS. Only the slow-judge test measures
# that budget (RUN_BUDGET_MS=600); every other test asserts what the fake judge received or
# printed, so it gets a budget a loaded machine can't exhaust. With 600 ms, a fake that took
# longer than that to start (load average ~45) was killed before it logged its call, and the
# test failed as if the hook had skipped the judge.
run_hook() { # run_hook <bin> <mode> <stdin-json> [extra env...]
  local bin="$1" mode="$2" input="$3"; shift 3
  env PATH="$bin:$PATH" FAKE_LOG="$bin/calls.log" FAKE_MODE="$mode" AW_PROMPT_SORT_BUDGET_MS="${RUN_BUDGET_MS:-30000}" "$@" "$BASH_BIN" "$HOOK" <<< "$input"
}

test_prints_context_and_passes_prompt_and_session_to_judge() {
  local bin out; bin="$(make_fake_judge)"
  out="$(run_hook "$bin" context '{"session_id":"s1","prompt":"fix the login button"}')"
  [ "$out" = "Prompt sorter note: state Goal and Verify." ] || { echo "FAIL: expected the context on stdout, got: $out"; exit 1; }
  grep -q 'ARGS: prompt-sort' "$bin/calls.log" || { echo "FAIL: judge not called with prompt-sort"; exit 1; }
  grep -q 'ENV_SESSION: s1' "$bin/calls.log" || { echo "FAIL: AW_SESSION_ID not set"; exit 1; }
  [ "$(grep '^STDIN:' "$bin/calls.log" | sed 's/^STDIN: //' | jq -r '.prompt + "|" + .sessionId')" = "fix the login button|s1" ] || { echo "FAIL: payload wrong"; exit 1; }
  echo "PASS: test_prints_context_and_passes_prompt_and_session_to_judge"
}

test_selected_helper_reaches_model() {
  local bin out
  bin="$(make_fake_judge)"
  cat > "$bin/aw-commands" <<'EOF'
#!/bin/sh
echo '[{"id":"bulk-read","purpose":"research brief","run":{"argv":["bulk-read"]},"effects":"read-only"},{"id":"other","purpose":"other helper"}]'
EOF
  chmod +x "$bin/aw-commands"
  out="$(run_hook "$bin" helper '{"prompt":"prepare a research brief"}' AW_PROMPT_SORT_COMMANDS=1)"
  sed -n 's/^STDIN: //p' "$bin/calls.log" | jq -e '.commands == {"bulk-read":"research brief","other":"other helper"}' >/dev/null
  tail -1 <<< "$out" | sed 's/^Catalog entry: //' | jq -e '.id == "bulk-read" and .run.argv == ["bulk-read"]' >/dev/null
  echo "PASS: test_selected_helper_reaches_model"
}
test_selected_helper_reaches_model

test_silent_when_no_scaffold_fires() {
  local bin out; bin="$(make_fake_judge)"
  out="$(run_hook "$bin" silent '{"session_id":"s1","prompt":"fix the login button"}')"
  [ -z "$out" ] || { echo "FAIL: expected no output, got: $out"; exit 1; }
  echo "PASS: test_silent_when_no_scaffold_fires"
}

# #3778: a timeout must not leave the judge it started running. The slow fake writes its own pid; after the hook returns,
# that pid must be gone within 1 s (10 checks, 0.1 s apart). Checked by the recorded pid only, never by process name.
assert_judge_gone() { # assert_judge_gone <bin>
  local pid n; pid="$(cat "$1/judge.pid" 2> /dev/null)"
  [ -n "$pid" ] || { echo "FAIL: the slow fake judge never wrote its pid"; exit 1; }
  for n in 1 2 3 4 5 6 7 8 9 10; do kill -0 "$pid" 2> /dev/null || return 0; sleep 0.1; done
  kill -9 "$pid" 2> /dev/null || true
  echo "FAIL: #3778: the judge (pid $pid) still runs after the hook timed out"; exit 1
}

test_slow_judge_is_killed_within_budget_with_no_output_rf2() {
  local bin out rc start end tmp; bin="$(make_fake_judge)"; tmp="$(mktemp -d)"
  start=$(date +%s)
  set +e; out="$(RUN_BUDGET_MS=600 run_hook "$bin" slow '{"session_id":"s1","prompt":"fix the login button"}' TMPDIR="$tmp")"; rc=$?; set -e
  end=$(date +%s)
  [ "$rc" -eq 0 ] || { echo "FAIL: RF-2 must exit 0, got $rc"; exit 1; }
  [ -z "$out" ] || { echo "FAIL: RF-2 must print nothing, got: $out"; exit 1; }
  grep -q '"hook":"prompt-sort","cause":"timeout"' "$AW_STATE_DIR/logs/failopen.log" 2>/dev/null || { echo "FAIL: JG-18: a timeout must be logged to failopen.log"; exit 1; }
  [ $((end - start)) -le 3 ] || { echo "FAIL: RF-2 hook took $((end - start))s, budget is 0.6s"; exit 1; }
  assert_judge_gone "$bin"
  [ -z "$(ls -A "$tmp")" ] || { echo "FAIL: #3778: the timeout left temp files behind: $(ls -A "$tmp")"; exit 1; }
  echo "PASS: test_slow_judge_is_killed_within_budget_with_no_output_rf2"
}

test_garbage_output_and_missing_judge_fail_open_rf2() {
  local bin out rc; bin="$(make_fake_judge)"
  set +e; out="$(run_hook "$bin" garbage '{"session_id":"s1","prompt":"fix the login button"}')"; rc=$?; set -e
  { [ "$rc" -eq 0 ] && [ -z "$out" ]; } || { echo "FAIL: garbage judge output must be silent, exit 0"; exit 1; }
  local nojudge; nojudge="$(mktemp -d)"
  local tool; for tool in jq grep cat mktemp; do ln -s "$(command -v "$tool")" "$nojudge/$tool"; done
  set +e; out="$(env PATH="$nojudge" "$BASH_BIN" "$HOOK" <<< '{"session_id":"s1","prompt":"fix the login button"}')"; rc=$?; set -e
  { [ "$rc" -eq 0 ] && [ -z "$out" ]; } || { echo "FAIL: a missing judge must be silent, exit 0"; exit 1; }
  echo "PASS: test_garbage_output_and_missing_judge_fail_open_rf2"
}

test_nonzero_exit_of_judge_is_swallowed() {
  local bin out rc; bin="$(make_fake_judge)"
  set +e; out="$(run_hook "$bin" crash '{"session_id":"s1","prompt":"fix the login button"}')"; rc=$?; set -e
  { [ "$rc" -eq 0 ] && [ -z "$out" ]; } || { echo "FAIL: a crashing judge must be silent, exit 0, got rc=$rc out=$out"; exit 1; }
  echo "PASS: test_nonzero_exit_of_judge_is_swallowed"
}

test_machine_text_slash_commands_and_judge_child_never_reach_judge_rf3() {
  local bin p; bin="$(make_fake_judge)"
  for p in '<system-reminder>x</system-reminder>' '<teammate-message teammate_id="a">hi</teammate-message>' \
           'Another Claude session sent a message: done' '[Request interrupted by user]' '/bugFixOrchestrator FRN-1' '/clear'; do
    run_hook "$bin" context "$(jq -nc --arg p "$p" '{session_id:"s1",prompt:$p}')" > /dev/null
  done
  run_hook "$bin" context '{"session_id":"s1","prompt":"fix the login button"}' AW_JUDGE_CHILD=1 > /dev/null
  run_hook "$bin" context '{}' > /dev/null
  run_hook "$bin" context '' > /dev/null
  [ ! -s "$bin/calls.log" ] 2>/dev/null || { echo "FAIL: RF-3 judge was called for machine text: $(cat "$bin/calls.log")"; exit 1; }
  echo "PASS: test_machine_text_slash_commands_and_judge_child_never_reach_judge_rf3"
}

test_pasted_absolute_path_is_still_sorted() {
  local bin; bin="$(make_fake_judge)"
  run_hook "$bin" silent '{"session_id":"s1","prompt":"/Users/joi/app/src/a.ts throws on save"}' > /dev/null
  grep -q 'ARGS: prompt-sort' "$bin/calls.log" || { echo "FAIL: a pasted absolute path was treated as a slash command"; exit 1; }
  echo "PASS: test_pasted_absolute_path_is_still_sorted"
}

test_prints_context_and_passes_prompt_and_session_to_judge
test_silent_when_no_scaffold_fires
test_slow_judge_is_killed_within_budget_with_no_output_rf2
test_garbage_output_and_missing_judge_fail_open_rf2
test_nonzero_exit_of_judge_is_swallowed
test_machine_text_slash_commands_and_judge_child_never_reach_judge_rf3
test_pasted_absolute_path_is_still_sorted
# A throwaway git checkout with a screenshot in it (the hooks only attach images under the checkout they run in).
make_checkout_with_png() {
  local d; d="$(mktemp -d)"; git -C "$d" init -q; printf '\211PNG\r\n\032\n' > "$d/shot.png"; echo "$d"
}

# --- judge images (spec 5.2): an existing screenshot named in the prompt goes to prompt-sort as `images` ---
test_a_screenshot_named_in_the_prompt_is_sent_to_prompt_sort_as_an_image() {
  local bin repo input
  bin="$(make_fake_judge)"; repo="$(make_checkout_with_png)"
  input="$(jq -nc --arg p "make the page look like $repo/shot.png" '{session_id:"s1",prompt:$p}')"
  ( cd "$repo" && run_hook "$bin" context "$input" > /dev/null )
  [ "$(grep '^STDIN:' "$bin/calls.log" | sed 's/^STDIN: //' | jq -c --arg p "$repo/shot.png" '(.images == [$p]) and (.imagesBestEffort == true)')" = "true" ] \
    || { echo "FAIL: expected prompt-sort to be sent images [$repo/shot.png] with imagesBestEffort, got $(grep '^STDIN:' "$bin/calls.log")"; exit 1; }
  echo "PASS: test_a_screenshot_named_in_the_prompt_is_sent_to_prompt_sort_as_an_image"
}

# Green today and must stay so: a prompt that names no image is today's payload, byte for byte.
test_a_prompt_naming_no_image_keeps_the_prompt_sort_payload_byte_identical() {
  local bin; bin="$(make_fake_judge)"
  run_hook "$bin" context '{"session_id":"s1","prompt":"fix the login button"}' > /dev/null
  [ "$(grep '^STDIN:' "$bin/calls.log")" = 'STDIN: {"prompt":"fix the login button","sessionId":"s1"}' ] \
    || { echo "FAIL: a call without images must be today's payload, got $(grep '^STDIN:' "$bin/calls.log")"; exit 1; }
  echo "PASS: test_a_prompt_naming_no_image_keeps_the_prompt_sort_payload_byte_identical"
}

test_a_prompt_naming_no_image_keeps_the_prompt_sort_payload_byte_identical
test_a_screenshot_named_in_the_prompt_is_sent_to_prompt_sort_as_an_image

# More than 4 named images: the newest 4 go, and one probe-log line says how many were left out.
test_images_past_four_leave_a_probe_log_line_with_the_dropped_count() {
  local bin repo probe n prompt=""
  bin="$(make_fake_judge)"; repo="$(make_checkout_with_png)"; probe="$(mktemp -d)"
  for n in 1 2 3 4 5; do cp "$repo/shot.png" "$repo/s$n.png"; prompt="$prompt $repo/s$n.png"; done
  ( cd "$repo" && run_hook "$bin" context "$(jq -nc --arg p "compare$prompt" '{session_id:"s1",prompt:$p}')" AW_PROBE_DIR="$probe" > /dev/null )
  [ "$(grep '^STDIN:' "$bin/calls.log" | sed 's/^STDIN: //' | jq -c '.images | length')" = "4" ] || { echo "FAIL: expected 4 images sent, got $(grep '^STDIN:' "$bin/calls.log")"; exit 1; }
  [ "$(jq -c 'select(.event == "image-paths") | .input' "$probe/image-paths.jsonl" 2> /dev/null)" = '{"hook":"prompt-sort","sent":4,"dropped":1}' ] \
    || { echo "FAIL: expected one probe line with sent 4 and dropped 1, got $(cat "$probe/image-paths.jsonl" 2> /dev/null)"; exit 1; }
  echo "PASS: test_images_past_four_leave_a_probe_log_line_with_the_dropped_count"
}

test_images_past_four_leave_a_probe_log_line_with_the_dropped_count

# #3778: the budget is wall-clock and covers the whole script, not a count of 100 ms passes after the judge started. A slow jq
# (0.4 s per call) before the judge call used to add to the budget; now the hook ends near AW_PROMPT_SORT_BUDGET_MS from its start,
# prints nothing and writes ONE failopen timeout row.
test_the_budget_is_wall_clock_over_the_whole_script() {
  local bin slow out rc t0 t1 real_jq rows; bin="$(make_fake_judge)"; slow="$(mktemp -d)"; real_jq="$(command -v jq)"
  printf '#!/bin/sh\n/bin/sleep 0.4\nexec "%s" "$@"\n' "$real_jq" > "$slow/jq"; chmod +x "$slow/jq"
  find "$AW_STATE_DIR/logs" -delete 2> /dev/null
  t0=$(date +%s%3N 2> /dev/null); case "$t0" in *[!0-9]* | '') echo "SKIP: no millisecond clock"; return 0 ;; esac
  set +e; out="$(PATH="$slow:$PATH" RUN_BUDGET_MS=1000 run_hook "$bin" slow '{"session_id":"s1","prompt":"fix the login button"}')"; rc=$?; set -e
  t1=$(date +%s%3N)
  [ "$rc" -eq 0 ] || { echo "FAIL: exit 0 expected, got $rc"; exit 1; }
  [ -z "$out" ] || { echo "FAIL: expected no output, got: $out"; exit 1; }
  [ $((t1 - t0)) -lt 1800 ] || { echo "FAIL: the hook ran $((t1 - t0)) ms against a 1000 ms wall-clock budget"; exit 1; }
  rows="$(grep -c '"hook":"prompt-sort","cause":"timeout"' "$AW_STATE_DIR/logs/failopen.log" 2> /dev/null || true)"
  [ "$rows" = "1" ] || { echo "FAIL: expected one failopen timeout row, got $rows"; exit 1; }
  echo "PASS: test_the_budget_is_wall_clock_over_the_whole_script"
}
test_the_budget_is_wall_clock_over_the_whole_script
# #4308: a prompt over 128 KiB must still be sorted. As one jq argv string it failed exec and the hook exited 0 silently.
test_a_200kb_prompt_is_still_sorted() {
  local bin out in; bin="$(make_fake_judge)"; in="$(mktemp)"
  jq -nc --rawfile p <(head -c 204800 /dev/zero | tr '\0' x) '{session_id:"s1",prompt:$p}' > "$in"
  out="$(env PATH="$bin:$PATH" FAKE_LOG="$bin/calls.log" FAKE_MODE=context AW_PROMPT_SORT_BUDGET_MS=30000 "$BASH_BIN" "$HOOK" < "$in")"
  [ "$out" = "Prompt sorter note: state Goal and Verify." ] || { echo "FAIL: expected the context on stdout for a 200 KB prompt, got: $(printf '%s' "$out" | head -c 200)"; exit 1; }
  [ "$(grep '^STDIN:' "$bin/calls.log" | sed 's/^STDIN: //' | jq -r '.prompt | length')" = "204800" ] || { echo "FAIL: the judge must get the whole 200 KB prompt"; exit 1; }
  echo "PASS: test_a_200kb_prompt_is_still_sorted"
}
test_a_200kb_prompt_is_still_sorted
echo "All prompt-sort hook tests passed."
