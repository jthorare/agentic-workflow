#!/usr/bin/env bash
# Every writer of a person's config file: a file it can't read as one JSON object keeps its bytes and the writer fails
# (#6133); a symlink stays a symlink and its target gets the change, a link whose target is missing or not writable is
# refused (#6134); the new file is written beside the target and renamed, keeping the mode. No writer leaves a temp file,
# also when a rename fails.
# Run: bash config/lib/tests/write-config.test.sh
set -uo pipefail

WORK="$(mktemp -d)"
trap 'chmod -R u+rwX "$WORK" 2>/dev/null; find "$WORK" -delete 2>/dev/null' EXIT
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
export HOME="$WORK/home" AW_STATE_DIR="$WORK/state" AW_DRY_RUN=0 ROOT WORK
mkdir -p "$HOME"
unset AW_NO_CLAUDE_BYPASS CLAUDE_DIR CURSOR_DIR ANTIGRAVITY_CONFIG_DIR ANTIGRAVITY_RULES_FILE CODEX_HOME AW_PACKS
# macOS `mktemp` without a template ignores TMPDIR, so give it one: the leftover check below needs every temp file there.
mkdir -p "$WORK/shim"
printf '#!/bin/sh\ncase "$*" in ""|-d) exec "%s" "$@" "${TMPDIR:-/tmp}/tmp.XXXXXXXXXX" ;; esac\nexec "%s" "$@"\n' \
  "$(command -v mktemp)" "$(command -v mktemp)" > "$WORK/shim/mktemp"
chmod +x "$WORK/shim/mktemp"; export PATH="$WORK/shim:$PATH"
fail=0
ok() { echo "ok - $1"; }
bad() { echo "not ok - $1"; fail=1; }

# Each writer takes the config file as $1. Run in its own shell, as the installers do.
PRELUDE='set -euo pipefail
export TOOLKIT_DIR="$ROOT"
source "$ROOT/providers/lib.sh"
source "$ROOT/config/hooks/adapters/install-lib.sh"
source "$ROOT/config/lib/claude-bypass.sh"
source "$ROOT/providers/claude/install.sh"
source "$ROOT/providers/cursor/install.sh"
source "$ROOT/providers/antigravity/install.sh"
AW_MCP_SERVERS="[{\"name\":\"serena\",\"command\":\"s\"}]" AW_MCP_RETIRED=""
ENTRY="{\"hooks\":[{\"type\":\"command\",\"command\":\"x.sh # aw:x\"}]}"
done_() { [ "${config_refused:-0}" = 0 ]; }'
writer() { # a TMPDIR of its own, which has to be empty afterwards
  local t rc=0
  t="$(mktemp -d "$WORK/t.XXXXXX")"
  TMPDIR="$t" bash -c "$PRELUDE
$2
done_" _ "$1" > "$WORK/out" 2>&1 || rc=$?
  [ -z "$(ls -A "$t")" ] || bad "${n:-writer}: temp files left: $(ls -A "$t" | tr '\n' ' ')"
  return "$rc"
}

names="merge merge-flat named-set named-unset prism bypass profile cursor-mcp antigravity-mcp claude-mcp-json block prism-block"
code_for() {
  case "$1" in
    merge) echo 'merge_hook "$1" Stop aw:x "$ENTRY"' ;;
    merge-flat) echo 'merge_hook_flat "$1" stop aw:x "{\"command\":\"x.sh # aw:x\"}"' ;;
    named-set) echo 'aw_hook_named_set "$1" Stop aw:x "x.sh # aw:x"' ;;
    named-unset) echo 'aw_hook_named_unset "$1" Stop aw:x' ;;
    prism) echo 'aw_retire_prism_hooks "$1" "$WORK/hooks"' ;;
    bypass) echo 'aw_claude_bypass "$1"' ;;
    profile) echo 'source "$ROOT/config/lib/apply-profile.sh"; apply_profile "$1" "$WORK/profile.json" "$WORK/manifest.json"' ;;
    cursor-mcp) echo 'CURSOR_DIR="$(dirname "$1")"; cursor_register_mcp' ;;
    antigravity-mcp) echo 'ANTIGRAVITY_CONFIG_DIR="$(dirname "$1")"; antigravity_register_mcp' ;;
    claude-mcp-json) echo 'CLAUDE_DIR="$(dirname "$1")"; AW_PACKS=core; claude_install_legacy_mcp_json' ;;
    block) echo 'printf "rule\n" > "$WORK/src"; aw_write_managed_block "$1" x "$WORK/src"' ;;
    prism-block) echo 'aw_retire_prism_block "$1"' ;;
  esac
}
file_for() {
  case "$1" in
    cursor-mcp | claude-mcp-json) echo mcp.json ;;
    antigravity-mcp) echo mcp_config.json ;;
    block | prism-block) echo CLAUDE.md ;;
    *) echo settings.json ;;
  esac
}
# A config the writer has something to change in.
seed_for() {
  case "$1" in
    named-unset) echo '{"aw:x":{"Stop":[]}}' ;;
    prism) echo '{"hooks":{"Stop":[{"hooks":[{"type":"command","command":"p # aw:prism-context"}]}]}}' ;;
    claude-mcp-json) echo '{"mcpServers":{"xcodebuildmcp":{"command":"x"}}}' ;;
    block) echo 'mine' ;;
    prism-block) printf '<!-- >>> prism connect managed: a -->\nx\n<!-- <<< prism connect managed: a -->\nmine\n' ;;
    *) echo '{"model":"opus"}' ;;
  esac
}
echo '{"skillOverrides":{"a":"off"}}' > "$WORK/profile.json"

for n in $names; do
  code="$(code_for "$n")" base="$(file_for "$n")"

  case "$n" in
    block | prism-block) ;;
    *) d="$WORK/$n-two"; mkdir -p "$d"; f="$d/$base"
       printf '%s\n%s\n' "$(seed_for "$n")" '{"xcodebuildmcp":1}' > "$f"; cp "$f" "$d/before"
       if ! writer "$f" "$code" && cmp -s "$f" "$d/before" && grep -q "$base" "$WORK/out"; then
         ok "$n: two JSON objects are refused and kept"
       else bad "$n: two JSON objects: $(cat "$WORK/out")"; fi ;;
  esac

  d="$WORK/$n-link"; mkdir -p "$d/dot"; f="$d/$base"
  seed_for "$n" > "$d/dot/real"; chmod 640 "$d/dot/real"; cp "$d/dot/real" "$d/before"; ln -s dot/real "$f"
  if writer "$f" "$code" && [ -L "$f" ] && ! cmp -s "$d/dot/real" "$d/before"; then ok "$n: a link stays and its target changes"
  else bad "$n: link: $(ls -l "$f") $(cat "$WORK/out")"; fi
  case "$n" in *-mcp) ;; *)   # the Cursor and Antigravity MCP files are set to 600, as before
    mode="$(ls -l "$d/dot/real" | cut -c1-10)"
    if [ "$mode" = "-rw-r-----" ]; then ok "$n: the mode is kept"; else bad "$n: mode $mode"; fi ;;
  esac

  case "$n" in named-unset | prism | prism-block | claude-mcp-json) ;; # nothing to remove behind a missing target
  *) d="$WORK/$n-dangling"; mkdir -p "$d"; f="$d/$base"; ln -s "$d/gone" "$f"
     if ! writer "$f" "$code" && [ -L "$f" ] && [ ! -e "$d/gone" ] && grep -q missing "$WORK/out"; then ok "$n: a link to a missing file is refused"
     else bad "$n: dangling: $(cat "$WORK/out")"; fi ;;
  esac

  if [ "$(id -u)" != 0 ]; then
    d="$WORK/$n-readonly"; mkdir -p "$d/dot"; f="$d/$base"
    seed_for "$n" > "$d/dot/real"; chmod 400 "$d/dot/real"; cp "$d/dot/real" "$d/before"; ln -s "$d/dot/real" "$f"
    if ! writer "$f" "$code" && [ -L "$f" ] && cmp -s "$d/dot/real" "$d/before"; then ok "$n: a link to a read-only file is refused"
    else bad "$n: read-only: $(cat "$WORK/out")"; fi
  fi

  # A stop between the write and the rename leaves the old file.
  d="$WORK/$n-stop"; mkdir -p "$d/bin"; f="$d/$base"
  printf '#!/bin/sh\nexit 1\n' > "$d/bin/mv"; chmod +x "$d/bin/mv"
  seed_for "$n" > "$f"; cp "$f" "$d/before"
  if ! PATH="$d/bin:$PATH" writer "$f" "$code" && cmp -s "$f" "$d/before" && [ -z "$(find "$d" -name '*.aw-tmp.*')" ] \
    && grep -q "$base" "$WORK/out"; then ok "$n: a failed rename keeps the old file and is refused"
  else bad "$n: failed rename: $(cat "$f") $(cat "$WORK/out")"; fi
done

# The toolkit's own files are renamed from a temp file too.
AGENTS='source "$ROOT/config/lib/install-agents.sh"'
for n in agents-install agents-uninstall registry shell-integration; do
  d="$WORK/$n-stop"; mkdir -p "$d/bin" "$d/dest" "$d/state"
  printf '#!/bin/sh\nexit 1\n' > "$d/bin/mv"; chmod +x "$d/bin/mv"
  case "$n" in
    agents-install) f="$d/manifest.json"; echo '{}' > "$f"
      code="$AGENTS; install_agents \"$ROOT/config/agents\" \"$d/dest\" \"\$1\"" ;;
    agents-uninstall) f="$d/manifest.json"
      writer "$f" "$AGENTS; install_agents \"$ROOT/config/agents\" \"$d/dest\" \"\$1\"" || bad "$n: setup: $(cat "$WORK/out")"
      code="$AGENTS; uninstall_agents \"$d/dest\" \"\$1\"" ;;
    registry) f="$d/state/providers"; echo "old $d" > "$f"
      code="AW_STATE_ROOT=\"$d/state\"; aw_write_provider_registry \"codex $d\"" ;;
    shell-integration) f="$d/shell-integration.sh"; echo mine > "$f"
      code="CLAUDE_DIR=\"$d\"; claude_install_shell_integration" ;;
  esac
  cp "$f" "$d/before"
  if ! PATH="$d/bin:$PATH" writer "$f" "$code" && cmp -s "$f" "$d/before" && grep -q "WARN: .*$(basename "$f")" "$WORK/out"; then
    ok "$n: a failed rename keeps the old file and is refused"
  else bad "$n: failed rename: $(cat "$WORK/out")"; fi
done

# Nothing to change behind a read-only link is no failure: a rerun on managed dotfiles stays green.
d="$WORK/rerun"; mkdir -p "$d"; f="$d/settings.json"
writer "$d/real" "$(code_for merge)"; chmod 400 "$d/real"; ln -s "$d/real" "$f"
if writer "$f" "$(code_for merge)"; then ok "an unchanged read-only file is not an error"; else bad "rerun: $(cat "$WORK/out")"; fi

# The installers that write a config on their own.
d="$WORK/hooks-link"; mkdir -p "$d" "$HOME/.claude"; echo '{}' > "$d/real"; ln -sfn "$d/real" "$HOME/.claude/settings.json"
for arg in --install --uninstall; do
  extra=""; [ "$arg" = --install ] || extra="$arg"
  if bash "$ROOT/providers/claude/install-hooks.sh" $extra > "$WORK/out" 2>&1 && [ -L "$HOME/.claude/settings.json" ]; then
    ok "claude install-hooks.sh ($arg) keeps the link"
  else bad "claude install-hooks.sh ($arg): $(cat "$WORK/out")"; fi
done
ln -sfn "$d/gone" "$HOME/.claude/settings.json"
if ! bash "$ROOT/providers/claude/install-hooks.sh" > "$WORK/out" 2>&1 && [ -L "$HOME/.claude/settings.json" ] && [ ! -e "$d/gone" ]; then
  ok "claude install-hooks.sh refuses a link to a missing file"
else bad "claude install-hooks.sh dangling: $(cat "$WORK/out")"; fi

# A broken config stops these installers, so their last line names the file and what to do.
for p in claude claude-settings codex cursor antigravity; do
  h="$WORK/last-$p"; case "$p" in
    claude | claude-settings) f="$h/.claude/settings.json" ;;
    codex) f="$h/.codex/hooks.json" ;;
    cursor) f="$h/.cursor/hooks.json" ;;
    antigravity) f="$h/.gemini/config/hooks.json" ;;
  esac
  mkdir -p "$(dirname "$f")"; printf '{}\n{}\n' > "$f"
  if [ "$p" = claude-settings ]; then
    HOME="$h" CLAUDE_DIR="$h/.claude" writer "$f" 'claude_install_settings'; rc=$?
  else
    HOME="$h" bash "$ROOT/providers/$p/install-hooks.sh" > "$WORK/out" 2>&1; rc=$?
  fi
  last="$(tail -n 1 "$WORK/out")"
  case "$last" in
    *"$f"*"run setup again"*) if [ "$rc" != 0 ]; then ok "$p: the last line names the broken file and what to do"; else bad "$p: exit 0"; fi ;;
    *) bad "$p: last line: $last" ;;
  esac
done

# setup.sh --install-agents returns early, before its last check: a refused write has to fail it too.
h="$WORK/setup-agents"; mkdir -p "$h/bin"
printf '#!/bin/sh\nfor a; do last="$a"; done\ncase "$last" in */agents*.json) exit 1 ;; esac\nexec "%s" "$@"\n' "$(command -v mv)" > "$h/bin/mv"
chmod +x "$h/bin/mv"
if HOME="$h" AW_STATE_DIR="$h/state" PATH="$h/bin:$PATH" bash "$ROOT/setup.sh" --install-agents --providers claude,cursor > "$WORK/out" 2>&1; then
  bad "setup.sh --install-agents: exit 0 after a refused write: $(cat "$WORK/out")"
else
  case "$(tail -n 1 "$WORK/out")" in
    *"run setup again"*) ok "setup.sh --install-agents fails after a refused write and says so last" ;;
    *) bad "setup.sh --install-agents: last line: $(tail -n 1 "$WORK/out")" ;;
  esac
fi
if HOME="$h" AW_STATE_DIR="$h/state" bash "$ROOT/setup.sh" --install-agents --providers claude,cursor > "$WORK/out" 2>&1; then
  ok "setup.sh --install-agents exits 0 when every write works"
else bad "setup.sh --install-agents: $(cat "$WORK/out")"; fi

# Antigravity's global instructions, written by install-clove.sh.
i=0
for seed in 'mine' $'<!-- clove:begin -->\nold\n<!-- clove:end -->' $'<!-- aw:memory:start -->\nm'; do
  i=$((i + 1)); d="$WORK/clove$i"; mkdir -p "$d/dot" "$d/bin"; printf '%s\n' "$seed" > "$d/dot/real"; ln -s "$d/dot/real" "$d/GEMINI.md"
  printf '#!/bin/sh\nexit 0\n' > "$d/bin/clove"; chmod +x "$d/bin/clove"
  PATH="$d/bin:$PATH" ANTIGRAVITY_RULES_FILE="$d/GEMINI.md" ANTIGRAVITY_CONFIG_DIR="$d/cfg" CLAUDE_DIR="$d/claude" \
    bash "$ROOT/scripts/install-clove.sh" > "$WORK/out" 2>&1
  if [ -L "$d/GEMINI.md" ] && grep -q '## clove' "$d/dot/real"; then ok "install-clove.sh keeps the GEMINI.md link (case $i)"
  else bad "install-clove.sh case $i: $(cat "$WORK/out")"; fi
done

exit "$fail"
