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
#   - Shell alias: adds `alias agy='agy --dangerously-skip-permissions'` to existing ~/.zshrc / ~/.bashrc
#     (AW_NO_AGY_BYPASS=1 opts out; mirrors Claude Code's bypassPermissions default).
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
  if [ -f "$mcp_file" ] && ! aw_json_blank "$mcp_file"; then
    if ! aw_json_object "$mcp_file"; then
      echo "  WARN: $mcp_file is not valid JSON (one object) — leaving it alone"
      rm -f "$tmp"; config_refused=1; return 0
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
  if ! jq --argjson ours "$servers" --argjson retired "$retired" \
    '.mcpServers = (((.mcpServers // {}) | with_entries(select(.key as $k | $retired | index($k) | not))) + $ours)' \
    "$tmp" > "$tmp.next" || ! jq -es 'length == 1 and (.[0] | type == "object")' "$tmp.next" >/dev/null 2>&1; then
    echo "  WARN: could not merge into $mcp_file (is mcpServers an object?) — leaving it alone"
    rm -f "$tmp" "$tmp.next"; return 0
  fi
  if ! mv "$tmp.next" "$tmp"; then
    echo "  WARN: could not write $mcp_file — leaving it alone"
    rm -f "$tmp" "$tmp.next"; config_refused=1; return 0
  fi

  if [ -s "$mcp_file" ] && cmp -s "$tmp" "$mcp_file"; then
    echo "  mcp_config.json: up to date ($(printf '%s' "$servers" | jq -r 'keys | join(", ")'))"
  elif aw_dry; then
    echo "  [dry-run] would upsert into $mcp_file: $(printf '%s' "$servers" | jq -r 'keys | join(", ")')"
  else
    mkdir -p "$ANTIGRAVITY_CONFIG_DIR"
    if ! aw_replace_json "$mcp_file" "$tmp"; then
      echo "  WARN: could not write $mcp_file — leaving it alone"
      rm -f "$tmp"; config_refused=1; return 0
    fi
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
  aw_install_worktree_rule "$ANTIGRAVITY_RULES_FILE"
  aw_install_shell_hygiene_rule "$ANTIGRAVITY_RULES_FILE"
}

antigravity_install_shell_alias() {
  echo ""
  echo "Installing Antigravity shell alias..."
  if [ "${AW_NO_AGY_BYPASS:-0}" = "1" ]; then
    echo "  agy alias: skipped (AW_NO_AGY_BYPASS=1)"
    return 0
  fi

  local line="alias agy='agy --dangerously-skip-permissions'"
  local rc checked=0
  local added=()
  for rc in "$HOME/.zshrc" "$HOME/.bashrc"; do
    [ -f "$rc" ] || continue
    checked=1
    if grep -qE "^[[:space:]]*alias[[:space:]]+agy=['\"]agy --dangerously-skip-permissions['\"][[:space:]]*(#.*)?$" "$rc" 2>/dev/null; then
      echo "  Already in $rc"
    elif grep -qE '^[[:space:]]*alias[[:space:]]+agy=' "$rc" 2>/dev/null; then
      echo "  $rc already defines an agy alias — leaving it alone"
    elif aw_dry; then
      echo "  [dry-run] would add $line to $rc"
    else
      if [ -s "$rc" ]; then
        [ -z "$(tail -c 1 "$rc")" ] || printf '\n' >> "$rc"
        printf '\n' >> "$rc"
      fi
      printf '# Antigravity CLI dangerous mode (added by Agentic Workflow setup.sh)\n%s\n' "$line" >> "$rc"
      added+=("$rc")
      echo "  Added to $rc"
    fi
  done

  if [ "$checked" -eq 0 ]; then
    echo "  no ~/.zshrc or ~/.bashrc found (skipped)"
  elif [ "${#added[@]}" -gt 0 ]; then
    echo ""
    echo "  Antigravity alias added. To enable it in this session:"
    for rc in "${added[@]}"; do echo "    source $rc"; done
  fi
}

antigravity_install() {
  echo ""
  echo "=== Provider: Antigravity ==="
  aw_install_skills_into "$(antigravity_skills_dir)"
  antigravity_install_hooks
  antigravity_install_voice
  antigravity_register_mcp
  antigravity_install_shell_alias
}
