#!/usr/bin/env bash
# claude-bypass.sh — the owner's permission mode (2026-10-14): every Claude Code session starts in bypassPermissions,
# so all sessions on the box run in the same mode and messages between them are never held for approval (a session
# holds a peer's message when the two modes differ). Sourced by setup.sh.
#
#   aw_claude_bypass <settings.json>   set permissions.defaultMode = "bypassPermissions", touching no other key
#   AW_NO_CLAUDE_BYPASS=1              skip (opt out)
#   AW_DRY_RUN=1                       print, write nothing
#
# setup.sh calls it after the provider install, so a fresh settings.json (copied from config/settings.json, which
# doesn't carry the key) and an existing one both get only this key. A file that isn't one JSON object, or that can't
# be written, is left alone and the step returns 1.
# shellcheck source=json-config.sh
source "$(dirname "${BASH_SOURCE[0]}")/json-config.sh"

aw_claude_bypass() {
  local settings="$1" tmp
  [ "${AW_NO_CLAUDE_BYPASS:-0}" = 1 ] && { echo "  permission mode: skipped (AW_NO_CLAUDE_BYPASS=1)"; return 0; }
  if [ -L "$settings" ] && [ ! -e "$settings" ]; then aw_config_target "$settings" > /dev/null; return 1; fi
  [ -f "$settings" ] || return 0
  if ! aw_json_blank "$settings" && ! aw_json_object "$settings"; then
    echo "  WARN: $settings is not one JSON object; permission mode not set" >&2
    return 1
  fi
  if [ "$(jq -r '.permissions.defaultMode // empty' "$settings" 2> /dev/null)" = bypassPermissions ]; then
    echo "  permission mode: bypassPermissions (already set)"
    return 0
  fi
  if [ "${AW_DRY_RUN:-0}" = 1 ]; then
    echo "  [dry-run] would set permissions.defaultMode = bypassPermissions in $settings"
    return 0
  fi
  aw_seed_config "$settings" || return 1   # jq writes nothing for an empty file (#6120)
  tmp="$(mktemp)" || return 1
  if ! { jq '.permissions = ((.permissions // {}) + {defaultMode: "bypassPermissions"})' "$settings" > "$tmp" &&
    aw_replace_json "$settings" "$tmp"; }; then
    rm -f "$tmp"
    echo "  WARN: $settings: permission mode not set" >&2
    return 1
  fi
  rm -f "$tmp"
  echo "  permission mode: bypassPermissions set in $settings"
}
