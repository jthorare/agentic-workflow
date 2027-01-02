#!/usr/bin/env bash
# aw:send-gate — PreToolUse hook on SendMessage (lever 1A). Classifies every
# outgoing message via `judge wake-gate` and allows, denies-and-queues, or
# denies-as-pure-ack. Fails open to allow on any judge failure (RF-1).
set -uo pipefail
HOOK_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# HOOK-FAILOPEN: record why this hook is failing open (config/lib/failopen.sh,
# installed at <hooks>/lib/failopen.sh). Logging only: it runs in a subshell
# with its output discarded, so it can never change this hook's exit code,
# stdout or stderr, whatever set -e/-u or the environment do to it.
failopen() {
  (
    set +eu
    d="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)" || exit 0
    for f in "$d/lib/failopen.sh" "$d/../lib/failopen.sh"; do
      if [ -f "$f" ]; then . "$f" && aw_failopen send-gate "$@"; exit 0; fi
    done
  ) > /dev/null 2>&1 || true
}
# The images a hook sends the judge (config/lib/image-paths.sh, installed beside failopen.sh). Without it the hook sends none, as before.
for _aw_f in "$(cd "$(dirname "${BASH_SOURCE[0]}")" 2> /dev/null && pwd)/lib/image-paths.sh" "$(cd "$(dirname "${BASH_SOURCE[0]}")" 2> /dev/null && pwd)/../lib/image-paths.sh"; do
  if [ -f "$_aw_f" ]; then . "$_aw_f" 2> /dev/null && break; fi
done
type aw_images_attach > /dev/null 2>&1 || { aw_images_attach() { printf '%s' "$1"; }; aw_image_paths() { :; }; aw_image_files() { cat > /dev/null; }; }
# No EXIT trap: on bash 3.2 a trap turns a set -u abort under set -e into exit 0. A crash keeps its exit code and
# is not counted under Claude Code (see "Fail-open logging" in .agents/rules/hooks-protocol.md); under Codex/Cursor the
# adapter counts it. The one trap is on TERM: Claude Code's host timeout sends TERM to the whole process group, so a
# slow foreground command dies at once and the hook logs `host-term`, then re-raises TERM (exit 143, as without it).
# A TERM sent to this pid alone would wait for the foreground command; the host doesn't send that.
trap 'failopen host-term; trap - TERM; kill -TERM $$' TERM
# Installed layout first (scripts/install-wake-gating.sh copies locks.sh to
# $HOOKS_DIR/lib/locks.sh alongside this script), then a raw repo-checkout
# layout (config/hooks/send-gate.sh next to config/lib/locks.sh) — a bare
# `cp` of this script alone, with neither sibling present, used to silently
# disable the whole outbox-queue/digest mechanism with no error at all
# (2026-09-27 finding); this must never happen quietly again.
if [ -f "$HOOK_DIR/lib/locks.sh" ]; then
  LOCKS_LIB="$HOOK_DIR/lib/locks.sh"
elif [ -f "$HOOK_DIR/../lib/locks.sh" ]; then
  LOCKS_LIB="$HOOK_DIR/../lib/locks.sh"
else
  LOCKS_LIB=""
fi
# The queue repair (config/lib/outbox.sh, installed beside locks.sh). Without it a broken line stays where it is.
for _aw_f in "$HOOK_DIR/lib/outbox.sh" "$HOOK_DIR/../lib/outbox.sh"; do
  if [ -f "$_aw_f" ]; then . "$_aw_f" 2> /dev/null && break; fi
done
type aw_queue_repair > /dev/null 2>&1 || aw_queue_repair() { AW_QUEUE_BROKEN=""; }
# shellcheck source=../lib/locks.sh — owned by Plan 6, Task 1; sourced only.
[ -n "$LOCKS_LIB" ] && source "$LOCKS_LIB" 2>/dev/null

if [ -z "$LOCKS_LIB" ] || ! command -v acquire_lock > /dev/null 2>&1; then
  # Loud fail-open: never again let a missing/broken locks.sh silently skip
  # the outbox mechanism. Allow the message through (RF-1's spirit — never
  # block a real send on our own plumbing being broken) but say so loudly,
  # via systemMessage, so it's visible in the transcript instead of a quiet
  # no-op. Recording a judge failure isn't done here: there's no CLI surface
  # for it — judge/src/db.ts's `failures` table is only ever written from
  # inside evaluate()'s own provider-failure path, not from a plain shell
  # hook — so it's skipped rather than faked.
  failopen locks-lib-missing
  # Fixed text, so echo and not jq: without jq the hook would print no answer (#5356).
  echo '{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow"},"systemMessage":"send-gate: locks.sh missing, wake gating disabled"}'
  exit 0
fi

if [ -n "${AW_JUDGE_CHILD:-}" ]; then
  echo '{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow"}}'
  exit 0
fi

# allow [msg]: with a msg, rewrite the message and keep every other field of the original tool input. updatedInput
# REPLACES the whole tool input, so emitting only {message} dropped the required `to` and Claude Code rejected the
# rewrite. If the rewrite can't be built, allow the original unchanged (fail open).
allow() {
  local msg="${1:-}" out=""
  if [ -n "$msg" ] && [ -n "${input:-}" ]; then
    out="$(printf '%s' "$input" | jq -ce --rawfile m <(printf '%s' "$msg") '(.tool_input | select(type == "object" and (.to // "") != "") | .message = $m) as $u | {"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow","updatedInput":$u}}' 2>/dev/null)" || out=""
  fi
  if [ -n "$out" ]; then
    printf '%s\n' "$out"
  else
    [ -z "$msg" ] || failopen rewrite-unbuildable
    echo '{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow"}}'
  fi
  exit 0
}
deny() {
  jq -nc --arg r "$1" '{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"deny","permissionDecisionReason":$r}}'
  exit 0
}

input="$(cat 2>/dev/null || true)"
[ -n "$input" ] || { failopen empty-input; allow; }
command -v jq > /dev/null 2>&1 || { failopen jq-missing; allow; }

SESSION_ID="$(printf '%s' "$input" | jq -r '.session_id // "unknown"')"
AGENT_TYPE="$(printf '%s' "$input" | jq -r '.agent_type // empty')"
MESSAGE="$(printf '%s' "$input" | jq -r '.tool_input.message // empty')"
TO="$(printf '%s' "$input" | jq -r '.tool_input.to // empty' 2>/dev/null)"   # stderr silenced: an unparsable payload is already reported by the jq calls above
# A control message carries no message and is not a failure; a plain
# SendMessage without one means the payload shape changed.
[ -n "$MESSAGE" ] || { failopen input "$input" '.tool_name == "SendMessage" and ((.tool_input.type // "message") == "message")'; allow; }

# BLOCKER fix (Step 2, F6): a control message (shutdown_request,
# shutdown_response, ...) is never routed through the classifier —
# deterministic, checked before senderKind derivation or any judge call.
TOOL_INPUT_TYPE="$(printf '%s' "$input" | jq -r '.tool_input.type // "message"')"
[ "$TOOL_INPUT_TYPE" = "message" ] || allow

# senderKind (Probe gate item 4): agent_type absent -> main; agent_type found
# in the teammate-name table -> teammate; otherwise -> subagent.
TEAMMATE_NAMES="${AW_TEAMMATE_NAMES_FILE:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/judge/teammate-names.jsonl}"
SENDER_KIND="main"
if [ -n "$AGENT_TYPE" ]; then
  SENDER_KIND="subagent"
  if [ -f "$TEAMMATE_NAMES" ] && jq -e --arg n "$AGENT_TYPE" 'select(.name == $n)' "$TEAMMATE_NAMES" > /dev/null 2>&1; then
    SENDER_KIND="teammate"
  fi
fi

OUTBOX_DIR="${AW_OUTBOX_DIR:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/judge/outbox}"
mkdir -p "$OUTBOX_DIR"
OUTBOX_FILE="$OUTBOX_DIR/$SESSION_ID.jsonl"
LOCK_DIR="$OUTBOX_FILE.lock"

# q93 JG-09: in a meta-harness lane or the meta (AW_META_LANE set), a message to the lead (main, team-lead) or to the team's meta lane
# is never wake-gated (not dropped, not queued): the sender waits on the reply. The meta lane's name is the metaLane of the team
# config AW_META_CONFIG names ("meta" when it names none). Ordinary sessions are gated as before.
if [ -n "${AW_META_LANE:-}" ] && [ -n "$TO" ]; then
  META_LANE="meta"
  [ -n "${AW_META_CONFIG:-}" ] && [ -f "$AW_META_CONFIG" ] && META_LANE="$(jq -r '.metaLane // "meta"' "$AW_META_CONFIG" 2> /dev/null || echo meta)"
  case "$TO" in main|team-lead|"$META_LANE") allow ;; esac
fi

if [ -s "$OUTBOX_FILE" ] && acquire_lock "$LOCK_DIR" 5; then
  REPAIRED=0
  aw_queue_repair "$OUTBOX_FILE" || REPAIRED=1
  release_lock "$LOCK_DIR"
  # A queue that stays broken would refuse the resend too, so the message goes out.
  [ "$REPAIRED" = 0 ] || { failopen outbox-unwritable; allow; }
  [ -z "$AW_QUEUE_BROKEN" ] || failopen outbox-broken-line
fi

# What is queued stays its sender's (#6139): the main session has a null agentType. An unnamed subagent is told apart by
# its agent_id too, because several share one type. A teammate's name is unique, so its id doesn't matter.
SENDER_ID=""
[ "$SENDER_KIND" = "subagent" ] && SENDER_ID="$(printf '%s' "$input" | jq -r '.agent_id // empty' 2>/dev/null)"
# The jq test for "queued by this sender for this recipient" (items from before recipients were recorded have no `to`).
MINE='(.agentType == (if $me == "" then null else $me end)) and (.to == null or .to == $to) and ($id == "" or .agentId == null or .agentId == $id)'

# Two kinds of message are never judged (#6139), so they are never queued:
# - one that asks for something: ACTION, a verdict ("review: OK at <sha>" or "blocked at <sha>" too), a blocking finding, a question, or "stop" /
#   "do not" / "don't" at
#   the start of a sentence. The judge and the debounce below held such messages back.
# - one the sender insists on: the same text is already queued, or outbox-flush.sh has asked for this queue (`held`).
FORCE=""
if grep -qE '(^|[^A-Za-z])(ACTION|BLOCKING|BLOCKER|VERDICT)([^A-Za-z]|$)|\?["'"'"')]?([[:space:]]|$)' <<< "$MESSAGE" \
  || grep -qiE '(^|[^A-Za-z])(verdict|blocking|changes requested|request changes)([^A-Za-z]|$)|(^|[^A-Za-z])review:?[[:space:]]+(OK|blocked) at [0-9a-f]{7}|(^[[:space:]]*|[.!:][[:space:]]+)(stop|do not|don'"'"'t)[[:space:]]' <<< "$MESSAGE"; then
  FORCE=1
elif [ -s "$OUTBOX_FILE" ] && [ -n "$(jq -r --arg to "$TO" --arg me "$AGENT_TYPE" --arg id "$SENDER_ID" --rawfile m <(printf '%s' "$MESSAGE") \
    "select($MINE and (.held == true or .text == \$m)) | \"y\"" "$OUTBOX_FILE" 2>/dev/null)" ]; then
  FORCE=1
fi

if [ -n "$FORCE" ]; then
  JUDGE_OUT='{"reason_code":"pre-rule"}'
  DECISION=send
else
  JUDGE_INPUT="$(jq -nc --rawfile text <(printf '%s' "$MESSAGE") --arg sk "$SENDER_KIND" '{text: $text, senderKind: $sk}')"
  JUDGE_INPUT="$(aw_images_attach "$JUDGE_INPUT" "$(aw_image_paths "$MESSAGE" send-gate)")"
  JUDGE_OUT="$(printf '%s' "$JUDGE_INPUT" | AW_SESSION_ID="$SESSION_ID" judge wake-gate 2>/dev/null)" || { failopen "judge-exit-$?"; allow; }
  DECISION="$(printf '%s' "$JUDGE_OUT" | jq -r '.decision // empty' 2>/dev/null)" || { failopen judge-output-unparsable; allow; }
  [ -n "$DECISION" ] || { failopen judge-decision-missing; allow; }
fi

# Burst debounce (packet judge-gate-calibration PR 2): a model-classified send to the same recipient within
# AW_SEND_GATE_DEBOUNCE_SEC (default 90; 0 turns it off) of this sender's last allowed send to it is queued like a batch item and rides along
# on the next real send. A pre-rule send (an explicit blocker or decision request) never waits. Per session, sender and recipient (#6139).
DEBOUNCE_SEC="${AW_SEND_GATE_DEBOUNCE_SEC:-90}"
case "$DEBOUNCE_SEC" in '' | *[!0-9]*) DEBOUNCE_SEC=90 ;; esac
DEBOUNCE_FILE="$OUTBOX_DIR/$SESSION_ID.debounce.json"
NOW_EPOCH="$(date +%s)"
DEBOUNCE_KEY="$AGENT_TYPE/$SENDER_ID>$TO"
if [ "$DECISION" = "send" ] && [ "$DEBOUNCE_SEC" -gt 0 ]; then
  REASON_CODE="$(printf '%s' "$JUDGE_OUT" | jq -r '.reason_code // .reasonCode // empty' 2>/dev/null || true)"
  if [ "$REASON_CODE" != "pre-rule" ] && [ -s "$DEBOUNCE_FILE" ]; then
    LAST_SEND="$(jq -r --arg k "$DEBOUNCE_KEY" '.[$k] // empty' "$DEBOUNCE_FILE" 2>/dev/null || true)"
    case "$LAST_SEND" in '' | *[!0-9]*) ;; *) [ "${#LAST_SEND}" -le 12 ] && [ "$((10#$LAST_SEND))" -le "$NOW_EPOCH" ] && [ $((NOW_EPOCH - 10#$LAST_SEND)) -lt "$DEBOUNCE_SEC" ] && DECISION=batch ;; esac
  fi
fi

case "$DECISION" in
  send)
    # Record when this sender last sent to this recipient, for the debounce above. Under the outbox lock (RF-4, taken on its own here); a lock we
    # can't take skips the record, which only means the next send isn't debounced.
    if [ "$DEBOUNCE_SEC" -gt 0 ] && acquire_lock "$LOCK_DIR" 5; then
      { jq -c --arg k "$DEBOUNCE_KEY" --argjson ts "$NOW_EPOCH" '(if type == "object" then . else {} end) | .[$k] = $ts' "$DEBOUNCE_FILE" 2>/dev/null || jq -nc --arg k "$DEBOUNCE_KEY" --argjson ts "$NOW_EPOCH" '{($k): $ts}'; } > "$DEBOUNCE_FILE.tmp" 2>/dev/null && mv "$DEBOUNCE_FILE.tmp" "$DEBOUNCE_FILE" 2>/dev/null
      release_lock "$LOCK_DIR"
    fi
    # RF-4: mkdir-based lock around the read-then-rewrite (no flock on macOS).
    if acquire_lock "$LOCK_DIR" 5; then
      if [ -s "$OUTBOX_FILE" ]; then
        # Classify every queued item: mine (queued by this sender for this recipient), other (another sender's or
        # recipient's: kept for its own send, never merged here). Nothing expires (q93 JG-10).
        # A queue that doesn't parse leaves the file untouched and the original send goes through (fail open).
        if CLASSIFIED="$(jq -c --arg to "$TO" --arg me "$AGENT_TYPE" --arg id "$SENDER_ID" \
            "if $MINE then {k:\"mine\",e:.} else {k:\"other\",e:.} end" \
            "$OUTBOX_FILE" 2>/dev/null)"; then
          OTHERS="$(printf '%s\n' "$CLASSIFIED" | jq -c 'select(.k == "other") | .e' 2>/dev/null)"
          FRESH="$(printf '%s\n' "$CLASSIFIED" | jq -c 'select(.k == "mine") | .e' 2>/dev/null)"
          if [ -n "$OTHERS" ]; then printf '%s\n' "$OTHERS" > "$OUTBOX_FILE"; else : > "$OUTBOX_FILE"; fi
          release_lock "$LOCK_DIR"
          if [ -n "$FRESH" ]; then
            # A queued text that this message already carries is not repeated.
            DIGEST="$(printf '%s\n' "$FRESH" | jq -rs --rawfile m <(printf '%s' "$MESSAGE") \
              '[.[].text | . as $t | select($t != $m and (($t | length) < 40 or ($m | contains($t) | not)))] | unique_by(.) | map("- " + .) | join("\n")')"
            SENDER_NAME="$AGENT_TYPE"
            [ -n "$SENDER_NAME" ] || SENDER_NAME="the main session"
            [ -z "$DIGEST" ] || allow "$MESSAGE

[queued progress, now attached] from $SENDER_NAME:
$DIGEST"
          fi
        else
          failopen outbox-unreadable
          release_lock "$LOCK_DIR"
        fi
      else
        release_lock "$LOCK_DIR"
      fi
    fi
    allow
    ;;
  drop)
    deny "This was a pure ack with nothing to act on — don't send it."
    ;;
  batch|*)
    if acquire_lock "$LOCK_DIR" 5; then
      if ! {
        jq -nc --arg ts "$(date -u +%Y-%m-%dT%H:%M:%SZ)" --arg agent "$AGENT_TYPE" --arg id "$SENDER_ID" --arg to "$TO" --rawfile text <(printf '%s' "$MESSAGE") \
        '{ts: $ts, agentType: (if $agent == "" then null else $agent end), to: (if $to == "" then null else $to end), text: $text}
         + (if $id == "" then {} else {agentId: $id} end)' >> "$OUTBOX_FILE";
      } 2> /dev/null; then
        # Nothing was queued (a full disk, a read-only file), so "Queued" would lose the text.
        release_lock "$LOCK_DIR"
        failopen outbox-unwritable
        allow
      fi
      release_lock "$LOCK_DIR"
    else
      # Could not take the lock, so the item was not queued: deny-as-queued would lose it. Send it instead.
      failopen outbox-lock-timeout
      allow
    fi
    # Only what is true for this sender: outbox-flush.sh runs when the main session's turn ends and when a teammate goes
    # idle. Nothing runs it for an unnamed subagent.
    RECIPIENT="$TO"
    [ -n "$RECIPIENT" ] || RECIPIENT="that recipient"
    case "$SENDER_KIND" in
      main) LATER=", and you're asked once to send it when your turn ends" ;;
      teammate) LATER=", and you're asked once to send it before you go idle" ;;
      *) LATER="; nothing else sends it" ;;
    esac
    deny "Queued, not sent: the send gate holds it back as progress, or as a quick follow-up. To send it now, send the same message again. Otherwise it's attached to your next message to $RECIPIENT$LATER."
    ;;
esac
# probe
