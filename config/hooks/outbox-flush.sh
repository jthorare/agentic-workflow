#!/usr/bin/env bash
# aw:outbox-flush — Stop and TeammateIdle hook (lever 1A). A hook can't send a message, so exit 2 holds the sender for
# one more round with the list of what it still has queued; send-gate.sh then lets those sends through and attaches the
# text. Each queued item is marked `held` and holds its sender once, so this can't loop, also when stop_hook_active is
# set: an item queued during the held round still gets out in this turn. Scoped by teammate_name == the queued item's
# agentType (confirmed field correspondence, 2026-09-27 probe) — not a fallback. An item with a null agentType is the
# lead's own: it matches the lead's Stop (no teammate_name) only, never a teammate (q93 JG-25). If the mark can't be
# written, the sender is let go (#6139).
set -uo pipefail
# HOOK-FAILOPEN: record why this hook is failing open (config/lib/failopen.sh,
# installed at <hooks>/lib/failopen.sh). Logging only: it runs in a subshell
# with its output discarded, so it can never change this hook's exit code,
# stdout or stderr, whatever set -e/-u or the environment do to it.
failopen() {
  (
    set +eu
    d="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)" || exit 0
    for f in "$d/lib/failopen.sh" "$d/../lib/failopen.sh"; do
      if [ -f "$f" ]; then . "$f" && aw_failopen outbox-flush "$@"; exit 0; fi
    done
  ) > /dev/null 2>&1 || true
}
# No EXIT trap: on bash 3.2 a trap turns a set -u abort under set -e into exit 0. A crash keeps its exit code and
# is not counted under Claude Code (see "Fail-open logging" in .agents/rules/hooks-protocol.md); under Codex/Cursor the
# adapter counts it. The one trap is on TERM: Claude Code's host timeout sends TERM to the whole process group, so a
# slow foreground command dies at once and the hook logs `host-term`, then re-raises TERM (exit 143, as without it).
# A TERM sent to this pid alone would wait for the foreground command; the host doesn't send that.
trap 'failopen host-term; trap - TERM; kill -TERM $$' TERM
[ -n "${AW_JUDGE_CHILD:-}" ] && exit 0

INPUT="$(cat 2>/dev/null || true)"
[ -n "$INPUT" ] || { failopen empty-input; exit 0; }
command -v jq > /dev/null 2>&1 || { failopen jq-missing; exit 0; }

SESSION_ID="$(printf '%s' "$INPUT" | jq -r '.session_id // empty')"
TEAMMATE_NAME="$(printf '%s' "$INPUT" | jq -r '.teammate_name // empty')"
[ -n "$SESSION_ID" ] || { failopen input "$INPUT"; exit 0; }

OUTBOX_DIR="${AW_OUTBOX_DIR:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/judge/outbox}"
OUTBOX_FILE="$OUTBOX_DIR/$SESSION_ID.jsonl"
[ -f "$OUTBOX_FILE" ] || exit 0
[ -s "$OUTBOX_FILE" ] || exit 0

HOOK_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
for _aw_f in "$HOOK_DIR/lib/locks.sh" "$HOOK_DIR/../lib/locks.sh"; do
  # shellcheck source=../lib/locks.sh
  if [ -f "$_aw_f" ]; then . "$_aw_f" 2> /dev/null && break; fi
done
for _aw_f in "$HOOK_DIR/lib/outbox.sh" "$HOOK_DIR/../lib/outbox.sh"; do
  if [ -f "$_aw_f" ]; then . "$_aw_f" 2> /dev/null && break; fi
done
type aw_queue_repair > /dev/null 2>&1 || aw_queue_repair() { AW_QUEUE_BROKEN=""; }
command -v acquire_lock > /dev/null 2>&1 || { failopen locks-lib-missing; exit 0; }

# The lead's items have a null agentType; a teammate's carry its name.
PENDING='(.agentType == (if $n == "" then null else $n end)) and .held != true'
LOCK_DIR="$OUTBOX_FILE.lock"
acquire_lock "$LOCK_DIR" 5 || { failopen outbox-lock-timeout; exit 0; }
aw_queue_repair "$OUTBOX_FILE" || failopen outbox-unwritable
[ -z "$AW_QUEUE_BROKEN" ] || failopen outbox-broken-line
LIST="" MARKED=""
if LIST="$(jq -rs --arg n "$TEAMMATE_NAME" "map(select($PENDING)) | group_by(.to) | .[] | \"- to \\(.[0].to // \"the recipient you meant\"): \\(map(.text) | join(\" | \") | .[0:300])\"" "$OUTBOX_FILE" 2> /dev/null)"; then
  if [ -n "$LIST" ]; then
    if jq -c --arg n "$TEAMMATE_NAME" "if $PENDING then .held = true else . end" "$OUTBOX_FILE" > "$OUTBOX_FILE.tmp" 2> /dev/null \
      && mv "$OUTBOX_FILE.tmp" "$OUTBOX_FILE" 2> /dev/null; then
      MARKED=1
    else
      failopen outbox-unwritable
    fi
  fi
else
  failopen outbox-unreadable
fi
release_lock "$LOCK_DIR"
[ -n "$MARKED" ] || exit 0

printf '%s\n%s\n' "Queued messages of yours were never sent. Before you stop, send one SendMessage to each recipient below. The queued text is attached to it by itself, so write one line and don't repeat it." "$LIST" >&2
exit 2
