#!/usr/bin/env bash
# Tests for providers/lib.sh + providers/*/install.sh (installer plumbing).
# Runs entirely inside a throwaway $HOME; never touches the real one.
set -euo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$DIR/../.." && pwd)"

fail() { echo "FAIL: $*"; exit 1; }

setup_env() {
  SANDBOX="$(mktemp -d)"
  export HOME="$SANDBOX/home"
  mkdir -p "$HOME"
  export TOOLKIT_DIR="$ROOT"
  export AW_DRY_RUN=0
  unset AW_STATE_ROOT AW_STATE_DIR CODEX_HOME CLAUDE_DIR CURSOR_DIR ANTIGRAVITY_CONFIG_DIR ANTIGRAVITY_RULES_FILE AW_NO_AGY_BYPASS
  unset AW_PACKS AW_PRUNE_PLUGINS AW_UNLINK_EXTERNAL AW_MCP_SERVERS AW_MCP_RETIRED
  # shellcheck source=../lib.sh
  source "$ROOT/providers/lib.sh"
  source "$ROOT/config/lib/install-agents.sh"
  source "$ROOT/providers/claude/install.sh"
  source "$ROOT/providers/codex/install.sh"
  source "$ROOT/providers/cursor/install.sh"
  source "$ROOT/providers/antigravity/install.sh"
  MANAGED_SKILLS=(review cso)
  ALL_NATIVE_SKILLS=()
  DEPRECATED_SKILLS=(bolder)
  AW_EXTERNAL_SKILL_DIRS=""
}
teardown_env() { rm -rf "$SANDBOX"; }

test_links_managed_and_bootstrap_then_is_idempotent() {
  setup_env
  local d="$HOME/.claude/skills" out
  aw_install_skills_into "$d" </dev/null >/dev/null
  [ "$(readlink "$d/review")" = "$ROOT/skills/review" ] || fail "review not linked"
  [ "$(readlink "$d/bootstrap")" = "$ROOT/bootstrap" ] || fail "bootstrap not linked"
  out="$(aw_install_skills_into "$d" </dev/null)"
  echo "$out" | has "review: up to date" || fail "second run should be up to date"
  teardown_env
  echo "PASS: test_links_managed_and_bootstrap_then_is_idempotent"
}

test_refreshes_legacy_link_and_removes_deprecated() {
  setup_env
  local d="$HOME/.codex/skills"
  mkdir -p "$d/bolder"
  ln -s "/old/place/agentic-workflow/skills/review" "$d/review"
  aw_install_skills_into "$d" </dev/null >/dev/null
  [ "$(readlink "$d/review")" = "$ROOT/skills/review" ] || fail "legacy link not refreshed"
  [ ! -e "$d/bolder" ] || fail "deprecated skill not removed"
  teardown_env
  echo "PASS: test_refreshes_legacy_link_and_removes_deprecated"
}

test_foreign_collision_is_kept_when_stdin_closed() {
  setup_env
  local d="$HOME/.cursor/skills"
  mkdir -p "$d" "$SANDBOX/other/cso"
  ln -s "$SANDBOX/other/cso" "$d/cso"
  aw_install_skills_into "$d" </dev/null >/dev/null || fail "collision prompt aborted the install"
  [ "$(readlink "$d/cso")" = "$SANDBOX/other/cso" ] || fail "foreign symlink was replaced without consent"
  teardown_env
  echo "PASS: test_foreign_collision_is_kept_when_stdin_closed"
}

test_stale_cleanup_only_removes_our_links() {
  setup_env
  local d="$HOME/.claude/skills"
  mkdir -p "$d" "$SANDBOX/foreign/x"
  ln -s "$ROOT/skills/retired-skill" "$d/retired-skill"
  ln -s "$SANDBOX/foreign/x" "$d/foreign-skill"
  AW_ASSUME_YES=1 aw_cleanup_stale_skills "$d" >/dev/null
  [ ! -L "$d/retired-skill" ] || fail "stale toolkit link not removed"
  [ -L "$d/foreign-skill" ] || fail "foreign link removed"
  teardown_env
  echo "PASS: test_stale_cleanup_only_removes_our_links"
}

test_external_skills_link_but_native_wins() {
  setup_env
  local d="$HOME/.claude/skills" ext="$HOME/.agentic-workflow/external-skills/pack/skills"
  mkdir -p "$ext/review" "$ext/polish-x"
  echo "---" > "$ext/review/SKILL.md"; echo "---" > "$ext/polish-x/SKILL.md"
  AW_EXTERNAL_SKILL_DIRS="$ext/review
$ext/polish-x"
  aw_install_skills_into "$d" </dev/null >/dev/null
  [ "$(readlink "$d/review")" = "$ROOT/skills/review" ] || fail "external pack overrode native skill"
  [ "$(readlink "$d/polish-x")" = "$ext/polish-x" ] || fail "external skill not linked"
  teardown_env
  echo "PASS: test_external_skills_link_but_native_wins"
}

test_toolkit_link_and_registry_merge() {
  setup_env
  aw_link_toolkit >/dev/null
  [ "$(readlink "$HOME/.agentic-workflow/toolkit")" = "$ROOT" ] || fail "toolkit link wrong"
  [ -d "$HOME/.agentic-workflow/toolkit/skills/_shared" ] || fail "_shared not reachable via toolkit"
  mkdir -p "$HOME/.claude/skills" "$HOME/.codex/skills"
  printf 'claude %s\ngone %s\n' "$HOME/.claude/skills" "$HOME/nope" > "$HOME/.agentic-workflow/providers"
  aw_write_provider_registry "codex $HOME/.codex/skills" >/dev/null
  local reg="$HOME/.agentic-workflow/providers"
  grep -qx "claude $HOME/.claude/skills" "$reg" || fail "existing provider dropped from registry"
  grep -qx "codex $HOME/.codex/skills" "$reg" || fail "new provider missing from registry"
  ! grep -q '^gone ' "$reg" || fail "provider with missing skills dir kept"
  teardown_env
  echo "PASS: test_toolkit_link_and_registry_merge"
}

test_cursor_mcp_merge_preserves_and_is_idempotent() {
  setup_env
  mkdir -p "$HOME/.cursor"
  echo '{"mcpServers":{"mine":{"url":"https://x"}},"other":1}' > "$HOME/.cursor/mcp.json"
  AW_MCP_SERVERS='[{"name":"sample-server","command":"node","args":["/b/mcp.js"]},{"name":"prism-mcp","command":"npx","args":["-y","p@1"],"env":{"PRISM_DASHBOARD_PORT":"7180"}}]'
  cursor_register_mcp >/dev/null
  local f="$HOME/.cursor/mcp.json"
  jq -e '.mcpServers.mine.url == "https://x" and .other == 1' "$f" >/dev/null || fail "existing entries not preserved"
  jq -e '.mcpServers["sample-server"].args == ["/b/mcp.js"]' "$f" >/dev/null || fail "sample server not added"
  jq -e '.mcpServers["prism-mcp"].env.PRISM_DASHBOARD_PORT == "7180"' "$f" >/dev/null || fail "env not written"
  jq -e '.mcpServers["sample-server"] | has("env") | not' "$f" >/dev/null || fail "empty env should be omitted"
  cursor_register_mcp | has "up to date" || fail "second merge should be a no-op"
  teardown_env
  echo "PASS: test_cursor_mcp_merge_preserves_and_is_idempotent"
}

# A server the toolkit no longer ships (AW_MCP_RETIRED) is removed from mcp.json on re-run; the user's own entries
# and our current ones stay, and a second run removes nothing.
test_cursor_retires_stale_servers() {
  setup_env
  mkdir -p "$HOME/.cursor"
  echo '{"mcpServers":{"mine":{"url":"https://x"},"agentic-bridge":{"command":"node","args":["/old/mcp.js"]}}}' > "$HOME/.cursor/mcp.json"
  AW_MCP_SERVERS='[{"name":"sample-server","command":"node","args":["/b/mcp.js"]}]'
  AW_MCP_RETIRED="agentic-bridge"
  local f="$HOME/.cursor/mcp.json" out
  out="$(cursor_register_mcp)"
  jq -e '.mcpServers | has("agentic-bridge") | not' "$f" >/dev/null || fail "retired server not removed from mcp.json"
  jq -e '.mcpServers.mine.url == "https://x" and (.mcpServers | has("sample-server"))' "$f" >/dev/null || fail "other servers not kept"
  echo "$out" | has "agentic-bridge: removed (retired)" || fail "removal not reported: $out"
  out="$(cursor_register_mcp)"
  echo "$out" | has "up to date" || fail "second run should be a no-op: $out"
  ! echo "$out" | has "removed" || fail "second run should remove nothing: $out"
  AW_MCP_RETIRED="sample-server"
  out="$(cursor_register_mcp)"
  ! echo "$out" | has "sample-server: removed" || fail "a shipped server is not retired, so don't report it removed: $out"
  jq -e '.mcpServers | has("sample-server")' "$f" >/dev/null || fail "a shipped server must stay"
  teardown_env
  echo "PASS: test_cursor_retires_stale_servers"
}

# CLI providers (claude, codex): a retired server is removed only where it is registered; dry-run only prints.
test_cli_retire_removes_only_registered() {
  setup_env
  local calls="$SANDBOX/calls" out
  fake_present() { [ "$1" = "agentic-bridge" ]; }
  fake_remove() { aw_run echo "remove $AW_MCP_NAME" >>"$calls"; }
  AW_MCP_RETIRED="agentic-bridge never-registered"
  out="$(aw_mcp_retire_cli "Fake" fake_present fake_remove)"
  [ "$(cat "$calls")" = "remove agentic-bridge" ] || fail "expected one removal, got: $(cat "$calls" 2>/dev/null)"
  echo "$out" | has "agentic-bridge: removed from Fake (retired)" || fail "removal not reported: $out"
  ! echo "$out" | has "never-registered" || fail "absent server should be silent: $out"
  rm -f "$calls"
  AW_DRY_RUN=1
  out="$(aw_mcp_retire_cli "Fake" fake_present fake_remove)"
  [ ! -s "$calls" ] || fail "dry run removed something: $(cat "$calls")"
  echo "$out" | has "would remove agentic-bridge from Fake (retired)" || fail "dry run should say what it would remove: $out"
  AW_MCP_RETIRED=""
  [ -z "$(aw_mcp_retire_cli "Fake" fake_present fake_remove)" ] || fail "nothing retired should print nothing"
  teardown_env
  echo "PASS: test_cli_retire_removes_only_registered"
}

# A name still shipped (in AW_MCP_SERVERS) is never retired, whatever order the installer calls register and retire
# in: cursor's upsert keeps it, so claude and codex must too.
test_cli_retire_skips_shipped_servers() {
  setup_env
  local calls="$SANDBOX/calls" out
  fake_present() { return 0; }
  fake_remove() { aw_run echo "remove $AW_MCP_NAME" >>"$calls"; }
  AW_MCP_SERVERS='[{"name":"serena","command":"x","args":[]}]'
  AW_MCP_RETIRED="serena agentic-bridge"
  out="$(aw_mcp_retire_cli "Fake" fake_present fake_remove)"
  [ "$(cat "$calls")" = "remove agentic-bridge" ] || fail "only the unshipped server should go, got: $(cat "$calls" 2>/dev/null)"
  ! echo "$out" | has "serena" || fail "a shipped server should be silent: $out"
  AW_MCP_SERVERS=""; AW_MCP_RETIRED=""
  teardown_env
  echo "PASS: test_cli_retire_skips_shipped_servers"
}

# Claude: a retired server is removed from every scope ~/.claude.json holds it in (user, and local scope under any
# project), each local one from its own project directory; dry-run sees a local-only entry and runs nothing.
test_claude_retire_removes_user_and_local_scopes() {
  setup_env
  local proj="$SANDBOX/proj" bin="$SANDBOX/bin" calls="$SANDBOX/calls" out
  mkdir -p "$proj" "$bin"
  printf '#!/usr/bin/env bash\necho "$PWD $*" >>"%s"\n' "$calls" >"$bin/claude"; chmod +x "$bin/claude"
  jq -n --arg p "$proj" '{mcpServers: {"agentic-bridge": {command: "node"}},
    projects: {($p): {mcpServers: {"agentic-bridge": {command: "node"}}}}}' >"$HOME/.claude.json"
  AW_MCP_SERVERS='[]'; AW_MCP_RETIRED="agentic-bridge"
  out="$(PATH="$bin:$PATH" claude_retire_mcp)"
  grep -qx "$proj mcp remove --scope local agentic-bridge" "$calls" || fail "local scope not removed from its project: $(cat "$calls")"
  grep -q " mcp remove --scope user agentic-bridge$" "$calls" || fail "user scope not removed: $(cat "$calls")"
  echo "$out" | has "agentic-bridge: removed from Claude Code (retired)" || fail "removal not reported: $out"
  rm -f "$calls"
  jq -n --arg p "$proj" '{projects: {($p): {mcpServers: {"agentic-bridge": {command: "node"}}}}}' >"$HOME/.claude.json"
  AW_DRY_RUN=1
  out="$(PATH="$bin:$PATH" claude_retire_mcp)"
  [ ! -s "$calls" ] || fail "dry run ran claude: $(cat "$calls")"
  echo "$out" | has "would remove agentic-bridge from Claude Code (retired)" || fail "dry run missed the local-only entry: $out"
  AW_DRY_RUN=0
  jq -n '{projects: {"/no/such/dir": {mcpServers: {"agentic-bridge": {command: "node"}}}}}' >"$HOME/.claude.json"
  [ -z "$(PATH="$bin:$PATH" claude_retire_mcp)" ] && [ ! -s "$calls" ] || fail "an entry under a deleted project should be left alone"
  mkdir -p "$SANDBOX/gitrepo/sub"; git -C "$SANDBOX/gitrepo" init -q
  jq -n --arg p "$SANDBOX/gitrepo/sub" '{projects: {($p): {mcpServers: {"agentic-bridge": {command: "node"}}}}}' >"$HOME/.claude.json"
  [ -z "$(PATH="$bin:$PATH" claude_retire_mcp)" ] && [ ! -s "$calls" ] || fail "an entry under a git subdirectory should be left alone"
  git -C "$SANDBOX/gitrepo" -c user.email=t@t -c user.name=t commit -q --allow-empty -m init
  git -C "$SANDBOX/gitrepo" worktree add -q "$SANDBOX/gitrepo-wt" 2>/dev/null
  jq -n --arg p "$SANDBOX/gitrepo-wt" '{projects: {($p): {mcpServers: {"agentic-bridge": {command: "node"}}}}}' >"$HOME/.claude.json"
  [ -z "$(PATH="$bin:$PATH" claude_retire_mcp)" ] && [ ! -s "$calls" ] || fail "an entry keyed at a linked worktree should be left alone"
  AW_MCP_SERVERS=""; AW_MCP_RETIRED=""
  teardown_env
  echo "PASS: test_claude_retire_removes_user_and_local_scopes"
}

# A retired package's leftover ignored output (dist, node_modules, a db) is removed once git tracks nothing in it;
# a directory git still tracks is kept, and dry-run only prints.
test_remove_retired_dir_only_when_untracked() {
  setup_env
  local repo="$SANDBOX/repo" out
  mkdir -p "$repo/old-pkg/dist" "$repo/kept"
  git -C "$repo" init -q
  touch "$repo/old-pkg/dist/mcp.js" "$repo/kept/file"
  printf 'dist/\n' >"$repo/.gitignore"
  git -C "$repo" add kept/file
  AW_DRY_RUN=1
  out="$(aw_remove_retired_dir "$repo" old-pkg)"
  [ -d "$repo/old-pkg" ] || fail "dry run removed the directory"
  echo "$out" | has "would remove $repo/old-pkg" || fail "dry run should say what it would remove: $out"
  AW_DRY_RUN=0
  out="$(aw_remove_retired_dir "$repo" old-pkg)"
  [ ! -e "$repo/old-pkg" ] || fail "untracked leftover not removed"
  echo "$out" | has "removed $repo/old-pkg (retired)" || fail "removal not reported: $out"
  out="$(aw_remove_retired_dir "$repo" kept)"
  [ -f "$repo/kept/file" ] || fail "a tracked directory must stay"
  mkdir -p "$repo/wip/dist"; touch "$repo/wip/dist/x.js" "$repo/wip/new-feature.ts"
  printf 'dist/\n' >"$repo/.gitignore"
  aw_remove_retired_dir "$repo" wip >/dev/null
  [ -f "$repo/wip/new-feature.ts" ] || fail "untracked work that git doesn't ignore must stay"
  mkdir -p "$SANDBOX/plain/old-pkg"
  aw_remove_retired_dir "$SANDBOX/plain" old-pkg >/dev/null
  [ -d "$SANDBOX/plain/old-pkg" ] || fail "outside a git repo nothing may be removed"
  [ -z "$(aw_remove_retired_dir "$repo" old-pkg)" ] || fail "a missing directory should print nothing"
  teardown_env
  echo "PASS: test_remove_retired_dir_only_when_untracked"
}

test_dry_run_writes_nothing() {
  setup_env
  AW_DRY_RUN=1
  AW_MCP_SERVERS='[{"name":"sample-server","command":"node","args":["/b/mcp.js"]}]'
  aw_link_toolkit >/dev/null
  aw_install_skills_into "$HOME/.claude/skills" </dev/null >/dev/null
  cursor_register_mcp >/dev/null
  aw_write_provider_registry "claude $HOME/.claude/skills" >/dev/null
  codex_install_agents >/dev/null
  antigravity_install_shell_alias >/dev/null
  [ -z "$(ls -A "$HOME")" ] || fail "dry run wrote into HOME: $(ls -A "$HOME")"
  teardown_env
  echo "PASS: test_dry_run_writes_nothing"
}

test_agents_render_per_provider() {
  setup_env
  codex_install_agents >/dev/null
  cursor_install_agents >/dev/null
  local c="$HOME/.codex/agents" u="$HOME/.cursor/agents"
  [ "$(ls "$c"/*.toml | wc -l | tr -d ' ')" = "4" ] || fail "expected 4 codex agent tomls"
  grep -q '^name = "lean-researcher"$' "$c/lean-researcher.toml" || fail "codex name missing"
  grep -q '^sandbox_mode = "read-only"$' "$c/lean-researcher.toml" || fail "read-only agent not sandboxed"
  ! grep -q '^sandbox_mode' "$c/lean-coder.toml" || fail "write agent must not be read-only"
  grep -q '^developer_instructions = """$' "$c/lean-coder.toml" || fail "developer_instructions missing"
  grep -q '^model_reasoning_effort = "low"$' "$c/lean-researcher.toml" || fail "haiku pin not mapped to low effort"
  grep -q '^model: fast$' "$u/lean-researcher.md" || fail "cursor haiku→fast mapping missing"
  grep -q '^readonly: true$' "$u/lean-reviewer.md" || fail "cursor readonly missing"
  ! grep -q '^tools:' "$u/lean-coder.md" || fail "claude tool names leaked into cursor agent"
  jq -e '."lean-coder.toml"' "$HOME/.agentic-workflow/managed/agents-codex.json" >/dev/null || fail "codex manifest missing"
  teardown_env
  echo "PASS: test_agents_render_per_provider"
}

test_resize_hooks_migrate_to_tagged_per_tty_entries() {
  setup_env
  local f="$HOME/.claude/settings.json" before after out
  mkdir -p "$HOME/.claude"
  cat >"$f" <<'JSON'
{"hooks":{
 "Stop":[{"hooks":[{"type":"command","command":"~/.claude/hooks/done-gate.sh"}]},
         {"hooks":[{"type":"command","command":"SHELL_PID=$(cat \"$HOME/.claude/shell_pid\" 2>/dev/null); [ -n \"$SHELL_PID\" ] && kill -WINCH \"$SHELL_PID\" 2>/dev/null; sleep 0.05; true"}]}],
 "PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":"~/.claude/hooks/scope-gate.sh"}]},
               {"matcher":".*","hooks":[{"type":"command","command":"SHELL_PID=$(cat \"$HOME/.claude/shell_pid\" 2>/dev/null); [ -n \"$SHELL_PID\" ] && kill -WINCH \"$SHELL_PID\" 2>/dev/null; true"}]}]},
 "statusLine":{"type":"command","command":"x"}}
JSON
  out="$(AW_DRY_RUN=1 claude_install_settings 2>&1)"
  echo "$out" | has "would migrate 2 legacy" || fail "dry-run should announce the migration: $out"
  [ "$(jq '[.. | .command? // empty | select(contains("shell_pid\""))] | length' "$f")" = 2 ] || fail "dry-run changed settings.json"
  claude_install_settings >/dev/null 2>&1 || fail "install failed"
  [ "$(jq '[.. | .command? // empty | select(contains("$HOME/.claude/shell_pid\""))] | length' "$f")" = 0 ] || fail "legacy commands remain"
  for e in Stop PreToolUse; do
    [ "$(jq --arg e "$e" '[.hooks[$e][].hooks[] | select(.command | endswith("# aw:winch"))] | length' "$f")" = 1 ] || fail "$e: expected exactly one aw:winch hook"
  done
  jq -e '.hooks.Stop | any(.[].hooks[]; .command == "~/.claude/hooks/done-gate.sh")' "$f" >/dev/null || fail "done-gate removed"
  jq -e '.hooks.PreToolUse | any(.[].hooks[]; .command == "~/.claude/hooks/scope-gate.sh")' "$f" >/dev/null || fail "scope-gate removed"
  [ "$(jq '.hooks.Stop | length' "$f")" = 2 ] && [ "$(jq '.hooks.PreToolUse | length' "$f")" = 2 ] || fail "unexpected group count"
  jq -e '.hooks.Stop[].hooks[] | select(.command | endswith("# aw:winch")) | .command | contains("shell_pid.d")' "$f" >/dev/null || fail "winch hook is not per-tty"
  before="$(cat "$f")"
  claude_install_settings >/dev/null 2>&1 || fail "second install failed"
  after="$(cat "$f")"
  [ "$before" = "$after" ] || fail "second install changed settings.json"
  teardown_env
  echo "PASS: test_resize_hooks_migrate_to_tagged_per_tty_entries"
}

test_state_root_follows_aw_state_dir() {
  setup_env
  local want="$SANDBOX/state"
  ( unset AW_STATE_ROOT; export AW_STATE_DIR="$want"; source "$ROOT/providers/lib.sh"; [ "$AW_STATE_ROOT" = "$want" ] ) \
    || fail "AW_STATE_ROOT does not default from AW_STATE_DIR"
  ( unset AW_STATE_DIR; export AW_STATE_ROOT="$want/alias"; source "$ROOT/providers/lib.sh"; [ "$AW_STATE_ROOT" = "$want/alias" ] ) \
    || fail "AW_STATE_ROOT alias no longer works"
  ( export AW_STATE_DIR="$want" AW_STATE_ROOT="$want/alias"; source "$ROOT/providers/lib.sh"; [ "$AW_STATE_ROOT" = "$want" ] ) \
    || fail "AW_STATE_DIR should win over the AW_STATE_ROOT alias"
  ( source "$ROOT/providers/lib.sh"; [ "$AW_STATE_ROOT" = "$HOME/.agentic-workflow" ] ) || fail "default state root changed"
  teardown_env
  echo "PASS: test_state_root_follows_aw_state_dir"
}

# config/mcp.json holds only xcodebuildmcp (Darwin-only, ios pack): the legacy copy runs on macOS with the pack on and is
# skipped elsewhere and without the pack.
test_darwin_only_mcp_json_copy() {
  setup_env
  mkdir -p "$HOME/.claude" "$SANDBOX/fakebin"
  CLAUDE_DIR="$HOME/.claude"
  printf '#!/usr/bin/env bash\necho Darwin\n' > "$SANDBOX/fakebin/uname"; chmod +x "$SANDBOX/fakebin/uname"
  AW_PACKS="core"
  PATH="$SANDBOX/fakebin:$PATH" claude_install_legacy_mcp_json >/dev/null
  [ ! -e "$HOME/.claude/mcp.json" ] || fail "mcp.json (xcodebuildmcp) copied without the ios pack"
  AW_PACKS="core ios"
  printf '#!/usr/bin/env bash\necho Linux\n' > "$SANDBOX/fakebin/uname"; chmod +x "$SANDBOX/fakebin/uname"
  PATH="$SANDBOX/fakebin:$PATH" claude_install_legacy_mcp_json >/dev/null
  [ ! -e "$HOME/.claude/mcp.json" ] || fail "mcp.json (xcodebuildmcp) copied on Linux"
  printf '#!/usr/bin/env bash\necho Darwin\n' > "$SANDBOX/fakebin/uname"
  PATH="$SANDBOX/fakebin:$PATH" claude_install_legacy_mcp_json >/dev/null
  [ -f "$HOME/.claude/mcp.json" ] || fail "mcp.json not copied on Darwin"
  teardown_env
  echo "PASS: test_darwin_only_mcp_json_copy"
}

test_antigravity_shell_alias() {
  setup_env
  local out before

  # No rc files yet: creates nothing and skips cleanly.
  out="$(antigravity_install_shell_alias)"
  echo "$out" | has "no ~/.zshrc or ~/.bashrc found" || fail "missing-rc message absent: $out"
  [ ! -e "$HOME/.zshrc" ] && [ ! -e "$HOME/.bashrc" ] || fail "created rc file that did not exist"

  # Existing ~/.zshrc without trailing newline + ~/.bashrc with trailing newline.
  printf 'export FOO=1' > "$HOME/.zshrc"
  printf 'export BAR=1\n' > "$HOME/.bashrc"

  # Dry-run writes nothing.
  out="$(AW_DRY_RUN=1 antigravity_install_shell_alias)"
  echo "$out" | has "would add alias agy='agy --dangerously-skip-permissions' to $HOME/.zshrc" || fail "dry run missed .zshrc: $out"
  [ "$(cat "$HOME/.zshrc")" = "export FOO=1" ] || fail "dry run edited .zshrc"

  # Opt-out writes nothing.
  out="$(AW_NO_AGY_BYPASS=1 antigravity_install_shell_alias)"
  echo "$out" | has "skipped (AW_NO_AGY_BYPASS=1)" || fail "opt-out message absent: $out"
  [ "$(cat "$HOME/.zshrc")" = "export FOO=1" ] || fail "opt-out edited .zshrc"

  # Real install adds alias to both existing rc files, preserving missing-newline separation.
  out="$(antigravity_install_shell_alias)"
  grep -qxF "alias agy='agy --dangerously-skip-permissions'" "$HOME/.zshrc" || fail "alias missing from .zshrc"
  grep -qxF "alias agy='agy --dangerously-skip-permissions'" "$HOME/.bashrc" || fail "alias missing from .bashrc"
  grep -qxF "export FOO=1" "$HOME/.zshrc" || fail "no-trailing-newline line corrupted in .zshrc"
  echo "$out" | has "source $HOME/.zshrc" || fail "source hint missing: $out"

  # Re-run is idempotent.
  before="$(cat "$HOME/.zshrc")"
  out="$(antigravity_install_shell_alias)"
  [ "$(cat "$HOME/.zshrc")" = "$before" ] || fail "second run changed .zshrc"
  echo "$out" | has "Already in $HOME/.zshrc" || fail "second run did not report already present: $out"

  # Commented-out alias does not block installing an active one; custom active alias is kept untouched.
  printf "# alias agy='agy --dangerously-skip-permissions'\n" > "$HOME/.zshrc"
  printf "alias agy='agy --model custom'\n" > "$HOME/.bashrc"
  out="$(antigravity_install_shell_alias)"
  grep -qxF "alias agy='agy --dangerously-skip-permissions'" "$HOME/.zshrc" || fail "commented alias blocked install"
  [ "$(cat "$HOME/.bashrc")" = "alias agy='agy --model custom'" ] || fail "custom agy alias was overwritten"
  echo "$out" | has "already defines an agy alias" || fail "custom alias notice absent: $out"

  # Symlinked rc file keeps its link and updates the target.
  rm -f "$HOME/.zshrc" "$HOME/.bashrc"
  printf 'export LINKED=1\n' > "$SANDBOX/real-zshrc"
  ln -s "$SANDBOX/real-zshrc" "$HOME/.zshrc"
  antigravity_install_shell_alias >/dev/null
  [ -L "$HOME/.zshrc" ] || fail "symlinked .zshrc was replaced"
  grep -qxF "alias agy='agy --dangerously-skip-permissions'" "$SANDBOX/real-zshrc" || fail "symlink target missing alias"

  teardown_env
  echo "PASS: test_antigravity_shell_alias"
}

# Fake uname for the tests below. Usage: fake_uname <Darwin|Linux> (prints the bin dir to put first on PATH)
fake_uname() {
  mkdir -p "$SANDBOX/fakebin"
  printf '#!/usr/bin/env bash\necho %s\n' "$1" > "$SANDBOX/fakebin/uname"; chmod +x "$SANDBOX/fakebin/uname"
  printf '%s\n' "$SANDBOX/fakebin"
}

# #4940: xcodebuildmcp belongs to the ios pack. Off: not in the catalog, in the retire list. On, macOS: in the catalog,
# not retired. On, Linux: in neither (it needs Xcode, and a --with-ios run must not remove it).
test_mcp_catalog_gates_xcodebuildmcp_on_the_ios_pack() {
  setup_env
  local bin
  bin="$(fake_uname Darwin)"
  AW_PACKS="core design external"
  PATH="$bin:$PATH" aw_set_mcp_catalog 2.3.0
  [ "$(printf '%s' "$AW_MCP_SERVERS" | jq -r 'map(.name) | join(" ")')" = "serena" ] || fail "default catalog should be serena only: $AW_MCP_SERVERS"
  [ "$AW_MCP_RETIRED" = "agentic-bridge headroom prism-mcp xcodebuildmcp" ] || fail "ios off should retire xcodebuildmcp: $AW_MCP_RETIRED"
  AW_PACKS="core ios"
  PATH="$bin:$PATH" aw_set_mcp_catalog 2.3.0
  printf '%s' "$AW_MCP_SERVERS" | jq -e 'map(select(.name == "xcodebuildmcp")) | length == 1 and .[0].args == ["-y", "xcodebuildmcp@2.3.0", "mcp"]' >/dev/null \
    || fail "ios on, macOS: xcodebuildmcp missing from the catalog: $AW_MCP_SERVERS"
  [ "$AW_MCP_RETIRED" = "agentic-bridge headroom prism-mcp" ] || fail "ios on must not retire xcodebuildmcp: $AW_MCP_RETIRED"
  bin="$(fake_uname Linux)"
  PATH="$bin:$PATH" aw_set_mcp_catalog 2.3.0
  [ "$(printf '%s' "$AW_MCP_SERVERS" | jq -r 'map(.name) | join(" ")')" = "serena" ] || fail "ios on, Linux: xcodebuildmcp needs macOS: $AW_MCP_SERVERS"
  [ "$AW_MCP_RETIRED" = "agentic-bridge headroom prism-mcp" ] || fail "ios on, Linux: must not retire xcodebuildmcp: $AW_MCP_RETIRED"
  teardown_env
  echo "PASS: test_mcp_catalog_gates_xcodebuildmcp_on_the_ios_pack"
}

# #4940: a default run (ios pack off) removes xcodebuildmcp from all four providers and from ~/.claude/mcp.json. Every
# other server stays, a dry run changes nothing, a second run removes nothing, and --with-ios puts it back.
test_xcodebuildmcp_is_retired_from_every_provider_without_the_ios_pack() {
  setup_env
  local bin calls="$SANDBOX/calls" out f before
  bin="$(fake_uname Darwin)"
  printf '#!/usr/bin/env bash\necho "claude $*" >>"%s"\n' "$calls" >"$bin/claude"
  # codex: `mcp get NAME` succeeds while NAME is a line of the registered file; `mcp remove NAME` deletes that line.
  printf 'xcodebuildmcp\nserena\nmine\n' >"$SANDBOX/codex-registered"
  cat >"$bin/codex" <<STUB
#!/usr/bin/env bash
reg="$SANDBOX/codex-registered"
echo "codex \$*" >>"$calls"
case "\$1 \$2" in
  "mcp get") grep -qx "\$3" "\$reg" ;;
  "mcp remove") grep -vx "\$3" "\$reg" >"\$reg.next"; mv "\$reg.next" "\$reg" ;;
esac
STUB
  chmod +x "$bin/claude" "$bin/codex"
  local theirs
  theirs="$(jq -nc '{mine: {url: "https://x"}, playwright: {command: "npx"},
    xcodebuildmcp: {command: "npx", args: ["-y", "xcodebuildmcp@2.3.0", "mcp"]}}')"
  mkdir -p "$HOME/.cursor" "$HOME/.gemini/config" "$HOME/.claude"
  CLAUDE_DIR="$HOME/.claude"
  jq -n --argjson s "$theirs" '{mcpServers: $s, other: 1}' >"$HOME/.cursor/mcp.json"
  jq -n --argjson s "$theirs" '{mcpServers: $s}' >"$HOME/.gemini/config/mcp_config.json"
  jq -n --argjson s "$theirs" '{mcpServers: $s}' >"$HOME/.claude/mcp.json"
  jq -n --argjson s "$theirs" '{mcpServers: $s}' >"$HOME/.claude.json"
  AW_PACKS="core"
  PATH="$bin:$PATH" aw_set_mcp_catalog 2.3.0

  AW_DRY_RUN=1
  before="$(cat "$HOME/.cursor/mcp.json" "$HOME/.gemini/config/mcp_config.json" "$HOME/.claude/mcp.json" "$SANDBOX/codex-registered")"
  out="$(PATH="$bin:$PATH"; cursor_register_mcp; antigravity_register_mcp; claude_install_legacy_mcp_json; claude_retire_mcp; codex_register_mcp)"
  [ "$(echo "$out" | grep -c 'would remove xcodebuildmcp')" = "5" ] || fail "dry run should name xcodebuildmcp five times (cursor, antigravity, mcp.json, claude, codex): $out"
  [ "$before" = "$(cat "$HOME/.cursor/mcp.json" "$HOME/.gemini/config/mcp_config.json" "$HOME/.claude/mcp.json" "$SANDBOX/codex-registered")" ] || fail "dry run changed a file"
  ! grep -q "remove" "$calls" 2>/dev/null || fail "dry run ran a remove: $(cat "$calls")"
  AW_DRY_RUN=0

  ( PATH="$bin:$PATH"; cursor_register_mcp; antigravity_register_mcp; claude_install_legacy_mcp_json; claude_retire_mcp; codex_register_mcp ) >/dev/null
  for f in "$HOME/.cursor/mcp.json" "$HOME/.gemini/config/mcp_config.json" "$HOME/.claude/mcp.json"; do
    jq -e '.mcpServers | has("xcodebuildmcp") | not' "$f" >/dev/null || fail "xcodebuildmcp still in $f"
    jq -e '.mcpServers.mine.url == "https://x" and (.mcpServers | has("playwright"))' "$f" >/dev/null || fail "another server was removed from $f"
  done
  jq -e '.other == 1' "$HOME/.cursor/mcp.json" >/dev/null || fail "cursor: a key outside mcpServers was dropped"
  grep -qx "claude mcp remove --scope user xcodebuildmcp" "$calls" || fail "claude: xcodebuildmcp not removed: $(cat "$calls")"
  ! grep -qE "^claude mcp remove .*(mine|playwright)" "$calls" || fail "claude removed another server: $(cat "$calls")"
  [ "$(cat "$SANDBOX/codex-registered")" = "$(printf 'serena\nmine')" ] || fail "codex: expected only xcodebuildmcp removed, got: $(cat "$SANDBOX/codex-registered")"

  # Second run: nothing left to remove (the claude stub does not edit ~/.claude.json, so drop its entry by hand).
  jq 'del(.mcpServers.xcodebuildmcp)' "$HOME/.claude.json" >"$HOME/.claude.json.next"; mv "$HOME/.claude.json.next" "$HOME/.claude.json"
  rm -f "$calls"
  out="$(PATH="$bin:$PATH"; cursor_register_mcp; antigravity_register_mcp; claude_install_legacy_mcp_json; claude_retire_mcp; codex_register_mcp)"
  ! echo "$out" | has "xcodebuildmcp" || fail "second run should not mention xcodebuildmcp: $out"
  ! grep -q "remove" "$calls" 2>/dev/null || fail "second run ran a remove: $(cat "$calls")"

  # --with-ios on macOS: back in the files, next to the user's servers.
  AW_PACKS="core ios"
  PATH="$bin:$PATH" aw_set_mcp_catalog 2.3.0
  ( PATH="$bin:$PATH"; cursor_register_mcp; antigravity_register_mcp; claude_install_legacy_mcp_json ) >/dev/null
  for f in "$HOME/.cursor/mcp.json" "$HOME/.gemini/config/mcp_config.json" "$HOME/.claude/mcp.json"; do
    jq -e '.mcpServers.xcodebuildmcp.args == ["-y", "xcodebuildmcp@2.3.0", "mcp"] and .mcpServers.mine.url == "https://x"' "$f" >/dev/null \
      || fail "--with-ios did not put xcodebuildmcp back in $f"
  done
  teardown_env
  echo "PASS: test_xcodebuildmcp_is_retired_from_every_provider_without_the_ios_pack"
}

# #4940: with the external pack off, every provider's skills dir loses its links into $AW_STATE_DIR/external-skills.
# A user's own link, a real directory and the native links stay; with the pack on, the external link stays.
test_external_pack_links_are_removed_from_every_provider_on_opt_out() {
  setup_env
  local ext="$AW_STATE_ROOT/external-skills/taste-skill/skills" p d
  mkdir -p "$ext/taste-skill" "$SANDBOX/mine/their-skill"
  echo "---" >"$ext/taste-skill/SKILL.md"
  for p in claude codex cursor antigravity; do
    d="$("${p}_skills_dir")"
    mkdir -p "$d/own-dir"
    ln -s "$ext/taste-skill" "$d/taste-skill"
    ln -s "$SANDBOX/mine/their-skill" "$d/their-skill"
    AW_UNLINK_EXTERNAL=0 aw_install_skills_into "$d" </dev/null >/dev/null
    [ -L "$d/taste-skill" ] || fail "$p: external link removed while the pack is on"
    [ "$(AW_DRY_RUN=1 AW_UNLINK_EXTERNAL=1 aw_install_skills_into "$d" </dev/null | grep -c 'taste-skill: unlinked (the external pack is off)')" = "1" ] \
      || fail "$p: dry run should name the unlink"
    [ -L "$d/taste-skill" ] || fail "$p: dry run removed the external link"
    AW_UNLINK_EXTERNAL=1 aw_install_skills_into "$d" </dev/null >/dev/null
    [ ! -e "$d/taste-skill" ] && [ ! -L "$d/taste-skill" ] || fail "$p: external link not removed on opt-out"
    [ "$(readlink "$d/their-skill")" = "$SANDBOX/mine/their-skill" ] || fail "$p: a user's link was removed"
    [ -d "$d/own-dir" ] || fail "$p: a user's directory was removed"
    [ "$(readlink "$d/review")" = "$ROOT/skills/review" ] || fail "$p: native link missing"
    ! AW_UNLINK_EXTERNAL=1 aw_install_skills_into "$d" </dev/null | has "unlinked" || fail "$p: second run should unlink nothing"
  done
  [ -f "$ext/taste-skill/SKILL.md" ] || fail "the fetched pack itself must stay on disk"
  teardown_env
  echo "PASS: test_external_pack_links_are_removed_from_every_provider_on_opt_out"
}

# #4940: setup installs playwright only (swift-lsp with the ios pack). The plugins an older setup installed are named
# on a plain run and removed only under --prune-plugins (AW_PRUNE_PLUGINS=1): settings key, CLI install and cache
# directory. warp, slack, playwright and anything else stay.
test_claude_plugins_default_list_and_prune() {
  setup_env
  local bin="$SANDBOX/bin" calls="$SANDBOX/calls" out before p mac
  local s="$HOME/.claude/settings.json" cache="$HOME/.claude/plugins/cache"
  mkdir -p "$bin" "$HOME/.claude/plugins"
  CLAUDE_DIR="$HOME/.claude"
  printf '#!/usr/bin/env bash\necho "$*" >>"%s"\n' "$calls" >"$bin/claude"; chmod +x "$bin/claude"
  cat >"$s" <<'JSON'
{"model":"opus","enabledPlugins":{
 "github@claude-plugins-official":true,"superpowers@claude-plugins-official":true,
 "compound-engineering@compound-engineering-plugin":false,"swift-lsp@claude-plugins-official":true,
 "playwright@claude-plugins-official":true,"slack@claude-plugins-official":true,"warp@claude-code-warp":true,
 "github@someone-else":true},"hooks":{"Stop":[]}}
JSON
  jq '{version: 2, plugins: (.enabledPlugins | with_entries(.value = [{scope: "user"}]))}' "$s" >"$HOME/.claude/plugins/installed_plugins.json"
  for p in claude-plugins-official/github claude-plugins-official/superpowers claude-plugins-official/swift-lsp \
    claude-plugins-official/playwright claude-plugins-official/slack compound-engineering-plugin/compound-engineering \
    claude-code-warp/warp someone-else/github; do
    mkdir -p "$cache/$p/1.0.0"; echo x >"$cache/$p/1.0.0/plugin.json"
  done
  AW_PACKS="core"
  [ "$(claude_plugins_wanted)" = "playwright@claude-plugins-official" ] || fail "default install list: $(claude_plugins_wanted)"
  mac="$(fake_uname Darwin)"
  [ "$(PATH="$mac:$PATH" AW_PACKS="core ios" claude_plugins_wanted)" = "playwright@claude-plugins-official swift-lsp@claude-plugins-official" ] || fail "ios install list"
  jq -e '.enabledPlugins == {"playwright@claude-plugins-official": true} and (has("extraKnownMarketplaces") | not)' "$ROOT/config/settings.json" >/dev/null \
    || fail "config/settings.json should enable playwright only"

  # Plain run: the retired plugins are named, nothing is removed, and only playwright is installed.
  before="$(cat "$s")"
  out="$(PATH="$bin:$PATH" claude_install_plugins)"
  echo "$out" | has "still on this box: github superpowers compound-engineering swift-lsp" || fail "plain run should name the retired plugins: $out"
  echo "$out" | has "./setup.sh --prune-plugins" || fail "plain run should name the flag: $out"
  [ "$before" = "$(cat "$s")" ] || fail "plain run changed settings.json"
  [ -d "$cache/claude-plugins-official/superpowers" ] || fail "plain run removed a cache dir"
  grep -qx "plugins install playwright@claude-plugins-official" "$calls" || fail "playwright not installed: $(cat "$calls")"
  [ "$(grep -c '^plugins install ' "$calls")" = "1" ] || fail "only playwright should be installed: $(cat "$calls")"
  ! grep -q "uninstall" "$calls" || fail "plain run uninstalled a plugin: $(cat "$calls")"
  [ "$(grep -c 'marketplace add' "$calls")" = "1" ] && grep -q "marketplace add github:anthropics/claude-plugins-official" "$calls" \
    || fail "only the official marketplace should be added: $(cat "$calls")"
  rm -f "$calls"

  # Dry run of a prune: every removal is printed, nothing changes.
  out="$(PATH="$bin:$PATH" AW_PRUNE_PLUGINS=1 AW_DRY_RUN=1 claude_install_plugins)"
  for p in github@claude-plugins-official superpowers@claude-plugins-official compound-engineering@compound-engineering-plugin swift-lsp@claude-plugins-official; do
    echo "$out" | has "would run: claude plugins uninstall $p" || fail "dry run should name the uninstall of $p: $out"
    echo "$out" | has "would remove $p from enabledPlugins" || fail "dry run should name the settings key of $p: $out"
    echo "$out" | has "would remove plugin $p cache" || fail "dry run should name the cache dir of $p: $out"
  done
  acts="$(grep -E "would (run|remove)" <<< "$out" || true)"
  ! grep -qE "playwright|slack|warp|someone-else" <<< "$acts" || fail "dry run names a plugin it must keep: $out"
  [ "$before" = "$(cat "$s")" ] && [ ! -s "$calls" ] && [ -d "$cache/claude-plugins-official/github" ] || fail "dry run changed something"

  # The prune.
  PATH="$bin:$PATH" AW_PRUNE_PLUGINS=1 claude_install_plugins >/dev/null
  jq -e '.enabledPlugins == {"playwright@claude-plugins-official": true, "slack@claude-plugins-official": true, "warp@claude-code-warp": true, "github@someone-else": true}' "$s" >/dev/null \
    || fail "after the prune enabledPlugins is: $(jq -c .enabledPlugins "$s")"
  jq -e '.model == "opus" and .hooks.Stop == []' "$s" >/dev/null || fail "the prune changed another settings key"
  for p in github@claude-plugins-official superpowers@claude-plugins-official compound-engineering@compound-engineering-plugin swift-lsp@claude-plugins-official; do
    grep -qx "plugins uninstall $p" "$calls" || fail "$p not uninstalled: $(cat "$calls")"
    [ ! -e "$cache/${p#*@}/${p%@*}" ] || fail "cache dir of $p not removed"
  done
  [ "$(grep -c '^plugins uninstall ' "$calls")" = "4" ] || fail "exactly four plugins should be uninstalled: $(cat "$calls")"
  for p in claude-plugins-official/playwright claude-plugins-official/slack claude-code-warp/warp someone-else/github; do
    [ -f "$cache/$p/1.0.0/plugin.json" ] || fail "cache dir of a kept plugin ($p) was removed"
  done

  # Second prune: nothing left (the stub does not edit installed_plugins.json, so drop the entries the CLI would).
  jq '.plugins |= with_entries(select(.key | test("^(playwright|slack|warp)@|@someone-else$")))' "$HOME/.claude/plugins/installed_plugins.json" >"$SANDBOX/ip.json"
  mv "$SANDBOX/ip.json" "$HOME/.claude/plugins/installed_plugins.json"
  rm -f "$calls"; before="$(cat "$s")"
  out="$(PATH="$bin:$PATH" AW_PRUNE_PLUGINS=1 claude_install_plugins)"
  ! grep -qE "uninstalled|removed|still on this box" <<< "$out" || fail "second prune should remove nothing: $out"
  ! grep -q "uninstall" "$calls" 2>/dev/null || fail "second prune ran an uninstall: $(cat "$calls")"
  [ "$before" = "$(cat "$s")" ] || fail "second prune changed settings.json"

  # With the ios pack (on macOS), swift-lsp is installed and never pruned.
  jq '.enabledPlugins["swift-lsp@claude-plugins-official"] = true | .enabledPlugins["github@claude-plugins-official"] = true' "$s" >"$SANDBOX/s.json"; mv "$SANDBOX/s.json" "$s"
  rm -f "$calls"
  AW_PACKS="core ios"
  PATH="$bin:$mac:$PATH" AW_PRUNE_PLUGINS=1 claude_install_plugins >/dev/null
  jq -e '.enabledPlugins | has("swift-lsp@claude-plugins-official") and (has("github@claude-plugins-official") | not)' "$s" >/dev/null \
    || fail "ios pack: swift-lsp must stay and github must go: $(jq -c .enabledPlugins "$s")"
  grep -qx "plugins install swift-lsp@claude-plugins-official" "$calls" || fail "ios pack: swift-lsp not installed: $(cat "$calls")"
  teardown_env
  echo "PASS: test_claude_plugins_default_list_and_prune"
}

# #5021: when `claude plugins uninstall` fails, that plugin's enabledPlugins key and cache directory stay (the CLI still
# lists it, and a listed plugin with no files is broken), and so does its marketplace. The other plugins are pruned.
test_claude_prune_keeps_a_plugin_whose_uninstall_fails() {
  setup_env
  local bin="$SANDBOX/bin" calls="$SANDBOX/calls" out p
  local s="$HOME/.claude/settings.json" cache="$HOME/.claude/plugins/cache" ce="compound-engineering@compound-engineering-plugin"
  mkdir -p "$bin" "$HOME/.claude/plugins"
  CLAUDE_DIR="$HOME/.claude"
  cat >"$bin/claude" <<SH
#!/usr/bin/env bash
echo "\$*" >>"$calls"
case "\$*" in "plugins uninstall $ce") exit 1 ;; esac
SH
  chmod +x "$bin/claude"
  printf '{"enabledPlugins":{"github@claude-plugins-official":true,"%s":true},"extraKnownMarketplaces":{"compound-engineering-plugin":{"source":{"source":"github","repo":"x/y"}}}}\n' "$ce" >"$s"
  jq '{version: 2, plugins: (.enabledPlugins | with_entries(.value = [{scope: "user"}]))}' "$s" >"$HOME/.claude/plugins/installed_plugins.json"
  echo '{"claude-plugins-official":{},"compound-engineering-plugin":{}}' >"$HOME/.claude/plugins/known_marketplaces.json"
  for p in claude-plugins-official/github compound-engineering-plugin/compound-engineering; do
    mkdir -p "$cache/$p/1.0.0"; echo x >"$cache/$p/1.0.0/plugin.json"
  done
  AW_PACKS="core"
  out="$(PATH="$bin:$PATH" AW_PRUNE_PLUGINS=1 claude_install_plugins)"
  echo "$out" | has "WARN: plugin $ce: claude plugins uninstall failed" || fail "the failed uninstall should be named: $out"
  grep -qx "plugins uninstall $ce" "$calls" || fail "the uninstall was not tried: $(cat "$calls")"
  jq -e --arg p "$ce" '.enabledPlugins == {($p): true}' "$s" >/dev/null || fail "enabledPlugins after a failed uninstall: $(jq -c .enabledPlugins "$s")"
  [ -f "$cache/compound-engineering-plugin/compound-engineering/1.0.0/plugin.json" ] || fail "cache dir removed after a failed uninstall"
  [ ! -e "$cache/claude-plugins-official/github" ] || fail "github (uninstall ok) should still be pruned"
  ! echo "$out" | has "plugin $ce: removed" || fail "nothing of the failed plugin should be removed: $out"
  echo "$out" | has "marketplace compound-engineering-plugin: kept ($ce is still on this box)" || fail "the marketplace of a kept plugin should stay: $out"
  jq -e '.extraKnownMarketplaces | has("compound-engineering-plugin")' "$s" >/dev/null || fail "extraKnownMarketplaces entry removed while its plugin is installed"
  ! grep -q "marketplace remove" "$calls" || fail "marketplace removed while its plugin is installed: $(cat "$calls")"
  teardown_env
  echo "PASS: test_claude_prune_keeps_a_plugin_whose_uninstall_fails"
}

# #5021: --prune-plugins also removes the compound-engineering-plugin marketplace (settings entry and registration)
# once no plugin from it is left. A plain run leaves it; another plugin from it keeps it; every other marketplace stays.
test_claude_prune_removes_the_retired_marketplace() {
  setup_env
  local bin="$SANDBOX/bin" calls="$SANDBOX/calls" out before
  local s="$HOME/.claude/settings.json" cache="$HOME/.claude/plugins/cache" ce="compound-engineering@compound-engineering-plugin"
  local known="$HOME/.claude/plugins/known_marketplaces.json" installed="$HOME/.claude/plugins/installed_plugins.json"
  mkdir -p "$bin" "$cache/compound-engineering-plugin/compound-engineering/1.0.0"
  CLAUDE_DIR="$HOME/.claude"
  printf '#!/usr/bin/env bash\necho "$*" >>"%s"\n' "$calls" >"$bin/claude"; chmod +x "$bin/claude"
  printf '{"model":"opus","enabledPlugins":{"%s":true},"extraKnownMarketplaces":{"compound-engineering-plugin":{"source":{"source":"github","repo":"x/y"}},"claude-code-warp":{"source":{"source":"github","repo":"w/w"}}}}\n' "$ce" >"$s"
  jq '{version: 2, plugins: (.enabledPlugins | with_entries(.value = [{scope: "user"}]))}' "$s" >"$installed"
  echo '{"claude-plugins-official":{},"compound-engineering-plugin":{},"claude-code-warp":{}}' >"$known"
  AW_PACKS="core"

  before="$(cat "$s")"
  out="$(PATH="$bin:$PATH" claude_install_plugins)"
  ! echo "$out" | has "marketplace compound-engineering-plugin" || fail "plain run should not touch the marketplace: $out"
  [ "$before" = "$(cat "$s")" ] && ! grep -q "marketplace remove" "$calls" || fail "plain run changed the marketplace"
  rm -f "$calls"

  out="$(PATH="$bin:$PATH" AW_PRUNE_PLUGINS=1 AW_DRY_RUN=1 claude_install_plugins)"
  echo "$out" | has "would run: claude plugins marketplace remove compound-engineering-plugin" || fail "dry run should name the marketplace removal: $out"
  echo "$out" | has "would remove compound-engineering-plugin from extraKnownMarketplaces" || fail "dry run should name the settings entry: $out"
  [ "$before" = "$(cat "$s")" ] && [ ! -s "$calls" ] || fail "dry run changed something"

  # Another plugin from the marketplace keeps it.
  jq '.plugins["other@compound-engineering-plugin"] = [{scope: "user"}]' "$installed" >"$SANDBOX/ip.json"; mv "$SANDBOX/ip.json" "$installed"
  out="$(PATH="$bin:$PATH" AW_PRUNE_PLUGINS=1 AW_DRY_RUN=1 claude_install_plugins)"
  echo "$out" | has "marketplace compound-engineering-plugin: kept (other@compound-engineering-plugin is still on this box)" || fail "a marketplace in use should stay: $out"
  jq 'del(.plugins["other@compound-engineering-plugin"])' "$installed" >"$SANDBOX/ip.json"; mv "$SANDBOX/ip.json" "$installed"

  # #5088: a user plugin that is only enabled in settings.json keeps it, and so does one that is only cached.
  cp "$s" "$SANDBOX/s.bak"
  jq '.enabledPlugins["mine@compound-engineering-plugin"] = true' "$SANDBOX/s.bak" >"$s"
  out="$(PATH="$bin:$PATH" AW_PRUNE_PLUGINS=1 AW_DRY_RUN=1 claude_install_plugins)"
  echo "$out" | has "marketplace compound-engineering-plugin: kept (mine@compound-engineering-plugin" || fail "an enabled-only plugin should keep the marketplace: $out"
  cp "$SANDBOX/s.bak" "$s"
  mkdir -p "$cache/compound-engineering-plugin/cached-only/1.0.0"
  out="$(PATH="$bin:$PATH" AW_PRUNE_PLUGINS=1 AW_DRY_RUN=1 claude_install_plugins)"
  echo "$out" | has "marketplace compound-engineering-plugin: kept (cached-only@compound-engineering-plugin" || fail "a cached-only plugin should keep the marketplace: $out"
  rm -rf "$cache/compound-engineering-plugin/cached-only"
  # installed_plugins.json's top-level .plugins is not read from settings.json, and .enabledPlugins not from installed.
  jq 'del(.enabledPlugins) | .plugins = {"x@compound-engineering-plugin": true}' "$SANDBOX/s.bak" >"$s"
  out="$(PATH="$bin:$PATH" AW_PRUNE_PLUGINS=1 AW_DRY_RUN=1 claude_install_plugins)"
  ! echo "$out" | has "x@compound-engineering-plugin" || fail "settings.json .plugins must not count: $out"
  cp "$SANDBOX/s.bak" "$s"

  # The prune (the stub does not edit installed_plugins.json, so drop the entry the CLI would).
  cat >"$bin/claude" <<SH
#!/usr/bin/env bash
echo "\$*" >>"$calls"
case "\$*" in "plugins uninstall "*) echo '{"version":2,"plugins":{}}' >"$installed" ;; esac
SH
  out="$(PATH="$bin:$PATH" AW_PRUNE_PLUGINS=1 claude_install_plugins)"
  grep -qx "plugins marketplace remove compound-engineering-plugin" "$calls" || fail "marketplace not removed: $(cat "$calls")"
  [ "$(grep -c 'marketplace remove' "$calls")" = "1" ] || fail "only the retired marketplace should be removed: $(cat "$calls")"
  jq -e '.model == "opus" and (.extraKnownMarketplaces | keys) == ["claude-code-warp"]' "$s" >/dev/null \
    || fail "after the prune extraKnownMarketplaces is: $(jq -c .extraKnownMarketplaces "$s")"

  # Second prune: nothing left.
  echo '{"claude-plugins-official":{},"claude-code-warp":{}}' >"$known"
  rm -f "$calls"
  out="$(PATH="$bin:$PATH" AW_PRUNE_PLUGINS=1 claude_install_plugins)"
  ! echo "$out" | has "marketplace compound-engineering-plugin" || fail "second prune should not name the marketplace: $out"
  ! grep -q "marketplace remove" "$calls" 2>/dev/null || fail "second prune removed a marketplace: $(cat "$calls")"
  teardown_env
  echo "PASS: test_claude_prune_removes_the_retired_marketplace"
}

# #5021: swift-lsp follows the same gate as xcodebuildmcp: installed with the ios pack on macOS only. On Linux with the
# pack on it is neither installed nor counted as retired.
test_claude_swift_lsp_is_macos_only() {
  setup_env
  local bin
  bin="$(fake_uname Linux)"
  [ "$(PATH="$bin:$PATH" AW_PACKS="core ios" claude_plugins_wanted)" = "playwright@claude-plugins-official" ] || fail "Linux + ios pack should install playwright only"
  ! PATH="$bin:$PATH" AW_PACKS="core ios" claude_plugins_retired | has "swift-lsp" || fail "Linux + ios pack must not retire swift-lsp"
  PATH="$bin:$PATH" AW_PACKS="core" claude_plugins_retired | has "swift-lsp" || fail "without the ios pack swift-lsp is retired"
  bin="$(fake_uname Darwin)"
  [ "$(PATH="$bin:$PATH" AW_PACKS="core ios" claude_plugins_wanted)" = "playwright@claude-plugins-official swift-lsp@claude-plugins-official" ] || fail "macOS + ios pack should install swift-lsp"
  teardown_env
  echo "PASS: test_claude_swift_lsp_is_macos_only"
}

# #4940: --prune-plugins removes the listed stock plugins from the Codex and Cursor caches, by exact name. Without the
# flag nothing is read; warp and any other plugin stay; a dry run prints and removes nothing.
test_codex_and_cursor_prune_only_listed_plugins() {
  setup_env
  local cx="$HOME/.codex/plugins/cache/openai-curated-remote" cu="$HOME/.cursor/plugins/cache" out n
  mkdir -p "$cx/work-pets/1" "$cx/sites" "$cx/visualize" "$cx/github" "$HOME/.codex/plugins/cache/codex-warp/warp" \
    "$cu/finance/1" "$cu/public/finance" "$cu/public/pstack" "$cu/public/github" "$cu/public/my-plugin" "$cu/team/team-skills" \
    "$cu/github/github" "$cu/github/other-plugin" "$cu/finance/github"
  printf '[plugins."sites@openai-curated-remote"]\nenabled = true\n' >"$HOME/.codex/config.toml"
  [ -z "$(codex_prune_plugins; cursor_prune_plugins)" ] || fail "without --prune-plugins nothing should print"
  [ -d "$cx/work-pets" ] && [ -d "$cu/public/finance" ] || fail "without --prune-plugins nothing should be removed"
  out="$(AW_PRUNE_PLUGINS=1 AW_DRY_RUN=1 codex_prune_plugins; AW_PRUNE_PLUGINS=1 AW_DRY_RUN=1 cursor_prune_plugins)"
  for n in work-pets sites visualize finance pstack github; do
    echo "$out" | has "would remove plugin $n (" || fail "dry run should name $n: $out"
  done
  [ -d "$cx/work-pets/1" ] && [ -d "$cu/public/pstack" ] || fail "dry run removed a plugin"
  ! echo "$out" | has "would remove plugin github ($cu/github)" || fail "cursor: dry run names a top-level directory: $out"
  out="$(AW_PRUNE_PLUGINS=1 codex_prune_plugins; AW_PRUNE_PLUGINS=1 cursor_prune_plugins)"
  [ ! -e "$cx/work-pets" ] && [ ! -e "$cx/sites" ] && [ ! -e "$cx/visualize" ] || fail "codex: a listed plugin is still there"
  [ -d "$cx/github" ] || fail "codex: github is not on the codex list and must stay"
  [ -d "$HOME/.codex/plugins/cache/codex-warp/warp" ] || fail "codex: warp was removed"
  echo "$out" | has 'config.toml still has a ' || fail "codex: config.toml still turning a pruned plugin on should be named: $out"
  grep -q 'sites@openai-curated-remote' "$HOME/.codex/config.toml" || fail "codex: config.toml must not be edited"
  [ ! -e "$cu/public/finance" ] && [ ! -e "$cu/public/pstack" ] && [ ! -e "$cu/public/github" ] || fail "cursor: a listed plugin is still there"
  [ -d "$cu/public/my-plugin" ] && [ -d "$cu/team/team-skills" ] || fail "cursor: an unlisted plugin was removed"
  # #5021: a listed name directly under cache/ may be a marketplace directory: kept whole and named, its own plugin of
  # that name removed.
  [ -d "$cu/github/other-plugin" ] && [ -d "$cu/finance/1" ] || fail "cursor: a directory directly under cache/ was removed"
  [ ! -e "$cu/github/github" ] || fail "cursor: github/github is a listed plugin one directory down and must go"
  echo "$out" | has "note: $cu/github is kept" || fail "cursor: the kept top-level directory should be named: $out"
  # #5088: a listed name used as a marketplace directory is not searched for another listed plugin.
  [ -d "$cu/finance/github" ] || fail "cursor: finance/github was removed: finance is not the github plugin's marketplace"
  rm -f "$HOME/.codex/config.toml"
  out="$(AW_PRUNE_PLUGINS=1 codex_prune_plugins; AW_PRUNE_PLUGINS=1 cursor_prune_plugins)"
  ! echo "$out" | has "removed" || fail "second prune should remove nothing: $out"
  ! echo "$out" | has "note:" || fail "second prune should print no kept note: $out"
  teardown_env
  echo "PASS: test_codex_and_cursor_prune_only_listed_plugins"
}

# Review of #5116: a marketplace symlinked into the cache (a local one under development) is never followed: the
# prune must not reach outside the cache.
test_cursor_prune_skips_a_symlinked_marketplace() {
  setup_env
  local cu="$HOME/.cursor/plugins/cache" outside="$HOME/outside"
  mkdir -p "$cu" "$outside/github" "$outside/finance"
  ln -s "$outside" "$cu/foo"
  AW_PRUNE_PLUGINS=1 cursor_prune_plugins >/dev/null
  [ -d "$outside/github" ] && [ -d "$outside/finance" ] || fail "cursor: the prune followed a symlinked marketplace out of the cache"
  [ -L "$cu/foo" ] || fail "cursor: the symlinked marketplace itself was removed"
  teardown_env
  echo "PASS: test_cursor_prune_skips_a_symlinked_marketplace"
}

test_setup_strips_executor_token_before_first_child() {
  setup_env
  mkdir "$SANDBOX/bin"
  cat > "$SANDBOX/bin/dirname" <<'SH'
#!/usr/bin/env bash
printf '%s\n' "${AW_EXECUTOR_TOKEN+present}" >> "$HOME/child-env"
exec /usr/bin/dirname "$@"
SH
  chmod +x "$SANDBOX/bin/dirname"
  PATH="$SANDBOX/bin:$PATH" AW_EXECUTOR_TOKEN=sentinel AW_NO_SYSTEM_INSTALL=1 \
    bash "$ROOT/setup.sh" --dry-run --help >/dev/null
  [ -s "$HOME/child-env" ] || fail "setup child probe never ran"
  [ -z "$(cat "$HOME/child-env")" ] || fail "setup passed AW_EXECUTOR_TOKEN to a child"
  teardown_env
  echo "PASS: test_setup_strips_executor_token_before_first_child"
}

# #6120: a hook config that exists but is empty (or only whitespace) gets the hook, and one that isn't a JSON object fails
# by name and keeps its bytes. hook_install <provider> [args...] runs that installer in the sandbox HOME.
hook_config() {
  case "$1" in
    claude | claude-settings) echo "$HOME/.claude/settings.json" ;;
    codex) echo "$HOME/.codex/hooks.json" ;;
    cursor) echo "$HOME/.cursor/hooks.json" ;;
    antigravity) echo "$HOME/.gemini/config/hooks.json" ;;
  esac
}
hook_install() {
  local p="$1"; shift
  if [ "$p" = claude-settings ]; then
    CLAUDE_DIR="$HOME/.claude" bash -c 'set -euo pipefail; source "$1/providers/lib.sh"; source "$1/providers/claude/install.sh"; claude_install_settings' _ "$ROOT"
  else
    env -u CLAUDE_DIR -u SETTINGS_FILE -u CODEX_HOOKS_FILE -u CURSOR_HOOKS_FILE -u ANTIGRAVITY_HOOKS_FILE -u AW_HOOKS_DIR \
      bash "$ROOT/providers/$p/install-hooks.sh" "$@"
  fi
}

test_hook_installers_write_into_an_empty_config() {
  local p blank f out entry
  for p in claude claude-settings codex cursor antigravity; do
    entry=block-destructive; [ "$p" != claude-settings ] || entry='# aw:winch'
    for blank in '' $' \n\t\n'; do
      setup_env
      f="$(hook_config "$p")"; mkdir -p "$(dirname "$f")"; printf '%s' "$blank" > "$f"
      out="$(hook_install "$p" 2>&1)" || fail "$p: install into an empty config failed: $out"
      grep -qF "$entry" "$f" || fail "$p: empty config (${#blank} bytes) has no hook after install: $out"
      jq -e 'type == "object"' "$f" >/dev/null || fail "$p: config is not a JSON object"
      teardown_env
    done
  done
  echo "PASS: test_hook_installers_write_into_an_empty_config"
}

test_hook_installers_refuse_a_broken_config() {
  local p broken f out
  for p in claude claude-settings codex cursor antigravity; do
    for broken in '{"hooks": ' '{} {}' '[]'; do
      setup_env
      f="$(hook_config "$p")"; mkdir -p "$(dirname "$f")"; printf '%s' "$broken" > "$f"
      if out="$(hook_install "$p" 2>&1)"; then fail "$p: install over $broken succeeded: $out"; fi
      printf '%s' "$out" | grep -qF "$f" || fail "$p: $broken: the message does not name $f: $out"
      [ "$(cat "$f")" = "$broken" ] || fail "$p: $broken was changed to $(cat "$f")"
      teardown_env
    done
  done
  echo "PASS: test_hook_installers_refuse_a_broken_config"
}

test_hook_uninstall_keeps_an_empty_or_broken_config() {
  local p f out
  for p in claude codex cursor antigravity; do
    setup_env
    f="$(hook_config "$p")"; mkdir -p "$(dirname "$f")"; printf ' \n' > "$f"
    out="$(hook_install "$p" --uninstall 2>&1)" || fail "$p: uninstall with an empty config failed: $out"
    [ "$(wc -c < "$f")" -eq 2 ] || fail "$p: uninstall rewrote an empty config"
    printf '{"hooks": ' > "$f"
    if out="$(hook_install "$p" --uninstall 2>&1)"; then fail "$p: uninstall of a broken config succeeded: $out"; fi
    printf '%s' "$out" | grep -qF "$f" || fail "$p: uninstall does not name the broken config: $out"
    [ "$(cat "$f")" = '{"hooks": ' ] || fail "$p: uninstall changed the broken config"
    [ "$(ls -A "$(dirname "$f")" | grep -c "^$(basename "$f")\.")" = 0 ] || fail "$p: uninstall left a temp file"
    teardown_env
  done
  echo "PASS: test_hook_uninstall_keeps_an_empty_or_broken_config"
}

test_permission_mode_and_profile_fill_an_empty_settings_file() {
  setup_env
  local f="$HOME/settings.json"
  : > "$f"
  (source "$ROOT/config/lib/claude-bypass.sh"; aw_claude_bypass "$f") >/dev/null || fail "bypass failed"
  [ "$(jq -r '.permissions.defaultMode' "$f")" = bypassPermissions ] || fail "permission mode not set in an empty file"
  : > "$f"; printf '{"skillOverrides":{"x":"off"}}' > "$HOME/profile.json"
  (source "$ROOT/config/lib/apply-profile.sh"; apply_profile "$f" "$HOME/profile.json" "$HOME/manifest.json") >/dev/null || fail "apply_profile failed"
  [ "$(jq -r '.skillOverrides.x' "$f")" = off ] || fail "profile not applied to an empty file"
  teardown_env
  echo "PASS: test_permission_mode_and_profile_fill_an_empty_settings_file"
}

test_setup_strips_executor_token_before_first_child
test_hook_installers_write_into_an_empty_config
test_hook_installers_refuse_a_broken_config
test_hook_uninstall_keeps_an_empty_or_broken_config
test_permission_mode_and_profile_fill_an_empty_settings_file
test_links_managed_and_bootstrap_then_is_idempotent
test_antigravity_shell_alias
test_darwin_only_mcp_json_copy
test_state_root_follows_aw_state_dir
test_refreshes_legacy_link_and_removes_deprecated
test_foreign_collision_is_kept_when_stdin_closed
test_stale_cleanup_only_removes_our_links
test_external_skills_link_but_native_wins
test_toolkit_link_and_registry_merge
test_cursor_mcp_merge_preserves_and_is_idempotent
test_cursor_retires_stale_servers
test_cli_retire_removes_only_registered
test_cli_retire_skips_shipped_servers
test_claude_retire_removes_user_and_local_scopes
test_remove_retired_dir_only_when_untracked
test_dry_run_writes_nothing
test_agents_render_per_provider
test_resize_hooks_migrate_to_tagged_per_tty_entries
test_mcp_catalog_gates_xcodebuildmcp_on_the_ios_pack
test_xcodebuildmcp_is_retired_from_every_provider_without_the_ios_pack
test_external_pack_links_are_removed_from_every_provider_on_opt_out
test_claude_plugins_default_list_and_prune
test_claude_prune_keeps_a_plugin_whose_uninstall_fails
test_claude_prune_removes_the_retired_marketplace
test_claude_swift_lsp_is_macos_only
test_codex_and_cursor_prune_only_listed_plugins
test_cursor_prune_skips_a_symlinked_marketplace
