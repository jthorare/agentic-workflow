#!/usr/bin/env bash
# Claude Code adapter for Agentic Workflow installer.
# Sourced by setup.sh (after providers/lib.sh). Defines claude_* functions only.
#
# End state (unchanged from the pre-multi-provider setup.sh):
#   ~/.claude/skills/<name>  → symlinks into this repo (+ bootstrap, + external packs)
#   ~/.claude/settings.json  (copied if absent; statusLine + WINCH hooks merged)
#   ~/.claude/statusline.sh, ~/.claude/shell-integration.sh (+ rc source line)
#   ~/.claude/hooks/*        via providers/claude/install-hooks.sh
#   ~/.claude/agents/*.md    via --install-agents
#   MCP servers registered with `claude mcp add --scope user`

CLAUDE_DIR="${CLAUDE_DIR:-$HOME/.claude}"

claude_detect() { aw_has claude; }
claude_skills_dir() { echo "$CLAUDE_DIR/skills"; }
claude_agents_dir() { echo "$CLAUDE_DIR/agents"; }

claude_install_settings() {
  echo ""
  echo "Installing Claude Code settings..."
  local settings="$CLAUDE_DIR/settings.json"
  # shellcheck source=../../config/lib/merge-hook.sh
  source "$TOOLKIT_DIR/config/lib/merge-hook.sh"
  if [ -f "$settings" ] && ! aw_json_blank "$settings"; then
    echo "  settings.json already exists."
    echo "  Current file will NOT be overwritten."
    echo "  Compare manually: diff $settings $TOOLKIT_DIR/config/settings.json"
  else
    aw_run mkdir -p "$CLAUDE_DIR"
    if aw_dry; then aw_run cp "$TOOLKIT_DIR/config/settings.json" "$settings"
    else aw_write_config "$settings" "$TOOLKIT_DIR/config/settings.json"; fi
    echo "  settings.json: copied"
  fi

  echo ""
  echo "Installing statusline..."
  aw_run cp "$TOOLKIT_DIR/config/statusline.sh" "$CLAUDE_DIR/statusline.sh"
  aw_run chmod +x "$CLAUDE_DIR/statusline.sh"
  echo "  statusline script installed"

  { [ -f "$settings" ] && ! aw_json_blank "$settings"; } || return 0
  if ! aw_dry && ! aw_json_object "$settings"; then
    echo "  settings.json: $settings is not a JSON object; left it alone. Fix it, then run setup again" >&2
    return 1
  fi
  # Resize hooks are owned, tagged entries ("# aw:winch"): installed no matter what other
  # Stop/PreToolUse hooks exist, replaced in place on re-run, never touching other hooks.
  # Migration: the old untagged form read the global $HOME/.claude/shell_pid file, which the
  # shell integration no longer writes; those commands (and only those) are removed.
  # Per-window: walks up to this session's own tty and signals only the shell that wrote
  # ~/.claude/shell_pid.d/<tty>. No pid file is shared between windows.
  local WINCH_CMD='p=$PPID; for i in 1 2 3 4 5 6 7 8; do o=$(ps -o ppid=,tty= -p $p 2>/dev/null); set -- $o; t=$2; case $t in ""|"??"|-) p=$1;; *) f="$HOME/.claude/shell_pid.d/$t"; [ -f "$f" ] && kill -WINCH "$(cat "$f")" 2>/dev/null; break;; esac; done; '
  local legacy_jq='[.hooks.Stop[]?, .hooks.PreToolUse[]? | .hooks[]? | (.command // "") | select(contains("$HOME/.claude/shell_pid\"") and (contains("# aw:") | not))] | length'
  local legacy_n
  legacy_n=$(jq "$legacy_jq" "$settings" 2>/dev/null || echo 0)
  if aw_dry; then
    echo "  [dry-run] would merge statusLine into $settings if absent"
    echo "  [dry-run] would migrate $legacy_n legacy global-shell_pid resize hook(s) and set per-tty '# aw:winch' hooks on Stop + PreToolUse"
    return 0
  fi

  # Add statusLine key if absent (use has() so null values are not re-merged)
  if ! jq -e 'has("statusLine")' "$settings" &>/dev/null; then
    jq '. + {"statusLine": {"type": "command", "command": "~/.claude/statusline.sh"}}' "$settings" > "$settings.tmp" \
      && aw_replace_json "$settings" "$settings.tmp" || { rm -f "$settings.tmp"; return 1; }
    rm -f "$settings.tmp"
    echo "  statusLine config added to existing settings.json"
  fi

  if [ "$legacy_n" -gt 0 ]; then
    jq 'def legacy: (.command // "") | (contains("$HOME/.claude/shell_pid\"") and (contains("# aw:") | not));
        reduce ("Stop","PreToolUse") as $e (.;
          if .hooks[$e] then
            .hooks[$e] = [ .hooks[$e][] | .hooks = [ (.hooks // [])[] | select(legacy | not) ] | select(.hooks | length > 0) ]
            | if (.hooks[$e] | length) == 0 then .hooks |= del(.[$e]) else . end
          else . end)' "$settings" > "$settings.tmp" \
      && aw_replace_json "$settings" "$settings.tmp" || { rm -f "$settings.tmp"; return 1; }
    rm -f "$settings.tmp"
    echo "  resize hooks: migrated $legacy_n legacy global-shell_pid hook(s)"
  fi
  local stop_hook ptu_hook
  stop_hook=$(jq -n --arg c "$WINCH_CMD sleep 0.05; true # aw:winch" '{hooks:[{type:"command",command:$c}]}')
  ptu_hook=$(jq -n --arg c "$WINCH_CMD true # aw:winch" '{matcher:".*",hooks:[{type:"command",command:$c}]}')
  merge_hook "$settings" Stop aw:winch "$stop_hook" || return 1
  merge_hook "$settings" PreToolUse aw:winch "$ptu_hook" || return 1
  echo "  hooks.Stop / hooks.PreToolUse: per-tty resize hooks set (aw:winch)"
}

claude_install_shell_integration() {
  echo ""
  echo "Installing shell integration (statusline width sync)..."
  if aw_dry; then
    echo "  [dry-run] would write $CLAUDE_DIR/shell-integration.sh and source it from ~/.zshrc / ~/.bashrc"
    return 0
  fi

  local si_file="$CLAUDE_DIR/shell-integration.sh" si_tmp
  si_tmp="$(mktemp)"
  cat > "$si_tmp" << 'SHELL_EOF'
# Claude Code shell integration — written by Agentic Workflow setup.sh
# Records THIS terminal's width in ~/.claude/terminal_width.d/<tty> (e.g. ttys003) and
# this shell's pid in ~/.claude/shell_pid.d/<tty>, so statusline.sh and the Claude Code
# hooks of a session running in this terminal can find them. Everything is keyed by tty:
# nothing is shared between windows. statusline.sh normally reads the tty size directly and
# uses this file only as a fallback. Only an interactive shell attached to a tty writes, and
# never a Claude Code tool shell (CLAUDECODE is set; its COLUMNS/tput values are bogus).
# When zsh/bash receive SIGWINCH they refresh $COLUMNS (ioctl TIOCGWINSZ) before the trap.

_claude_update_width() {
  case $- in *i*) ;; *) return 0 ;; esac
  [ -t 1 ] || return 0
  [ -z "${CLAUDECODE:-}" ] || return 0
  local tty width
  tty=$(basename "$(tty 2>/dev/null)")
  case "$tty" in ""|"not a tty"|"not") return 0 ;; esac
  mkdir -p "$HOME/.claude/terminal_width.d" "$HOME/.claude/shell_pid.d" 2>/dev/null
  printf '%s\n' "$$" > "$HOME/.claude/shell_pid.d/$tty"
  # $COLUMNS (kept current by the shell) first; tput cols when it is unset.
  width="${COLUMNS:-$(tput cols 2>/dev/null)}"
  [ -n "$width" ] && [ "$width" -gt 0 ] 2>/dev/null && \
    printf '%s\n' "$width" > "$HOME/.claude/terminal_width.d/$tty"
  return 0
}

if [ -n "$ZSH_VERSION" ]; then
  autoload -U add-zsh-hook 2>/dev/null && add-zsh-hook precmd _claude_update_width
  trap '_claude_update_width' WINCH
elif [ -n "$BASH_VERSION" ]; then
  [[ "$PROMPT_COMMAND" != *"_claude_update_width"* ]] && \
    PROMPT_COMMAND="${PROMPT_COMMAND:+$PROMPT_COMMAND; }_claude_update_width"
  trap '_claude_update_width' WINCH
fi

_claude_update_width
SHELL_EOF

  if cmp -s "$si_tmp" "$si_file" 2>/dev/null; then
    echo "  shell-integration.sh: already up to date (skipped)"
  else
    if ! mv "$si_tmp" "$si_file"; then
      echo "  WARN: could not write $si_file — leaving it alone" >&2
      rm -f "$si_tmp"; config_refused=1; return 0
    fi
    echo "  shell-integration.sh: written"
  fi
  rm -f "$si_tmp"

  local line='[ -f ~/.claude/shell-integration.sh ] && source ~/.claude/shell-integration.sh'
  local rc added=""
  for rc in "$HOME/.zshrc" "$HOME/.bashrc"; do
    [ -f "$rc" ] || continue
    if ! grep -qF 'source ~/.claude/shell-integration.sh' "$rc" 2>/dev/null; then
      printf '\n# Claude Code statusline width sync\n%s\n' "$line" >> "$rc"
      added="$added $rc"
      echo "  Added to $rc"
    else
      echo "  Already in $rc"
    fi
  done

  if [ -n "$added" ]; then
    echo ""
    echo "  Shell integration added. To enable width sync in this session:"
    for rc in $added; do echo "    source $rc"; done
  fi
}

# config/mcp.json holds only xcodebuildmcp, which needs Xcode and belongs to the ios pack (#4940): copied on macOS when
# the pack is on (the catalog, aw_set_mcp_catalog, gates it the same way). With the pack off, the xcodebuildmcp entry an
# older setup wrote is removed from ~/.claude/mcp.json; every other server in the file stays.
claude_install_legacy_mcp_json() {
  local mcp_file="$CLAUDE_DIR/mcp.json" tmp
  # Both branches below write the file when it lacks or holds our entry, so one that can't be read is refused first.
  if [ -L "$mcp_file" ] && [ ! -e "$mcp_file" ] && aw_has_pack ios; then
    aw_config_target "$mcp_file" > /dev/null || config_refused=1
    return 0
  fi
  if [ -f "$mcp_file" ] && ! aw_json_blank "$mcp_file" && ! aw_json_object "$mcp_file" &&
    { aw_has_pack ios || grep -q xcodebuildmcp "$mcp_file"; }; then
    echo "  WARN: $mcp_file is not valid JSON (one object) — leaving it alone"
    config_refused=1
    return 0
  fi
  if ! aw_has_pack ios; then
    [ -f "$mcp_file" ] && jq -e '(.mcpServers // {}) | has("xcodebuildmcp")' "$mcp_file" &>/dev/null || return 0
    echo ""
    if aw_dry; then
      echo "  [dry-run] would remove xcodebuildmcp from $mcp_file (the ios pack is off)"
      return 0
    fi
    tmp="$(mktemp)"
    if ! { jq 'del(.mcpServers.xcodebuildmcp)' "$mcp_file" > "$tmp" && aw_replace_json "$mcp_file" "$tmp"; }; then
      rm -f "$tmp"; config_refused=1; return 0
    fi
    rm -f "$tmp"
    echo "  xcodebuildmcp: removed from $mcp_file (the ios pack is off; ./setup.sh --with-ios adds it back)"
    return 0
  fi
  [ "$(uname)" = "Darwin" ] || return 0
  echo ""
  echo "Installing MCP config..."
  if [ -f "$mcp_file" ] && jq -e '(.mcpServers // {}) | has("xcodebuildmcp")' "$mcp_file" &>/dev/null; then
    echo "  mcp.json already exists."
    echo "  Current file will NOT be overwritten."
    echo "  Compare manually: diff $mcp_file $TOOLKIT_DIR/config/mcp.json"
  elif [ -f "$mcp_file" ] && jq -e 'type == "object"' "$mcp_file" &>/dev/null; then
    # The file is there without the entry (a run without the ios pack removed it): add it back, keep the rest.
    if aw_dry; then
      echo "  [dry-run] would add xcodebuildmcp to $mcp_file"
    else
      tmp="$(mktemp)"
      if ! { jq --slurpfile ours "$TOOLKIT_DIR/config/mcp.json" '.mcpServers = ((.mcpServers // {}) + $ours[0].mcpServers)' "$mcp_file" > "$tmp" \
        && aw_replace_json "$mcp_file" "$tmp"; }; then
        rm -f "$tmp"; config_refused=1; return 0
      fi
      rm -f "$tmp"
      echo "  mcp.json: xcodebuildmcp added"
    fi
  elif [ -f "$mcp_file" ] && ! aw_json_blank "$mcp_file"; then
    echo "  WARN: $mcp_file is not valid JSON — leaving it alone"
    config_refused=1
  else
    if aw_dry; then aw_run cp "$TOOLKIT_DIR/config/mcp.json" "$mcp_file"
    else aw_write_config "$mcp_file" "$TOOLKIT_DIR/config/mcp.json" || { config_refused=1; return 0; }; fi
    echo "  mcp.json: copied"
  fi
}

claude_install_hooks() {
  echo ""
  echo "Installing Claude Code hooks..."
  local hooks_script="$TOOLKIT_DIR/providers/claude/install-hooks.sh"
  if [ ! -f "$hooks_script" ]; then
    echo "  WARN: $hooks_script not found — safety hooks not installed"
  else
    TOOLKIT_DIR="$TOOLKIT_DIR" CLAUDE_DIR="$CLAUDE_DIR" AW_DRY_RUN="${AW_DRY_RUN:-0}" bash "$hooks_script"
  fi

  # judge's SessionStart health hook lands after settings.json is seeded.
  if aw_dry; then
    echo "  [dry-run] would run scripts/install-judge-hooks.sh"
  else
    bash "$TOOLKIT_DIR/scripts/install-judge-hooks.sh"
  fi
  # sindri's SessionStart nudge and per-prompt fix-task hook.
  if aw_dry; then
    echo "  [dry-run] would run scripts/install-sindri-hooks.sh (sindri-nudge, sindri-tasks)"
  else
    bash "$TOOLKIT_DIR/scripts/install-sindri-hooks.sh"
  fi
  # The retry guard: a pre-tool gate and a post-tool record (issue 4248).
  if aw_dry; then
    echo "  [dry-run] would run scripts/install-retry-guard.sh (retry-gate, retry-record)"
  else
    bash "$TOOLKIT_DIR/scripts/install-retry-guard.sh"
  fi
  # The duplicate-script gate: points a script that redoes a catalog helper at the helper (#4221).
  if aw_dry; then
    echo "  [dry-run] would run scripts/install-dup-script-guard.sh (dup-script-gate)"
  else
    bash "$TOOLKIT_DIR/scripts/install-dup-script-guard.sh"
  fi
  # The heavy-nudge hook: advises wrapping raw dotnet/xcodebuild/ios-sim/playwright commands with heavy (#7482).
  if aw_dry; then
    echo "  [dry-run] would run scripts/install-heavy-nudge.sh (heavy-nudge)"
  else
    bash "$TOOLKIT_DIR/scripts/install-heavy-nudge.sh"
  fi
  aw_install_levers claude
}

claude_mcp_present() {
  local name="$1"
  if [ -f "$HOME/.claude.json" ] && jq -e --arg n "$name" '.mcpServers[$n] != null' "$HOME/.claude.json" &>/dev/null; then
    return 0
  fi
  # `claude mcp get` health-checks and may rewrite ~/.claude.json; skip it in dry-run.
  aw_dry && return 1
  claude mcp get "$name" &>/dev/null
}

claude_mcp_add() {
  local envflags=() e
  for e in ${AW_MCP_ENV[@]+"${AW_MCP_ENV[@]}"}; do envflags+=(--env "$e"); done
  aw_run claude mcp add --scope user "$AW_MCP_NAME" ${envflags[@]+"${envflags[@]}"} \
    -- "$AW_MCP_CMD" ${AW_MCP_ARGV[@]+"${AW_MCP_ARGV[@]}"}
}

# A retired server can sit in user scope and in local scope under any project (old installs ran `claude mcp add`
# without --scope from the repo), all in ~/.claude.json. Read it with jq so dry-run sees every scope too.
claude_mcp_local_projects() {
  [ -f "$HOME/.claude.json" ] || return 0
  jq -r --arg n "$1" '(.projects // {}) | to_entries[] | select(.value.mcpServers[$n] != null) | .key' "$HOME/.claude.json"
}

# The local entries the CLI can remove: under a directory that still exists and, inside a git repo, keyed at the main
# repository's root (the CLI keys local scope by it, also from a subdirectory or a linked worktree). Any other entry
# can't be removed with the CLI and is never loaded, so it is left alone.
claude_mcp_removable_projects() {
  local proj common top
  while IFS= read -r proj; do
    [ -d "$proj" ] || continue
    common="$(git -C "$proj" rev-parse --path-format=absolute --git-common-dir 2>/dev/null)" || common=""
    top=""; [ -z "$common" ] || top="$(cd "$common/.." && pwd -P)"
    [ -z "$top" ] || [ "$top" = "$(cd "$proj" && pwd -P)" ] || continue
    printf '%s\n' "$proj"
  done < <(claude_mcp_local_projects "$1")
}

# Present = a user entry, or a local one the CLI can remove.
claude_mcp_present_any_scope() {
  jq -e --arg n "$1" '.mcpServers[$n] != null' "$HOME/.claude.json" &>/dev/null && return 0
  [ -n "$(claude_mcp_removable_projects "$1")" ]
}

# Each local entry is removed from its own project directory; succeeds only if every removal does.
claude_mcp_remove() {
  local proj rc=0
  while IFS= read -r proj; do
    (cd "$proj" && aw_run claude mcp remove --scope local "$AW_MCP_NAME") || rc=1
  done < <(claude_mcp_removable_projects "$AW_MCP_NAME")
  if jq -e --arg n "$AW_MCP_NAME" '.mcpServers[$n] != null' "$HOME/.claude.json" &>/dev/null; then
    aw_run claude mcp remove --scope user "$AW_MCP_NAME" || rc=1
  fi
  return "$rc"
}

claude_retire_mcp() {
  aw_mcp_retire_cli "Claude Code" claude_mcp_present_any_scope claude_mcp_remove
}

claude_register_mcp() {
  aw_mcp_register_cli "Claude Code" claude_mcp_present claude_mcp_add
  claude_retire_mcp
}

# The plugins setup installs (#4940): playwright always, swift-lsp with the ios pack on macOS (the same gate as the
# xcodebuildmcp server, aw_set_mcp_catalog: both need Xcode; #5021).
AW_CLAUDE_PLUGINS="playwright@claude-plugins-official"
AW_CLAUDE_PLUGINS_IOS="swift-lsp@claude-plugins-official"
# The plugins an older setup installed and this one no longer does: almost never used, and each one adds its skill
# catalog or tools to every session. `./setup.sh --prune-plugins` removes them, by these exact names only.
AW_CLAUDE_PLUGINS_RETIRED="github@claude-plugins-official superpowers@claude-plugins-official compound-engineering@compound-engineering-plugin"
# The marketplaces an older setup added and this one no longer does. `--prune-plugins` removes one only when no plugin
# from it is left on the box (#5021).
AW_CLAUDE_MARKETPLACES_RETIRED="compound-engineering-plugin"

# Print the plugins this run installs, on one line.
claude_plugins_wanted() {
  if aw_has_pack ios && [ "$(uname)" = "Darwin" ]; then echo "$AW_CLAUDE_PLUGINS $AW_CLAUDE_PLUGINS_IOS"; else echo "$AW_CLAUDE_PLUGINS"; fi
}

# Print the plugins this run counts as retired, on one line (swift-lsp joins them when the ios pack is off; with the
# pack on it is never retired, on Linux too, where this run does not install it).
claude_plugins_retired() {
  if aw_has_pack ios; then echo "$AW_CLAUDE_PLUGINS_RETIRED"; else echo "$AW_CLAUDE_PLUGINS_RETIRED $AW_CLAUDE_PLUGINS_IOS"; fi
}

# The retired plugins still on this box. A plain run names each one and changes nothing: the user may have come to
# rely on one. With AW_PRUNE_PLUGINS=1 (./setup.sh --prune-plugins) each one is removed in three places: its
# `enabledPlugins` key in ~/.claude/settings.json, its install (`claude plugins uninstall`, when the CLI lists it) and
# its directory under ~/.claude/plugins/cache/<marketplace>/. When the uninstall fails, the key and the directory of
# that plugin stay (#5021): installed_plugins.json still lists it, and a listed plugin with no files is broken. A plugin
# that is not in claude_plugins_retired is never read or changed (warp, slack, playwright and anything else the user
# installed). Running sessions keep what they loaded; restart them after a prune.
claude_retire_plugins() {
  local settings="$CLAUDE_DIR/settings.json" installed="$CLAUDE_DIR/plugins/installed_plugins.json"
  local p cache in_settings in_cli tmp left=""
  for p in $(claude_plugins_retired); do
    cache="$CLAUDE_DIR/plugins/cache/${p#*@}/${p%@*}"
    in_settings=0; in_cli=0
    if [ -f "$settings" ] && jq -e --arg p "$p" '(.enabledPlugins // {}) | has($p)' "$settings" &>/dev/null; then in_settings=1; fi
    if [ -f "$installed" ] && jq -e --arg p "$p" '(.plugins // {}) | has($p)' "$installed" &>/dev/null; then in_cli=1; fi
    [ "$in_settings" = "1" ] || [ "$in_cli" = "1" ] || [ -e "$cache" ] || [ -L "$cache" ] || continue
    if [ "${AW_PRUNE_PLUGINS:-0}" != "1" ]; then
      left="$left ${p%@*}"
      continue
    fi
    if [ "$in_cli" = "1" ] && aw_has claude; then
      if aw_dry; then
        echo "  [dry-run] would run: claude plugins uninstall $p"
      elif claude plugins uninstall "$p" </dev/null >/dev/null 2>&1; then
        echo "  plugin $p: uninstalled"
      else
        echo "  WARN: plugin $p: claude plugins uninstall failed; its enabledPlugins key and cache directory are kept (non-fatal)"
        continue
      fi
    fi
    # The CLI may have removed the key already; read it again.
    if [ -f "$settings" ] && jq -e --arg p "$p" '(.enabledPlugins // {}) | has($p)' "$settings" &>/dev/null; then
      if aw_dry; then
        echo "  [dry-run] would remove $p from enabledPlugins in $settings"
      else
        tmp="$(mktemp)"
        jq --arg p "$p" 'del(.enabledPlugins[$p])' "$settings" > "$tmp" && aw_replace_json "$settings" "$tmp" || config_refused=1
        rm -f "$tmp"
        echo "  plugin $p: removed from enabledPlugins in $settings"
      fi
    fi
    aw_prune_plugin_dir "$cache" "plugin $p cache"
  done
  if [ -n "$left" ]; then
    echo "  no longer installed by setup, still on this box:$left"
    echo "  remove them with ./setup.sh --prune-plugins (add --dry-run to see the list first)"
  fi
  claude_retire_marketplaces
}

# Under AW_PRUNE_PLUGINS=1, remove each marketplace of AW_CLAUDE_MARKETPLACES_RETIRED in two places: its
# `extraKnownMarketplaces` entry in ~/.claude/settings.json (an older config/settings.json copy holds it) and its
# registration (`claude plugins marketplace remove`, when ~/.claude/plugins/known_marketplaces.json lists it). A
# marketplace stays, with a note, while any plugin from it is still enabled, installed or cached: one the user added,
# or a retired one whose uninstall failed. In a dry run the retired plugins are still there, so they don't count.
# Every other marketplace is never read or changed.
claude_retire_marketplaces() {
  [ "${AW_PRUNE_PLUGINS:-0}" = "1" ] || return 0
  local settings="$CLAUDE_DIR/settings.json" installed="$CLAUDE_DIR/plugins/installed_plugins.json"
  local known="$CLAUDE_DIR/plugins/known_marketplaces.json" m in_settings in_cli used tmp f d p skip
  skip=" "; if aw_dry; then skip=" $(claude_plugins_retired) "; fi
  for m in $AW_CLAUDE_MARKETPLACES_RETIRED; do
    in_settings=0; in_cli=0
    if [ -f "$settings" ] && jq -e --arg m "$m" '(.extraKnownMarketplaces // {}) | has($m)' "$settings" &>/dev/null; then in_settings=1; fi
    if [ -f "$known" ] && jq -e --arg m "$m" 'has($m)' "$known" &>/dev/null; then in_cli=1; fi
    [ "$in_settings" = "1" ] || [ "$in_cli" = "1" ] || continue
    used=""
    while IFS= read -r p; do
      [ -n "$p" ] || continue
      case "$skip" in *" $p "*) ;; *) used="$p" ;; esac
    done < <(
      [ -f "$settings" ] && jq -r --arg s "@$m" '((.enabledPlugins // {}) | keys[] | select(endswith($s)))' "$settings" 2>/dev/null
      [ -f "$installed" ] && jq -r --arg s "@$m" '((.plugins // {}) | keys[] | select(endswith($s)))' "$installed" 2>/dev/null
      for d in "$CLAUDE_DIR/plugins/cache/$m"/*/; do
        [ -d "$d" ] || continue
        d="${d%/}"; printf '%s@%s\n' "${d##*/}" "$m"
      done
    )
    if [ -n "$used" ]; then
      echo "  marketplace $m: kept ($used is still on this box)"
      continue
    fi
    if [ "$in_cli" = "1" ] && aw_has claude; then
      if aw_dry; then
        echo "  [dry-run] would run: claude plugins marketplace remove $m"
      elif claude plugins marketplace remove "$m" </dev/null >/dev/null 2>&1; then
        echo "  marketplace $m: removed"
      else
        echo "  WARN: marketplace $m: claude plugins marketplace remove failed; its extraKnownMarketplaces entry is kept (non-fatal)"
        continue
      fi
    fi
    if [ "$in_cli" = "1" ] && ! aw_has claude; then
      echo "  note: marketplace $m: no claude on PATH, so its known_marketplaces.json entry stays; only the extraKnownMarketplaces entry goes"
    fi
    # The CLI may have removed the entry already; read it again.
    if [ -f "$settings" ] && jq -e --arg m "$m" '(.extraKnownMarketplaces // {}) | has($m)' "$settings" &>/dev/null; then
      if aw_dry; then
        echo "  [dry-run] would remove $m from extraKnownMarketplaces in $settings"
      else
        tmp="$(mktemp)"
        jq --arg m "$m" 'del(.extraKnownMarketplaces[$m])' "$settings" > "$tmp" && aw_replace_json "$settings" "$tmp" || config_refused=1
        rm -f "$tmp"
        echo "  marketplace $m: removed from extraKnownMarketplaces in $settings"
      fi
    fi
  done
}

claude_install_plugins() {
  echo ""
  echo "Installing Claude Code plugins..."
  claude_retire_plugins
  if aw_dry; then
    echo "  [dry-run] would add the claude-plugins-official marketplace and install plugins: $(claude_plugins_wanted | sed 's/@[^ ]*//g; s/ /, /g')"
    return 0
  fi
  local plugin
  if claude plugins marketplace list 2>&1 | grep -q "claude-plugins-official"; then
    echo "  marketplace claude-plugins-official: already added"
  else
    claude plugins marketplace add "github:anthropics/claude-plugins-official" 2>&1 && \
      echo "  marketplace claude-plugins-official: added" || \
      echo "  marketplace claude-plugins-official: failed to add (non-fatal)"
  fi
  for plugin in $(claude_plugins_wanted); do
    if claude plugins list 2>&1 | grep -q "$plugin"; then
      echo "  plugin $plugin: already installed"
    else
      claude plugins install "$plugin" 2>&1 && \
        echo "  plugin $plugin: installed" || \
        echo "  plugin $plugin: failed to install (non-fatal)"
    fi
  done
}

claude_security_check() {
  if grep -qE "Users/${USER:-}/\*\*|home/${USER:-}/\*\*" "$CLAUDE_DIR/settings.local.json" 2>/dev/null; then
    echo "WARN: Broad Read rule detected in settings.local.json — narrow to repos/**, .claude/**, .agentic-workflow/**"
  fi
}

claude_install_agents() {
  local manifest="$AW_STATE_ROOT/managed/agents.json"
  aw_run mkdir -p "$AW_STATE_ROOT/managed"
  aw_dry || { [ -f "$manifest" ] || echo '{}' > "$manifest"; }
  install_agents "$TOOLKIT_DIR/config/agents" "$(claude_agents_dir)" "$manifest" claude
  echo "  claude: lean agent types → $(claude_agents_dir) (manifest: $manifest)"
}

claude_install_voice() { aw_retire_prism_block "$CLAUDE_DIR/CLAUDE.md"; aw_install_voice "$CLAUDE_DIR/CLAUDE.md"; aw_install_worktree_rule "$CLAUDE_DIR/CLAUDE.md"; }

# Full Claude install (skills, config, hooks, voice, MCP, plugins). Agents are opt-in
# via `setup.sh --install-agents`.
claude_install() {
  echo ""
  echo "=== Provider: Claude Code ==="
  aw_install_skills_into "$(claude_skills_dir)"
  claude_install_settings
  claude_install_hooks
  claude_install_shell_integration
  claude_install_voice
  claude_install_legacy_mcp_json
  claude_register_mcp
  echo "=== Security check ==="
  claude_security_check
  claude_install_plugins
}
