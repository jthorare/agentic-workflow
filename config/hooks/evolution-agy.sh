#!/usr/bin/env bash
# PostToolUse only. Never block the agent or copy a command to a log.
[ "${AW_EVOLUTION_DISABLE:-0}" != 1 ] || exit 0
worker="${AW_STATE_DIR:-$HOME/.agentic-workflow}/bin/cs/current/aw-evolution"
[ -f "$worker" ] || exit 0
python3 -I -B "$worker" record-agy >/dev/null 2>&1 || :
