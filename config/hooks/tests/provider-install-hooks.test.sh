#!/usr/bin/env bash
# Tests for providers/<name>/install-hooks.sh and the --provider flag on the
# scripts/install-*.sh lever installers and scripts/probe.sh.
# Run: bash config/hooks/tests/provider-install-hooks.test.sh
# Everything runs under a temp HOME — never the real ~/.claude, ~/.codex, ~/.cursor.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$DIR/../../.." && pwd)"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
unset ANTIGRAVITY_CONFIG_DIR ANTIGRAVITY_HOOKS_FILE AW_STATE_DIR AW_HOOKS_DIR CODEX_HOOKS_FILE CODEX_HOME CURSOR_HOOKS_FILE CLAUDE_SETTINGS_FILE CLAUDE_HOOKS_DIR CLAUDE_DIR SETTINGS_FILE TOOLKIT_DIR AW_DRY_RUN
BIN="$WORK/bin"; mkdir -p "$BIN"
printf '#!/usr/bin/env bash\nexit 0\n' > "$BIN/judge"; chmod +x "$BIN/judge"
export PATH="$BIN:$PATH"
q() { "$@" > /dev/null 2>&1; }

CODEX_FILE="$HOME/.codex/hooks.json"
CURSOR_FILE="$HOME/.cursor/hooks.json"
AWH="$HOME/.agentic-workflow/hooks"

# ---------------- codex base install ----------------
mkdir -p "$HOME/.codex"
echo '{"hooks":{"PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":"/usr/local/bin/theirs.sh"}]}]}}' > "$CODEX_FILE"
q bash "$ROOT/providers/codex/install-hooks.sh"
check "codex: scripts staged in ~/.agentic-workflow/hooks" "$([ -x "$AWH/block-destructive.sh" ] && [ -x "$AWH/adapters/codex.sh" ] && [ -f "$AWH/lib/locks.sh" ] && [ -f "$AWH/lib/failopen.sh" ] && echo y)" "y"
check "codex: image-paths.sh staged next to failopen.sh" "$([ -f "$AWH/lib/image-paths.sh" ] && echo y)" "y"
check "codex: kill-tree.sh staged next to failopen.sh" "$([ -f "$AWH/lib/kill-tree.sh" ] && echo y)" "y"
check "codex: 5 owned PreToolUse commands" "$(jq '[.hooks.PreToolUse[].hooks[].command | select(test("# aw:"))] | length' "$CODEX_FILE")" "5"
check "codex: commands go through the adapter" \
  "$(jq -r '.hooks.PreToolUse[].hooks[].command | select(endswith("# aw:block-destructive"))' "$CODEX_FILE")" \
  "'$AWH/adapters/codex.sh' '$AWH/block-destructive.sh' # aw:block-destructive"
check "codex: SessionStart git-context" "$(jq '[.hooks.SessionStart[].hooks[].command | select(test("# aw:git-context$"))] | length' "$CODEX_FILE")" "1"
check "codex: foreign hook kept first" "$(jq -r '.hooks.PreToolUse[0].hooks[0].command' "$CODEX_FILE")" "/usr/local/bin/theirs.sh"
snap="$(jq -Sc . "$CODEX_FILE")"
q bash "$ROOT/providers/codex/install-hooks.sh"
check "codex: reinstall is idempotent" "$(jq -Sc . "$CODEX_FILE")" "$snap"
# The installed entry really works end to end.
cmd="$(jq -r '.hooks.PreToolUse[].hooks[].command | select(endswith("# aw:block-destructive"))' "$CODEX_FILE")"
echo '{"hook_event_name":"PreToolUse","tool_name":"Bash","tool_input":{"command":"git clean -fd"},"cwd":"/tmp"}' | sh -c "$cmd" > /dev/null 2>&1; rc=$?
check "codex: installed command blocks git clean -f (exit 2)" "$rc" "2"
q bash "$ROOT/providers/codex/install-hooks.sh" --uninstall
check "codex: uninstall leaves only the foreign hook" "$(jq -c . "$CODEX_FILE")" '{"hooks":{"PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":"/usr/local/bin/theirs.sh"}]}]}}'

# ---------------- cursor base install ----------------
mkdir -p "$HOME/.cursor"
echo '{"version":1,"hooks":{"beforeShellExecution":[{"command":"./theirs.sh","matcher":"curl"}]}}' > "$CURSOR_FILE"
q bash "$ROOT/providers/cursor/install-hooks.sh"
check "cursor: 4 owned beforeShellExecution entries + foreign" "$(jq '.hooks.beforeShellExecution | length' "$CURSOR_FILE")" "5"
check "cursor: flat entry shape" \
  "$(jq -c '.hooks.beforeShellExecution[] | select(.command | endswith("# aw:detect-secrets"))' "$CURSOR_FILE")" \
  "$(jq -nc --arg c "'$AWH/adapters/cursor.sh' '$AWH/detect-secrets.sh' # aw:detect-secrets" '{command:$c}')"
check "cursor: rtk on preToolUse(Shell)" "$(jq -r '.hooks.preToolUse[] | select(.command | endswith("# aw:rtk-rewrite")) | .matcher' "$CURSOR_FILE")" "Shell"
check "cursor: sessionStart context hooks" "$(jq '.hooks.sessionStart | length' "$CURSOR_FILE")" "1"
check "cursor: version kept at 1" "$(jq '.version' "$CURSOR_FILE")" "1"
snap="$(jq -Sc . "$CURSOR_FILE")"
q bash "$ROOT/providers/cursor/install-hooks.sh"
check "cursor: reinstall is idempotent" "$(jq -Sc . "$CURSOR_FILE")" "$snap"
cmd="$(jq -r '.hooks.beforeShellExecution[] | select(.command | endswith("# aw:block-push-main")) | .command' "$CURSOR_FILE")"
out="$(echo '{"hook_event_name":"beforeShellExecution","command":"git push origin main","cwd":"/tmp"}' | sh -c "$cmd" 2>/dev/null)"
check "cursor: installed command denies push to main" "$(printf '%s' "$out" | jq -r '.permission')" "deny"
q bash "$ROOT/providers/cursor/install-hooks.sh" --uninstall
check "cursor: uninstall leaves only the foreign hook" "$(jq -c . "$CURSOR_FILE")" '{"version":1,"hooks":{"beforeShellExecution":[{"command":"./theirs.sh","matcher":"curl"}]}}'

# ---------------- claude base install (moved from setup.sh) ----------------
CD="$WORK/claude"; mkdir -p "$CD"; echo '{}' > "$CD/settings.json"
q env CLAUDE_DIR="$CD" bash "$ROOT/providers/claude/install-hooks.sh"
check "claude: Bash safety group" "$(jq -c '[.hooks.PreToolUse[] | select(.matcher=="Bash") | .hooks[].command]' "$CD/settings.json")" \
  '["~/.claude/hooks/block-destructive.sh","~/.claude/hooks/block-push-main.sh","~/.claude/hooks/block-worktree-add.sh","~/.claude/hooks/detect-secrets.sh","~/.claude/hooks/rtk-rewrite.sh"]'
check "claude: EnterWorktree|Agent worktree guard" "$(jq -c '[.hooks.PreToolUse[] | select(.matcher=="EnterWorktree|Agent") | .hooks[].command]' "$CD/settings.json")" \
  '["~/.claude/hooks/block-worktree-add.sh"]'
check "claude: SessionStart git-context" "$(jq -c '[.hooks.SessionStart[].hooks[].command]' "$CD/settings.json")" \
  '["~/.claude/hooks/git-context.sh"]'
check "claude: scripts copied to CLAUDE_DIR/hooks" "$([ -x "$CD/hooks/done-gate.sh" ] && echo y)" "y"
check "claude: HOOK-FAILOPEN logger installed next to the hooks" "$([ -f "$CD/hooks/lib/failopen.sh" ] && echo y)" "y"
# Hook cost records (issue 4256): the writer, the wrapper and the version stamp land next to the hooks; the safety group
# above stays unwrapped (its command lines are checked byte for byte).
check "claude: hook cost writer installed" "$([ -f "$CD/hooks/lib/hook-cost.sh" ] && [ -x "$CD/hooks/hook-run.sh" ] && echo y)" "y"
check "claude: lib/VERSION is a commit or unknown" "$(grep -cE '^([0-9a-f]{8}|unknown)$' "$CD/hooks/lib/VERSION" 2> /dev/null)" "1"
check "claude: no safety hook runs through the cost wrapper" "$(jq '[.. | .command? // empty | select(contains("hook-run.sh"))] | length' "$CD/settings.json")" "0"
check "claude: image-paths.sh installed next to failopen.sh" "$([ -f "$CD/hooks/lib/image-paths.sh" ] && echo y)" "y"
check "claude: kill-tree.sh installed next to failopen.sh" "$([ -f "$CD/hooks/lib/kill-tree.sh" ] && echo y)" "y"
snap="$(jq -Sc . "$CD/settings.json")"
q env CLAUDE_DIR="$CD" bash "$ROOT/providers/claude/install-hooks.sh"
check "claude: reinstall is idempotent" "$(jq -Sc . "$CD/settings.json")" "$snap"
check "claude: bridge-context.sh is not installed" "$([ -e "$CD/hooks/bridge-context.sh" ] && echo present || echo absent)" "absent"
q env CLAUDE_DIR="$CD" bash "$ROOT/providers/claude/install-hooks.sh" --uninstall
check "claude: uninstall removes the entries it wrote" "$(jq -c . "$CD/settings.json")" '{"hooks":{}}'

# Legacy bridge-context entry from an older install is removed on reinstall,
# including when it shares a group with a foreign command.
CL="$WORK/claude-legacy"; mkdir -p "$CL/hooks"
printf '#!/usr/bin/env bash\n' > "$CL/hooks/bridge-context.sh"
echo '{"hooks":{"SessionStart":[{"hooks":[{"type":"command","command":"~/.claude/hooks/bridge-context.sh"}]},{"hooks":[{"type":"command","command":"/opt/theirs.sh"},{"type":"command","command":"~/.claude/hooks/bridge-context.sh"}]}]}}' > "$CL/settings.json"
q env CLAUDE_DIR="$CL" bash "$ROOT/providers/claude/install-hooks.sh"
check "claude: legacy bridge-context entries removed, foreign kept" "$(jq -c '[.hooks.SessionStart[].hooks[].command]' "$CL/settings.json")" \
  '["/opt/theirs.sh","~/.claude/hooks/git-context.sh"]'
check "claude: legacy bridge-context.sh copy removed" "$([ -e "$CL/hooks/bridge-context.sh" ] && echo present || echo absent)" "absent"
snap="$(jq -Sc . "$CL/settings.json")"
q env CLAUDE_DIR="$CL" bash "$ROOT/providers/claude/install-hooks.sh"
check "claude: legacy cleanup is idempotent" "$(jq -Sc . "$CL/settings.json")" "$snap"

# ---------------- lever installers --provider ----------------
rm -f "$CODEX_FILE" "$CURSOR_FILE"
q bash "$ROOT/scripts/install-context-guard.sh" --provider codex
check "context-guard codex: PostToolUse .*" "$(jq -r '.hooks.PostToolUse[0].matcher' "$CODEX_FILE")" ".*"
q bash "$ROOT/scripts/install-context-guard.sh" --provider cursor
check "context-guard cursor: unsupported, nothing written" "$([ -f "$CURSOR_FILE" ] && echo written || echo none)" "none"

q bash "$ROOT/scripts/install-done-gate.sh" --provider codex
check "done-gate codex: Stop, timeout 25" "$(jq -c '.hooks.Stop[0].hooks[0].timeout' "$CODEX_FILE")" "25"
q bash "$ROOT/scripts/install-done-gate.sh" --provider cursor
check "done-gate cursor: stop" "$(jq -r '.hooks.stop[0].command | test("done-gate.sh.? # aw:done-gate$")' "$CURSOR_FILE")" "true"

q bash "$ROOT/scripts/install-scope-gate.sh" --provider codex
check "scope-gate codex: PreToolUse Agent matcher" "$(jq -r '.hooks.PreToolUse[] | select(.hooks[0].command | endswith("# aw:scope-gate")) | .matcher' "$CODEX_FILE")" '^(Agent|spawn_agent)$'
check "scope-gate codex: SubagentStart map" "$(jq '.hooks.SubagentStart | length' "$CODEX_FILE")" "1"
q bash "$ROOT/scripts/install-scope-gate.sh" --provider cursor
check "scope-gate cursor: subagentStart" "$(jq '.hooks.subagentStart | length' "$CURSOR_FILE")" "1"

q bash "$ROOT/scripts/install-external-write-guard.sh" --provider codex
check "external-write-guard codex: UserPromptSubmit turn-origin" "$(jq -r '.hooks.UserPromptSubmit[0].hooks[0].command | endswith("# aw:turn-origin")' "$CODEX_FILE")" "true"
q bash "$ROOT/scripts/install-external-write-guard.sh" --provider cursor
check "external-write-guard cursor: shell + MCP + prompt" \
  "$(jq -c '[.hooks.beforeShellExecution, .hooks.beforeMCPExecution, .hooks.beforeSubmitPrompt | length]' "$CURSOR_FILE")" "[1,1,1]"

q bash "$ROOT/scripts/install-judge-hooks.sh" --hook-only --provider codex
check "judge codex: UserPromptSubmit prompt-sort, timeout 10" "$(jq -c '[.hooks.UserPromptSubmit[].hooks[] | select(.command | endswith("# aw:prompt-sort")) | .timeout]' "$CODEX_FILE")" "[10]"
check "judge codex: prompt-sort runs through the adapter" "$(jq -r '.hooks.UserPromptSubmit[].hooks[] | select(.command | endswith("# aw:prompt-sort")) | .command | contains("adapters/codex.sh")' "$CODEX_FILE")" "true"
q bash "$ROOT/scripts/install-judge-hooks.sh" --hook-only --provider cursor
check "judge cursor: no prompt-sort (beforeSubmitPrompt cannot inject context)" "$(jq -r '[.hooks.beforeSubmitPrompt[]?.command | select(endswith("# aw:prompt-sort"))] | length' "$CURSOR_FILE")" "0"

# judge has no uninstaller: drop its entries so the lever-uninstall check below stays exact.
for f in "$CODEX_FILE" "$CURSOR_FILE"; do
  jq 'def keep: (.command // .hooks[0].command // "") | (endswith("# aw:judge-health") or endswith("# aw:prompt-sort")) | not;
      .hooks |= (with_entries(.value |= map(select(keep))) | with_entries(select(.value | length > 0)))' "$f" > "$f.tmp" && mv "$f.tmp" "$f"
done

snap_codex="$(jq -Sc . "$CODEX_FILE")"; snap_cursor="$(jq -Sc . "$CURSOR_FILE")"
q bash "$ROOT/scripts/install-wake-gating.sh" --provider codex
q bash "$ROOT/scripts/install-wake-gating.sh" --provider cursor
check "wake-gating: unsupported on codex/cursor, nothing written" "$(jq -Sc . "$CODEX_FILE")$(jq -Sc . "$CURSOR_FILE")" "$snap_codex$snap_cursor"

for s in context-guard done-gate scope-gate external-write-guard; do
  q bash "$ROOT/scripts/install-$s.sh" --provider codex --uninstall
  q bash "$ROOT/scripts/install-$s.sh" --uninstall --provider cursor
done
check "lever uninstall (codex) removes every owned entry" "$(jq -c . "$CODEX_FILE")" '{"hooks":{}}'
check "lever uninstall (cursor) removes every owned entry" "$(jq -c . "$CURSOR_FILE")" '{"hooks":{},"version":1}'

bash "$ROOT/scripts/install-done-gate.sh" --provider bogus > /dev/null 2>&1; rc=$?
check "unknown provider is rejected" "$rc" "1"

# ---------------- sindri-tasks (UserPromptSubmit fix-task hook) ----------------
: > /dev/null
echo '{"hooks":{}}' > "$CODEX_FILE"
q bash "$ROOT/scripts/install-sindri-hooks.sh" --provider codex
check "sindri-tasks codex: UserPromptSubmit through the adapter, timeout 4" "$(jq -c '[.hooks.UserPromptSubmit[].hooks[] | select(.command | endswith("# aw:sindri-tasks")) | [(.command | contains("adapters/codex.sh")), .timeout]]' "$CODEX_FILE")" "[[true,4]]"
check "sindri-tasks codex: nudge still on SessionStart" "$(jq '[.hooks.SessionStart[].hooks[].command | select(endswith("# aw:sindri-nudge"))] | length' "$CODEX_FILE")" "1"
check "sindri-tasks codex: script staged" "$([ -x "$AWH/sindri-tasks.sh" ] && echo y)" "y"
q bash "$ROOT/scripts/install-sindri-hooks.sh" --provider codex
check "sindri-tasks codex: idempotent" "$(jq '[.hooks.UserPromptSubmit[].hooks[] | select(.command | endswith("# aw:sindri-tasks"))] | length' "$CODEX_FILE")" "1"
q bash "$ROOT/scripts/install-sindri-hooks.sh" --provider cursor
check "sindri-tasks cursor: none (beforeSubmitPrompt cannot add context)" "$(jq -r '[.hooks.beforeSubmitPrompt[]?.command | select(endswith("# aw:sindri-tasks"))] | length' "$CURSOR_FILE")" "0"
check "sindri-tasks cursor: nudge installed" "$(jq -r '[.hooks.sessionStart[]?.command | select(endswith("# aw:sindri-nudge"))] | length' "$CURSOR_FILE")" "1"
CDS="$WORK/claude-sindri"; mkdir -p "$CDS"; echo '{}' > "$CDS/settings.json"
q env CLAUDE_SETTINGS_FILE="$CDS/settings.json" CLAUDE_HOOKS_DIR="$CDS/hooks" bash "$ROOT/scripts/install-sindri-hooks.sh"
check "sindri-tasks claude: UserPromptSubmit entry, timeout 4" "$(jq -c '[.hooks.UserPromptSubmit[].hooks[] | select(.command | endswith("# aw:sindri-tasks")) | .timeout]' "$CDS/settings.json")" "[4]"
check "sindri-tasks claude: script copied" "$([ -x "$CDS/hooks/sindri-tasks.sh" ] && echo y)" "y"
check "sindri-tasks claude: runs through the cost wrapper" "$(jq -r '.hooks.UserPromptSubmit[].hooks[] | select(.command | endswith("# aw:sindri-tasks")) | .command' "$CDS/settings.json")" \
  "$CDS/hooks/hook-run.sh aw:sindri-tasks $CDS/hooks/sindri-tasks.sh # aw:sindri-tasks"
check "sindri-nudge claude: runs through the cost wrapper" "$(jq -r '.hooks.SessionStart[].hooks[] | select(.command | endswith("# aw:sindri-nudge")) | .command' "$CDS/settings.json")" \
  "$CDS/hooks/hook-run.sh aw:sindri-nudge $CDS/hooks/sindri-nudge.sh # aw:sindri-nudge"
check "sindri claude: wrapper, writer and VERSION installed" "$([ -x "$CDS/hooks/hook-run.sh" ] && [ -f "$CDS/hooks/lib/hook-cost.sh" ] && [ -f "$CDS/hooks/lib/VERSION" ] && echo y)" "y"
# The wrapped command runs: a SessionStart through it records one line and passes the hook's exit code through.
printf '{"hook_event_name":"SessionStart","session_id":"sess-pih"}' \
  | env AW_STATE_DIR="$WORK/state-pih" sh -c "$(jq -r '.hooks.SessionStart[].hooks[] | select(.command | endswith("# aw:sindri-nudge")) | .command' "$CDS/settings.json")" > /dev/null 2>&1
check "sindri-nudge claude: the wrapped command records one line" "$(wc -l < "$WORK/state-pih/hook-costs/sess-pih.jsonl" 2> /dev/null | tr -d ' ')" "1"
q env CLAUDE_SETTINGS_FILE="$CDS/settings.json" CLAUDE_HOOKS_DIR="$CDS/hooks" bash "$ROOT/scripts/install-sindri-hooks.sh"
check "sindri claude: a reinstall keeps one wrapped entry" "$(jq '[.. | .command? // empty | select(endswith("# aw:sindri-tasks"))] | length' "$CDS/settings.json")" "1"

# The cost wrapper on Claude: the listed hooks only (docs/hooks/hook-costs.md "Which Claude hooks are wrapped").
CDW="$WORK/claude-wrap"; mkdir -p "$CDW"; echo '{}' > "$CDW/settings.json"
for inst in install-done-gate install-scope-gate install-trait-check install-external-write-guard install-judge-hooks install-wake-gating install-retry-guard install-dup-script-guard; do
  q env CLAUDE_SETTINGS_FILE="$CDW/settings.json" CLAUDE_HOOKS_DIR="$CDW/hooks" AW_STATE_DIR="$WORK/state-wrap" bash "$ROOT/scripts/$inst.sh"
done
wrapped_ids() { jq -r '[.. | .command? // empty | select(contains("/hook-run.sh ")) | capture("# (?<id>aw:[a-z-]+)$").id] | sort | unique | join(" ")' "$CDW/settings.json"; }
bare_ids() { jq -r '[.. | .command? // empty | select(contains("/hook-run.sh ") | not) | capture("# (?<id>aw:[a-z-]+)$").id] | sort | unique | join(" ")' "$CDW/settings.json"; }
check "claude levers: wrapped ids" "$(wrapped_ids)" "aw:done-gate aw:judge-health aw:prompt-sort aw:scope-gate aw:send-gate aw:trait-check-edit aw:trait-check-stop aw:turn-origin"
check "claude levers: per-tool and policy hooks stay bare" "$(bare_ids)" \
  "aw:done-gate-annotate aw:dup-script-gate aw:external-write-guard aw:outbox-flush aw:record-teammate-name aw:retry-gate aw:retry-record aw:subagent-start-map"
check "claude levers: each wrapped command names its own script" \
  "$(jq -r '[.. | .command? // empty | select(contains("/hook-run.sh ")) | test("/hook-run\\.sh aw:[a-z-]+ /[^ ]+/[a-z-]+\\.sh # aw:[a-z-]+$")] | all' "$CDW/settings.json")" "true"
# The shapes the sandbox's dropped-hook filter matches (tests/fixtures/hooks/installed-commands.json); DroppedHooksTests reads the same file (#4712).
SHAPES="$ROOT/tests/fixtures/hooks/installed-commands.json"
for id in $(jq -r '.dropped | keys[]' "$SHAPES"); do
  check "claude levers: $id is installed in its fixture shape" \
    "$(jq -r --arg t "# aw:$id" '[.. | .command? // empty | select(endswith($t))] | unique | join("\n")' "$CDW/settings.json")" \
    "$(jq -r --arg id "$id" --arg h "$CDW/hooks" '.shapes[.dropped[$id]] | gsub("<hooks>"; $h) | gsub("<id>"; $id)' "$SHAPES")"
done
check "claude levers: done-gate keeps its timeout" "$(jq -r '.hooks.Stop[].hooks[] | select(.command | endswith("# aw:done-gate")) | .timeout' "$CDW/settings.json")" "25"
check "sindri-tasks dry run names the hook" "$(AW_DRY_RUN=1 bash "$ROOT/scripts/install-sindri-hooks.sh" --provider codex | grep -c 'sindri-tasks')" "1"

# ---------------- probe --provider ----------------
rm -f "$CODEX_FILE" "$CURSOR_FILE"
q bash "$ROOT/scripts/probe.sh" --provider codex on
check "probe codex: no TeammateIdle" "$(jq '.hooks | has("TeammateIdle")' "$CODEX_FILE")" "false"
check "probe codex: logs under probe/codex" "$(jq -r '.hooks.Stop[0].hooks[0].command' "$CODEX_FILE")" "$AWH/probe-log.sh Stop codex # aw:probe"
check "probe codex: status lists events" "$(bash "$ROOT/scripts/probe.sh" --provider codex status | wc -l | tr -d ' ')" "6"
q bash "$ROOT/scripts/probe.sh" --provider codex off
check "probe codex: off removes everything" "$(jq -c . "$CODEX_FILE")" '{"hooks":{}}'
q bash "$ROOT/scripts/probe.sh" --provider cursor on
check "probe cursor: raw adapter entry" "$(jq -r '.hooks.stop[0].command' "$CURSOR_FILE")" "$AWH/adapters/cursor.sh --raw --event stop $AWH/probe-log.sh stop cursor # aw:probe"
check "probe cursor: preToolUse matcher Task" "$(jq -r '.hooks.preToolUse[0].matcher' "$CURSOR_FILE")" "Task"
q bash "$ROOT/scripts/probe.sh" --provider cursor off
check "probe cursor: off removes everything" "$(jq -c '.hooks' "$CURSOR_FILE")" '{}'
check "probe claude (default) untouched by provider runs" "$([ -e "$HOME/.claude/settings.json" ] && echo touched || echo untouched)" "untouched"

# ---------------- antigravity (named hooks in ~/.gemini/config/hooks.json) ----------------
AGY_FILE="$HOME/.gemini/config/hooks.json"
mkdir -p "$HOME/.gemini/config"
echo '{"theirs":{"PreToolUse":[{"matcher":"run_command","hooks":[{"type":"command","command":"./theirs.sh"}]}]}}' > "$AGY_FILE"
q bash "$ROOT/providers/antigravity/install-hooks.sh"
check "antigravity: one named hook per owned script" \
  "$(jq -r '[keys[] | select(startswith("aw:"))] | sort | join(",")' "$AGY_FILE")" \
  "aw:block-destructive,aw:block-push-main,aw:block-worktree-add,aw:detect-secrets,aw:evolution-agy,aw:git-context,aw:rtk-rewrite"
check "antigravity: PreToolUse entry on run_command through the adapter" \
  "$(jq -c '."aw:block-destructive".PreToolUse' "$AGY_FILE")" \
  "$(jq -nc --arg c "'$AWH/adapters/antigravity.sh' '$AWH/block-destructive.sh' # aw:block-destructive" '[{matcher:"run_command",hooks:[{type:"command",command:$c}]}]')"
check "antigravity: SessionStart has no matcher group" "$(jq -r '."aw:git-context".SessionStart[0] | has("matcher")' "$AGY_FILE")" "false"
check "antigravity: foreign hook kept" "$(jq -c '.theirs' "$AGY_FILE")" '{"PreToolUse":[{"matcher":"run_command","hooks":[{"type":"command","command":"./theirs.sh"}]}]}'
snap="$(jq -Sc . "$AGY_FILE")"
q bash "$ROOT/providers/antigravity/install-hooks.sh"
check "antigravity: reinstall is idempotent" "$(jq -Sc . "$AGY_FILE")" "$snap"
cmd="$(jq -r '."aw:block-push-main".PreToolUse[0].hooks[0].command' "$AGY_FILE")"
out="$(jq -nc --arg cwd "$WORK" '{conversationId:"c",cwd:$cwd,hookEventName:"PreToolUse",toolCall:{id:"1",name:"run_command",args:{CommandLine:"git push origin main"}}}' | sh -c "$cmd" 2> /dev/null)"
check "antigravity: installed command denies push to main" "$(printf '%s' "$out" | jq -r .decision)" "deny"
q bash "$ROOT/providers/antigravity/install-hooks.sh" --uninstall
check "antigravity: uninstall leaves only the foreign hook" "$(jq -c . "$AGY_FILE")" '{"theirs":{"PreToolUse":[{"matcher":"run_command","hooks":[{"type":"command","command":"./theirs.sh"}]}]}}'

# Antigravity lever hooks: judge-health + sindri-nudge (SessionStart), done-gate (Stop), external-write-guard (PreToolUse) +
# turn-origin (PreInvocation). Others stay refused for antigravity.
q bash "$ROOT/providers/antigravity/install-hooks.sh"
for s in install-judge-hooks install-sindri-hooks install-done-gate install-external-write-guard; do
  q bash "$ROOT/scripts/$s.sh" --provider antigravity
done
check "antigravity levers: named hooks added" \
  "$(jq -r '[keys[] | select(startswith("aw:"))] | sort | join(",")' "$AGY_FILE")" \
  "aw:block-destructive,aw:block-push-main,aw:block-worktree-add,aw:detect-secrets,aw:done-gate,aw:evolution-agy,aw:external-write-guard,aw:git-context,aw:judge-health,aw:rtk-rewrite,aw:sindri-nudge,aw:turn-origin"
check "antigravity levers: judge-health and sindri-nudge are bare SessionStart handlers" \
  "$(jq -c '[."aw:judge-health".SessionStart[0].command, ."aw:sindri-nudge".SessionStart[0].command | endswith("# aw:judge-health") or endswith("# aw:sindri-nudge")]' "$AGY_FILE")" "[true,true]"
check "antigravity levers: done-gate on Stop with a 25s timeout" "$(jq -c '."aw:done-gate".Stop[0].timeout' "$AGY_FILE")" "25"
check "antigravity levers: external-write-guard matches every tool" "$(jq -r '."aw:external-write-guard".PreToolUse[0].matcher' "$AGY_FILE")" "*"
check "antigravity levers: turn-origin runs on PreInvocation" "$(jq -r '."aw:turn-origin" | keys | join(",")' "$AGY_FILE")" "PreInvocation"
check "antigravity levers: no UserPromptSubmit lever (prompt-sort, sindri-tasks) installed" \
  "$(jq -r '[.[] | keys[]] | map(select(. == "UserPromptSubmit")) | length' "$AGY_FILE")" "0"
snap="$(jq -Sc . "$AGY_FILE")"
for s in install-judge-hooks install-sindri-hooks install-done-gate install-external-write-guard; do
  q bash "$ROOT/scripts/$s.sh" --provider antigravity
done
check "antigravity levers: reinstall is idempotent" "$(jq -Sc . "$AGY_FILE")" "$snap"
check "antigravity levers: an unmapped lever installer still refuses antigravity" "$(bash "$ROOT/scripts/install-retry-guard.sh" --provider antigravity > /dev/null 2>&1; echo $?)" "1"
for s in install-done-gate install-external-write-guard; do q bash "$ROOT/scripts/$s.sh" --provider antigravity --uninstall; done
check "antigravity levers: uninstall drops done-gate, external-write-guard and turn-origin" \
  "$(jq -r '[keys[] | select(. == "aw:done-gate" or . == "aw:external-write-guard" or . == "aw:turn-origin")] | length' "$AGY_FILE")" "0"
q bash "$ROOT/providers/antigravity/install-hooks.sh" --uninstall
jq 'del(."aw:judge-health", ."aw:sindri-nudge")' "$AGY_FILE" > "$AGY_FILE.tmp" && mv "$AGY_FILE.tmp" "$AGY_FILE"

# Upgrade removes Prism's startup and prompt hooks, including mixed groups.
# Fresh-install assertions cannot catch stale commands surviving an upgrade.
for provider in claude codex cursor antigravity; do
  UPGRADE="$WORK/upgrade-$provider"
  mkdir -p "$UPGRADE/hooks"
  printf 'retired hook\n' > "$UPGRADE/hooks/prism-context.sh"
  config="$UPGRADE/hooks.json"
  if [ "$provider" = antigravity ]; then
    echo '{"prism-context":{"SessionStart":[{"type":"command","command":"~/.gemini/hooks/prism-context.sh"}]},"mine":{"enabled":true,"SessionStart":[{"type":"command","command":"keep-start","timeout":9},{"type":"command","command":"old # aw:prism-context"}],"PreInvocation":[{"type":"command","command":"python3 /home/user/.gemini/hooks/prism-route/on_prompt.py --v3"},{"type":"command","command":"keep-prompt"}]}}' > "$config"
  elif [ "$provider" = cursor ]; then
    echo '{"version":1,"hooks":{"sessionStart":[{"command":"old # aw:prism-context"},{"command":"keep-start","timeout":9}],"beforeSubmitPrompt":[{"command":"python3 /home/user/.cursor/hooks/prism-route/on_prompt.py --v3"},{"command":"keep-prompt"}]}}' > "$config"
  else
    echo '{"hooks":{"SessionStart":[{"matcher":"startup","hooks":[{"type":"command","command":"~/.claude/hooks/prism-context.sh"},{"type":"command","command":"python3 /home/user/.codex/hooks/prism-route/on_prompt.py --v5"},{"type":"command","command":"keep-start","timeout":9}]}],"UserPromptSubmit":[{"hooks":[{"type":"command","command":"python3 /home/user/.claude/hooks/prism-route/on_prompt.py --v3"},{"type":"command","command":"keep-prompt"}]}]}}' > "$config"
  fi
  before="$(cat "$config")"
  q env AW_DRY_RUN=1 SETTINGS_FILE="$config" CLAUDE_DIR="$UPGRADE" CODEX_HOOKS_FILE="$config" CURSOR_HOOKS_FILE="$config" ANTIGRAVITY_HOOKS_FILE="$config" AW_HOOKS_DIR="$UPGRADE/hooks" bash "$ROOT/providers/$provider/install-hooks.sh"
  check "$provider: retirement dry-run succeeds" "$?" "0"
  check "$provider: retirement dry-run leaves settings unchanged" "$(cat "$config")" "$before"
  q env SETTINGS_FILE="$config" CLAUDE_DIR="$UPGRADE" CODEX_HOOKS_FILE="$config" CURSOR_HOOKS_FILE="$config" ANTIGRAVITY_HOOKS_FILE="$config" AW_HOOKS_DIR="$UPGRADE/hooks" bash "$ROOT/providers/$provider/install-hooks.sh"
  check "$provider: upgrade succeeds" "$?" "0"
  check "$provider: upgrade removes Prism commands" "$(jq '[.. | objects | .command? // empty | select(contains("prism"))] | length' "$config")" "0"
  check "$provider: upgrade preserves unrelated hooks and timeout" "$(jq '[.. | objects | select(.command? == "keep-start" and .timeout == 9), select(.command? == "keep-prompt")] | length' "$config")" "2"
  check "$provider: upgrade removes retired script" "$([ -e "$UPGRADE/hooks/prism-context.sh" ] && echo exists || echo absent)" "absent"
done
check "antigravity: a named hook left empty by the retire is dropped" "$(jq -r 'has("prism-context")' "$WORK/upgrade-antigravity/hooks.json")" "false"


exit "$fail"
