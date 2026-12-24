# Provider-aware hook installation helpers. Source this file (bash 3.2 safe).
# Used by providers/<name>/install-hooks.sh, the scripts/install-*.sh lever
# installers, and scripts/probe.sh.
#
#   aw_hooks_init <claude|codex|cursor|antigravity>
#                                         sets AW_HOOK_PROVIDER, AW_HOOKS_CONFIG,
#                                         AW_HOOKS_INSTALL_DIR, AW_HOOKS_FLAT
#                                         (0 nested, 1 Cursor's flat list, 2 Antigravity's named hooks)
#   aw_hooks_stage                        copy canonical hooks + adapters + lib/locks.sh
#                                         into AW_HOOKS_INSTALL_DIR (codex/cursor)
#   aw_sq <text>                          single-quote one shell word
#   aw_hook_set <event> <id> <script> [matcher] [timeout] [script-args...]
#                                         install one owned entry, wrapped in the
#                                         provider adapter (codex/cursor), or in
#                                         hook-run.sh for a cost-wrapped Claude id
#   aw_claude_hook_cmd <dir> <id> <script>   a Claude command, cost-wrapped or bare
#   aw_hook_set_cmd <event> <id> <command> [matcher] [timeout]
#                                         install one owned entry verbatim
#   aw_hook_unset <event> <id>            remove our entry (never touches others)
#   aw_parse_provider_args "$@"           sets AW_PROVIDER (default claude) and
#                                         AW_ARGS (remaining args, bash array)
#
# Locations (all overridable, so tests never touch a real home dir):
#   claude  config ${CLAUDE_SETTINGS_FILE:-~/.claude/settings.json}
#           scripts ${CLAUDE_HOOKS_DIR:-~/.claude/hooks}
#   codex   config ${CODEX_HOOKS_FILE:-${CODEX_HOME:-~/.codex}/hooks.json}
#           scripts ${AW_HOOKS_DIR:-${AW_STATE_DIR:-~/.agentic-workflow}/hooks}
#   cursor  config ${CURSOR_HOOKS_FILE:-~/.cursor/hooks.json}
#           scripts ${AW_HOOKS_DIR:-${AW_STATE_DIR:-~/.agentic-workflow}/hooks}
#   antigravity config ${ANTIGRAVITY_HOOKS_FILE:-${ANTIGRAVITY_CONFIG_DIR:-~/.gemini/config}/hooks.json}
#           scripts ${AW_HOOKS_DIR:-${AW_STATE_DIR:-~/.agentic-workflow}/hooks}

AW_INSTALL_LIB_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
AW_TOOLKIT_ROOT="$(cd "$AW_INSTALL_LIB_DIR/../../.." && pwd)"
# shellcheck source=../../lib/merge-hook.sh
source "$AW_TOOLKIT_ROOT/config/lib/merge-hook.sh"

aw_parse_provider_args() {
  AW_PROVIDER="claude"
  AW_ARGS=()
  while [ $# -gt 0 ]; do
    case "$1" in
      --provider) AW_PROVIDER="${2:-}"; shift 2 || shift ;;
      --provider=*) AW_PROVIDER="${1#--provider=}"; shift ;;
      *) AW_ARGS+=("$1"); shift ;;
    esac
  done
  # Antigravity is opt-in per installer: a lever script sets AW_PROVIDER_ANTIGRAVITY=1 before this call once it maps its hooks
  # to agy events. Every other script keeps refusing it, so it can't fall into a codex- or cursor-shaped branch by accident.
  case "$AW_PROVIDER" in
    claude|codex|cursor) return 0 ;;
    antigravity)
      [ "${AW_PROVIDER_ANTIGRAVITY:-0}" = "1" ] && return 0
      echo "provider 'antigravity' is not mapped for this script yet (expected claude, codex, or cursor)" >&2; return 1 ;;
    *) echo "unknown provider '$AW_PROVIDER' (expected claude, codex, or cursor)" >&2; return 1 ;;
  esac
}

aw_hooks_init() {
  AW_HOOK_PROVIDER="$1"
  local state="${AW_STATE_DIR:-$HOME/.agentic-workflow}"
  case "$AW_HOOK_PROVIDER" in
    claude)
      AW_HOOKS_CONFIG="${CLAUDE_SETTINGS_FILE:-$HOME/.claude/settings.json}"
      AW_HOOKS_INSTALL_DIR="${CLAUDE_HOOKS_DIR:-$HOME/.claude/hooks}"
      AW_HOOKS_FLAT=0 ;;
    codex)
      AW_HOOKS_CONFIG="${CODEX_HOOKS_FILE:-${CODEX_HOME:-$HOME/.codex}/hooks.json}"
      AW_HOOKS_INSTALL_DIR="${AW_HOOKS_DIR:-$state/hooks}"
      AW_HOOKS_FLAT=0 ;;
    cursor)
      AW_HOOKS_CONFIG="${CURSOR_HOOKS_FILE:-$HOME/.cursor/hooks.json}"
      AW_HOOKS_INSTALL_DIR="${AW_HOOKS_DIR:-$state/hooks}"
      AW_HOOKS_FLAT=1 ;;
    antigravity)
      AW_HOOKS_CONFIG="${ANTIGRAVITY_HOOKS_FILE:-${ANTIGRAVITY_CONFIG_DIR:-$HOME/.gemini/config}/hooks.json}"
      AW_HOOKS_INSTALL_DIR="${AW_HOOKS_DIR:-$state/hooks}"
      AW_HOOKS_FLAT=2 ;;
    *) echo "unknown provider '$AW_HOOK_PROVIDER'" >&2; return 1 ;;
  esac
}

# aw_install_failopen_lib <hooks-dir> — copy config/lib/failopen.sh to
# <hooks-dir>/lib/, where every fail-open hook looks for its HOOK-FAILOPEN logger, and config/lib/image-paths.sh beside it,
# where the hooks that attach images for the judge (done-gate, scope-gate, send-gate, prompt-sort) look, and
# config/lib/kill-tree.sh, which the watchdog hooks (done-gate, prompt-sort, sindri-tasks) kill a timed-out script with.
# It also lays down the hook cost pieces (issue 4256, docs/hooks/hook-costs.md): lib/hook-cost.sh (the record writer the
# adapters and the wrapper source), hook-run.sh (the Claude wrapper) and lib/VERSION (aw_write_hooks_version).
aw_install_failopen_lib() {
  mkdir -p "$1/lib"
  cp "$AW_TOOLKIT_ROOT/config/lib/failopen.sh" "$1/lib/failopen.sh"
  cp "$AW_TOOLKIT_ROOT/config/lib/image-paths.sh" "$1/lib/image-paths.sh"
  cp "$AW_TOOLKIT_ROOT/config/lib/kill-tree.sh" "$1/lib/kill-tree.sh"
  cp "$AW_TOOLKIT_ROOT/config/lib/hook-cost.sh" "$1/lib/hook-cost.sh"
  cp "$AW_TOOLKIT_ROOT/config/hooks/hook-run.sh" "$1/hook-run.sh"
  chmod +x "$1/hook-run.sh"
  aw_write_hooks_version "$1"
}

# aw_write_hooks_version <hooks-dir> — <hooks-dir>/lib/VERSION: the toolkit commit (8 hex characters), or `unknown`
# outside a git checkout. The cost records carry it as `hv`; bash reads it with no fork.
aw_write_hooks_version() {
  local v
  v="$(git -C "$AW_TOOLKIT_ROOT" rev-parse --short=8 HEAD 2> /dev/null)" || v=""
  [ -n "$v" ] || v=unknown
  mkdir -p "$1/lib"
  printf '%s\n' "$v" > "$1/lib/VERSION"
}

# aw_hook_cost_wrapped <id> — true for the Claude hooks the cost wrapper sits in front of: they run at most once per turn,
# or the wrapper's ~7 ms is small next to their own cost (docs/hooks/hook-costs.md "Which Claude hooks are wrapped").
# Every other id is never wrapped: the Bash safety group (a missing wrapper exits 127, which Claude treats as allow), the
# policy hooks and the per-tool hooks.
aw_hook_cost_wrapped() {
  case "$1" in
    aw:judge-health | aw:sindri-nudge | aw:prompt-sort | aw:sindri-tasks | aw:turn-origin | aw:done-gate \
      | aw:trait-check-stop | aw:trait-check-edit | aw:scope-gate | aw:send-gate) return 0 ;;
  esac
  return 1
}

# aw_claude_hook_cmd <hooks-dir> <id> <script> — the Claude command for a hook, without the owner tag:
# `<dir>/hook-run.sh <id> <dir>/<script>` for a wrapped id, `<dir>/<script>` for any other.
aw_claude_hook_cmd() {
  if aw_hook_cost_wrapped "$2"; then
    printf '%s/hook-run.sh %s %s/%s' "$1" "$2" "$1" "$3"
  else
    printf '%s/%s' "$1" "$3"
  fi
}

# Copy every canonical hook, the adapters, lib/locks.sh (send-gate.sh
# resolves it at <hooks-dir>/lib/locks.sh) and lib/failopen.sh into the
# provider-neutral dir.
aw_hooks_stage() {
  local f
  mkdir -p "$AW_HOOKS_INSTALL_DIR/adapters" "$AW_HOOKS_INSTALL_DIR/lib"
  for f in "$AW_TOOLKIT_ROOT/config/hooks/"*.sh; do
    [ -f "$f" ] || continue
    cp "$f" "$AW_HOOKS_INSTALL_DIR/$(basename "$f")"
    chmod +x "$AW_HOOKS_INSTALL_DIR/$(basename "$f")"
  done
  for f in "$AW_TOOLKIT_ROOT/config/hooks/adapters/"*.sh; do
    [ -f "$f" ] || continue
    cp "$f" "$AW_HOOKS_INSTALL_DIR/adapters/$(basename "$f")"
    chmod +x "$AW_HOOKS_INSTALL_DIR/adapters/$(basename "$f")"
  done
  cp "$AW_TOOLKIT_ROOT/config/lib/locks.sh" "$AW_HOOKS_INSTALL_DIR/lib/locks.sh"
  aw_install_failopen_lib "$AW_HOOKS_INSTALL_DIR"
}

aw_hook_set_cmd() {
  local event="$1" id="$2" cmd="$3" matcher="${4:-}" timeout="${5:-}" entry
  cmd="$cmd # $id"
  if [ "$AW_HOOKS_FLAT" = "2" ]; then
    aw_hook_named_set "$AW_HOOKS_CONFIG" "$event" "$id" "$cmd" "$matcher" "$timeout"
  elif [ "$AW_HOOKS_FLAT" = "1" ]; then
    entry="$(jq -nc --arg c "$cmd" --arg m "$matcher" --arg t "$timeout" \
      '{command: $c} + (if $m == "" then {} else {matcher: $m} end)
                     + (if $t == "" then {} else {timeout: ($t | tonumber)} end)')"
    merge_hook_flat "$AW_HOOKS_CONFIG" "$event" "$id" "$entry"
  else
    entry="$(jq -nc --arg c "$cmd" --arg m "$matcher" --arg t "$timeout" \
      '(if $m == "" then {} else {matcher: $m} end)
       + {hooks: [{type: "command", command: $c}
                  + (if $t == "" then {} else {timeout: ($t | tonumber)} end)]}')"
    merge_hook "$AW_HOOKS_CONFIG" "$event" "$id" "$entry"
  fi
}

# aw_sq <text> — the text as one single-quoted shell word (a ' inside becomes '\''), so a path with a space, a $ or a
# backtick still runs. Codex and Cursor entries quote the adapter and the script this way, in every installer.
aw_sq() { printf "'%s'" "$(printf '%s' "$1" | sed "s/'/'\\\\''/g")"; }

aw_hook_set() {
  local event="$1" id="$2" script="$3" matcher="${4:-}" timeout="${5:-}" cmd
  shift 3; [ $# -gt 0 ] && shift; [ $# -gt 0 ] && shift
  case "$AW_HOOK_PROVIDER" in
    claude) cmd="$(aw_claude_hook_cmd "$AW_HOOKS_INSTALL_DIR" "$id" "$script")" ;;
    *) cmd="$(aw_sq "$AW_HOOKS_INSTALL_DIR/adapters/$AW_HOOK_PROVIDER.sh") ${AW_HOOK_ADAPTER_FLAGS:+$AW_HOOK_ADAPTER_FLAGS }$(aw_sq "$AW_HOOKS_INSTALL_DIR/$script")" ;;
  esac
  [ $# -gt 0 ] && cmd="$cmd $*"
  aw_hook_set_cmd "$event" "$id" "$cmd" "$matcher" "$timeout"
}

# Antigravity's hooks.json is {"<hook name>": {"<Event>": [...]}, ...}: one named hook per aw:<id>, so ours never share an
# entry with anyone else's. PreToolUse and PostToolUse take {matcher, hooks: [handler]} groups; every other event takes the
# handlers directly. A missing or empty file starts as {}; a file that isn't a JSON object is refused, untouched.
# aw_hook_named_set <config> <event> <id> <command> [matcher] [timeout]
aw_hook_named_set() {
  local config="$1" event="$2" id="$3" cmd="$4" matcher="${5:-}" timeout="${6:-}" tmp
  aw_seed_config "$config" || return 1
  aw_json_object "$config" || { echo "  WARN: $config is not a JSON object; left it alone. Fix it, then run setup again" >&2; return 1; }
  tmp="$(mktemp)" || return 1
  jq --arg ev "$event" --arg id "$id" --arg c "$cmd" --arg m "$matcher" --arg t "$timeout" '
    ({type: "command", command: $c} + (if $t == "" then {} else {timeout: ($t | tonumber)} end)) as $h
    | .[$id] = ((.[$id] // {}) | .[$ev] = (if ($ev == "PreToolUse" or $ev == "PostToolUse")
        then [{matcher: (if $m == "" then "*" else $m end), hooks: [$h]}] else [$h] end))
  ' "$config" > "$tmp" && aw_write_config "$config" "$tmp" || { rm -f "$tmp"; return 1; }
  rm -f "$tmp"
}

# aw_hook_named_unset <config> <event> <id> — drop our event from the named hook, and the hook once no event is left.
aw_hook_named_unset() {
  local config="$1" tmp
  [ -s "$config" ] && ! aw_json_blank "$config" || return 0
  aw_json_object "$config" || { echo "  WARN: $config is not a JSON object; left it alone. Fix it, then run setup again" >&2; return 1; }
  tmp="$(mktemp)" || return 1
  jq --arg ev "$2" --arg id "$3" '
    if has($id) then (.[$id] |= del(.[$ev])) | (if (.[$id] | keys - ["enabled"] | length) == 0 then del(.[$id]) else . end)
    else . end
  ' "$config" > "$tmp" && aw_write_config "$config" "$tmp" || { rm -f "$tmp"; return 1; }
  rm -f "$tmp"
}

aw_hook_unset() {
  if [ "$AW_HOOKS_FLAT" = "2" ]; then
    aw_hook_named_unset "$AW_HOOKS_CONFIG" "$1" "$2"
  elif [ "$AW_HOOKS_FLAT" = "1" ]; then
    [ -f "$AW_HOOKS_CONFIG" ] || return 0
    merge_hook_flat "$AW_HOOKS_CONFIG" "$1" "$2" null
  else
    [ -f "$AW_HOOKS_CONFIG" ] || return 0
    merge_hook "$AW_HOOKS_CONFIG" "$1" "$2" null
  fi
}

# aw_unsupported <lever> <reason> — a lever that has no equivalent event on
# the chosen provider. Prints why and succeeds (so a multi-provider loop
# keeps going); nothing is written.
aw_unsupported() {
  echo "  $1: skipped for $AW_HOOK_PROVIDER — $2 (see config/hooks/adapters/README.md)"
}

# Remove the Prism integration, including hooks installed by prism connect. Keep other commands in a shared group and all unrelated event metadata.
# Handles the nested ({hooks: {Event: [...]}}), Cursor flat and Antigravity named ({name: {Event: [...]}}) shapes.
aw_retire_prism_hooks() {
  local config="$1" hooks_dir="$2" tmp
  if [ "${AW_DRY_RUN:-0}" = 1 ]; then
    echo "  [dry-run] would remove Prism hooks from $config"
    return 0
  fi
  if [ -f "$config" ] && ! aw_json_blank "$config"; then
    aw_json_object "$config" || { echo "Cannot remove Prism hooks from $config: it is not a JSON object. Fix it, then run setup again" >&2; return 1; }
    tmp="$(mktemp)" || return 1
    if jq '
      def prism:
        (.command // "") | (endswith("# aw:prism-context")
          or test("/prism-context\\.sh$")
          or test("/hooks/prism-route/on_prompt\\.py([[:space:]\u0027\u0022]|$)"));
      def events: with_entries(
        if (.value | type) == "array" then
          .value |= map(if has("hooks") then
            .hooks |= map(select(prism | not)) | select(.hooks | length > 0)
          else select(prism | not) end)
          | select(.value | length > 0)
        else . end);
      if (.hooks | type) == "object" then .hooks |= events
      elif ($named == "2") then with_entries(
        if (.value | type) == "object" then .value |= events | select(.value | keys - ["enabled"] | length > 0) else . end)
      else . end
    ' --arg named "${AW_HOOKS_FLAT:-0}" "$config" > "$tmp"; then
      aw_write_config "$config" "$tmp" || { rm -f "$tmp"; return 1; }
      rm -f "$tmp"
    else
      rm -f "$tmp"
      echo "Cannot remove Prism hooks from $config: invalid hook configuration. Fix it, then run setup again" >&2
      return 1
    fi
  fi
  rm -f "$hooks_dir/prism-context.sh"
}
