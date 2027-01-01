#!/usr/bin/env bash
# Tests for config/hooks/fleet-state.sh (id aw:fleet; session collector CO-1, spec 2026-10-16-sindri-session-collector-design.md 5.4).
# Run: bash config/hooks/tests/fleet-state.test.sh   Everything runs under a temp HOME; nothing real is touched.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO="$(cd "$DIR/../../.." && pwd)"
HOOK="$REPO/config/hooks/fleet-state.sh"
FIX="$REPO/tests/fixtures/fleet-input/claude-code"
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
export AW_FLEET_DIR="$WORK/fleet"
unset AW_JUDGE_CHILD AW_FLEET_DISABLE AW_HOOK_PROVIDER REX_BLOCK AW_META_TEAM AW_META_LANE TERM_PROGRAM
SID="3970893f-1c2d-4e5f-8a9b-0c1d2e3f4a5b"
FILE="$AW_FLEET_DIR/claude-code/$SID.json"

# Ajv comes from scripts/node_modules (a dev dependency of scripts/), installed once under a lock.
# shellcheck source=../../../scripts/lib/ensure-scripts-deps.sh
. "$REPO/scripts/lib/ensure-scripts-deps.sh"
ensure_scripts_deps "$REPO/scripts" || exit 1
valid() { node "$DIR/validate-fleet-state.mjs" "$1" 2>/dev/null && echo valid || echo invalid; }

# run <fixture-name>: the hook as Claude runs it (payload on stdin); sets OUT and RC.
run() { OUT="$(bash "$HOOK" < "$FIX/$1.json" 2>"$WORK/stderr")"; RC=$?; }
field() { jq -r "$1" "$FILE"; }
mode() { stat -c %a "$1" 2>/dev/null || stat -f %Lp "$1"; }
fresh() { rm -rf "$AW_FLEET_DIR"; }

# --- each Claude event of 5.2, in the order a session lives ---
step() { # <fixture> <state> <reason|-> <tool|->
  run "$1"
  check "$1: exit 0, silent" "$RC:$OUT" "0:"
  check "$1: stderr silent" "$(cat "$WORK/stderr")" ""
  check "$1: schema-valid file" "$(valid "$FILE")" "valid"
  check "$1: state" "$(field .state)" "$2"
  check "$1: reason" "$(field '.reason // "-"')" "$3"
  check "$1: tool" "$(field '.tool // "-"')" "$4"
}
step session-start idle - -
check "provider and directory are the AgentId" "$(field .provider)" "claude-code"
check "event is the hook event name" "$(field .event)" "SessionStart"
check "session id" "$(field .sessionId)" "$SID"
check "cwd" "$(field .cwd)" "/home/dev/repo"
check "transcript" "$(field .transcript)" "/home/dev/.claude/projects/-home-dev-repo/$SID.jsonl"
check "env is {} on Linux" "$(field '.env | length')" "0"
check "at is a millisecond UTC stamp" "$(field .at | grep -cE '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}\.[0-9]{3}Z$')" "1"
step prompt-submit running - -
step permission-request asking approval Bash
cp "$FILE" "$WORK/before-notification"
step notification-permission asking approval Bash   # the notification that follows the request leaves the file as it is
check "permission_prompt after the request: the file is byte-identical" "$(cmp -s "$FILE" "$WORK/before-notification" && echo same || echo changed)" "same"
step post-tool-use running - Bash   # an approval ends: running again, the finished tool is the last tool
step notification-elicitation asking input -
step post-tool-use running - Bash
step notification-idle idle - -
cp "$FILE" "$WORK/before-other"
run notification-other
check "other notification types write nothing" "$(cmp -s "$FILE" "$WORK/before-other" && echo same || echo changed):$RC:$OUT" "same:0:"
step prompt-submit running - -
step stop idle - -
step session-end ended - -

# --- a permission_prompt notification never writes: the request wrote asking, and a late notification must not undo an approval ---
fresh
run notification-permission
check "notification alone: nothing written" "$([ -e "$FILE" ] && echo file || echo none):$RC:$OUT" "none:0:"
for f in permission-request post-tool-use notification-permission; do run "$f"; done
check "request, approval, then the late notification: ends running" "$(field '[.state, .event, (.reason // "-")] | join(" ")')" "running PostToolUse -"
run notification-elicitation
cp "$FILE" "$WORK/before-late"
run notification-permission
check "permission_prompt while asking input: unchanged" "$(field '[.state, .reason] | join(" ")'):$(cmp -s "$FILE" "$WORK/before-late" && echo same || echo changed)" "asking input:same"
fresh; run session-start; run notification-permission
check "permission_prompt on an idle file: unchanged" "$(field .state)" "idle"

# --- SessionStart by source (#7003): Claude fires it again after it summarized the conversation, often in the middle of a turn. That one keeps the
# file as it is; a real start, a resume and a clear say idle. ---
for src in startup resume clear compact; do jq --arg s "$src" '.source = $s' "$FIX/session-start.json" > "$WORK/start-$src.json"; done
start() { OUT="$(bash "$HOOK" < "$WORK/start-$1.json" 2>&1)"; RC=$?; } # <source>
keeps() { # <label> <state the file holds>
  cp "$FILE" "$WORK/before-compact"; start compact
  check "compact $1: exit 0, silent, the file is byte-identical" "$RC:$OUT:$(field .state):$(cmp -s "$FILE" "$WORK/before-compact" && echo same || echo changed)" "0::$2:same"
}
fresh; run prompt-submit; keeps "after a prompt" running
run pre-tool-use; keeps "between two tools" running
run permission-request; keeps "while asking approval" asking
run post-tool-use; run notification-elicitation; keeps "while asking input" asking
run stop; keeps "by hand between two turns" idle
run prompt-submit; start compact; run pre-tool-use
check "a tool after a compact: still running, with the tool" "$(field '[.state, .event, .tool] | join(" ")'):$(valid "$FILE")" "running PreToolUse Read:valid"
fresh; start compact
check "compact with no file: running, for a turn may be going on" "$RC:$OUT:$(field '[.state, .event] | join(" ")'):$(valid "$FILE")" "0::running SessionStart:valid"
echo 'not json {' > "$FILE"; start compact
check "compact over an unparseable file: running" "$(field .state):$(valid "$FILE")" "running:valid"
for src in startup resume clear; do
  fresh; start "$src"
  check "$src with no file: idle" "$(field .state):$(valid "$FILE")" "idle:valid"
  run prompt-submit; start "$src"
  check "$src over a running file: idle" "$(field .state)" "idle"
  run permission-request; start "$src"
  check "$src over an asking file: idle" "$(field .state)" "idle"
done
for p in codex cursor antigravity; do
  fresh; AW_HOOK_PROVIDER=$p bash "$HOOK" < "$FIX/prompt-submit.json"; AW_HOOK_PROVIDER=$p bash "$HOOK" < "$WORK/start-compact.json"
  check "$p: a SessionStart with source compact still says idle" "$(jq -r .state "$AW_FLEET_DIR/$p/$SID.json")" "idle"
done

# --- PostToolUse over an empty or unparseable file leaves it alone ---
fresh; run session-start
: > "$FILE"; run post-tool-use
check "PostToolUse on an empty file: exit 0, still empty" "$RC:$OUT:$(wc -c < "$FILE" | tr -d ' ')" "0::0"
echo 'not json {' > "$FILE"; run post-tool-use
check "PostToolUse on an unparseable file: exit 0, untouched" "$RC:$(cat "$FILE")" "0:not json {"

# --- no payload text in the file ---
fresh
for f in session-start prompt-submit permission-request notification-permission notification-elicitation post-tool-use pre-tool-use stop session-end; do run "$f"; done
run permission-request
check "no tool_input, command, message or prompt in the file" "$(grep -cE 'tool_input|"command"|"message"|List files|list the files|needs your' "$FILE")" "0"
check "only schema keys (approval ask: tool, no toolAt)" "$(jq -r 'keys | join(",")' "$FILE")" "agentPid,agentStartTicks,at,cwd,env,event,provider,reason,schema,sessionId,state,tool,transcript"

# --- modes: file 0600, directories 0700, marker ---
check "file mode 0600" "$(mode "$FILE")" "600"
check "provider dir mode 0700" "$(mode "$AW_FLEET_DIR/claude-code")" "700"
check "provider dir has the .aw-fleet marker" "$([ -f "$AW_FLEET_DIR/claude-code/.aw-fleet" ] && echo yes || echo no)" "yes"
check "no temp file left beside the state file" "$(ls -A "$AW_FLEET_DIR/claude-code" | grep -v -e "^$SID.json$" -e '^.aw-fleet$' | wc -l | tr -d ' ')" "0"

# --- PostToolUse writes only when the file says asking, and otherwise exits before jq ---
SHIM="$WORK/shim"; mkdir -p "$SHIM"
cat > "$SHIM/jq" <<SH
#!/usr/bin/env bash
echo x >> "$WORK/jq-calls"
exec "$(command -v jq)" "\$@"
SH
chmod +x "$SHIM/jq"
jqcalls() { if [ -f "$WORK/jq-calls" ]; then wc -l < "$WORK/jq-calls" | tr -d ' '; else echo 0; fi; }
fresh; rm -f "$WORK/jq-calls"
PATH="$SHIM:$PATH" bash "$HOOK" < "$FIX/post-tool-use.json" > "$WORK/o" 2>&1; rc=$?
check "PostToolUse with no file: exit 0, no file, no output, no jq" "$rc:$([ -e "$FILE" ] && echo file || echo none):$(cat "$WORK/o"):$(jqcalls)" "0:none::0"
run prompt-submit
cp "$FILE" "$WORK/running"; rm -f "$WORK/jq-calls"
PATH="$SHIM:$PATH" bash "$HOOK" < "$FIX/post-tool-use.json" > "$WORK/o" 2>&1; rc=$?
check "PostToolUse on a running file: tool written, no jq" "$rc:$(field '[.state, .event, .tool] | join(" ")'):$(valid "$FILE"):$(jqcalls)" "0:running PostToolUse Bash:valid:0"
run permission-request; rm -f "$WORK/jq-calls"
PATH="$SHIM:$PATH" bash "$HOOK" < "$FIX/post-tool-use.json" > "$WORK/o" 2>&1; rc=$?
# The Bash transition parses the row with jq. Native code uses System.Text.Json.
expected_calls=1
[ "${AW_NATIVE_CONTRACT:-}" = 1 ] && expected_calls=0
check "PostToolUse on an asking file: running, expected jq count" "$rc:$(field .state):$(jqcalls)" "0:running:$expected_calls"

# --- the last tool: PreToolUse and PostToolUse write tool + toolAt (the name only) into a running file ---
STAMP='^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}[.][0-9]{3}Z$'
fresh; run prompt-submit
check "UserPromptSubmit: running, no tool yet" "$(field '.tool // "-"'):$(field '.toolAt // "-"')" "-:-"
: > "$WORK/jq-calls"
PATH="$SHIM:$PATH" bash "$HOOK" < "$FIX/pre-tool-use.json" > "$WORK/o" 2>&1; rc=$?
check "PreToolUse on a running file: exit 0, silent, no jq" "$rc:$(cat "$WORK/o"):$(jqcalls)" "0::0"
check "PreToolUse: running with tool Read" "$(field '[.state, .event, .tool] | join(" ")')" "running PreToolUse Read"
check "PreToolUse: toolAt is a millisecond UTC stamp equal to at" "$(field '[.toolAt, .at] | map(test("'"$STAMP"'")) | all'):$(field '.toolAt == .at')" "true:true"
check "PreToolUse: schema-valid" "$(valid "$FILE")" "valid"
check "PreToolUse: only schema keys" "$(jq -r 'keys | join(",")' "$FILE")" "agentPid,agentStartTicks,at,cwd,env,event,provider,schema,sessionId,state,tool,toolAt,transcript"
check "PreToolUse: no tool_input, key or secret from it in the file" "$(grep -cE 'tool_input|file_path|Sneaky|canary-7f3a|README' "$FILE")" "0"
check "PreToolUse: file mode 0600, no temp file left" "$(mode "$FILE"):$(ls -A "$AW_FLEET_DIR/claude-code" | grep -c '^\.tmp')" "600:0"
run post-tool-use
check "PostToolUse replaces tool and event" "$(field '[.state, .event, .tool] | join(" ")')" "running PostToolUse Bash"
check "PostToolUse: schema-valid, one line" "$(valid "$FILE"):$(wc -l < "$FILE" | tr -d ' ')" "valid:1"
check "PostToolUse: no tool_input or output text in the file" "$(grep -cE 'tool_input|tool_response|README|List files' "$FILE")" "0"
run stop
check "Stop drops the last tool" "$(field '[.state, (.tool // "-"), (.toolAt // "-")] | join(" ")'):$(valid "$FILE")" "idle - -:valid"
cp "$FILE" "$WORK/idle"; run pre-tool-use
check "PreToolUse on an idle file: unchanged" "$(cmp -s "$FILE" "$WORK/idle" && echo same || echo changed)" "same"
run permission-request; cp "$FILE" "$WORK/asking"; run pre-tool-use
check "PreToolUse on an asking file: unchanged (a parallel call must not undo the ask)" "$(cmp -s "$FILE" "$WORK/asking" && echo same || echo changed)" "same"
fresh; run pre-tool-use
check "PreToolUse with no file: running with the tool (hook installed mid-turn)" "$(field '[.state, .tool] | join(" ")'):$(valid "$FILE")" "running Read:valid"
sed 's/"tool_name": *"Read"/"tool_name":"bad tool\/x"/' "$FIX/pre-tool-use.json" > "$WORK/bad-tool.json"
cp "$FILE" "$WORK/before-bad"; bash "$HOOK" < "$WORK/bad-tool.json"
check "a tool name outside the pattern on a running file: unchanged" "$(cmp -s "$FILE" "$WORK/before-bad" && echo same || echo changed)" "same"
fresh; run permission-request
check "the approval ask still writes tool and no toolAt" "$(field '[.state, .reason, .tool, (.toolAt // "-")] | join(" ")'):$(valid "$FILE")" "asking approval Bash -:valid"

# --- refusals: exit 0, no file, no output ---
refuse() { # <label> <fleet-dir> <stdin-file>
  local out rc
  rm -rf "$2"
  out="$(AW_FLEET_DIR="$2" bash "$HOOK" < "$3" 2>&1)"; rc=$?
  check "$1: exit 0, no output" "$rc:$out" "0:"
  check "$1: no state file written" "$(find "$2" -name '*.json' 2>/dev/null | wc -l | tr -d ' ')" "0"
}
jq '.session_id = "../escape"' "$FIX/session-start.json" > "$WORK/bad-id.json"
refuse "path as session id" "$AW_FLEET_DIR" "$WORK/bad-id.json"
check "path as session id: no directory made" "$([ -e "$AW_FLEET_DIR" ] && echo made || echo none)" "none"
jq '.session_id = ""' "$FIX/session-start.json" > "$WORK/empty-id.json"
refuse "empty session id" "$AW_FLEET_DIR" "$WORK/empty-id.json"
jq 'del(.session_id)' "$FIX/session-start.json" > "$WORK/no-id.json"
refuse "missing session id" "$AW_FLEET_DIR" "$WORK/no-id.json"
echo 'this is not json {' > "$WORK/garbage.json"
refuse "bad payload" "$AW_FLEET_DIR" "$WORK/garbage.json"
: > "$WORK/empty.json"
refuse "empty stdin" "$AW_FLEET_DIR" "$WORK/empty.json"
jq '.hook_event_name = "SomethingElse"' "$FIX/session-start.json" > "$WORK/unknown-event.json"
refuse "unknown event" "$AW_FLEET_DIR" "$WORK/unknown-event.json"
jq 'del(.cwd)' "$FIX/session-start.json" > "$WORK/no-cwd.json"
refuse "missing cwd" "$AW_FLEET_DIR" "$WORK/no-cwd.json"
echo file > "$WORK/a-file"
refuse "unwritable dir (a file in the way)" "$WORK/a-file/fleet" "$FIX/session-start.json"
jq '.tool_name = "bad name; touch x"' "$FIX/permission-request.json" > "$WORK/bad-tool.json"
fresh
bash "$HOOK" < "$WORK/bad-tool.json" > "$WORK/o" 2>&1
check "tool name outside the pattern: asking approval without a tool, still valid" "$(valid "$FILE"):$(field '(.reason) + " " + (.tool // "-")')" "valid:approval -"

# --- off switches ---
fresh
AW_FLEET_DISABLE=1 bash "$HOOK" < "$FIX/session-start.json" > "$WORK/o" 2>&1
check "AW_FLEET_DISABLE=1 writes nothing" "$(cat "$WORK/o"):$([ -e "$AW_FLEET_DIR" ] && echo made || echo none)" ":none"
AW_JUDGE_CHILD=1 bash "$HOOK" < "$FIX/session-start.json" > "$WORK/o" 2>&1
check "AW_JUDGE_CHILD set writes nothing" "$(cat "$WORK/o"):$([ -e "$AW_FLEET_DIR" ] && echo made || echo none)" ":none"

# --- provider mapping (5.1): unset or claude -> claude-code; codex, cursor as is; anything else nothing ---
fresh
AW_HOOK_PROVIDER=claude bash "$HOOK" < "$FIX/session-start.json"
check "AW_HOOK_PROVIDER=claude -> claude-code" "$(ls "$AW_FLEET_DIR")" "claude-code"
fresh
AW_HOOK_PROVIDER=codex bash "$HOOK" < "$FIX/session-start.json"
check "AW_HOOK_PROVIDER=codex -> codex" "$(ls "$AW_FLEET_DIR"):$(jq -r .provider "$AW_FLEET_DIR/codex/$SID.json")" "codex:codex"
fresh
AW_HOOK_PROVIDER=cursor bash "$HOOK" < "$FIX/session-start.json"
check "AW_HOOK_PROVIDER=cursor -> cursor" "$(ls "$AW_FLEET_DIR")" "cursor"
fresh
AW_HOOK_PROVIDER=antigravity bash "$HOOK" < "$FIX/session-start.json"
check "AW_HOOK_PROVIDER=antigravity -> antigravity" "$(ls "$AW_FLEET_DIR"):$(jq -r .provider "$AW_FLEET_DIR/antigravity/$SID.json"):$(valid "$AW_FLEET_DIR/antigravity/$SID.json")" "antigravity:antigravity:valid"
fresh
AW_HOOK_PROVIDER=aider bash "$HOOK" < "$FIX/session-start.json"
check "any other AW_HOOK_PROVIDER writes nothing" "$([ -e "$AW_FLEET_DIR" ] && echo made || echo none)" "none"

# --- Codex side chats (#5419): /side is an ephemeral thread in the same process, with its own session id and transcript_path null on every event
# (seen live on codex-cli 0.139.0). It gets no file, or its newer one would hide the main session. A normal session has a path from its
# SessionStart on; the adapter nulls the path on Stop, so these rows run through the real adapter. ---
codex_event() { # <session id> <event> <transcript path, or null>
  jq -nc --arg s "$1" --arg e "$2" --arg t "$3" '{session_id:$s, hook_event_name:$e, cwd:"/home/dev/repo", turn_id:"t1", tool_name:"Bash", transcript_path:(if $t == "null" then null else $t end)}' \
    | bash "$REPO/config/hooks/adapters/codex.sh" "$HOOK" > "$WORK/o" 2>&1
}
codex_files() { (cd "$AW_FLEET_DIR/codex" 2>/dev/null && ls -- *.json 2>/dev/null) | tr '\n' ' '; }
codex_state() { jq -r '[.state, .event] | join(" ")' "$AW_FLEET_DIR/codex/$1.json" 2>/dev/null || echo none; }
for e in SessionStart UserPromptSubmit PreToolUse PermissionRequest Stop; do
  fresh; codex_event side "$e" null
  check "codex side chat: $e writes no file" "$(codex_files):$(cat "$WORK/o")" ":"
done
fresh
codex_event main SessionStart /home/dev/.codex/sessions/main.jsonl
codex_event main UserPromptSubmit /home/dev/.codex/sessions/main.jsonl
check "codex session: its prompt makes it running" "$(codex_state main)" "running UserPromptSubmit"
codex_event main PermissionRequest /home/dev/.codex/sessions/main.jsonl
for e in SessionStart UserPromptSubmit Stop; do codex_event side "$e" null; done
check "codex side chat over a main session that asks: one file, still asking" "$(codex_files):$(codex_state main)" "main.json :asking PermissionRequest"
codex_event main Stop /home/dev/.codex/sessions/main.jsonl
check "codex session: its Stop makes it idle, though the adapter drops the path" "$(codex_state main)" "idle Stop"

# --- default directory: $AW_STATE_DIR/fleet ---
rm -rf "$AW_STATE_DIR"
(unset AW_FLEET_DIR; bash "$HOOK" < "$FIX/session-start.json")
check "AW_FLEET_DIR unset: \$AW_STATE_DIR/fleet" "$([ -f "$AW_STATE_DIR/fleet/claude-code/$SID.json" ] && echo yes || echo no)" "yes"

# --- env (boards spec D6): REX_BLOCK, AW_META_TEAM, AW_META_LANE and TERM_PROGRAM ride into the file, each against its own pattern ---
fresh
REX_BLOCK="blk_01.ab:c-d" AW_META_TEAM=aw-dec15 AW_META_LANE=boards TERM_PROGRAM=WezTerm bash "$HOOK" < "$FIX/session-start.json"
check "env: all four names are written" "$(field '.env | to_entries | map(.key + "=" + .value) | sort | join(",")')" "AW_META_LANE=boards,AW_META_TEAM=aw-dec15,REX_BLOCK=blk_01.ab:c-d,TERM_PROGRAM=WezTerm"
check "env: schema-valid" "$(valid "$FILE")" "valid"
fresh; export REX_BLOCK="blk_1"
run prompt-submit; run post-tool-use
check "env: the in-place PostToolUse rewrite keeps env and stays valid" "$(field '.env.REX_BLOCK'):$(valid "$FILE")" "blk_1:valid"
unset REX_BLOCK
fresh
# TERM_PROGRAM has its own pattern: a space never passes
TERM_PROGRAM="Apple Terminal" bash "$HOOK" < "$FIX/session-start.json"
check "env: TERM_PROGRAM with a space is left out" "$(field '.env | length')" "0"
fresh; TERM_PROGRAM="iTerm.app" bash "$HOOK" < "$FIX/session-start.json"
check "env: TERM_PROGRAM iTerm.app is kept (its own pattern, not REX_BLOCK's)" "$(field '.env.TERM_PROGRAM')" "iTerm.app"
for bad in '../x' 'a..b' '-lead' 'has space' 'semi;colon' "$(printf 'a%.0s' $(seq 1 129))"; do
  fresh; REX_BLOCK="$bad" bash "$HOOK" < "$FIX/session-start.json"
  check "env: REX_BLOCK '${bad:0:12}' is left out" "$(field '.env | has("REX_BLOCK")'):$(valid "$FILE")" "false:valid"
done
fresh; AW_META_TEAM='bad/team' AW_META_LANE='' bash "$HOOK" < "$FIX/session-start.json"
check "env: a bad or empty AW_META value is left out" "$(field '.env | length')" "0"
fresh; REX_BLOCK="blk_1" bash "$HOOK" < "$FIX/session-start.json"
check "env: no other variable leaks into the file" "$(grep -c "$HOME" "$FILE")" "0"

# --- agent pid and start ticks (5.4): the nearest ancestor whose argv[0] is claude ---
if [ -r /proc/self/stat ]; then
  fresh
  # A process named claude (exec -a) that runs the hook as its child and then reports its own pid and start ticks (stat field 22).
  ( exec -a claude bash -c "bash '$HOOK' < '$FIX/session-start.json'; echo \$\$ > '$WORK/agent-pid'; sed 's/^.*) //' /proc/\$\$/stat | cut -d' ' -f20 > '$WORK/agent-ticks'; true" )
  check "agentPid is the claude ancestor" "$(field .agentPid)" "$(cat "$WORK/agent-pid")"
  check "agentStartTicks is its stat start time" "$(field .agentStartTicks)" "$(cat "$WORK/agent-ticks")"
  check "ancestor found: schema-valid" "$(valid "$FILE")" "valid"
  fresh
  # Orphaned (setsid -f reparents it to init), so the test passes even when it runs inside a Claude session.
  setsid -f bash -c "bash '$HOOK' < '$FIX/session-start.json'; echo done > '$WORK/orphan-done'" < /dev/null > /dev/null 2>&1
  for _ in $(seq 1 50); do [ -f "$WORK/orphan-done" ] && break; sleep 0.1; done
  check "no claude ancestor: pid and ticks are null" "$(field '[.agentPid, .agentStartTicks] | @json')" "[null,null]"
  check "no claude ancestor: schema-valid" "$(valid "$FILE")" "valid"
fi

# --- agent pid and start time on macOS: no /proc, so one ps per ancestor step; the start is ps's lstart in UTC as epoch seconds ---
if [ ! -r /proc/self/stat ] && [ -x /bin/ps ]; then
  fresh
  # A process named claude (exec -a) that runs the hook as its child and then reports its own pid and start (ps lstart, UTC).
  ( exec -a claude bash -c "bash '$HOOK' < '$FIX/session-start.json'; echo \$\$ > '$WORK/agent-pid'; TZ=UTC /bin/ps -p \$\$ -o lstart= > '$WORK/agent-lstart'; true" )
  expected="$(date -j -u -f '%a %b %e %T %Y' "$(cat "$WORK/agent-lstart")" +%s)"
  check "macOS: agentPid is the claude ancestor" "$(field .agentPid)" "$(cat "$WORK/agent-pid")"
  check "macOS: agentStartTicks is its lstart in epoch seconds" "$(field .agentStartTicks)" "$expected"
  check "macOS: ancestor found: schema-valid" "$(valid "$FILE")" "valid"
  fresh
  # Orphaned (its parent exits, so launchd adopts it), so the test passes even when it runs inside a Claude session.
  ( bash -c "sleep 0.3; bash '$HOOK' < '$FIX/session-start.json'; echo done > '$WORK/orphan-done'" < /dev/null > /dev/null 2>&1 & )
  for _ in $(seq 1 50); do [ -f "$WORK/orphan-done" ] && break; sleep 0.1; done
  check "macOS: no claude ancestor: pid and ticks are null" "$(field '[.agentPid, .agentStartTicks] | @json')" "[null,null]"
  check "macOS: no claude ancestor: schema-valid" "$(valid "$FILE")" "valid"
fi

# --- under 100 ms per invocation (best of 5, every event) ---
# The budget is the hook's (100 ms on a dev box). A shared CI runner is slower and noisier (main's run 40431361763 read 104 ms), so CI gets
# 250 ms: still catches a hook that does real work per event (a network call, a big jq), without failing main on a busy runner.
budget_ms=100; [ "${CI:-}" = true ] && budget_ms=250
# bash 5 has EPOCHREALTIME; macOS's bash 3.2 doesn't, so perl's clock stands in there.
now_us() { if [ -n "${EPOCHREALTIME:-}" ]; then echo "${EPOCHREALTIME/./}"; else perl -MTime::HiRes=time -e 'printf "%d\n", time * 1000000'; fi; }
fresh
slowest=0
if [ "${AW_NATIVE_CONTRACT:-}" = 1 ]; then . "$DIR/time-native.sh"; fi
for f in session-start prompt-submit permission-request notification-permission post-tool-use pre-tool-use stop session-end; do
  best=999999
  if [ "${AW_NATIVE_CONTRACT:-}" = 1 ]; then
    time_native_hook fleet-state "$FIX/$f.json" "$WORK/times" 5 dispatch || exit 1
    while read -r us; do
      ms=$((us / 1000)); [ "$ms" -lt "$best" ] && best=$ms
    done < "$WORK/times"
  else
    for _ in 1 2 3 4 5; do
      s="$(now_us)"; bash "$HOOK" < "$FIX/$f.json"; e="$(now_us)"
      ms=$(( (e - s) / 1000 )); [ "$ms" -lt "$best" ] && best=$ms
    done
  fi
  [ "$best" -gt "$slowest" ] && slowest=$best
done
check "every event runs under ${budget_ms} ms (slowest best-of-5: ${slowest} ms)" "$([ "$slowest" -lt "$budget_ms" ] && echo fast || echo slow)" "fast"
exit $fail
