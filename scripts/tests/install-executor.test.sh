#!/usr/bin/env bash
# scripts/install-executor.sh in disposable homes with stub claude and codex CLIs: on, repeated on, a user's own entry, rollback and off.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
export HOME="$work/home" AW_STATE_DIR="$work/state" AW_DRY_RUN=0
export CODEX_HOME="$HOME/.codex" CLAUDE_CONFIG_DIR="$HOME/.claude" CLAUDE_DIR="$HOME/.claude"
export CURSOR_DIR="$HOME/.cursor" ANTIGRAVITY_CONFIG_DIR="$HOME/.gemini/config"
unset AW_SINDRI_HOME
mkdir -p "$CURSOR_DIR" "$ANTIGRAVITY_CONFIG_DIR" "$CLAUDE_CONFIG_DIR" "$CODEX_HOME" "$work/bin" "$AW_STATE_DIR/bin/cs/current"
worker="$AW_STATE_DIR/bin/cs/current/aw-executor-stdio"
printf '#!/bin/sh\n' > "$worker"
chmod +x "$worker"
marker="$AW_STATE_DIR/sindri-app/executor/enabled"

# Stubs: 'mcp add' and 'mcp remove' edit a JSON file the way each CLI would.
cat > "$work/bin/claude" <<'STUB'
#!/usr/bin/env bash
f="$CLAUDE_CONFIG_DIR/.claude.json"
[ -s "$f" ] || echo '{}' > "$f"
case "$2" in
  add) shift 6; jq --arg c "$1" '.mcpServers.executor = {command: $c}' "$f" > "$f.tmp" && mv "$f.tmp" "$f" ;;
  remove) jq 'del(.mcpServers.executor)' "$f" > "$f.tmp" && mv "$f.tmp" "$f" ;;
esac
STUB
cat > "$work/bin/codex" <<'STUB'
#!/usr/bin/env bash
f="$CODEX_HOME/executor"
case "$2" in
  add) [ -z "${FAIL_CODEX:-}" ] || exit 1; shift 4; printf '%s' "$1" > "$f" ;;
  get) [ -z "${BROKEN_CODEX:-}" ] && [ -f "$f" ] || exit 1; jq -n --arg c "$(cat "$f")" '{transport: {command: $c}}' ;;
  remove) rm -f "$f" ;;
  list) [ -z "${BROKEN_CODEX:-}" ] || exit 1; if [ -f "$f" ]; then echo '[{"name":"executor"}]'; else echo '[]'; fi ;;
esac
STUB
chmod +x "$work/bin/claude" "$work/bin/codex"
export PATH="$work/bin:$PATH"
run() { bash "$root/scripts/install-executor.sh" "$@"; }
command_in() { jq -r '.mcpServers.executor.command // ""' "$1"; }

run --dry-run
[ ! -e "$marker" ] && [ ! -e "$CURSOR_DIR/mcp.json" ] && [ ! -e "$CODEX_HOME/executor" ]

echo '{"mcpServers":{"executor":{"command":"mine"}}}' > "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json"
run
run
[ -f "$marker" ]
[ "$(command_in "$CLAUDE_CONFIG_DIR/.claude.json")" = "$worker" ]
[ "$(command_in "$CURSOR_DIR/mcp.json")" = "$worker" ]
[ "$(command_in "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json")" = mine ]
[ "$(cat "$CODEX_HOME/executor")" = "$worker" ]

run --uninstall
[ ! -e "$marker" ] && [ ! -e "$CODEX_HOME/executor" ]
[ -z "$(command_in "$CLAUDE_CONFIG_DIR/.claude.json")" ] && [ -z "$(command_in "$CURSOR_DIR/mcp.json")" ]
[ "$(command_in "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json")" = mine ]

rc=0
FAIL_CODEX=1 run || rc=$?
[ "$rc" = 1 ]
[ ! -e "$marker" ] && [ -z "$(command_in "$CLAUDE_CONFIG_DIR/.claude.json")" ]
# A codex that cannot be read is never overwritten or removed.
printf mine > "$CODEX_HOME/executor"
rc=0
BROKEN_CODEX=1 run || rc=$?
[ "$rc" = 1 ] && [ "$(cat "$CODEX_HOME/executor")" = mine ]
[ ! -e "$marker" ] && [ -z "$(command_in "$CLAUDE_CONFIG_DIR/.claude.json")" ]
rc=0
BROKEN_CODEX=1 run --uninstall || rc=$?
[ "$rc" = 1 ] && [ "$(cat "$CODEX_HOME/executor")" = mine ]
rm -f "$CODEX_HOME/executor"

# A config whose mcpServers is not an object is left byte for byte, on register and on removal.
bad='{"mcpServers":"mine","other":1}'
echo "$bad" > "$CURSOR_DIR/mcp.json"
echo "$bad" > "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json"
run --providers cursor || true
run --providers antigravity || true
run --providers cursor,antigravity --uninstall || true
[ "$(cat "$CURSOR_DIR/mcp.json")" = "$bad" ]
[ "$(cat "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json")" = "$bad" ]
echo "PASS: executor on, off, user entry kept, rollback, unreadable entry and bad config left alone"
