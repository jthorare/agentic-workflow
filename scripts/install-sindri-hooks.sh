#!/usr/bin/env bash
# Install the SessionStart nudge (aw:sindri-nudge) and the per-prompt fix-task hook (aw:sindri-tasks) for one host. The C# `sindri` itself is installed by
# scripts/install-cs.sh; this script is only the hook half, run by the provider installers.
#
#   install-sindri-hooks.sh [--provider claude|codex|cursor|antigravity]
#                                     install both hooks for that host (default claude); AW_DRY_RUN=1 prints them.
#                                     sindri-tasks is UserPromptSubmit on claude and codex; cursor's beforeSubmitPrompt can't add context, so none there.
#                                     antigravity gets the SessionStart nudge only (sindri-tasks needs PreInvocation, not verified live yet).
#
# The git template hook is a separate, explicit opt-in (it changes global git config): `sindri repo onboard --template`.
# The nudge is silent until sindri is installed, so it may land before or after the install.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
# shellcheck source=../config/hooks/adapters/install-lib.sh
source "$SCRIPT_DIR/config/hooks/adapters/install-lib.sh"
export AW_PROVIDER_ANTIGRAVITY=1
aw_parse_provider_args "$@" || exit 1
if [ ${#AW_ARGS[@]} -gt 0 ]; then
  echo "usage: install-sindri-hooks.sh [--provider claude|codex|cursor|antigravity]" >&2
  exit 1
fi

aw_hooks_init "$AW_PROVIDER"
case "$AW_PROVIDER" in
  cursor) EVENT=sessionStart ;;
  *) EVENT=SessionStart ;;
esac
if [ "${AW_DRY_RUN:-0}" = "1" ]; then
  echo "  [dry-run] would install sindri-nudge ($EVENT) for $AW_PROVIDER in $AW_HOOKS_CONFIG"
  case "$AW_PROVIDER" in
    cursor | antigravity) ;;
    *) echo "  [dry-run] would install sindri-tasks (UserPromptSubmit) for $AW_PROVIDER in $AW_HOOKS_CONFIG" ;;
  esac
elif [ "$AW_PROVIDER" = "claude" ]; then
  mkdir -p "$AW_HOOKS_INSTALL_DIR"
  aw_install_failopen_lib "$AW_HOOKS_INSTALL_DIR"   # sindri-tasks logs its budget timeout through lib/failopen.sh
  cp "$SCRIPT_DIR/config/hooks/sindri-nudge.sh" "$AW_HOOKS_INSTALL_DIR/sindri-nudge.sh"
  chmod +x "$AW_HOOKS_INSTALL_DIR/sindri-nudge.sh"
  ENTRY=$(jq -nc --arg c "$(aw_claude_hook_cmd "$AW_HOOKS_INSTALL_DIR" aw:sindri-nudge sindri-nudge.sh) # aw:sindri-nudge" '{hooks:[{type:"command",command:$c}]}')
  merge_hook "$AW_HOOKS_CONFIG" SessionStart aw:sindri-nudge "$ENTRY"
  echo "  sindri: SessionStart nudge installed for claude in $AW_HOOKS_CONFIG"
  cp "$SCRIPT_DIR/config/hooks/sindri-tasks.sh" "$AW_HOOKS_INSTALL_DIR/sindri-tasks.sh"
  chmod +x "$AW_HOOKS_INSTALL_DIR/sindri-tasks.sh"
  TASKS_ENTRY=$(jq -nc --arg c "$(aw_claude_hook_cmd "$AW_HOOKS_INSTALL_DIR" aw:sindri-tasks sindri-tasks.sh) # aw:sindri-tasks" '{hooks:[{type:"command",command:$c,timeout:4}]}')
  merge_hook "$AW_HOOKS_CONFIG" UserPromptSubmit aw:sindri-tasks "$TASKS_ENTRY"
  echo "  sindri: UserPromptSubmit fix-task hook installed for claude in $AW_HOOKS_CONFIG"
else
  aw_hooks_stage
  aw_hook_set "$EVENT" aw:sindri-nudge sindri-nudge.sh
  echo "  sindri: $EVENT nudge installed for $AW_PROVIDER in $AW_HOOKS_CONFIG"
  case "$AW_PROVIDER" in
    cursor) aw_unsupported sindri-tasks "beforeSubmitPrompt cannot inject context" ;;
    antigravity) aw_unsupported sindri-tasks "its PreInvocation payload is not verified against a live agy run yet" ;;
    *)
      aw_hook_set UserPromptSubmit aw:sindri-tasks sindri-tasks.sh "" 4
      echo "  sindri: UserPromptSubmit fix-task hook installed for $AW_PROVIDER in $AW_HOOKS_CONFIG"
      ;;
  esac
fi
