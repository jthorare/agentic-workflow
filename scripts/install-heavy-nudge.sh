#!/usr/bin/env bash
# Install the heavy-nudge PreToolUse advisory hook (#7482) for one host: heavy-nudge.sh before shell calls
# (aw:heavy-nudge). Provider installers (providers/{claude,codex,cursor}/install.sh) run it.
#
#   install-heavy-nudge.sh [--provider claude|codex|cursor] [--uninstall]   AW_DRY_RUN=1 prints what it would do.
#
#   claude  PreToolUse ^Bash$ (regex avoids colliding with providers/claude/install-hooks.sh's exact "Bash" safety group replace)
#   codex   PreToolUse .* (the adapter maps shell to Bash)
#   cursor  preToolUse Shell (beforeShellExecution is left out so each Shell call is checked once)
# Stages config/lib/heavy-config.sh beside the hook under <hooks-dir>/lib/ so the installed copy reads heavy-registry.json.
set -euo pipefail
SCRIPT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
# shellcheck source=../config/hooks/adapters/install-lib.sh
source "$SCRIPT_DIR/config/hooks/adapters/install-lib.sh"
aw_parse_provider_args "$@" || exit 1
set -- ${AW_ARGS[@]+"${AW_ARGS[@]}"}
UNINSTALL=0
case "${1:-}" in
  "") ;;
  --uninstall) UNINSTALL=1 ;;
  *) echo "usage: install-heavy-nudge.sh [--provider claude|codex|cursor] [--uninstall]" >&2; exit 1 ;;
esac

aw_hooks_init "$AW_PROVIDER"
case "$AW_PROVIDER" in
  claude) EVENT=PreToolUse; MATCHER="^Bash$" ;;
  codex) EVENT=PreToolUse; MATCHER=".*" ;;
  cursor) EVENT=preToolUse; MATCHER="Shell" ;;
esac

WHERE="$EVENT"; [ -n "$MATCHER" ] && WHERE="$EVENT $MATCHER"
if [ "${AW_DRY_RUN:-0}" = "1" ]; then
  echo "  [dry-run] would $([ "$UNINSTALL" = 1 ] && echo remove || echo install) heavy-nudge ($WHERE) for $AW_PROVIDER in $AW_HOOKS_CONFIG"
  exit 0
fi

if [ "$UNINSTALL" = 1 ]; then
  aw_hook_unset "$EVENT" aw:heavy-nudge
  echo "  heavy-nudge: hook entry removed from $AW_HOOKS_CONFIG"
  exit 0
fi

if [ "$AW_PROVIDER" = claude ]; then
  mkdir -p "$AW_HOOKS_INSTALL_DIR/lib"
  aw_install_failopen_lib "$AW_HOOKS_INSTALL_DIR"
  cp "$SCRIPT_DIR/config/hooks/heavy-nudge.sh" "$AW_HOOKS_INSTALL_DIR/heavy-nudge.sh"
  chmod +x "$AW_HOOKS_INSTALL_DIR/heavy-nudge.sh"
else
  aw_hooks_stage
fi
mkdir -p "$AW_HOOKS_INSTALL_DIR/lib"
cp "$SCRIPT_DIR/config/lib/heavy-config.sh" "$AW_HOOKS_INSTALL_DIR/lib/heavy-config.sh"
aw_hook_set "$EVENT" aw:heavy-nudge heavy-nudge.sh "$MATCHER"
echo "  heavy-nudge: heavy-nudge ($WHERE) installed for $AW_PROVIDER in $AW_HOOKS_CONFIG"
