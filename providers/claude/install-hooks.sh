#!/usr/bin/env bash
# Claude Code base hooks: PreToolUse guards, Bash PermissionRequest and SessionStart context.
# Copies config/hooks/*.sh to ~/.claude/hooks/ and merges the entries into
# ~/.claude/settings.json. Lever hooks (context-guard, done-gate, ...) stay in
# scripts/install-*.sh behind their own approval step.
#
# Usage: providers/claude/install-hooks.sh [--uninstall] [--target-dir DIR]
#        --target-dir DIR  install into DIR as if it were the agent's config home: DIR/settings.json,
#                          DIR/hooks/*.sh, and hook commands in settings.json that name DIR/hooks
#                          (absolute), so ~/.claude is never read or written (a separate-login home)
# Env:   TOOLKIT_DIR   (default: repo root)
#        CLAUDE_DIR    (default: ~/.claude)
#        SETTINGS_FILE (default: $CLAUDE_DIR/settings.json)
#        AW_NO_CLAUDE_BYPASS=1 removes the Bash auto-approval hook
set -euo pipefail
USAGE="Usage: providers/claude/install-hooks.sh [--uninstall] [--target-dir DIR]"
UNINSTALL=0
TARGET_DIR=""
while [ $# -gt 0 ]; do
  case "$1" in
    --uninstall) UNINSTALL=1; shift ;;
    --target-dir)
      [ $# -ge 2 ] && [ -n "$2" ] || { echo "$USAGE" >&2; exit 2; }
      TARGET_DIR="$2"; shift 2 ;;
    --target-dir=*)
      TARGET_DIR="${1#--target-dir=}"
      [ -n "$TARGET_DIR" ] || { echo "$USAGE" >&2; exit 2; }
      shift ;;
    *) shift ;;
  esac
done
SCRIPT_DIR="${TOOLKIT_DIR:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
CLAUDE_DIR="${CLAUDE_DIR:-$HOME/.claude}"
SETTINGS_FILE="${SETTINGS_FILE:-$CLAUDE_DIR/settings.json}"
HOOKS_DIR="$CLAUDE_DIR/hooks"
# Hook commands in settings.json: the literal ~/.claude path by default, DIR/hooks under --target-dir.
CMD_DIR="~/.claude/hooks"
HOOKS_PATH_RE='\.claude/hooks'
if [ -n "$TARGET_DIR" ]; then
  case "$TARGET_DIR" in /*) ;; *) TARGET_DIR="$PWD/$TARGET_DIR" ;; esac
  TARGET_DIR="${TARGET_DIR%/}"
  CLAUDE_DIR="$TARGET_DIR"
  SETTINGS_FILE="$TARGET_DIR/settings.json"
  HOOKS_DIR="$TARGET_DIR/hooks"
  CMD_DIR="$HOOKS_DIR"
  HOOKS_PATH_RE='hooks'
fi

permission_action=install
if [ "$UNINSTALL" = 1 ] || [ "${AW_NO_CLAUDE_BYPASS:-0}" = 1 ]; then permission_action=remove; fi
if [ "${AW_DRY_RUN:-0}" = "1" ]; then
  echo "  [dry-run] would $([ "$UNINSTALL" = 1 ] && echo 'run --uninstall on ')copy config/hooks/*.sh → $HOOKS_DIR and merge hooks into $SETTINGS_FILE"
  echo "  [dry-run] would $permission_action Bash PermissionRequest auto-approval for bypassPermissions"
  exit 0
fi

# The merged settings in $SETTINGS_FILE.tmp become the settings file (a symlink stays one, #6134).
put_settings() {
  local rc=0
  aw_replace_json "$SETTINGS_FILE" "$SETTINGS_FILE.tmp" || rc=1
  rm -f "$SETTINGS_FILE.tmp"
  return "$rc"
}
# A link to a missing file would read as "no settings file" below and be skipped without a word.
refuse_broken_link() {
  if [ -L "$SETTINGS_FILE" ] && [ ! -e "$SETTINGS_FILE" ]; then aw_config_target "$SETTINGS_FILE" > /dev/null; exit 1; fi
}

if [ "$UNINSTALL" = 1 ]; then
  # Remove exactly the entries this installer writes (the canonical Bash
  # safety group, the EnterWorktree|Agent worktree guard, Bash PermissionRequest and the
  # git-context/prism-context SessionStart commands).
  # Script files in ~/.claude/hooks/ are left in place: lever installers
  # reference the same copies.
  # shellcheck source=../../config/lib/merge-hook.sh
  source "$SCRIPT_DIR/config/lib/merge-hook.sh"
  refuse_broken_link
  if [ -f "$SETTINGS_FILE" ] && ! aw_json_blank "$SETTINGS_FILE" && command -v jq &>/dev/null; then
    aw_json_object "$SETTINGS_FILE" || { echo "  claude hooks: $SETTINGS_FILE is not a JSON object; left it alone. Fix it, then run setup again" >&2; exit 1; }
    jq --arg re "$HOOKS_PATH_RE" '
      def ours: test("/" + $re + "/(block-destructive|block-push-main|block-worktree-add|detect-secrets|rtk-rewrite|git-context|prism-context)\\.sh$");
      if .hooks then
        .hooks.PreToolUse = [ .hooks.PreToolUse[]? | select(((.matcher == "Bash" or .matcher == "EnterWorktree|Agent") and ([.hooks[]? | (.command // "") | ours] | all)) | not) ]
        | .hooks.SessionStart = [ .hooks.SessionStart[]? | .hooks = [ .hooks[]? | select((.command // "") | ours | not) ] | select(.hooks | length > 0) ]
        | if (.hooks.PreToolUse | length) == 0 then .hooks |= del(.PreToolUse) else . end
        | if (.hooks.SessionStart | length) == 0 then .hooks |= del(.SessionStart) else . end
      else . end' "$SETTINGS_FILE" > "$SETTINGS_FILE.tmp" && put_settings
    merge_hook "$SETTINGS_FILE" PermissionRequest aw:bash-permission null
    echo "  claude hooks: safety, PermissionRequest and SessionStart entries removed from $SETTINGS_FILE"
  fi
  exit 0
fi

# shellcheck source=../../config/hooks/adapters/install-lib.sh
source "$SCRIPT_DIR/config/hooks/adapters/install-lib.sh"
refuse_broken_link
aw_retire_prism_hooks "$SETTINGS_FILE" "$HOOKS_DIR"

# --- Safety Hooks ---
echo ""
echo "Installing safety hooks..."

mkdir -p "$HOOKS_DIR"
# A fresh agent home has no settings.json yet; the default install leaves a missing one alone.
# An empty one is seeded in both cases (#6120).
if { [ -n "$TARGET_DIR" ] && [ ! -f "$SETTINGS_FILE" ]; } || { [ -f "$SETTINGS_FILE" ] && aw_json_blank "$SETTINGS_FILE"; }; then
  aw_seed_config "$SETTINGS_FILE"
fi

for hook_file in "$SCRIPT_DIR/config/hooks/"*.sh; do
  [ -f "$hook_file" ] || continue
  hook_name="$(basename "$hook_file")"
  cp "$hook_file" "$HOOKS_DIR/$hook_name"
  chmod +x "$HOOKS_DIR/$hook_name"
  echo "  $hook_name: installed"
done
# The safety hooks log HOOK-FAILOPEN through lib/failopen.sh next to them.
mkdir -p "$HOOKS_DIR/lib"
cp "$SCRIPT_DIR/config/lib/failopen.sh" "$HOOKS_DIR/lib/failopen.sh"
# done-gate, scope-gate, send-gate and prompt-sort attach images through lib/image-paths.sh next to them.
cp "$SCRIPT_DIR/config/lib/image-paths.sh" "$HOOKS_DIR/lib/image-paths.sh"
# done-gate, prompt-sort and sindri-tasks kill a timed-out script and its children through lib/kill-tree.sh next to them.
cp "$SCRIPT_DIR/config/lib/kill-tree.sh" "$HOOKS_DIR/lib/kill-tree.sh"
# The cost wrapper (hook-run.sh, copied with config/hooks/*.sh above) records through lib/hook-cost.sh and stamps each record
# with lib/VERSION (docs/hooks/hook-costs.md). The safety group below is never wrapped.
cp "$SCRIPT_DIR/config/lib/hook-cost.sh" "$HOOKS_DIR/lib/hook-cost.sh"
hooks_version="$(git -C "$SCRIPT_DIR" rev-parse --short=8 HEAD 2>/dev/null)" || hooks_version=""
printf '%s\n' "${hooks_version:-unknown}" > "$HOOKS_DIR/lib/VERSION"

# Merge safety hooks into existing settings.json
if [ -f "$SETTINGS_FILE" ] && command -v jq &>/dev/null; then
  # Replace any existing Bash matcher entry with the canonical one (fully idempotent, handles version drift)
  HOOK_BASH_ENTRY='{"matcher":"Bash","hooks":[{"type":"command","command":"'"$CMD_DIR"'/block-destructive.sh"},{"type":"command","command":"'"$CMD_DIR"'/block-push-main.sh"},{"type":"command","command":"'"$CMD_DIR"'/block-worktree-add.sh"},{"type":"command","command":"'"$CMD_DIR"'/detect-secrets.sh"},{"type":"command","command":"'"$CMD_DIR"'/rtk-rewrite.sh"}]}'
  # Claude Code's own worktree tools (EnterWorktree, Agent with isolation: "worktree") go through the same
  # block-worktree-add.sh, which denies them in a Sindri-profiled repo. Codex, Cursor and Antigravity have no such tools.
  HOOK_WT_ENTRY='{"matcher":"EnterWorktree|Agent","hooks":[{"type":"command","command":"'"$CMD_DIR"'/block-worktree-add.sh"}]}'
  jq --argjson entry "$HOOK_BASH_ENTRY" --argjson wt "$HOOK_WT_ENTRY" \
    '.hooks.PreToolUse = ([.hooks.PreToolUse[]? | select(.matcher != "Bash" and .matcher != "EnterWorktree|Agent")] + [$entry, $wt])' \
    "$SETTINGS_FILE" > "$SETTINGS_FILE.tmp" \
    && put_settings
  echo "  hooks.PreToolUse: Bash safety hooks and the EnterWorktree|Agent worktree guard installed (idempotent replace)"

  # Claude can still ask about zsh syntax in bypassPermissions. Use the template's
  # mode check on upgrades too, leaving other Bash hooks and aw:fleet in place.
  permission_entry=null
  if [ "$permission_action" = install ]; then
    permission_entry="$(jq -ce '.hooks.PermissionRequest[] | select(any(.hooks[]; .command | endswith("# aw:bash-permission")))' "$SCRIPT_DIR/config/settings.json")"
  fi
  merge_hook "$SETTINGS_FILE" PermissionRequest aw:bash-permission "$permission_entry"
  echo "  hooks.PermissionRequest: $permission_action Bash auto-approval for bypassPermissions"

  # Add git-context SessionStart hook if not already present
  if ! jq -e '.hooks.SessionStart[]? | select(.hooks[]?.command | test("git-context"))' "$SETTINGS_FILE" &>/dev/null; then
    HOOK_ENTRY='[{"hooks":[{"type":"command","command":"'"$CMD_DIR"'/git-context.sh"}]}]'
    if jq -e 'has("hooks") and (.hooks | has("SessionStart"))' "$SETTINGS_FILE" &>/dev/null; then
      jq --argjson entry '{"hooks":[{"type":"command","command":"'"$CMD_DIR"'/git-context.sh"}]}' '.hooks.SessionStart += [$entry]' \
        "$SETTINGS_FILE" > "$SETTINGS_FILE.tmp" \
        && put_settings
    else
      jq --argjson entries "$HOOK_ENTRY" '.hooks.SessionStart = $entries' \
        "$SETTINGS_FILE" > "$SETTINGS_FILE.tmp" \
        && put_settings
    fi
    echo "  hooks.SessionStart: git-context added"
  fi

  # Remove the legacy bridge-context SessionStart hook left by older installs
  # (it queried the removed /memory/context endpoint). Drops only that command
  # from each group, then any group left empty. No-op when absent.
  if jq -e '[.hooks.SessionStart[]?.hooks[]? | (.command // "") | select(test("bridge-context\\.sh"))] | length > 0' "$SETTINGS_FILE" &>/dev/null; then
    jq '.hooks.SessionStart = [ .hooks.SessionStart[]?
          | .hooks = [ .hooks[]? | select((.command // "") | test("bridge-context\\.sh") | not) ]
          | select(.hooks | length > 0) ]' \
      "$SETTINGS_FILE" > "$SETTINGS_FILE.tmp" && put_settings
    echo "  hooks.SessionStart: removed legacy bridge-context hook"
  fi
  if [ -f "$HOOKS_DIR/bridge-context.sh" ]; then
    rm -f "$HOOKS_DIR/bridge-context.sh"
    echo "  bridge-context.sh: removed legacy copy from $HOOKS_DIR"
  fi

  # Print installed hooks by owner (aw:* = agentic-workflow, prism = prism connect)
  # shellcheck source=../../config/lib/merge-hook.sh
  source "$SCRIPT_DIR/config/lib/merge-hook.sh"
  echo "  hooks by owner:"
  hook_owners "$SETTINGS_FILE" | awk -F'\t' '{printf "    %-18s %-8s %s\n", $1, $3, $4}'
fi
