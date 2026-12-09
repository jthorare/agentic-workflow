#!/usr/bin/env bash
# Antigravity CLI (`agy`) adapter for Agentic Workflow installer.
# Sourced by setup.sh (after providers/lib.sh). Defines antigravity_* functions only.
#
# Checked against agy on 2026-12-08 (its built-in agy-customizations skill and a live headless run):
#   - Skills: global skills are ~/.gemini/config/skills/<name>/SKILL.md (name + description frontmatter, the same
#     format as ours); workspace skills are <repo>/.agents/skills/. We link into the global dir only.
#   - Rules: ~/.gemini/GEMINI.md is read as a global rule file (a `prism connect` block there runs on every session),
#     so the reply voice goes there as the aw:voice block. Shared with the Gemini CLI.
#   - MCP: ~/.gemini/config/mcp_config.json `mcpServers` ({command, args, env} or {url}). `agy mcp add` exists, but a
#     jq merge keeps env and lets the retire list run in the same pass, like Cursor.
#   - Hooks: ~/.gemini/config/hooks.json, named hooks; installed by providers/antigravity/install-hooks.sh.
#   - No custom agent files in the Claude sense: `agy agents` lists built-in types only, so --install-agents skips it.

ANTIGRAVITY_CONFIG_DIR="${ANTIGRAVITY_CONFIG_DIR:-$HOME/.gemini/config}"
ANTIGRAVITY_RULES_FILE="${ANTIGRAVITY_RULES_FILE:-$HOME/.gemini/GEMINI.md}"

antigravity_detect() { aw_has agy; }
antigravity_skills_dir() { echo "$ANTIGRAVITY_CONFIG_DIR/skills"; }

# Upsert our servers into mcp_config.json and drop retired ones; every other server is left as it is. agy creates the
# file empty (0 bytes), which counts as {}.
antigravity_register_mcp() {
  local mcp_file="$ANTIGRAVITY_CONFIG_DIR/mcp_config.json" servers tmp retired name
  echo ""
  echo "Registering MCP servers with Antigravity ($mcp_file)..."
  servers="$(printf '%s' "${AW_MCP_SERVERS:-[]}" | jq -c '
    map({key: .name, value: ({command: .command, args: (.args // [])}
      + (if (.env // {}) == {} then {} else {env: .env} end))}) | from_entries')"
  tmp="$(mktemp)"
  if [ -s "$mcp_file" ]; then
    if ! jq -e 'type == "object"' "$mcp_file" &>/dev/null; then
      echo "  WARN: $mcp_file is not valid JSON — leaving it alone"
      rm -f "$tmp"; return 0
    fi
    cp "$mcp_file" "$tmp"
  else
    echo '{}' > "$tmp"
  fi
  retired="$(printf '%s\n' ${AW_MCP_RETIRED:-} | jq -R . | jq -sc --argjson ours "$servers" \
    'map(select(. as $n | $n != "" and ($ours | has($n) | not)))')"
  for name in $(printf '%s' "$retired" | jq -r '.[]'); do
    if jq -e --arg n "$name" '(.mcpServers // {}) | has($n)' "$tmp" &>/dev/null; then
      if aw_dry; then echo "  [dry-run] would remove $name from $mcp_file (retired)"; else echo "  $name: removed (retired)"; fi
    fi
  done
  jq --argjson ours "$servers" --argjson retired "$retired" \
    '.mcpServers = (((.mcpServers // {}) | with_entries(select(.key as $k | $retired | index($k) | not))) + $ours)' \
    "$tmp" > "$tmp.next"
  mv "$tmp.next" "$tmp"

  if [ -s "$mcp_file" ] && cmp -s "$tmp" "$mcp_file"; then
    echo "  mcp_config.json: up to date ($(printf '%s' "$servers" | jq -r 'keys | join(", ")'))"
  elif aw_dry; then
    echo "  [dry-run] would upsert into $mcp_file: $(printf '%s' "$servers" | jq -r 'keys | join(", ")')"
  else
    mkdir -p "$ANTIGRAVITY_CONFIG_DIR"
    mv "$tmp" "$mcp_file"
    chmod 600 "$mcp_file"
    echo "  mcp_config.json: upserted $(printf '%s' "$servers" | jq -r 'keys | join(", ")')"
  fi
  rm -f "$tmp"
}

antigravity_install_hooks() {
  echo ""
  TOOLKIT_DIR="$TOOLKIT_DIR" AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$TOOLKIT_DIR/providers/antigravity/install-hooks.sh"
  # Lever hooks mapped for agy (each honors AW_DRY_RUN itself): judge-health and sindri-nudge on SessionStart, done-gate on
  # Stop, external-write-guard on PreToolUse + turn-origin on PreInvocation. Not mapped yet: retry guard, dup-script gate,
  # wake gating, context-guard, scope-gate, trait-check (see config/hooks/adapters/README.md).
  AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$TOOLKIT_DIR/scripts/install-judge-hooks.sh" --provider antigravity
  AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$TOOLKIT_DIR/scripts/install-sindri-hooks.sh" --provider antigravity
  AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$TOOLKIT_DIR/scripts/install-done-gate.sh" --provider antigravity
  AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$TOOLKIT_DIR/scripts/install-external-write-guard.sh" --provider antigravity
  echo "  lever hooks: retry guard, dup-script gate, wake gating, context-guard, scope-gate, trait-check skipped for antigravity (not mapped yet)"
}

antigravity_install_agents() {
  echo "  antigravity: skipped (agy has no user-defined agent files; its subagent types are built in)"
}

antigravity_install_voice() {
  aw_retire_prism_block "$ANTIGRAVITY_RULES_FILE"
  aw_install_voice "$ANTIGRAVITY_RULES_FILE"
}

antigravity_install() {
  echo ""
  echo "=== Provider: Antigravity ==="
  aw_install_skills_into "$(antigravity_skills_dir)"
  antigravity_install_hooks
  antigravity_install_voice
  antigravity_register_mcp
}
