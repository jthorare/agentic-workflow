#!/usr/bin/env bash
set -euo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT
. "$(dirname "${BASH_SOURCE[0]}")/../../../scripts/lib/test-grep.sh"
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$DIR/../../.." && pwd)"

fake_judge_bin_dir() {
  local bin_dir; bin_dir="$(mktemp -d)"
  cat > "$bin_dir/judge" <<'EOF'
#!/usr/bin/env bash
echo '{"status":"ok"}'
EOF
  chmod +x "$bin_dir/judge"
  echo "$bin_dir"
}

test_refuses_without_judge_on_path() {
  local settings home out rc
  settings="$(mktemp -d)/settings.json"; home="$(mktemp -d)"
  echo '{}' > "$settings"
  set +e
  out="$(CLAUDE_SETTINGS_FILE="$settings" HOME="$home" PATH="/usr/bin:/bin" bash "$ROOT/scripts/install-external-write-guard.sh" 2>&1)"
  rc=$?
  set -e
  [ "$rc" -ne 0 ] || { echo "FAIL: expected a nonzero exit when judge isn't installed, got 0: $out"; exit 1; }
  echo "$out" | has -i "judge" || { echo "FAIL: expected the refusal message to mention judge, got: $out"; exit 1; }
  jq -e '.hooks.PreToolUse' "$settings" > /dev/null 2>&1 \
    && { echo "FAIL: refusal must not install any hook entries"; exit 1; }
  echo "PASS: test_refuses_without_judge_on_path"
}

test_installs_both_entries() {
  local settings home bin_dir
  settings="$(mktemp -d)/settings.json"; home="$(mktemp -d)"
  echo '{}' > "$settings"
  bin_dir="$(fake_judge_bin_dir)"
  PATH="$bin_dir:$PATH" CLAUDE_SETTINGS_FILE="$settings" HOME="$home" bash "$ROOT/scripts/install-external-write-guard.sh" > /dev/null

  jq -e '.hooks.PreToolUse[]?.hooks[]? | select(.command | contains("external-write-guard"))' "$settings" > /dev/null \
    || { echo "FAIL: expected a PreToolUse external-write-guard entry"; exit 1; }
  jq -e '.hooks.UserPromptSubmit[]?.hooks[]? | select(.command | contains("turn-origin"))' "$settings" > /dev/null \
    || { echo "FAIL: expected a UserPromptSubmit turn-origin entry"; exit 1; }
  echo "PASS: test_installs_both_entries"
}

test_uninstall_restores_settings_byte_for_byte() {
  local settings home bin_dir before after
  settings="$(mktemp -d)/settings.json"; home="$(mktemp -d)"
  echo '{"hooks":{"SessionStart":[{"hooks":[{"type":"command","command":"/some/other/hook.sh # aw:judge-health"}]}]}}' > "$settings"
  before="$(jq -S . "$settings")"
  bin_dir="$(fake_judge_bin_dir)"
  PATH="$bin_dir:$PATH" CLAUDE_SETTINGS_FILE="$settings" HOME="$home" bash "$ROOT/scripts/install-external-write-guard.sh" > /dev/null
  CLAUDE_SETTINGS_FILE="$settings" HOME="$home" bash "$ROOT/scripts/install-external-write-guard.sh" --uninstall > /dev/null
  after="$(jq -S . "$settings")"
  [ "$before" = "$after" ] || { echo "FAIL: expected settings to be byte-for-byte restored after uninstall (jq -S compared)"; echo "before: $before"; echo "after: $after"; exit 1; }
  echo "PASS: test_uninstall_restores_settings_byte_for_byte"
}

# A PATH with only the tools named, so the CLIs of the computer that runs this suite don't count.
only_these_clis() {
  local bin_dir t c; bin_dir="$(fake_judge_bin_dir)"
  for t in bash env jq dirname basename cat cp mv rm mkdir chmod mktemp sed grep awk tr cut head tail sort date ln ls id uname touch cmp readlink stat; do
    c="$(type -P "$t" || true)"; [ -z "$c" ] || ln -sf "$c" "$bin_dir/$t"
  done
  for t in "$@"; do printf '#!/bin/sh\nexit 0\n' > "$bin_dir/$t"; chmod +x "$bin_dir/$t"; done
  echo "$bin_dir"
}

guard_entries() { [ -f "$1" ] && jq -r '[.. | strings | select(contains("aw:external-write-guard"))] | length' "$1" || echo 0; }

test_provider_all_covers_every_installed_tool() {
  local home bin_dir f
  home="$(mktemp -d)"; bin_dir="$(only_these_clis claude codex cursor-agent agy)"
  env -i HOME="$home" PATH="$bin_dir" bash "$ROOT/scripts/install-external-write-guard.sh" --provider all > /dev/null
  for f in .claude/settings.json .codex/hooks.json .cursor/hooks.json .gemini/config/hooks.json; do
    [ "$(guard_entries "$home/$f")" -gt 0 ] || { echo "FAIL: --provider all left $f without the guard"; exit 1; }
  done
  env -i HOME="$home" PATH="$bin_dir" bash "$ROOT/scripts/install-external-write-guard.sh" --provider all --uninstall > /dev/null
  for f in .claude/settings.json .codex/hooks.json .cursor/hooks.json .gemini/config/hooks.json; do
    [ "$(guard_entries "$home/$f")" -eq 0 ] || { echo "FAIL: --provider all --uninstall left the guard in $f"; exit 1; }
  done
  echo "PASS: test_provider_all_covers_every_installed_tool"
}

test_provider_all_leaves_missing_tools_alone() {
  local home bin_dir
  home="$(mktemp -d)"; bin_dir="$(only_these_clis claude codex)"
  env -i HOME="$home" PATH="$bin_dir" bash "$ROOT/scripts/install-external-write-guard.sh" --provider=all > /dev/null
  [ "$(guard_entries "$home/.claude/settings.json")" -gt 0 ] && [ "$(guard_entries "$home/.codex/hooks.json")" -gt 0 ] \
    || { echo "FAIL: the two installed tools must get the guard"; exit 1; }
  [ ! -e "$home/.cursor" ] && [ ! -e "$home/.gemini" ] || { echo "FAIL: a tool that isn't installed got a config folder"; exit 1; }
  echo "PASS: test_provider_all_leaves_missing_tools_alone"
}

test_provider_all_reports_a_failed_tool_and_does_the_others() {
  local home bin_dir out rc=0
  home="$(mktemp -d)"; bin_dir="$(only_these_clis claude codex)"
  mkdir -p "$home/.claude"; echo '{broken' > "$home/.claude/settings.json"
  out="$(env -i HOME="$home" PATH="$bin_dir" bash "$ROOT/scripts/install-external-write-guard.sh" --provider all 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] && has "not installed for claude" <<< "$out" || { echo "FAIL: a failed tool must be named, with a nonzero exit, got $rc: $out"; exit 1; }
  [ "$(guard_entries "$home/.codex/hooks.json")" -gt 0 ] || { echo "FAIL: codex must still get the guard"; exit 1; }
  echo "PASS: test_provider_all_reports_a_failed_tool_and_does_the_others"
}

test_refuses_without_judge_on_path
test_installs_both_entries
test_uninstall_restores_settings_byte_for_byte
test_provider_all_covers_every_installed_tool
test_provider_all_leaves_missing_tools_alone
test_provider_all_reports_a_failed_tool_and_does_the_others
echo "All install-external-write-guard tests passed."
