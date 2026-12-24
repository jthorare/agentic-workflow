#!/usr/bin/env bash
# Default roots for ui-before-after, with no repo name written in. Sourced by proof.sh, stack.sh, lease.sh and release.sh.
#
#   ui_ba_web_app_root   $WEB_APP_ROOT, else the git root of the current directory, else the current directory.
#   ui_ba_out_root       <AW_DIR>/ui-before-after for the web-app checkout, where skills/_shared/repo-slug.sh sets AW_DIR.
#                        UI_BEFORE_AFTER_OUT_ROOT overrides it; a repo without a remote falls back to its folder name.
#   ui_ba_state_dir      <out root>/.stacks; UI_BEFORE_AFTER_STATE_DIR overrides it.
#
# Works sourced from bash and zsh (BASH_SOURCE is empty in zsh; $0 is the sourced file there).

_ui_ba_paths_self="${BASH_SOURCE[0]:-$0}"
_UI_BA_SHARED="$(cd "$(dirname "$_ui_ba_paths_self")/../../../_shared" 2>/dev/null && pwd)"
[ -f "$_UI_BA_SHARED/repo-slug.sh" ] || _UI_BA_SHARED="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
unset _ui_ba_paths_self

ui_ba_web_app_root() {
  if [ -n "${WEB_APP_ROOT:-}" ]; then
    printf '%s\n' "$WEB_APP_ROOT"
  else
    # From a linked worktree, the main checkout (the common git dir's parent), so every worktree of the repo shares one root.
    local common
    common="$(git rev-parse --path-format=absolute --git-common-dir 2>/dev/null)"
    case "$common" in
      */.git) dirname "$common" ;;
      *) git rev-parse --show-toplevel 2>/dev/null || pwd ;;
    esac
  fi
}

ui_ba_out_root() {
  if [ -n "${UI_BEFORE_AFTER_OUT_ROOT:-}" ]; then
    printf '%s\n' "$UI_BEFORE_AFTER_OUT_ROOT"
    return
  fi
  local root
  root="$(ui_ba_web_app_root)"
  (
    cd "$root" 2>/dev/null || true
    # shellcheck disable=SC1091
    . "$_UI_BA_SHARED/repo-slug.sh" >/dev/null 2>&1
    [ -n "${AW_DIR:-}" ] || { echo "paths.sh: could not load $_UI_BA_SHARED/repo-slug.sh" >&2; exit 1; }
    printf '%s/ui-before-after\n' "$AW_DIR"
  )
}

ui_ba_state_dir() {
  if [ -n "${UI_BEFORE_AFTER_STATE_DIR:-}" ]; then
    printf '%s\n' "$UI_BEFORE_AFTER_STATE_DIR"
  else
    printf '%s/.stacks\n' "$(ui_ba_out_root)"
  fi
}
