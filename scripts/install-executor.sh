#!/usr/bin/env bash
# Turn the Sindri Executor layer on or off (docs/csharp/executor.md). On: register the stdio MCP server 'executor' with each
# provider and write the marker that makes 'sindri serve' open the listener. Off (--uninstall): remove both.
# Direct MCP routes are never touched. An 'executor' entry that is not ours is left as it is.
# Usage: scripts/install-executor.sh [--providers claude,codex,cursor,antigravity] [--uninstall] [--dry-run]
# Exit: 0 done, 1 a registration failed (entries this run added are removed again), 2 usage.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
TOOLKIT_DIR="${TOOLKIT_DIR:-$root}"
AW_DRY_RUN="${AW_DRY_RUN:-0}"
uninstall=0
providers=""
while [ $# -gt 0 ]; do
  case "$1" in
    --providers) providers="${2:-}"; shift 2 || { echo "--providers needs a value" >&2; exit 2; } ;;
    --uninstall) uninstall=1; shift ;;
    --dry-run) AW_DRY_RUN=1; shift ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
done
export AW_DRY_RUN TOOLKIT_DIR
# shellcheck source=/dev/null
source "$root/providers/lib.sh"
CLAUDE_DIR="${CLAUDE_DIR:-$HOME/.claude}"
for p in claude codex cursor antigravity; do
  # shellcheck source=/dev/null
  source "$root/providers/$p/install.sh"
done

sindri_home="${AW_SINDRI_HOME:-$AW_STATE_ROOT/sindri-app}"
marker="$sindri_home/executor/enabled"
worker="$AW_STATE_ROOT/bin/cs/current/aw-executor-stdio"
channel="$sindri_home/executor/broker.sock"
claude_json="${CLAUDE_CONFIG_DIR:+$CLAUDE_CONFIG_DIR/.claude.json}"
claude_json="${claude_json:-$HOME/.claude.json}"

[ -n "$providers" ] || providers="claude codex cursor antigravity"
providers="${providers//,/ }"

# Present on this box: the CLI for claude and codex, the config folder for the other two.
installed() {
  case "$1" in
    claude) command -v claude >/dev/null 2>&1 ;;
    codex) command -v codex >/dev/null 2>&1 ;;
    cursor) [ -d "$CURSOR_DIR" ] ;;
    antigravity) [ -d "$ANTIGRAVITY_CONFIG_DIR" ] ;;
    *) echo "unknown provider: $1" >&2; exit 2 ;;
  esac
}

json_command() { [ -s "$1" ] && jq -r '.mcpServers.executor | if . == null then "" else (.command // .url // "?") end' "$1" 2>/dev/null || true; }

# 'codex mcp get' exits 1 both for a missing entry and for a failure, so a failed get counts as "none" only when the list
# reads fine and has no 'executor' in it. Anything else is UNKNOWN, which is never overwritten or removed.
codex_registered() {
  command -v codex >/dev/null 2>&1 || return 0
  local out
  if out="$(codex mcp get executor --json 2>/dev/null)"; then
    printf '%s' "$out" | jq -er '.transport.command // .transport.url // "?"' 2>/dev/null || echo "$UNKNOWN"
  elif ! { out="$(codex mcp list --json 2>/dev/null)" && printf '%s' "$out" | jq -e 'all(.[]; .name != "executor")' >/dev/null 2>&1; }; then
    echo "$UNKNOWN"
  fi
}
UNKNOWN="unknown"

# The command of the provider's 'executor' entry; empty when it has none.
registered() {
  case "$1" in
    claude) json_command "$claude_json" ;;
    codex) codex_registered ;;
    cursor) json_command "$CURSOR_DIR/mcp.json" ;;
    antigravity) json_command "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json" ;;
  esac
}

ours() { [ "${1##*/}" = aw-executor-stdio ]; }

add() {
  case "$1" in
    claude) claude mcp add --scope user executor -- "$worker" "$channel" >/dev/null ;;
    codex) codex mcp add executor -- "$worker" "$channel" >/dev/null ;;
    cursor) AW_MCP_SERVERS="$(aw_executor_catalog "$worker" "$channel")" AW_MCP_RETIRED="" cursor_register_mcp >/dev/null ;;
    antigravity) AW_MCP_SERVERS="$(aw_executor_catalog "$worker" "$channel")" AW_MCP_RETIRED="" antigravity_register_mcp >/dev/null ;;
  esac
  [ "$(registered "$1")" = "$worker" ]
}

drop_json() {
  local tmp
  tmp="$(mktemp)"
  if jq 'del(.mcpServers.executor)' "$1" > "$tmp" && aw_replace_json "$1" "$tmp"; then rm -f "$tmp"; else rm -f "$tmp"; return 1; fi
}

remove() {
  case "$1" in
    claude) claude mcp remove --scope user executor >/dev/null ;;
    codex) codex mcp remove executor >/dev/null ;;
    cursor) drop_json "$CURSOR_DIR/mcp.json" ;;
    antigravity) drop_json "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json" ;;
  esac
}

if [ "$uninstall" = 1 ]; then
  failed=0
  for p in $providers; do
    installed "$p" || continue
    current="$(registered "$p")"
    if [ "$current" = "$UNKNOWN" ]; then
      echo "  WARN: executor: could not read $p's 'executor' entry, left as it is"; failed=1; continue
    fi
    ours "$current" || continue
    if aw_dry; then echo "  [dry-run] would remove 'executor' from $p"
    elif remove "$p"; then echo "  executor: removed from $p"
    else echo "  WARN: executor: could not remove it from $p"; failed=1
    fi
  done
  # A provider that was not asked for, or failed, may still use the listener: the marker goes only when none does.
  left=""
  for p in claude codex cursor antigravity; do
    current="$(registered "$p")"
    if ours "$current" || { [ "$current" = "$UNKNOWN" ] && installed "$p"; }; then left="$left $p"; fi
  done
  if aw_dry; then
    echo "  [dry-run] would remove $marker once no provider is registered"
  elif [ -n "$left" ]; then
    echo "  the listener stays on: still registered with$left"
  elif [ -f "$marker" ]; then
    rm -f "$marker"
    echo "  Executor layer off. Run 'sindri restart' to close the listener."
  fi
  exit "$failed"
fi

if ! aw_dry && [ ! -x "$worker" ]; then
  echo "executor: $worker is missing (fix: ./setup.sh)" >&2
  exit 1
fi
added=""
failed=0
for p in $providers; do
  if ! installed "$p"; then echo "  executor: $p is not installed, skipped"; continue; fi
  current="$(registered "$p")"
  if [ "$current" = "$worker" ]; then echo "  executor: already registered with $p"; continue; fi
  if [ "$current" = "$UNKNOWN" ]; then
    echo "  WARN: executor: could not read $p's 'executor' entry, not overwriting it"
    failed=1
    break
  fi
  if [ -n "$current" ] && ! ours "$current"; then echo "  executor: $p already has its own 'executor' server, left as it is"; continue; fi
  if aw_dry; then echo "  [dry-run] would register 'executor' with $p ($worker $channel)"; continue; fi
  # An entry of ours that names an older worker path is replaced.
  if [ -n "$current" ]; then remove "$p" || true; fi
  if add "$p"; then
    added="$added $p"
    echo "  executor: registered with $p"
  else
    echo "  WARN: executor: registration with $p failed"
    failed=1
    break
  fi
done

if [ "$failed" = 1 ]; then
  for p in $added; do
    if remove "$p"; then echo "  executor: rolled back $p"; else echo "  WARN: executor: could not roll back $p"; fi
  done
  exit 1
fi
if aw_dry; then
  echo "  [dry-run] would write $marker"
  exit 0
fi
mkdir -p "${marker%/*}"
chmod 700 "${marker%/*}"
: > "$marker"
echo "  Executor layer on. Run 'sindri restart', then start a new agent session in a repo of the Sindri profile."
