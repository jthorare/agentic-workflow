#!/usr/bin/env bash
# Check both CLI argument vectors and both JSON files without touching the user's provider homes.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
export HOME="$work/home with spaces" AW_STATE_DIR="$work/state" AW_DRY_RUN=0
export CODEX_HOME="$HOME/.codex" CLAUDE_CONFIG_DIR="$HOME/.claude" CLAUDE_DIR="$HOME/.claude"
export CURSOR_DIR="$HOME/.cursor" ANTIGRAVITY_CONFIG_DIR="$HOME/.gemini/config"
export TOOLKIT_DIR="$root"
mkdir -p "$CURSOR_DIR" "$ANTIGRAVITY_CONFIG_DIR" "$CLAUDE_CONFIG_DIR" "$CODEX_HOME"
source "$root/providers/lib.sh"
for provider in claude codex cursor antigravity; do source "$root/providers/$provider/install.sh"; done

worker="$HOME/stamped build/aw-executor-stdio"
channel="$HOME/broker.socket"
AW_MCP_SERVERS="$(aw_executor_catalog "$worker" "$channel")"
AW_MCP_RETIRED=""
if [ "${1:-}" != --real-cli ]; then
  claude() { [ "$2" = add ] || return 1; printf '%s\n' "$@" > "$work/claude.args"; }
  codex() { [ "$2" = add ] || return 1; printf '%s\n' "$@" > "$work/codex.args"; }
fi
claude_register_mcp
codex_register_mcp
if [ "${1:-}" = --real-cli ]; then
  jq -e --arg w "$worker" --arg s "$channel" '.mcpServers.executor | .command == $w and .args == [$s]' "$CLAUDE_CONFIG_DIR/.claude.json"
  codex mcp get executor --json | jq -e --arg w "$worker" --arg s "$channel" '.transport | .command == $w and .args == [$s]'
else
  printf '%s\n' mcp add --scope user executor -- "$worker" "$channel" | cmp - "$work/claude.args"
  printf '%s\n' mcp add executor -- "$worker" "$channel" | cmp - "$work/codex.args"
fi
for f in "$CURSOR_DIR/mcp.json" "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json"; do
  echo '{"mcpServers":{"mine":{"command":"manual"}}}' > "$f"
done
for pass in 1 2; do
  cursor_register_mcp
  antigravity_register_mcp
  for f in "$CURSOR_DIR/mcp.json" "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json"; do
    jq -e --arg w "$worker" --arg s "$channel" '.mcpServers == {mine:{command:"manual"}, executor:{command:$w,args:[$s]}}' "$f"
    if [ "$pass" = 1 ]; then cp "$f" "$f.initial"; else cmp "$f" "$f.initial"; fi
  done
done
echo "PASS: four stdio registrations, no bearer or environment settings"
