#!/usr/bin/env bash
# Fixtures only. No model, network, real credentials or user transcripts.
set -eu
cd "$(dirname "$0")/../.."
python3 -I -B scripts/test_aw_evolution.py
if [ -d tests/evolution ]; then
  python3 -I -B -m unittest discover -s tests/evolution
fi

# Exercise the actual provider adapter with a private installation and synthetic input.
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
export HOME="$tmp" AW_STATE_DIR="$tmp/state" AW_SINDRI_HOME="$tmp/sindri"
export AW_HOOKS_DIR="$tmp/hooks" ANTIGRAVITY_HOOKS_FILE="$tmp/config/hooks.json"
export AW_DRY_RUN=0 AW_EVOLUTION_DISABLE=0
mkdir -p "$AW_STATE_DIR/bin/cs/current" "$tmp/config"
cp scripts/aw-evolution.py "$AW_STATE_DIR/bin/cs/current/aw-evolution"
bash providers/antigravity/install-hooks.sh >/dev/null
jq -e 'has("aw:evolution-agy")' "$ANTIGRAVITY_HOOKS_FILE" >/dev/null
send_event() {
  echo '{"hookEventName":"PostToolUse","conversationId":"demo","toolCall":{"name":"run_command","args":{"CommandLine":"aw-commands search private"}}}' |
    "$AW_HOOKS_DIR/adapters/antigravity.sh" "$AW_HOOKS_DIR/evolution-agy.sh" >/dev/null
}
send_event
AW_EVOLUTION_DISABLE=1 send_event
python3 -I - "$AW_SINDRI_HOME/evolution/signals.db" <<'PY'
import sqlite3
import sys
with sqlite3.connect(sys.argv[1]) as db:
    assert db.execute("select count(*) from signal where kind='catalog'").fetchone() == (1,)
    assert "private" not in "".join(db.iterdump())
PY
bash providers/antigravity/install-hooks.sh --uninstall >/dev/null
jq -e 'has("aw:evolution-agy") | not' "$ANTIGRAVITY_HOOKS_FILE" >/dev/null
echo 'Antigravity hook install, collection, opt-out and removal passed'
