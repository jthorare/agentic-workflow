#!/usr/bin/env bash
# Antigravity hook adapter: runs a canonical (Claude-protocol) hook script under the Antigravity CLI's (`agy`) hook system
# (~/.gemini/config/hooks.json, named hooks).
#
# Usage (from ~/.gemini/config/hooks.json):
#   ~/.agentic-workflow/hooks/adapters/antigravity.sh ~/.agentic-workflow/hooks/<script>.sh # aw:<id>
#
# Normalizes Antigravity's camelCase stdin to the Claude shape:
#   PreToolUse  {toolCall: {name, args, id}}   -> PreToolUse; run_command -> Bash with tool_input {command: args.CommandLine}
#   PostToolUse {toolCall, error}              -> PostToolUse (same tool mapping), error kept
#   SessionStart                               -> SessionStart
#   PreInvocation {invocationNum: 0}           -> UserPromptSubmit, prompt = lastUserInput (later calls in a turn: no-op)
#   Stop {continuationActive}                  -> Stop, stop_hook_active = continuationActive
# and session_id = conversationId, cwd = cwd | workspacePaths[0]. transcript_path is dropped: Antigravity's transcript is not a
# Claude transcript.
#
# Output, per event:
#   PreToolUse     {decision: allow|ask|deny, reason?, overwrite?}. Always a decision: agy 1.x treats a PreToolUse hook that
#                  prints {} (or anything without a valid decision) as a DENY, though its docs say fail-open (seen 2026-12-08).
#                  `allow` does not skip the user's own permission prompt (seen the same day, headless run). An updatedInput
#                  command for run_command becomes overwrite.CommandLine (the rtk rewrite).
#   SessionStart / PreInvocation  {injectSteps: [{systemMessage: {systemMessage: <context>}}]} when the hook gave context, else {}.
#   everything else  {}.
# Fails open: on any adapter-internal error PreToolUse prints {"decision":"allow"} and every other event {}.
set -uo pipefail
# shellcheck source=common.sh
source "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/common.sh"
# Tell canonical hooks (and the judge they call) which host is running them.
export AW_PROVIDER="antigravity"

default_output() {
  case "$1" in
    PreToolUse) echo '{"decision":"allow"}' ;;
    *) echo '{}' ;;
  esac
}

aw_adapter_parse_args "$@" || { aw_adapter_failopen antigravity args-invalid; default_output "${AW_ADAPTER_EVENT:-}"; exit 0; }

RAW_INPUT="$(cat 2>/dev/null || true)"
aw_adapter_capture antigravity "$RAW_INPUT"
aw_adapter_failopen antigravity input "$RAW_INPUT"
[ -n "$RAW_INPUT" ] || { RAW_INPUT='{}'; export AW_FAILOPEN_INPUT_LOGGED=1; }
printf '%s' "$RAW_INPUT" | jq -e 'type == "object"' > /dev/null 2>&1 || { RAW_INPUT='{}'; export AW_FAILOPEN_INPUT_LOGGED=1; }

EVENT="$AW_ADAPTER_EVENT"
[ -n "$EVENT" ] || EVENT="$(printf '%s' "$RAW_INPUT" | jq -r '.hookEventName // .hook_event_name // empty' 2>/dev/null)"

# PreInvocation runs before every model call in a turn; only the first one (invocationNum 0) is a new user prompt.
if [ "$EVENT" = "PreInvocation" ] && [ "$AW_ADAPTER_RAW" != "1" ]; then
  n="$(printf '%s' "$RAW_INPUT" | jq -r '.invocationNum // 0' 2>/dev/null)"
  [ "$n" = "0" ] || { echo '{}'; exit 0; }
fi

if [ "$AW_ADAPTER_RAW" = "1" ]; then
  PAYLOAD="$RAW_INPUT"
else
  PAYLOAD="$(printf '%s' "$RAW_INPUT" | jq -c --arg ev "$EVENT" '
    def tool:
      if (.toolCall.name // "") == "run_command" then
        .tool_name = "Bash" | .tool_input = {command: (.toolCall.args.CommandLine // "")}
      else .tool_name = (.toolCall.name // "") | .tool_input = (.toolCall.args // {}) end
      | .tool_use_id = (.toolCall.id // null);
    .session_id = (.conversationId // .session_id)
    | .cwd = (.cwd // (.workspacePaths // [])[0])
    | .transcript_path = null
    | if $ev == "PreToolUse" then .hook_event_name = "PreToolUse" | tool
      elif $ev == "PostToolUse" then .hook_event_name = "PostToolUse" | tool
        | if (.error // "") != "" then .error = (.error | tostring) else . end
      elif $ev == "PreInvocation" then .hook_event_name = "UserPromptSubmit" | .prompt = (.lastUserInput // "")
      elif $ev == "Stop" then .hook_event_name = "Stop" | .stop_hook_active = (.continuationActive // false)
      else .hook_event_name = $ev end
    # session_id and hook_event_name first: hooks read the first regex match in the raw text (#4304).
    | {session_id: .session_id, hook_event_name: .hook_event_name} + del(.session_id, .hook_event_name)
  ' 2>/dev/null)"
  [ -n "$PAYLOAD" ] || { aw_adapter_failopen antigravity payload-unparsable; default_output "$EVENT"; exit 0; }
fi

aw_adapter_run "$PAYLOAD" antigravity
[ -n "$AW_ERR" ] && [ "$AW_RC" != "2" ] && printf '%s\n' "$AW_ERR" >&2

OUT_JSON="$(aw_adapter_out_json)"
[ "$AW_RC" = "0" ] || [ "$AW_RC" = "2" ] || { aw_adapter_failopen antigravity "hook-exit-$AW_RC"; AW_RC=0; OUT_JSON=null; AW_OUT=""; }
MSG=""
[ "$AW_RC" = "2" ] && MSG="$(aw_adapter_message)"

# Hook output goes in through pipes, never as arguments (#4300: one argv string past 128 KiB fails exec on Linux).
RESULT="$(printf '%s' "$RAW_INPUT" | jq -c \
    --arg ev "$EVENT" --argjson rc "$AW_RC" --rawfile msg <(printf '%s' "$MSG") --rawfile text <(printf '%s' "$AW_OUT") \
    --slurpfile outs <(printf '%s' "$OUT_JSON") --arg script "$(basename "$AW_ADAPTER_SCRIPT")" '
  . as $raw
  | $outs[0] as $out
  | ($out // {}) as $o
  | ($o.hookSpecificOutput // {}) as $h
  | (if $rc == 2 then "deny" else ($h.permissionDecision // "allow") end) as $decision
  | (if $rc == 2 then (if $msg == "" then "Blocked by " + $script + "." else $msg end)
     else ($h.permissionDecisionReason // $o.reason // "") end) as $reason
  | if $ev == "PreToolUse" then
      if $decision == "deny" or $decision == "ask" then
        {decision: $decision} + (if $reason == "" then {} else {reason: $reason} end)
      else
        {decision: "allow"}
        + (if (($raw.toolCall.name // "") == "run_command") and ((($h.updatedInput // {}).command // null) | type) == "string"
           then {overwrite: {CommandLine: $h.updatedInput.command}} else {} end)
        + (if ($h.additionalContext // "") != "" then {reason: $h.additionalContext} else {} end)
      end
    elif $ev == "SessionStart" or $ev == "PreInvocation" then
      (if ($h.additionalContext // "") != "" then $h.additionalContext
       elif $out == null then $text else "" end) as $ctx
      | if ($ctx | gsub("\\s"; "")) == "" then {}
        else {injectSteps: [{systemMessage: {systemMessage: $ctx}}]} end
    else {} end
' 2>/dev/null)"

if [ -n "$RESULT" ]; then
  printf '%s\n' "$RESULT"
else
  aw_adapter_failopen antigravity result-unparsable
  default_output "$EVENT"
fi
exit 0
