#!/usr/bin/env bash
set -euo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$DIR/../../hooks/external-write-guard.sh"
# The hook logs fail-open events under $AW_STATE_DIR (default ~/.agentic-workflow): this suite gets its own, never an inherited one.
AW_STATE_DIR="$(mktemp -d)" || exit 2; export AW_STATE_DIR
# A lane session that runs this suite carries its own exemption, and gh its own target: drop them, each test sets what it needs.
unset AW_META_TEAM AW_META_LANE GH_REPO GH_HOST GIT_DIR GIT_WORK_TREE
ROOT="$(cd "$DIR/../../.." && pwd)"

write_session_with_auto_continue() {
  local dir="$1" session="$2"
  mkdir -p "$dir"
  echo '{"auto_continued_at":"2026-09-27T00:00:00Z"}' > "$dir/$session.json"
}

run_guard() { # $1 sessions_dir, $2 command
  AW_JUDGE_SESSIONS_DIR="$1" bash "$HOOK" <<< "$(jq -nc --arg c "$2" '{session_id:"s1",tool_name:"Bash",tool_input:{command:$c}}')"
}

test_auto_continued_plus_feature_branch_push_allows() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(run_guard "$sessions_dir" 'git push origin feat/x')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "allow"' > /dev/null \
    || { echo "FAIL: expected allow for a branch push after auto-continue, got $out"; exit 1; }
  echo "PASS: test_auto_continued_plus_feature_branch_push_allows"
}

test_auto_continued_plus_gh_pr_create_allows() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(run_guard "$sessions_dir" 'gh pr create --title t --body b')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "allow"' > /dev/null \
    || { echo "FAIL: expected allow for gh pr create after auto-continue, got $out"; exit 1; }
  echo "PASS: test_auto_continued_plus_gh_pr_create_allows"
}

test_no_auto_continue_plus_gh_pr_merge_allows() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  out="$(run_guard "$sessions_dir" 'gh pr merge 123')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "allow"' > /dev/null \
    || { echo "FAIL: expected allow when auto_continued_at is unset, got $out"; exit 1; }
  echo "PASS: test_no_auto_continue_plus_gh_pr_merge_allows"
}

test_gh_pr_comment_and_review_are_gated() {
  local sessions_dir out c
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  for c in 'gh pr comment 1 -b hi' 'gh pr review 1 --approve'; do
    out="$(run_guard "$sessions_dir" "$c")"
    echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null \
      || { echo "FAIL: expected '$c' to be gated, got $out"; exit 1; }
  done
  echo "PASS: test_gh_pr_comment_and_review_are_gated"
}

test_deny_reason_does_not_mention_push() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(run_guard "$sessions_dir" 'gh pr merge 123')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecisionReason | test("push"; "i") | not' > /dev/null \
    || { echo "FAIL: deny reason must not mention push, got $out"; exit 1; }
  echo "PASS: test_deny_reason_does_not_mention_push"
}

test_auto_continued_but_unmatched_tool_always_allows_rf5() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< '{"session_id":"s1","tool_name":"Bash","tool_input":{"command":"npm test"}}')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "allow"' > /dev/null \
    || { echo "FAIL: RF-5 — a tool outside the matched set must always allow, got $out"; exit 1; }
  echo "PASS: test_auto_continued_but_unmatched_tool_always_allows_rf5"
}

test_linear_save_is_matched_and_gated() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< '{"session_id":"s1","tool_name":"mcp__claude_ai_Linear__save_issue","tool_input":{}}')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null \
    || { echo "FAIL: expected Linear save_* to be gated, got $out"; exit 1; }
  echo "PASS: test_linear_save_is_matched_and_gated"
}

test_slack_send_is_matched_and_gated() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< '{"session_id":"s1","tool_name":"mcp__claude_ai_Slack__slack_send_message","tool_input":{}}')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null \
    || { echo "FAIL: expected Slack send_* to be gated, got $out"; exit 1; }
  echo "PASS: test_slack_send_is_matched_and_gated"
}

test_gh_pr_merge_is_matched_and_gated() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< '{"session_id":"s1","tool_name":"Bash","tool_input":{"command":"gh pr merge 123"}}')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null \
    || { echo "FAIL: expected gh pr merge to be gated, got $out"; exit 1; }
  echo "PASS: test_gh_pr_merge_is_matched_and_gated"
}

test_aw_judge_child_gets_explicit_allow() {
  local out
  out="$(AW_JUDGE_CHILD=1 bash "$HOOK" <<< '{}')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "allow"' > /dev/null \
    || { echo "FAIL: expected explicit allow under AW_JUDGE_CHILD, got $out"; exit 1; }
  echo "PASS: test_aw_judge_child_gets_explicit_allow"
}

# A matched (gated) command, so the fallback tests prove the state-file
# handling rather than a trivially allowed command.
risky_command_text() {
  printf 'gh pr merge 123'
}

test_corrupt_session_file_falls_back_to_allow() {
  local sessions_dir out cmd
  sessions_dir="$(mktemp -d)"
  echo 'not valid json {{{' > "$sessions_dir/s1.json"
  cmd="$(risky_command_text)"
  out="$(AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< "$(jq -nc --arg c "$cmd" '{session_id:"s1",tool_name:"Bash",tool_input:{command:$c}}')" 2>/dev/null)"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "allow"' > /dev/null \
    || { echo "FAIL: a corrupt session state file must fall back to 'no auto-continue happened' (allow), got $out"; exit 1; }
  echo "PASS: test_corrupt_session_file_falls_back_to_allow"
}

test_unreadable_session_file_falls_back_to_allow() {
  local sessions_dir out cmd
  sessions_dir="$(mktemp -d)"
  echo '{"auto_continued_at":"2026-09-27T00:00:00Z"}' > "$sessions_dir/s1.json"
  chmod 000 "$sessions_dir/s1.json"
  cmd="$(risky_command_text)"
  out="$(AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< "$(jq -nc --arg c "$cmd" '{session_id:"s1",tool_name:"Bash",tool_input:{command:$c}}')" 2>/dev/null)"
  chmod 644 "$sessions_dir/s1.json"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "allow"' > /dev/null \
    || { echo "FAIL: an unreadable session state file must fall back to allow, got $out"; exit 1; }
  echo "PASS: test_unreadable_session_file_falls_back_to_allow"
}

test_a_meta_lane_is_never_denied_after_an_auto_continue() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(AW_META_TEAM=t AW_META_LANE=lane-a run_guard "$sessions_dir" 'gh pr merge 123')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "allow"' > /dev/null \
    || { echo "FAIL: a lane (AW_META_TEAM + AW_META_LANE) must be allowed gh pr merge after an auto-continue, got $out"; exit 1; }
  out="$(AW_META_LANE=lane-a run_guard "$sessions_dir" 'gh pr merge 123')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null \
    || { echo "FAIL: AW_META_LANE alone (no team) is not a lane: still denied, got $out"; exit 1; }
  echo "PASS: test_a_meta_lane_is_never_denied_after_an_auto_continue"
}

# --- a repo's own exception: externalWriteGuard in .agentic-workflow/hooks.json on its base branch ---

FULL_CONFIG='{"version":1,"externalWriteGuard":{"repo":"acme/app","allowUnattended":["gh pr merge","gh pr comment","gh pr review"]}}'

# A checkout of acme/app (remote `up`) whose base branch, as the checkout knows it, holds $1 as hooks.json ("" = no file).
# Prints its path. The working copy has the same file.
make_repo() {
  local r
  r="$(mktemp -d)"
  git -C "$r" init -q
  mkdir -p "$r/.agentic-workflow"
  if [ -n "$1" ]; then printf '%s\n' "$1" > "$r/.agentic-workflow/hooks.json"; fi
  echo x > "$r/readme"
  git -C "$r" add -A
  git -C "$r" -c user.name=t -c user.email=t@example.invalid -c commit.gpgsign=false commit -qm base
  git -C "$r" remote add up https://github.com/acme/app.git
  git -C "$r" update-ref refs/remotes/up/main HEAD
  printf '%s\n' "$r"
}

# $1 allow|deny, $2 checkout, $3 command, $4 what it proves. The session is marked as auto-continued.
expect_in() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< "$(jq -nc --arg c "$3" --arg d "$2" '{session_id:"s1",cwd:$d,tool_name:"Bash",tool_input:{command:$c}}')" 2>&1)"
  [ "$(printf '%s' "$out" | jq -r '.hookSpecificOutput.permissionDecision' 2>&1)" = "$1" ] \
    || { echo "FAIL: $4: expected $1 for: $3 -- got $out"; exit 1; }
}

test_other_repo_is_refused() {
  local r c
  r="$(make_repo "$FULL_CONFIG")"
  git -C "$r" remote add fork https://github.com/someone/app.git
  git -C "$r" update-ref refs/remotes/fork/main HEAD
  for c in 'gh pr merge 1 -R other/app' 'gh pr merge 1 --repo other/app' 'gh pr merge 1 --repo=other/app' 'gh pr merge 1 -Rother/app' \
           'gh pr merge 1 -sR other/app' 'gh pr merge https://github.com/other/app/pull/1' 'gh pr comment https://github.com/other/app/pull/1 -b hi' \
           'gh pr review https://github.com/other/app/pull/1 --approve' 'gh pr merge 1 -R ghe.example.com/acme/app' \
           'gh pr merge https://ghe.example.com/acme/app/pull/1' 'gh pr merge https://github.com@evil.example/acme/app/pull/1' \
           'gh pr merge 1 -R acme/app -R other/app' 'gh pr merge https://github.com/other/app/pull/1 -R acme/app' \
           'gh pr merge 1 -R someone/app'; do
    expect_in deny "$r" "$c" "another repo is refused, also a fork whose main carries the same file"
  done
  echo "PASS: test_other_repo_is_refused"
}

test_changed_working_copy_does_not_count() {
  local r
  r="$(make_repo '')"
  mkdir -p "$r/.agentic-workflow"
  printf '%s\n' "$FULL_CONFIG" > "$r/.agentic-workflow/hooks.json"
  expect_in deny "$r" 'gh pr merge 1 -R acme/app' "an uncommitted file must not open the hook"
  git -C "$r" checkout -qb feat
  git -C "$r" add -A
  git -C "$r" -c user.name=t -c user.email=t@example.invalid -c commit.gpgsign=false commit -qm feat
  git -C "$r" update-ref refs/remotes/up/feat HEAD
  expect_in deny "$r" 'gh pr merge 1 -R acme/app' "a file on an unmerged branch must not open the hook"
  # The other way round: a branch that lost the file keeps what the base branch says.
  r="$(make_repo "$FULL_CONFIG")"
  rm "$r/.agentic-workflow/hooks.json"
  expect_in allow "$r" 'gh pr merge 1 -R acme/app' "the base branch decides, not the working copy"
  echo "PASS: test_changed_working_copy_does_not_count"
}

test_missing_or_broken_config_is_refused() {
  local r cfg
  for cfg in '' '{not json' '[]' '"gh pr merge"' '{}' '{"version":1}' $'{}\n'"$FULL_CONFIG" \
             '{"version":2,"externalWriteGuard":{"repo":"acme/app","allowUnattended":["gh pr merge"]}}' \
             '{"version":1,"externalWriteGuard":{"allowUnattended":["gh pr merge"]}}' \
             '{"version":1,"externalWriteGuard":{"repo":"acme/app","allowUnattended":"gh pr merge"}}' \
             '{"version":1,"externalWriteGuard":{"repo":"acme/app","allowUnattended":{"a":"gh pr merge"}}}' \
             '{"version":1,"externalWriteGuard":{"repo":"acme/app","allowUnattended":[]}}'; do
    r="$(make_repo "$cfg")"
    expect_in deny "$r" 'gh pr merge 1 -R acme/app' "config '$cfg' keeps the block"
  done
  expect_in deny "$(mktemp -d)" 'gh pr merge 1 -R acme/app' "a folder outside any repo keeps the block"
  expect_in deny /nonexistent/dir 'gh pr merge 1 -R acme/app' "a folder that doesn't exist keeps the block"
  echo "PASS: test_missing_or_broken_config_is_refused"
}

test_unknown_entries_are_ignored() {
  local r c t sessions_dir out
  r="$(make_repo '{"version":1,"externalWriteGuard":{"repo":"acme/app","allowUnattended":["gh pr comment","gh pr","gh","*","gh pr merge --admin","mcp__claude_ai_Linear__save_issue","mcp__claude_ai_Slack__slack_send_message"]}}')"
  for c in 'gh pr merge 1 -R acme/app' 'gh pr merge 1 --admin -R acme/app' 'gh pr review 1 --approve -R acme/app'; do
    expect_in deny "$r" "$c" "only an exact entry opens a command"
  done
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  for t in mcp__claude_ai_Linear__save_issue mcp__claude_ai_Slack__slack_send_message mcp__linear__save_issue mcp__slack__slack_send_message; do
    out="$(AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< "$(jq -nc --arg t "$t" --arg d "$r" '{session_id:"s1",cwd:$d,tool_name:$t,tool_input:{command:"gh pr comment 1 -R acme/app"}}')")"
    echo "$out" | jq -e '.hookSpecificOutput.permissionDecision == "deny"' > /dev/null \
      || { echo "FAIL: $t stays refused whatever the config lists, got $out"; exit 1; }
  done
  echo "PASS: test_unknown_entries_are_ignored"
}

test_every_gh_command_in_a_call_must_be_allowed() {
  local r c
  r="$(make_repo '{"version":1,"externalWriteGuard":{"repo":"acme/app","allowUnattended":["gh pr merge","gh pr comment"]}}')"
  for c in 'gh pr merge 1 -R acme/app && gh pr merge 2 -R other/app' 'gh pr merge 1 -R acme/app; gh pr review 1 --approve -R acme/app' \
           'gh pr merge 1 -R acme/app | gh pr merge 2' $'gh pr merge 1 -R acme/app\ngh pr comment 2 -b hi -R other/app' \
           'gh pr merge 1 -R acme/app; gh  pr  merge 2 -R other/app' 'gh pr merge 1 -R acme/app; gh -R other/app pr merge 2' \
           'gh pr merge 1 -R acme/app; gh pr -R other/app merge 2' 'gh pr merge 1 -R acme/app; bash -c "gh pr merge 2 -R other/app"' \
           'gh pr merge 1 -R acme/app & gh pr merge 2 -R other/app' 'gh pr merge 1 -R acme/app; (gh pr merge 2 -R other/app)'; do
    expect_in deny "$r" "$c" "one refused command refuses the whole call"
  done
  echo "PASS: test_every_gh_command_in_a_call_must_be_allowed"
}

test_a_target_that_cannot_be_told_is_refused() {
  local r c
  r="$(make_repo "$FULL_CONFIG")"
  # shellcheck disable=SC2016
  for c in 'gh pr merge "$PR" -R acme/app' 'gh pr merge 1 -R "$REPO"' 'gh pr merge 1 -R $(cat repo)' 'gh pr merge `cat pr` -R acme/app' \
           'gh pr merge 1 {-R,other/app}' 'gh pr merge 1 -R acme/app --unknown other/app' 'gh pr merge 1 2 -R acme/app' 'gh pr merge 1 -R' \
           'export GH_HOST=ghe.example.com; gh pr merge 1 -R acme/app' 'xargs gh pr merge < prs' 'eval "gh pr merge 1 -R acme/app"' \
           "gh pr merge 1 -R acme/app -b 'open" $'gh pr comment 1 -R acme/app -F - <<EOF\nhi\nEOF' 'echo "gh pr merge"' \
           "gh pr merge 1 -R 'acme/app other/app'" 'gh pr merge "1" -R "acme/app;x"'; do
    expect_in deny "$r" "$c" "a target the hook can't read is refused"
  done
  (export GH_HOST=ghe.example.com; expect_in deny "$r" 'gh pr merge 1 -R acme/app' "GH_HOST names another host") || exit 1
  echo "PASS: test_a_target_that_cannot_be_told_is_refused"
}

# No guess from the remotes, gh's default repo or an earlier `cd`: the command names its repo, or it is refused.
test_a_command_without_a_repo_is_refused() {
  local r c
  r="$(make_repo "$FULL_CONFIG")"
  for c in 'gh pr merge 1' 'gh pr merge' 'gh pr merge --squash' 'gh pr comment 1 -b hi' 'gh pr review 1 --approve' 'cd /x; gh pr merge 1' \
           'cd /elsewhere && gh pr merge 1' 'gh repo set-default other/app; gh pr merge 1' 'GH_REPO=acme/app gh pr merge 1' \
           'gh pr merge 1 -R acme/app --squash && cd /x && gh pr merge 2' $'gh pr comment 1 -R acme/app -b \'x\' &&\ngh pr merge 2'; do
    expect_in deny "$r" "$c" "no repo named"
  done
  (export GH_REPO=acme/app; expect_in deny "$r" 'gh pr merge 1' "GH_REPO in the environment doesn't name it") || exit 1
  echo "PASS: test_a_command_without_a_repo_is_refused"
}

# The hook stands inside an allowed checkout here: with the folder missing it must refuse, not look at its own.
test_a_missing_folder_is_refused() {
  local r sessions_dir out c edit
  r="$(make_repo "$FULL_CONFIG")"
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  for c in 'gh pr merge 1' 'gh pr merge 1 -R acme/app'; do
    for edit in 'del(.cwd)' '.cwd = ""' '.cwd = null' '.cwd = "."'; do
      out="$(cd "$r" && AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< "$(jq -nc --arg c "$c" --arg d "$r" '{session_id:"s1",cwd:$d,tool_name:"Bash",tool_input:{command:$c}}' | jq -c "$edit")")"
      [ "$(printf '%s' "$out" | jq -r '.hookSpecificOutput.permissionDecision')" = deny ] \
        || { echo "FAIL: '$edit' must refuse: $c -- got $out"; exit 1; }
    done
  done
  echo "PASS: test_a_missing_folder_is_refused"
}

test_flags_around_the_merge_rules_are_refused() {
  local r c
  r="$(make_repo "$FULL_CONFIG")"
  for c in --admin --admin=true --auto --auto=true --disable-auto --disable-auto=true; do
    expect_in deny "$r" "gh pr merge 1 -R acme/app $c" "$c goes around the repo's merge rules or merges later"
    expect_in deny "$r" "gh pr merge 1 $c --squash -R acme/app" "$c in front"
  done
  echo "PASS: test_flags_around_the_merge_rules_are_refused"
}

# A `#` that only looks like a comment to a simple reader must not drop the rest of the line, with a second merge in it.
test_a_hash_hides_no_second_command() {
  local r c bad=""
  r="$(make_repo "$FULL_CONFIG")"
  # shellcheck disable=SC2016
  for c in 'echo "$(echo "see #12")"' 'echo "${x:-"a #b"}"' 'echo `true # x`' 'echo ${x:-a #b}' 'echo "`echo "a #b"`"' 'echo $[ 1 #b ]' \
           '(( 1 #b ))' 'echo @(a #b)' 'a=(x "y #z")'; do
    (expect_in deny "$r" "gh pr merge 1 -R acme/app; $c; gh pr merge 2 -R other/app" "a hash hides a second merge") || bad=1
  done
  [ -z "$bad" ] || exit 1
  echo "PASS: test_a_hash_hides_no_second_command"
}

# A redirect's target is dropped, so it must be a plain name. bash expands the word after >& again, even in single quotes. These rows
# come from random command lines run against a real bash with a stub gh.
test_a_redirect_hides_no_second_command() {
  local r c bad=""
  r="$(make_repo "$FULL_CONFIG")"
  # shellcheck disable=SC2016
  for c in ">&'o \$(gh pr merge 2 -R other/app)'" '> "$(gh pr merge 2 -R other/app)"' '> x`gh pr merge 2 -R other/app`' \
           '>& `gh pr merge 2 -R other/app`' "> 'o \$(gh pr merge 2)'" '> $F' $'>\\\n# x; gh pr merge 2 -R other/app' '>&& gh pr merge 2 -R other/app' \
           '; 2>&-gh "pr" merge 2 -R other/app'; do
    (expect_in deny "$r" "gh pr merge 1 -R acme/app; echo hi $c" "a redirect hides a second merge") || bad=1
    (expect_in deny "$r" "gh pr merge 1 -R acme/app $c" "a redirect of the command itself") || bad=1
  done
  [ -z "$bad" ] || exit 1
  for c in '> /tmp/o.txt' '>> o' '2>/dev/null' '>/dev/null 2>&1' '&> ~/o' '>| "o"' '< /dev/null' '2>&-'; do
    expect_in allow "$r" "gh pr merge 1 -R acme/app $c" "a plain redirect"
  done
  expect_reason "$r" 'gh pr merge 1 -R acme/app > $F' 'a redirect'
  echo "PASS: test_a_redirect_hides_no_second_command"
}

# After an allowed command, a gh command whose verb the hook can't read is refused too.
test_an_unreadable_second_gh_command_is_refused() {
  local r c bad=""
  r="$(make_repo "$FULL_CONFIG")"
  # shellcheck disable=SC2016
  for c in 'gh pr "$VERB" 2 -R other/app' 'gh $X 2' 'bash -c "gh -R other/app pr merge 2"' 'bash -c "gh pr -R other/app merge 2"'; do
    (expect_in deny "$r" "gh pr merge 1 -R acme/app; $c" "an unreadable second command") || bad=1
  done
  [ -z "$bad" ] || exit 1
  # Other gh commands beside it stay fine.
  expect_in allow "$r" 'gh pr merge 1 -R acme/app; gh pr view 1 -R acme/app --json comments; gh issue comment 5 -b "$X"' "ordinary gh commands"
  echo "PASS: test_an_unreadable_second_gh_command_is_refused"
}

# Ways to write a second repo or a second command that a reader could miss.
test_hidden_targets_are_refused() {
  local r c
  r="$(make_repo "$FULL_CONFIG")"
  expect_in deny "$r" $'for run in 1 2; do\n  gh pr comment 1 -b ok -R acme/app\ndone' "a multiline loop"
  expect_in deny "$r" $'if true; then\n  gh pr merge 1 -R acme/app\nfi' "a multiline conditional"
  # shellcheck disable=SC2016
  for c in 'gh pr merge 1 -R acme/app > o -R other/app' 'gh pr merge 1 -R acme/app 2>&1 -R other/app' 'gh pr merge 1 -R acme/app >&2 -R other/app' \
           'gh pr merge 1 -R acme/app -dR other/app' 'gh pr merge 1 -R acme/app -- https://github.com/other/app/pull/3' \
           "gh pr merge 1 -R acme/app; 'gh' \"pr\" me''rge 2 -R other/app" $'gh pr merge 1 -R acme/app; gh \\\n pr merge 2 -R other/app' \
           'gh pr comment 1 -R acme/app -b x#y; gh pr merge 2 -R other/app' 'gh pr comment 1 -R acme/app -b a\ ; gh pr merge 2 -R other/app' \
           'gh pr comment 1 -R acme/app -b ok; echo "$(gh pr merge 2 -R other/app)"' \
           "gh pr merge 1 -R acme/app; echo \$'\\'' ; gh pr merge 2 -R other/app; echo ''" \
           "gh pr merge 1 -R acme/app; echo \$'\\'' ; gh \"pr\" merge 2 -R other/app; echo '" \
           "gh pr merge 1 -R acme/app; bash -c 'gh  pr  merge 2 -R other/app'" "gh pr merge 1 -R acme/app; bash -c \$'gh\\tpr merge 2 -R other/app'" \
           'GH_TOKEN=x gh pr merge 1 -R acme/app' 'if gh pr merge 1 -R acme/app; then echo ok; fi' \
           "gh pr merge 1 -R acme/app && echo 'done: gh pr merge 1'" 'gh pr comment 1 -R acme/app --body "uses `foo`"' \
           'gh pr comment 1 -R acme/app -b "$(gh pr merge 2 -R other/app)"' 'gh pr merge 1 -R acme/app; /usr/bin/gh  pr  merge 2 -R other/app' \
           'gh pr merge 1 -R acme/app; env X=1 gh  pr merge 2 -R other/app' 'gh pr merge 1 -R acme/app >x gh pr merge 2 -R other/app' \
           'gh pr merge 1 -R acme/app --subject x -R other/app' 'gh pr merge 1 -R acme/app --repo=' 'gh pr merge 1 -R acme/app -t' \
           'gh pr merge http://github.com/other/app/pull/3' 'gh pr merge HTTPS://github.com/other/app/pull/3 -R acme/app' 'gh pr merge 1 -R acme/app.git' \
           'gh pr merge 1 -R www.github.com/acme/app' 'gh pr merge 1 -R acme/app; gh pr merge 2 -R other/app # x' $'gh pr merge 1 -R acme/app\r'; do
    expect_in deny "$r" "$c" "a hidden target or command"
  done
  echo "PASS: test_hidden_targets_are_refused"
}

test_the_repos_config_allows_its_own_three_commands() {
  local r c url
  r="$(make_repo "$FULL_CONFIG")"
  # shellcheck disable=SC2016
  for c in 'gh pr merge 123 --squash --delete-branch -R acme/app' 'gh pr comment 1 -b hi -R acme/app' 'gh pr review 1 --approve --repo acme/app' \
           'gh pr merge -R acme/app' 'gh pr merge 1 -sd -R Acme/App' 'gh pr merge 1 -Racme/app' 'gh pr merge 1 --repo=github.com/acme/app' \
           'gh pr merge https://github.com/acme/app/pull/1 --squash' 'gh pr merge https://github.com/acme/app/pull/1#issuecomment-2' \
           'cd /elsewhere && gh pr merge 1 -R acme/app' 'gh pr merge 1 -R acme/app 2>&1 | tail -3' 'gh pr merge 1 -R acme/app > out.txt; echo $?' \
           "gh pr comment 1 -R acme/app --body 'see https://github.com/other/app/pull/9; costs \$5 & \"more\"'" \
           "gh pr comment 1 -R acme/app -b 'I ran gh pr merge 2 -R other/app by hand'" 'gh pr comment 1 -R acme/app --body-file /tmp/b.md' \
           $'gh pr merge 1 \\\n  -R acme/app' $'gh pr merge 1 -R acme/app\ngh pr review 2 -c -b ok -R acme/app' \
           'gh pr merge 1 --match-head-commit abc123 -R acme/app' "gh pr comment 1 -R acme/app -b 'fixes #12, see \`foo\` and \${x}'" \
           'gh pr comment 1 -R acme/app -b "fixes #12"' 'gh pr merge 1 -R acme/app; (cd /x && ls); echo $(date +%s)' \
           'gh pr merge 12 -R acme/app --squash --match-head-commit 0123456789abcdef0123456789abcdef01234567' \
           'gh pr review 12 -R acme/app --approve --body-file /tmp/f.md' 'gh pr merge 12 -R acme/app --squash --delete-branch=true' \
           'gh pr comment 12 -R acme/app --body ""' 'gh pr comment 12 -R acme/app --body-file /tmp/f.md --attach /tmp/a.png' \
           'gh pr view 1 -R acme/app --json state && gh pr merge 1 -R acme/app --squash 2>&1 | tail -5 || true' \
           'gh pr merge 1 -R acme/app &> /tmp/o' $'gh pr merge 1 -R acme/app\t--squash\t-d' $'# don\'t stop\ngh pr merge 1 -R acme/app' \
           $'gh pr comment 1 -R acme/app --body \'a\n# don\'\\\'\'t\nb\'' 'unset GH_TOKEN; gh pr merge 1 -R acme/app' \
           'gh pr merge 1 -R acme/app; gh api -X PUT repos/other/app/pulls/2/merge' 'gh pr merge other:branch -R acme/app'; do
    expect_in allow "$r" "$c" "the repo's own config opens it"
  done
  for url in git@github.com:acme/app.git ssh://git@github.com/acme/app https://github.com/acme/app/; do
    git -C "$r" remote set-url up "$url"
    expect_in allow "$r" 'gh pr merge 1 -R acme/app' "the remote may be written as $url"
  done
  # The default branch is the one the remote's HEAD names; without it, main and then master.
  git -C "$r" update-ref refs/remotes/up/trunk refs/remotes/up/main
  git -C "$r" symbolic-ref refs/remotes/up/HEAD refs/remotes/up/trunk
  git -C "$r" update-ref -d refs/remotes/up/main
  expect_in allow "$r" 'gh pr merge 1 -R acme/app' "the default branch is read from the remote's HEAD"
  # A folder below the top level is the same checkout.
  mkdir -p "$r/a/b"
  expect_in allow "$r/a/b" 'gh pr merge 1 -R acme/app' "a folder inside the checkout"
  echo "PASS: test_the_repos_config_allows_its_own_three_commands"
}

test_a_fork_remote_beside_the_repo_changes_nothing() {
  local r
  r="$(make_repo "$FULL_CONFIG")"
  # `fork` sorts before `up`, so git lists it first.
  git -C "$r" remote add fork git@github.com:someone/app.git
  git -C "$r" update-ref refs/remotes/fork/main HEAD
  expect_in allow "$r" 'gh pr merge 1 -R acme/app' "the repo itself, with a fork remote beside it"
  expect_in deny "$r" 'gh pr merge 1 -R someone/app' "the fork"
  echo "PASS: test_a_fork_remote_beside_the_repo_changes_nothing"
}

test_several_remotes_for_the_same_repo() {
  local r
  r="$(make_repo "$FULL_CONFIG")"
  git -C "$r" remote add a-ssh git@github.com:acme/app.git
  expect_in allow "$r" 'gh pr merge 1 -R acme/app' "a second remote that was never fetched is skipped"
  git -C "$r" update-ref refs/remotes/a-ssh/main HEAD
  expect_in allow "$r" 'gh pr merge 1 -R acme/app' "both remotes know the file"
  # They disagree: which one is newer can't be told without the network, so both must allow. Either one can be first.
  git -C "$r" rm -q --cached .agentic-workflow/hooks.json
  git -C "$r" -c user.name=t -c user.email=t@example.invalid -c commit.gpgsign=false commit -qm gone
  git -C "$r" update-ref refs/remotes/a-ssh/main HEAD
  expect_in deny "$r" 'gh pr merge 1 -R acme/app' "the first remote has no file"
  git -C "$r" update-ref refs/remotes/a-ssh/main HEAD~1
  git -C "$r" update-ref refs/remotes/up/main HEAD
  expect_in deny "$r" 'gh pr merge 1 -R acme/app' "the second remote has no file"
  git -C "$r" update-ref -d refs/remotes/a-ssh/main
  git -C "$r" update-ref -d refs/remotes/up/main
  expect_in deny "$r" 'gh pr merge 1 -R acme/app' "no remote was ever fetched"
  echo "PASS: test_several_remotes_for_the_same_repo"
}

# The repo moved: the clone has its old address as `origin`, and maybe the new one beside it.
test_the_old_address_of_the_repo() {
  local r
  r="$(make_repo "$FULL_CONFIG")"
  git -C "$r" remote add origin https://github.com/old/app.git
  expect_in allow "$r" 'gh pr merge 1 -R acme/app' "the new address has the file, the old one was never fetched"
  git -C "$r" update-ref refs/remotes/origin/main HEAD
  git -C "$r" update-ref -d refs/remotes/up/main
  expect_in deny "$r" 'gh pr merge 1 -R acme/app' "only the old address has the file"
  expect_reason "$r" 'gh pr merge 1 -R acme/app' 'git fetch up'
  git -C "$r" remote remove up
  expect_in deny "$r" 'gh pr merge 1 -R acme/app' "only the old address is a remote"
  expect_reason "$r" 'gh pr merge 1 -R acme/app' 'git remote add acme https://github.com/acme/app.git' 'git fetch acme'
  echo "PASS: test_the_old_address_of_the_repo"
}

# $1 checkout, $2 command, then the texts the refusal must hold.
expect_reason() {
  local sessions_dir out r="$1" c="$2" want
  shift 2
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< "$(jq -nc --arg c "$c" --arg d "$r" '{session_id:"s1",cwd:$d,tool_name:"Bash",tool_input:{command:$c}}')" | jq -r '.hookSpecificOutput.permissionDecisionReason // "allowed"')"
  for want in 'gh pr merge 123 --squash -R owner/name' "$@"; do
    case "$out" in
      *"$want"*) ;;
      *) echo "FAIL: the refusal of '$c' must say '$want', got: $out"; exit 1 ;;
    esac
  done
}

# An unattended session reads only the refusal: it names the real cause, not advice the command already follows.
test_the_refusal_names_the_cause() {
  local r
  r="$(make_repo '{"version":1,"externalWriteGuard":{"repo":"acme/app","allowUnattended":["gh pr merge","gh pr comment"]}}')"
  expect_reason "$r" 'gh pr merge 1' 'names no repo'
  # shellcheck disable=SC2016
  expect_reason "$r" 'gh pr merge 1 -R acme/app --match-head-commit "$SHA"' 'a variable'
  # shellcheck disable=SC2016
  expect_reason "$r" $'gh pr comment 1 -R acme/app --body "$(cat <<\'EOF\'\nhi\nEOF\n)"' '$(...)' '--body-file'
  expect_reason "$r" $'cat > /tmp/b.md <<\'EOF\'\nhi\nEOF\ngh pr comment 1 -R acme/app --body-file /tmp/b.md' 'a heredoc' 'an earlier call'
  # shellcheck disable=SC2016
  expect_reason "$r" 'for n in 1 2; do gh pr merge $n -R acme/app; done' 'a loop'
  expect_reason "$r" 'timeout 60 gh pr merge 1 -R acme/app' 'timeout'
  expect_reason "$r" 'gh pr merge 1 -R acme/app --admin' '--admin'
  expect_reason "$r" 'gh pr merge 1 -R acme/app --auto' '--auto'
  expect_reason "$r" 'gh pr merge 1 -R acme/app # done' 'a # after a command'
  expect_reason "$r" 'gh pr merge 1 -R acme/app --nope' 'a flag'
  expect_reason "$r" 'gh pr merge 1 -R acme/app -R other/app' 'one repo'
  expect_reason "$r" "gh pr merge 1 -R acme/app -b 'open" 'quote'
  expect_reason "$r" 'gh pr merge 1 -R other/app' 'no remote' 'other/app'
  expect_reason "$r" 'gh pr review 1 --approve -R acme/app' 'up/main' 'git fetch up'
  expect_reason "$(make_repo '')" 'gh pr merge 1 -R acme/app' 'up/main' 'git fetch up'
  expect_reason '' 'gh pr merge 1 -R acme/app' 'folder'
  echo "PASS: test_the_refusal_names_the_cause"
}

test_oversized_repo_gets_a_short_refusal() {
  local r sessions_dir out
  r="$(make_repo "$FULL_CONFIG")"
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(jq -nc --arg d "$r" '{session_id:"s1",cwd:$d,tool_name:"Bash",
    tool_input:{command:("gh pr comment 1 -b ok -R acme/" + ("x" * 204800))}}' |
    AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK")"
  printf '%s' "$out" | jq -e '.hookSpecificOutput | .permissionDecision == "deny"
    and (.permissionDecisionReason | contains("owner/name") and length < 1024)' > /dev/null \
    || { echo "FAIL: a 200 KB repo argument must get a short denial"; exit 1; }
  echo "PASS: test_oversized_repo_gets_a_short_refusal"
}

test_gh_deny_reason_names_the_config_file() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(run_guard "$sessions_dir" 'gh pr merge 123')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecisionReason | contains(".agentic-workflow/hooks.json")' > /dev/null \
    || { echo "FAIL: the gh deny reason must name the config file, got $out"; exit 1; }
  # The config can't open Linear or Slack, so their reason must not name it.
  out="$(AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$HOOK" <<< '{"session_id":"s1","tool_name":"mcp__claude_ai_Linear__save_issue","tool_input":{}}')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecisionReason | contains("hooks.json") | not' > /dev/null \
    || { echo "FAIL: the Linear deny reason must not name a file that can't open it, got $out"; exit 1; }
  echo "PASS: test_gh_deny_reason_names_the_config_file"
}

# The three adapters hand the hook a cwd and a Bash command: the same config decides there.
test_the_config_works_through_the_adapters() {
  local r sessions_dir a c want out payload got
  r="$(make_repo "$FULL_CONFIG")"
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  for a in codex cursor antigravity; do
    for want in allow deny; do
      c='gh pr merge 1 -R acme/app'; [ "$want" = allow ] || c='gh pr merge 1 -R other/app'
      case "$a" in
        codex) payload="$(jq -nc --arg c "$c" --arg d "$r" '{session_id:"s1",cwd:$d,hook_event_name:"PreToolUse",tool_name:"Bash",tool_input:{command:$c}}')" ;;
        cursor) payload="$(jq -nc --arg c "$c" --arg d "$r" '{conversation_id:"s1",hook_event_name:"beforeShellExecution",cwd:$d,command:$c}')" ;;
        antigravity) payload="$(jq -nc --arg c "$c" --arg d "$r" '{conversationId:"s1",hookEventName:"PreToolUse",cwd:$d,toolCall:{name:"run_command",args:{CommandLine:$c},id:"1"}}')" ;;
      esac
      out="$(AW_HOOK_COST_DISABLE=1 AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$ROOT/config/hooks/adapters/$a.sh" "$HOOK" <<< "$payload" 2> /dev/null)" || true
      # Codex gets no output for an allow (an ordinary call carries no bare allow).
      got="$(printf '%s' "${out:-null}" | jq -r '.hookSpecificOutput.permissionDecision? // .permission? // .decision? // "allow"')"
      [ "$got" = "$want" ] || { echo "FAIL: $a: expected $want for: $c -- got '$out'"; exit 1; }
    done
  done
  echo "PASS: test_the_config_works_through_the_adapters"
}

# The tool may run the command in a folder of its own, which the adapters don't pass on: without a named repo it is refused.
test_a_tools_own_folder_is_never_guessed() {
  local r o sessions_dir a payload out
  r="$(make_repo "$FULL_CONFIG")"
  o="$(make_repo "$FULL_CONFIG")"
  git -C "$o" remote set-url up https://github.com/other/app.git
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  for a in codex cursor antigravity; do
    case "$a" in
      codex) payload="$(jq -nc --arg d "$r" --arg o "$o" '{session_id:"s1",cwd:$d,hook_event_name:"PreToolUse",tool_name:"exec_command",tool_input:{cmd:"gh pr merge 1",workdir:$o}}')" ;;
      cursor) payload="$(jq -nc --arg d "$r" '{conversation_id:"s1",hook_event_name:"beforeShellExecution",cwd:"",workspace_roots:[$d],command:"gh pr merge 1"}')" ;;
      antigravity) payload="$(jq -nc --arg d "$r" --arg o "$o" '{conversationId:"s1",hookEventName:"PreToolUse",workspacePaths:[$d],toolCall:{name:"run_command",args:{CommandLine:"gh pr merge 1",Cwd:$o},id:"1"}}')" ;;
    esac
    out="$(cd "$r" && AW_HOOK_COST_DISABLE=1 AW_JUDGE_SESSIONS_DIR="$sessions_dir" bash "$ROOT/config/hooks/adapters/$a.sh" "$HOOK" <<< "$payload" 2> /dev/null)" || true
    [ "$(printf '%s' "${out:-null}" | jq -r '.hookSpecificOutput.permissionDecision? // .permission? // .decision? // "allow"')" = deny ] \
      || { echo "FAIL: $a: a command without a repo must be refused, got '$out'"; exit 1; }
  done
  echo "PASS: test_a_tools_own_folder_is_never_guessed"
}

# This repo's own file, against the JSON Schema: it is valid, and an entry the hook ignores is a finding.
test_this_repos_config_matches_its_schema() {
  local ajv cfg="$ROOT/.agentic-workflow/hooks.json" res
  jq -e '.version == 1 and (.externalWriteGuard.allowUnattended | length) > 0' "$cfg" > /dev/null \
    || { echo "FAIL: $cfg is missing or not in the shape the hook reads"; exit 1; }
  source "$ROOT/scripts/tests/repo-config-schema.sh"
  if ! ajv="$(repo_config_ajv_dir "$ROOT")"; then
    echo "ok - skip: the JSON Schema check needs node and Ajv (npm ci --prefix scripts)"; return 0
  fi
  res="$(repo_config_schema_check "$ajv" "$ROOT/schemas/repo-config/hooks.schema.json" "$cfg" '
    const change = (f) => { const c = JSON.parse(JSON.stringify(good)); f(c); return check(c); };
    console.log([check(good), change((c) => c.externalWriteGuard.allowUnattended.push("gh pr close")),
      change((c) => { delete c.externalWriteGuard.repo; }), change((c) => { c.version = 2; }), change((c) => { c.other = 1; })].join(","));
  ' 2>&1)" || true
  [ "$res" = "true,false,false,false,false" ] || { echo "FAIL: schema check: expected true,false,false,false,false, got $res"; exit 1; }
  echo "PASS: test_this_repos_config_matches_its_schema"
}

test_guard_never_invokes_judge() {
  grep -qE '(^|[^_a-zA-Z-])judge($| )' "$HOOK" && { echo "FAIL: external-write-guard.sh must be deterministic only — it must never call the judge binary"; exit 1; }
  echo "PASS: test_guard_never_invokes_judge"
}

test_auto_continued_plus_feature_branch_push_allows
test_auto_continued_plus_gh_pr_create_allows
test_no_auto_continue_plus_gh_pr_merge_allows
test_gh_pr_comment_and_review_are_gated
test_deny_reason_does_not_mention_push
test_auto_continued_but_unmatched_tool_always_allows_rf5
test_linear_save_is_matched_and_gated
test_slack_send_is_matched_and_gated
test_gh_pr_merge_is_matched_and_gated
test_aw_judge_child_gets_explicit_allow
test_corrupt_session_file_falls_back_to_allow
test_unreadable_session_file_falls_back_to_allow
test_guard_never_invokes_judge
test_a_meta_lane_is_never_denied_after_an_auto_continue
test_other_repo_is_refused
test_missing_or_broken_config_is_refused
test_unknown_entries_are_ignored
test_every_gh_command_in_a_call_must_be_allowed
test_a_target_that_cannot_be_told_is_refused
test_the_repos_config_allows_its_own_three_commands
test_changed_working_copy_does_not_count
test_the_config_works_through_the_adapters
test_a_fork_remote_beside_the_repo_changes_nothing
test_several_remotes_for_the_same_repo
test_a_command_without_a_repo_is_refused
test_a_missing_folder_is_refused
test_flags_around_the_merge_rules_are_refused
test_a_hash_hides_no_second_command
test_a_redirect_hides_no_second_command
test_an_unreadable_second_gh_command_is_refused
test_hidden_targets_are_refused
test_a_tools_own_folder_is_never_guessed
test_the_old_address_of_the_repo
test_the_refusal_names_the_cause
test_oversized_repo_gets_a_short_refusal
test_gh_deny_reason_names_the_config_file
test_this_repos_config_matches_its_schema
echo "All external-write-guard tests passed."
