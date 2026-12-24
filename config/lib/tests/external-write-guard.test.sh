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
  for cfg in '' '{not json' '[]' '"gh pr merge"' '{}' '{"version":1}' \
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
           'GH_REPO=other/app gh pr merge 1' 'export GH_HOST=ghe.example.com; gh pr merge 1 -R acme/app' 'cd /elsewhere && gh pr merge 1' \
           'gh repo set-default other/app; gh pr merge 1' 'xargs gh pr merge < prs' 'eval "gh pr merge 1 -R acme/app"' \
           "gh pr merge 1 -R acme/app -b 'open" $'gh pr comment 1 -R acme/app -F - <<EOF\nhi\nEOF' 'echo "gh pr merge"' \
           "gh pr merge 1 -R 'acme/app other/app'" 'gh pr merge "1" -R "acme/app;x"'; do
    expect_in deny "$r" "$c" "a target the hook can't read is refused"
  done
  # No repo named, and the checkout has two: gh's own choice can't be read from here.
  git -C "$r" remote add fork https://github.com/someone/app.git
  expect_in deny "$r" 'gh pr merge 1' "no repo named and two remotes"
  git -C "$r" remote remove fork
  git -C "$r" config remote.up.gh-resolved other/app
  expect_in deny "$r" 'gh pr merge 1' "gh's default repo is another one"
  (export GH_REPO=other/app; expect_in deny "$(make_repo "$FULL_CONFIG")" 'gh pr merge 1' "GH_REPO names another repo") || exit 1
  (export GH_HOST=ghe.example.com; expect_in deny "$(make_repo "$FULL_CONFIG")" 'gh pr merge 1 -R acme/app' "GH_HOST names another host") || exit 1
  echo "PASS: test_a_target_that_cannot_be_told_is_refused"
}

test_the_repos_config_allows_its_own_three_commands() {
  local r c url
  r="$(make_repo "$FULL_CONFIG")"
  # shellcheck disable=SC2016
  for c in 'gh pr merge 123 --squash --delete-branch -R acme/app' 'gh pr comment 1 -b hi -R acme/app' 'gh pr review 1 --approve --repo acme/app' \
           'gh pr merge 1' 'gh pr merge' 'gh pr merge 1 -sd -R Acme/App' 'gh pr merge 1 -Racme/app' 'gh pr merge 1 --repo=github.com/acme/app' \
           'gh pr merge https://github.com/acme/app/pull/1 --squash' 'gh pr merge https://github.com/acme/app/pull/1#issuecomment-2' \
           'cd /elsewhere && gh pr merge 1 -R acme/app' 'gh pr merge 1 -R acme/app 2>&1 | tail -3' 'gh pr merge 1 -R acme/app > out.txt; echo $?' \
           "gh pr comment 1 -R acme/app --body 'see https://github.com/other/app/pull/9; costs \$5 & \"more\"'" \
           "gh pr comment 1 -R acme/app -b 'I ran gh pr merge 2 -R other/app by hand'" 'gh pr comment 1 -R acme/app --body-file /tmp/b.md' \
           $'gh pr merge 1 \\\n  -R acme/app' $'gh pr merge 1 -R acme/app\ngh pr review 2 -c -b ok -R acme/app' \
           'gh pr merge 1 --match-head-commit abc123 -R acme/app # gh pr merge 2'; do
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
  expect_in allow "$r" 'gh pr merge 1' "two remotes, one repo: no -R needed"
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

test_gh_deny_reason_names_the_config_file() {
  local sessions_dir out
  sessions_dir="$(mktemp -d)"
  write_session_with_auto_continue "$sessions_dir" "s1"
  out="$(run_guard "$sessions_dir" 'gh pr merge 123')"
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecisionReason | contains(".agentic-workflow/hooks.json")' > /dev/null \
    || { echo "FAIL: the gh deny reason must name the config file, got $out"; exit 1; }
  # An unattended session reads only this text: it must say how to write the command.
  echo "$out" | jq -e '.hookSpecificOutput.permissionDecisionReason | contains("-R owner/name") and contains("no variables") and contains("--body-file")' > /dev/null \
    || { echo "FAIL: the gh deny reason must say what a plain command is, got $out"; exit 1; }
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

# This repo's own file, against the JSON Schema: it is valid, and an entry the hook ignores is a finding.
test_this_repos_config_matches_its_schema() {
  local d ajv="" cfg="$ROOT/.agentic-workflow/hooks.json" res
  jq -e '.version == 1 and (.externalWriteGuard.allowUnattended | length) > 0' "$cfg" > /dev/null \
    || { echo "FAIL: $cfg is missing or not in the shape the hook reads"; exit 1; }
  for d in "$ROOT/scripts/node_modules" "$(git -C "$ROOT" worktree list --porcelain 2> /dev/null | sed -n '1s/^worktree //p')/scripts/node_modules"; do
    if [ -d "$d/ajv" ]; then ajv="$d"; break; fi
  done
  if [ -z "$ajv" ] || ! command -v node > /dev/null 2>&1; then
    echo "ok - skip: the JSON Schema check needs node and Ajv (npm ci --prefix scripts)"; return 0
  fi
  res="$(node -e '
    const { createRequire } = require("module"); const req = createRequire(process.argv[1] + "/");
    const Ajv = req("ajv/dist/2020").default; const fs = require("fs");
    const check = new Ajv({ allErrors: true }).compile(JSON.parse(fs.readFileSync(process.argv[2])));
    const good = JSON.parse(fs.readFileSync(process.argv[3]));
    const change = (f) => { const c = JSON.parse(JSON.stringify(good)); f(c); return check(c); };
    console.log([check(good), change((c) => c.externalWriteGuard.allowUnattended.push("gh pr close")),
      change((c) => { delete c.externalWriteGuard.repo; }), change((c) => { c.version = 2; }), change((c) => { c.other = 1; })].join(","));
  ' "$ajv" "$ROOT/schemas/repo-config/hooks.schema.json" "$cfg" 2>&1)" || true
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
test_gh_deny_reason_names_the_config_file
test_this_repos_config_matches_its_schema
echo "All external-write-guard tests passed."
