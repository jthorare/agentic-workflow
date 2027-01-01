#!/usr/bin/env bash
# Cursor adapter for Agentic Workflow installer.
# Sourced by setup.sh (after providers/lib.sh). Defines cursor_* functions only.
#
# Verified against cursor-agent 2026.09.02 (bundle source, 2026-09-28):
#   - Skills: user dirs scanned in order ~/.cursor/skills, ~/.claude/skills*,
#     ~/.codex/skills*, ~/.grok/skills*, ~/.agents/skills (*third-party dirs,
#     on by default). Entries are de-duplicated by the path suffix after the
#     config dir (e.g. `skills/review/SKILL.md`), first wins — so linking the
#     same skill names into ~/.cursor/skills does not double-register when the
#     Claude or Codex dirs are also populated, and ~/.cursor/skills wins.
#   - Custom agents: ~/.cursor/agents/*.md (also ~/.claude/agents when
#     third-party is on), merged by `name`, .cursor first. Frontmatter keys:
#     name, description, model (default "inherit"; "fast" allowed), readonly,
#     background/is_background, tools. Files must be real files (symlinks
#     pointing outside the root are rejected), so agents are rendered+copied.
#   - MCP: ~/.cursor/mcp.json `mcpServers` (no CLI `add`; `cursor-agent mcp`
#     only lists/enables/logs in). New servers may need approval on first use
#     (`cursor-agent mcp enable <name>` or `--approve-mcps`).

CURSOR_DIR="${CURSOR_DIR:-$HOME/.cursor}"

cursor_detect() { aw_has cursor-agent || aw_has cursor; }
cursor_skills_dir() { echo "$CURSOR_DIR/skills"; }
cursor_agents_dir() { echo "$CURSOR_DIR/agents"; }

# Merge our servers into ~/.cursor/mcp.json with jq. Idempotent; every server
# not named by the toolkit is preserved untouched. Our entries are upserted so
# a moved repo path (the serena wrapper) is corrected on re-run, and a server the toolkit retired (AW_MCP_RETIRED)
# is removed.
cursor_register_mcp() {
  local mcp_file="$CURSOR_DIR/mcp.json" servers tmp
  echo ""
  echo "Registering MCP servers with Cursor ($mcp_file)..."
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
  # Servers the toolkit no longer ships (AW_MCP_RETIRED, less any name still in AW_MCP_SERVERS) go first, then ours
  # are upserted.
  local retired name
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

  if [ -f "$mcp_file" ] && cmp -s "$tmp" "$mcp_file"; then
    echo "  mcp.json: up to date ($(printf '%s' "$servers" | jq -r 'keys | join(", ")'))"
  elif aw_dry; then
    echo "  [dry-run] would upsert into $mcp_file: $(printf '%s' "$servers" | jq -r 'keys | join(", ")')"
  else
    mkdir -p "$CURSOR_DIR"
    if ! aw_replace_json "$mcp_file" "$tmp"; then
      echo "  WARN: could not write $mcp_file — leaving it alone"
      rm -f "$tmp"; config_refused=1; return 0
    fi
    chmod 600 "$mcp_file"
    echo "  mcp.json: upserted $(printf '%s' "$servers" | jq -r 'keys | join(", ")')"
  fi
  rm -f "$tmp"
}

# Stock Cursor plugins with no use next to the `gh` CLI and the registered MCP servers (#4940).
# `./setup.sh --prune-plugins` removes their directories one marketplace directory down, as
# ~/.cursor/plugins/cache/<marketplace>/<name>, by these exact names only; every other plugin stays.
# A directory with one of these names directly under cache/ is never removed (#5021): the cache layout is not verified
# on a box that has Cursor plugins, and if Cursor keys a marketplace as `github`, that directory holds every plugin of
# the marketplace. It is named instead, so the user can look.
AW_CURSOR_PLUGINS_PRUNE="finance google-calendar pstack github"

cursor_prune_plugins() {
  [ "${AW_PRUNE_PLUGINS:-0}" = "1" ] || return 0
  local root="$CURSOR_DIR/plugins/cache" n market name hit
  echo ""
  echo "Pruning unused Cursor plugins ($root)..."
  for n in $AW_CURSOR_PLUGINS_PRUNE; do
    hit=0
    for market in "$root"/*/; do
      [ -d "$market" ] || continue
      # A symlinked marketplace (a local one under development) points outside the cache: never prune through it.
      [ -L "${market%/}" ] && continue
      name="$(basename "${market%/}")"
      # A directory named like a listed plugin is a marketplace of another name's plugin only when it is not that
      # plugin's own marketplace (github/github): never look for `github` inside `finance`.
      case " $AW_CURSOR_PLUGINS_PRUNE " in *" $name "*) [ "$name" = "$n" ] || continue ;; esac
      [ -e "${market%/}/$n" ] || [ -L "${market%/}/$n" ] && hit=1
      aw_prune_plugin_dir "${market%/}/$n" "plugin $n"
    done
    # Name the kept directory only on a run that removed (or would remove) something, so a second run is silent.
    if [ "$hit" = "1" ] && { [ -e "$root/$n" ] || [ -L "$root/$n" ]; }; then
      echo "  note: $root/$n is kept: it may be a marketplace directory, not the plugin $n; remove it by hand if it is the plugin"
    fi
  done
}

cursor_install_hooks() {
  local hooks_script="$TOOLKIT_DIR/providers/cursor/install-hooks.sh"
  echo ""
  if [ -f "$hooks_script" ]; then
    TOOLKIT_DIR="$TOOLKIT_DIR" AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$hooks_script"
  else
    echo "  (no providers/cursor/install-hooks.sh — skipping)"
  fi
  # judge's SessionStart health hook (honors AW_DRY_RUN itself).
  AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$TOOLKIT_DIR/scripts/install-judge-hooks.sh" --provider cursor
  # sindri's SessionStart nudge (honors AW_DRY_RUN itself).
  AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$TOOLKIT_DIR/scripts/install-sindri-hooks.sh" --provider cursor
  # The retry guard (issue 4248; honors AW_DRY_RUN itself).
  AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$TOOLKIT_DIR/scripts/install-retry-guard.sh" --provider cursor
  # The duplicate-script gate (#4221; honors AW_DRY_RUN itself).
  AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$TOOLKIT_DIR/scripts/install-dup-script-guard.sh" --provider cursor
  # The heavy-nudge hook (#7482; honors AW_DRY_RUN itself).
  AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$TOOLKIT_DIR/scripts/install-heavy-nudge.sh" --provider cursor
}

cursor_install_agents() {
  local manifest="$AW_STATE_ROOT/managed/agents-cursor.json"
  aw_run mkdir -p "$AW_STATE_ROOT/managed"
  aw_dry || { [ -f "$manifest" ] || echo '{}' > "$manifest"; }
  install_agents "$TOOLKIT_DIR/config/agents" "$(cursor_agents_dir)" "$manifest" cursor
  echo "  cursor: lean agent types → $(cursor_agents_dir) (manifest: $manifest)"
}

# Cursor keeps user rules in the app's settings, not in a file, so the voice and the worktree rule can't be written for it.
# Skill runs still get both through the preamble.
# The pasteable copy has the user's name filled in (aw_voice_name), so it's written under the state root.
cursor_install_voice() {
  local out
  out="$(aw_voice_copy_path)"
  aw_write_voice_copy "$(aw_voice_name "$out")"
  echo "  voice: Cursor has no global rules file; paste $out into"
  echo "         Cursor > Settings > Rules > User Rules once (skills read it on their own)"
  echo "  worktree rule: paste $TOOLKIT_DIR/config/worktree-rule.md there too (skills read it through the preamble)"
  cursor_install_rules
}

# The toolkit's own rule files in ~/.cursor/rules (cursor-agent's "User Rule" folder, read in every project), each one alwaysApply: aw-gh-elevated.mdc (gh and git push ask for full
# permissions on the first try) and aw-shell-hygiene.mdc (config/shell-hygiene.md with frontmatter). Other files there stay.
cursor_install_rules() {
  local dir="$CURSOR_DIR/rules" tmp
  if aw_dry; then
    echo "  [dry-run] would write aw-gh-elevated.mdc and aw-shell-hygiene.mdc to $dir"
    return 0
  fi
  tmp="$(mktemp)"
  { printf -- '---\ndescription: How to run shell commands\nalwaysApply: true\n---\n\n'; cat "$TOOLKIT_DIR/config/shell-hygiene.md"; } > "$tmp"
  if aw_write_config "$dir/aw-shell-hygiene.mdc" "$tmp"; then echo "  rule: $dir/aw-shell-hygiene.mdc"; else config_refused=1; fi
  if aw_write_config "$dir/aw-gh-elevated.mdc" "$TOOLKIT_DIR/config/cursor/aw-gh-elevated.mdc"; then echo "  rule: $dir/aw-gh-elevated.mdc"; else config_refused=1; fi
  rm -f "$tmp"
}

cursor_install() {
  echo ""
  echo "=== Provider: Cursor ==="
  aw_install_skills_into "$(cursor_skills_dir)"
  cursor_install_hooks
  cursor_install_voice
  aw_install_levers cursor
  cursor_register_mcp
  cursor_prune_plugins
}
