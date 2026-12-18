#!/usr/bin/env bash
# Tests for config/hooks/adapters/antigravity.sh. Run: bash config/hooks/tests/antigravity-adapter.test.sh
# Payloads follow the shapes a live `agy` 1.x run sent on 2026-12-08 (camelCase: conversationId, cwd, workspacePaths,
# hookEventName, toolCall {name, args, id}). The adapter must always exit 0, and on PreToolUse always print a decision:
# agy denies the tool when a PreToolUse hook prints {} or nothing. Runs under a temp HOME.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOKS="$(cd "$DIR/.." && pwd)"
ADAPTER="$HOOKS/adapters/antigravity.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$WORK/state"
unset AW_JUDGE_CHILD
for v in $(compgen -e | grep '^AW_META_'); do unset "$v"; done

BIN="$WORK/bin"; mkdir -p "$BIN"
# rtk stub: `rtk rewrite <cmd>` prints the rewrite for git commands, exits 1 otherwise.
cat > "$BIN/rtk" <<'STUB'
#!/usr/bin/env bash
if [ "${1:-}" = rewrite ]; then case "${2:-}" in git*) echo "rtk $2"; exit 0 ;; esac; exit 1; fi
exit 0
STUB
chmod +x "$BIN/rtk"
export PATH="$BIN:$PATH"

REPO="$WORK/repo"; mkdir -p "$REPO"; git -C "$REPO" init -q; git -C "$REPO" commit -q --allow-empty -m init

pre() { # pre <command-line> — a PreToolUse run_command payload; the command goes through a file, since Linux caps one argv string at 128 KB
  printf '%s' "$1" > "$WORK/pre-cmd"
  jq -nc --rawfile c "$WORK/pre-cmd" --arg cwd "$REPO" '{conversationId: "c-1", cwd: $cwd, workspacePaths: [$cwd],
    hookEventName: "PreToolUse", stepIdx: 2, toolCall: {id: "call_1", name: "run_command",
    args: {CommandLine: $c, WaitMsBeforeAsync: 5000, toolSummary: "x"}}}'
}
run() { OUT="$(printf '%s' "$1" | bash "$ADAPTER" "${@:2}" 2> "$WORK/err")"; RC=$?; }

run "$(pre 'rm -rf /')" "$HOOKS/block-destructive.sh"
check "rm -rf: exit 0" "$RC" "0"
check "rm -rf: decision deny" "$(printf '%s' "$OUT" | jq -r .decision)" "deny"
check "rm -rf: reason names the block" "$(printf '%s' "$OUT" | jq -r '.reason | test("BLOCKED")')" "true"

run "$(pre 'ls -la')" "$HOOKS/block-destructive.sh"
check "ls: explicit allow (never {})" "$OUT" '{"decision":"allow"}'

run "$(pre 'rm -rf /')" "block-destructive.sh" "#" "aw:block-destructive"
check "bare script name + trailing owner tag" "$(printf '%s' "$OUT" | jq -r .decision)" "deny"

run "$(pre 'git push origin main')" "$HOOKS/block-push-main.sh"
check "push to main: deny" "$(printf '%s' "$OUT" | jq -r .decision)" "deny"

cat > "$BIN/clove" <<'STUB'
#!/usr/bin/env bash
printf '{"name":"repo","golden":{"generation":1}}\n'
STUB
chmod +x "$BIN/clove"
run "$(pre 'git worktree add ../wt feat/x')" "$HOOKS/block-worktree-add.sh"
check "worktree add in clove repo: deny" "$(printf '%s' "$OUT" | jq -r .decision)" "deny"
check "worktree add in clove repo: reason names clove new" "$(printf '%s' "$OUT" | jq -r '.reason | test("clove new")')" "true"
rm -f "$BIN/clove"

# A Sindri-profiled repo (REPO is a top-level repos[].path of the live profile): git worktree add and clove new are
# denied with the sindri worktree create redirect; AW_SINDRI_DISABLE=1 drops back to the clove-only rule (no clove here).
mkdir -p "$AW_STATE_DIR/sindri-app/profile"
printf 'repos:\n  - name: repo\n    path: %s\n' "$REPO" > "$AW_STATE_DIR/sindri-app/profile/profile.yaml"
run "$(pre 'git worktree add -b feat/x ../wt')" "$HOOKS/block-worktree-add.sh"
check "worktree add in a profiled repo: deny" "$(printf '%s' "$OUT" | jq -r .decision)" "deny"
check "worktree add in a profiled repo: reason names sindri worktree create" "$(printf '%s' "$OUT" | jq -r '.reason | test("sindri worktree create <branch> --json")')" "true"
run "$(pre 'clove new feat/x --json')" "$HOOKS/block-worktree-add.sh"
check "clove new in a profiled repo: deny" "$(printf '%s' "$OUT" | jq -r .decision)" "deny"
OUT="$(pre 'git worktree add -b feat/x ../wt' | AW_SINDRI_DISABLE=1 bash "$ADAPTER" "$HOOKS/block-worktree-add.sh" 2> "$WORK/err")"
check "AW_SINDRI_DISABLE=1, no clove: allow" "$OUT" '{"decision":"allow"}'
run "$(pre 'git worktree add -b bugfix/x-a1 ../wt HEAD')" "$HOOKS/block-worktree-add.sh"
check "worktree add with a start point in a profiled repo: deny (#5154)" "$(printf '%s' "$OUT" | jq -r .decision)" "deny"
check "worktree add with a start point in a profiled repo: reason names --base" "$(printf '%s' "$OUT" | jq -r '.reason | test("--base <ref>")')" "true"
rm -rf "$AW_STATE_DIR/sindri-app"

if [ -f "$HOOKS/rtk-rewrite.sh" ]; then
  run "$(pre 'git status')" "$HOOKS/rtk-rewrite.sh"
  check "rtk: allow" "$(printf '%s' "$OUT" | jq -r .decision)" "allow"
  check "rtk: overwrite.CommandLine carries the rewrite" "$(printf '%s' "$OUT" | jq -r '.overwrite.CommandLine // "none"')" "rtk git status"
fi

# A tool other than run_command keeps its name and args.
OTHER="$(jq -nc --arg cwd "$REPO" '{conversationId: "c-1", cwd: $cwd, hookEventName: "PreToolUse",
  toolCall: {id: "call_2", name: "view_file", args: {AbsolutePath: "/etc/hosts"}}}')"
run "$OTHER" "$HOOKS/block-destructive.sh"
check "view_file: allow" "$OUT" '{"decision":"allow"}'

# Fail-open paths still print a decision.
run "$(pre 'ls')" "$HOOKS/does-not-exist.sh"
check "missing hook script: allow" "$OUT" '{"decision":"allow"}'
run "not json" --event PreToolUse "$HOOKS/block-destructive.sh"
check "unparsable payload: allow" "$OUT" '{"decision":"allow"}'
OUT="$(printf '%s' "$(pre ls)" | bash "$ADAPTER" --event PreToolUse 2> /dev/null)"
check "no hook script argument: allow" "$OUT" '{"decision":"allow"}'

# A hook that crashes (exit other than 0 or 2) fails open.
printf '#!/usr/bin/env bash\nexit 7\n' > "$WORK/crash.sh"
run "$(pre ls)" "$WORK/crash.sh"
check "crashing hook: allow" "$OUT" '{"decision":"allow"}'

# A hook that asks.
printf '#!/usr/bin/env bash\necho %s\n' "'{\"hookSpecificOutput\":{\"permissionDecision\":\"ask\",\"permissionDecisionReason\":\"sure?\"}}'" > "$WORK/ask.sh"
run "$(pre ls)" "$WORK/ask.sh"
check "ask: decision ask with reason" "$OUT" '{"decision":"ask","reason":"sure?"}'

# The hook sees the Claude shape: tool_name Bash, tool_input.command, session_id, cwd.
cat > "$WORK/capture.sh" <<'CAP'
#!/usr/bin/env bash
cat > "$CAPTURE_OUT"; exit 0
CAP
export CAPTURE_OUT="$WORK/seen.json"
run "$(pre 'echo hi')" "$WORK/capture.sh"
check "normalized: tool_name" "$(jq -r .tool_name "$CAPTURE_OUT")" "Bash"
check "normalized: command" "$(jq -r .tool_input.command "$CAPTURE_OUT")" "echo hi"
check "normalized: session_id" "$(jq -r .session_id "$CAPTURE_OUT")" "c-1"
check "normalized: hook_event_name first" "$(jq -r 'keys_unsorted[0:2] | join(",")' "$CAPTURE_OUT")" "session_id,hook_event_name"
check "normalized: transcript_path dropped" "$(jq -r .transcript_path "$CAPTURE_OUT")" "null"

# A 200 KB command still reaches the hook and gets a decision (#4300: nothing payload-sized on argv).
BIG="rm -rf / $(head -c 200000 /dev/zero | tr '\0' a)"
run "$(pre "$BIG")" "$HOOKS/block-destructive.sh"
check "200 KB command: still denied" "$(printf '%s' "$OUT" | jq -r .decision)" "deny"

# SessionStart: plain stdout becomes an injected system message.
START="$(jq -nc --arg cwd "$REPO" '{conversationId: "c-1", cwd: $cwd, hookEventName: "SessionStart", workspacePaths: [$cwd]}')"
run "$START" "$HOOKS/git-context.sh"
check "SessionStart: exit 0" "$RC" "0"
check "SessionStart: git context injected" \
  "$(printf '%s' "$OUT" | jq -r '.injectSteps[0].systemMessage.systemMessage | test("Branch")')" "true"
printf '#!/usr/bin/env bash\nexit 0\n' > "$WORK/quiet.sh"
run "$START" "$WORK/quiet.sh"
check "SessionStart: no output -> {}" "$OUT" "{}"

# PreInvocation: only the first model call of a turn runs the hook (as UserPromptSubmit with the prompt).
INV() { jq -nc --arg cwd "$REPO" --argjson n "$1" '{conversationId: "c-1", cwd: $cwd, hookEventName: "PreInvocation",
  invocationNum: $n, lastUserInput: "fix the test"}'; }
rm -f "$CAPTURE_OUT"
run "$(INV 0)" "$WORK/capture.sh"
check "PreInvocation 0: event" "$(jq -r .hook_event_name "$CAPTURE_OUT")" "UserPromptSubmit"
check "PreInvocation 0: prompt" "$(jq -r .prompt "$CAPTURE_OUT")" "fix the test"
rm -f "$CAPTURE_OUT"
run "$(INV 3)" "$WORK/capture.sh"
check "PreInvocation 3: hook not run" "$([ -f "$CAPTURE_OUT" ] && echo ran || echo skipped)" "skipped"
check "PreInvocation 3: {}" "$OUT" "{}"

# Stop: continuationActive -> stop_hook_active; output {}.
STOP="$(jq -nc --arg cwd "$REPO" '{conversationId: "c-1", cwd: $cwd, hookEventName: "Stop", continuationActive: true}')"
run "$STOP" "$WORK/capture.sh"
check "Stop: stop_hook_active" "$(jq -r .stop_hook_active "$CAPTURE_OUT")" "true"
check "Stop: {}" "$OUT" "{}"

[ "$fail" = 0 ] && echo "all antigravity adapter tests passed"
exit "$fail"
