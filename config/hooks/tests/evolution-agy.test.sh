#!/usr/bin/env bash
# aw-hook's evolution-agy records a tool call of Antigravity in the signals database, with no word of the command, and records
# nothing when AW_EVOLUTION_DISABLE is 1. Fixtures only: no model, no network.
# Run: AW_HOOK_BIN=<aw-hook> bash config/hooks/tests/run-native.sh config/hooks/tests/evolution-agy.test.sh
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
WORK="$(cd "$(mktemp -d)" && pwd -P)"
trap 'find "$WORK" -delete 2> /dev/null' EXIT
export HOME="$WORK" AW_STATE_DIR="$WORK/state" AW_SINDRI_HOME="$WORK/sindri" AW_EVOLUTION_DISABLE=0
mkdir -p "$AW_STATE_DIR/bin/cs/current"
cp "$ROOT/scripts/aw-evolution.py" "$AW_STATE_DIR/bin/cs/current/aw-evolution"
send_event() {
  echo '{"hookEventName":"PostToolUse","conversationId":"demo","toolCall":{"name":"run_command","args":{"CommandLine":"aw-commands search private"}}}' |
    "$AW_HOOK_BIN" post-tool-use --provider antigravity --only evolution-agy > /dev/null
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
echo "PASS: one signal, and none when disabled"
