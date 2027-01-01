#!/usr/bin/env bash
# scripts/check-serena-config.sh — verify .serena/project.yml and .agents/rules/mcp-servers.md parity.
#
# Usage: scripts/check-serena-config.sh [--root DIR]
# Exit codes:
#   0  all checks pass
#   1  one or more violations (each printed as `FAIL: <path> measured: ..., limit: ..., fix: ...`)
#   2  usage error or missing --root directory
#
# Bash 3.2 compatible (macOS /bin/bash): set -euo pipefail, no associative arrays, NO_COLOR-safe plain text.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

usage() {
  echo "ERR: usage: $0 [--root DIR]" >&2
  exit 2
}

while [ $# -gt 0 ]; do
  case "$1" in
    --root)
      [ $# -ge 2 ] && [ -n "$2" ] || usage
      root="$2"
      shift 2
      ;;
    -h|--help)
      usage
      ;;
    *)
      usage
      ;;
  esac
done

if [ ! -d "$root" ]; then
  echo "ERR: root directory not found: $root" >&2
  exit 2
fi

root="$(cd "$root" && pwd)"
findings=0

fail() {
  printf 'FAIL: %s measured: %s, limit: %s, fix: %s\n' "$1" "$2" "$3" "$4"
  findings=$((findings + 1))
}

project_yml="$root/.serena/project.yml"
mcp_rule="$root/.agents/rules/mcp-servers.md"
mcp_limit=3072

# Known Serena MCP tool names (from serena.tools.ToolRegistry).
valid_serena_tools=" activate_project create_text_file delete_lines delete_memory edit_memory execute_shell_command find_declaration find_file find_implementations find_referencing_symbols find_symbol get_current_config get_diagnostics_for_file get_diagnostics_for_symbol get_symbols_overview initial_instructions insert_after_symbol insert_at_line insert_before_symbol jet_brains_debug jet_brains_find_declaration jet_brains_find_implementations jet_brains_find_referencing_symbols jet_brains_find_symbol jet_brains_get_symbols_overview jet_brains_inline_symbol jet_brains_list_inspections jet_brains_move jet_brains_rename jet_brains_run_inspections jet_brains_safe_delete jet_brains_type_hierarchy list_dir list_memories list_queryable_projects onboarding open_dashboard query_project read_file read_memory remove_project rename_memory rename_symbol replace_content replace_in_files replace_lines replace_symbol_body restart_language_server safe_delete_symbol search_for_pattern serena_info serena_repl write_memory "

# Parse a YAML list key (block sequence `- item` or inline `[a, b]`) into one item per line.
yaml_list_items() {
  awk -v key="$2" '
    function trim(s) { sub(/^[ \t]+/, "", s); sub(/[ \t]+$/, "", s); return s }
    function unquote(s) {
      s = trim(s)
      if ((substr(s, 1, 1) == "\"" && substr(s, length(s), 1) == "\"") ||
          (substr(s, 1, 1) == "\x27" && substr(s, length(s), 1) == "\x27")) {
        s = substr(s, 2, length(s) - 2)
      }
      return s
    }
    /^[ \t]*#/ || /^[ \t]*$/ { next }
    {
      line = $0
      sub(/[ \t]+#.*$/, "", line)
      if (index(line, key ":") == 1) {
        val = substr(line, length(key) + 2)
        val = trim(val)
        if (val != "") {
          sub(/^\[/, "", val); sub(/\]$/, "", val)
          n = split(val, parts, ",")
          for (i = 1; i <= n; i++) {
            item = unquote(parts[i])
            if (item != "") print item
          }
          in_list = 0
        } else {
          in_list = 1
        }
        next
      }
      if (in_list) {
        if (line ~ /^[ \t]*-[ \t]*/) {
          sub(/^[ \t]*-[ \t]*/, "", line)
          item = unquote(line)
          if (item != "") print item
          next
        }
        in_list = 0
      }
    }
  ' "$1"
}

# Check 1: .serena/project.yml presence, C# block-sequence parity, and security posture.
if [ ! -f "$project_yml" ]; then
  fail ".serena/project.yml" "missing" "present" "create .serena/project.yml (run /bootstrap)"
else
  # Detect whether this repository contains C# solutions or projects.
  has_csharp=0
  if [ -n "$(find "$root" -maxdepth 4 \( -name .git -o -name node_modules -o -name bin -o -name obj \) -prune -o -type f \( -name '*.slnx' -o -name '*.csproj' \) -print -quit 2>/dev/null)" ]; then
    has_csharp=1
  fi

  if [ "$has_csharp" -eq 1 ]; then
    # scripts/serena-docker matches `^[[:space:]]*-[[:space:]]*csharp([[:space:]]|$)`.
    # Require canonical `language_servers:` (legacy `languages:` triggers a startup migration
    # write that crashes Serena >= 1.7 when .serena/project.yml is mounted :ro) and block-sequence
    # `- csharp` (inline `[csharp]` does not match scripts/serena-docker).
    has_block_csharp="$(awk '
      /^[ \t]*#/ || /^[ \t]*$/ { next }
      {
        line = $0
        sub(/[ \t]+#.*$/, "", line)
        if (line ~ /^language_servers:[ \t]*$/) { in_ls = 1; next }
        if (line ~ /^language_servers:/) { in_ls = 0; next }
        if (in_ls && line ~ /^[ \t]*-[ \t]*csharp([ \t]*)$/) { found = 1; exit }
        if (in_ls && line !~ /^[ \t]*-/) { in_ls = 0 }
      }
      END { print found + 0 }
    ' "$project_yml")"

    if [ "$has_block_csharp" -ne 1 ]; then
      actual_ls="$(grep -E '^(language_servers|languages):' "$project_yml" | head -n 1 || echo "missing")"
      if [ "$actual_ls" = "language_servers:" ]; then
        first_item="$(yaml_list_items "$project_yml" "language_servers" | tr '\n' ',' | sed 's/,$//')"
        actual_ls="language_servers=[${first_item:-empty}]"
      fi
      fail ".serena/project.yml" "$actual_ls" "block-sequence '- csharp'" "declare 'language_servers:' with a block-sequence '  - csharp' entry matching scripts/serena-docker"
    fi
  fi

  # Security posture: read_only: true
  if ! grep -qE '^read_only:[[:space:]]*true([[:space:]]*(#.*)?)?$' "$project_yml"; then
    actual_ro="$(grep -E '^read_only:' "$project_yml" | head -n 1 || echo "missing")"
    fail ".serena/project.yml" "$actual_ro" "read_only: true" "set 'read_only: true' in .serena/project.yml"
  fi

  # Security posture: excluded_tools must include execute_shell_command and read_file
  excluded=" $(yaml_list_items "$project_yml" "excluded_tools" | tr '\n' ' ') "
  case "$excluded" in
    *" execute_shell_command "*) ;;
    *) fail ".serena/project.yml" "excluded_tools missing execute_shell_command" "execute_shell_command excluded" "add '  - execute_shell_command' under excluded_tools in .serena/project.yml" ;;
  esac
  case "$excluded" in
    *" read_file "*) ;;
    *) fail ".serena/project.yml" "excluded_tools missing read_file" "read_file excluded" "add '  - read_file' under excluded_tools in .serena/project.yml" ;;
  esac

  # Security posture: activation_command must be empty or omitted
  bad_act="$(awk '
    /^[ \t]*#/ { next }
    /^activation_command:/ {
      val = $0
      sub(/^activation_command:[ \t]*/, "", val)
      sub(/[ \t]*#.*$/, "", val)
      sub(/[ \t]+$/, "", val)
      if (val != "" && val != "\"\"" && val != "\x27\x27" && val != "null" && val != "~") {
        print val
        exit
      }
      in_act = 1
      next
    }
    in_act {
      if ($0 ~ /^[ \t]+[^ \t#]/) { print $0; exit }
      if ($0 !~ /^[ \t]*$/) { in_act = 0 }
    }
  ' "$project_yml")"
  if [ -n "$bad_act" ]; then
    fail ".serena/project.yml" "activation_command=$bad_act" "empty activation_command" "clear activation_command in .serena/project.yml"
  fi
fi

# Check 2: .agents/rules/mcp-servers.md byte cap, intact server table, and valid serena: tool names.
mcp_bytes=0
if [ ! -f "$mcp_rule" ]; then
  fail ".agents/rules/mcp-servers.md" "missing" "${mcp_limit} bytes" "restore .agents/rules/mcp-servers.md"
else
  mcp_bytes="$(wc -c < "$mcp_rule" | tr -d ' ')"
  if [ "$mcp_bytes" -gt "$mcp_limit" ]; then
    fail ".agents/rules/mcp-servers.md" "${mcp_bytes} bytes" "${mcp_limit} bytes" "trim .agents/rules/mcp-servers.md to <= ${mcp_limit} bytes and move setup details to docs/reference/mcp-setup.md"
  fi

  # Must keep the backticked `| `<server>` |` table parsed by scripts/check-skill-requires.sh.
  known_servers=" $(sed -n 's/^| `\([a-z0-9_-]*\)` |.*/\1/p' "$mcp_rule" | tr '\n' ' ') "
  case "$known_servers" in
    *" serena "*) ;;
    *) fail ".agents/rules/mcp-servers.md" "server table missing backticked serena row" "backticked server table with serena" "keep the '| \`serena\` |' table intact for scripts/check-skill-requires.sh" ;;
  esac

  # Every `serena: <tool>` reference must name a real Serena MCP tool.
  found_tools="$(grep -oE 'serena:[[:space:]]*[a-z][a-z0-9_]*' "$mcp_rule" 2>/dev/null | sed -E 's/^serena:[[:space:]]*//' | LC_ALL=C sort -u || true)"
  if [ -n "$found_tools" ]; then
    while IFS= read -r tool; do
      [ -n "$tool" ] || continue
      case "$valid_serena_tools" in
        *" $tool "*) ;;
        *) fail ".agents/rules/mcp-servers.md" "unknown tool serena:${tool}" "valid Serena MCP tool" "replace 'serena: ${tool}' with a real Serena tool (e.g. find_symbol, find_referencing_symbols, get_symbols_overview)" ;;
      esac
    done <<< "$found_tools"
  fi
fi

if [ "$findings" -gt 0 ]; then
  exit 1
fi

printf 'PASS: .serena/project.yml and .agents/rules/mcp-servers.md (%s / %s bytes)\n' "$mcp_bytes" "$mcp_limit"
exit 0
