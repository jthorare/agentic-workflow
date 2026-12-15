#!/usr/bin/env bash
# Antigravity base hooks: the safety PreToolUse chain on run_command, the rtk rewrite (overwrite.CommandLine) and the
# SessionStart git context: the Antigravity equivalent of providers/cursor/install-hooks.sh.
#
# Scripts are copied to a provider-neutral dir (~/.agentic-workflow/hooks/) and every hook the toolkit writes to
# ~/.gemini/config/hooks.json is a named hook "aw:<id>" whose command runs through config/hooks/adapters/antigravity.sh.
# Reinstall and uninstall only ever touch those names.
#
# Usage: providers/antigravity/install-hooks.sh [--uninstall]
# Env:   ANTIGRAVITY_HOOKS_FILE (default ${ANTIGRAVITY_CONFIG_DIR:-~/.gemini/config}/hooks.json)
#        AW_HOOKS_DIR           (default ${AW_STATE_DIR:-~/.agentic-workflow}/hooks)
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck source=../../config/hooks/adapters/install-lib.sh
source "$ROOT/config/hooks/adapters/install-lib.sh"
aw_hooks_init antigravity

SAFETY_IDS="aw:block-destructive aw:block-push-main aw:block-worktree-add aw:detect-secrets"

if [ "${1:-}" = "--uninstall" ]; then
  for id in $SAFETY_IDS aw:rtk-rewrite; do aw_hook_unset PreToolUse "$id"; done
  aw_hook_unset PostToolUse aw:evolution-agy
  aw_hook_unset SessionStart aw:git-context
  echo "  antigravity hooks: safety + SessionStart entries removed from $AW_HOOKS_CONFIG"
  exit 0
fi

if [ "${AW_DRY_RUN:-0}" = "1" ]; then
  echo "  [dry-run] would copy hooks to $AW_HOOKS_INSTALL_DIR and merge aw:* named hooks into $AW_HOOKS_CONFIG"
  aw_retire_prism_hooks "$AW_HOOKS_CONFIG" "$AW_HOOKS_INSTALL_DIR"
  exit 0
fi

echo ""
echo "Installing Antigravity hooks..."
aw_hooks_stage
echo "  hooks: copied to $AW_HOOKS_INSTALL_DIR (adapter: adapters/antigravity.sh)"

# Named hooks for one event run in file order; the safety three go first so rtk-rewrite sees the original command.
aw_hook_set PreToolUse aw:block-destructive block-destructive.sh run_command
aw_hook_set PreToolUse aw:block-push-main block-push-main.sh run_command
aw_hook_set PreToolUse aw:block-worktree-add block-worktree-add.sh run_command
aw_hook_set PreToolUse aw:detect-secrets detect-secrets.sh run_command
aw_hook_set PreToolUse aw:rtk-rewrite rtk-rewrite.sh run_command
echo "  PreToolUse(run_command): block-destructive, block-push-main, block-worktree-add, detect-secrets, rtk-rewrite"

aw_hook_set PostToolUse aw:evolution-agy evolution-agy.sh run_command
aw_hook_set SessionStart aw:git-context git-context.sh
aw_retire_prism_hooks "$AW_HOOKS_CONFIG" "$AW_HOOKS_INSTALL_DIR"
echo "  SessionStart: git-context"
echo "  named hooks in $AW_HOOKS_CONFIG: $(jq -r 'keys | join(", ")' "$AW_HOOKS_CONFIG")"
