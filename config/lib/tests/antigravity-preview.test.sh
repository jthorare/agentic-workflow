#!/usr/bin/env bash
# Previewing installation or removal must leave existing hooks intact even without judge.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../../.." && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
export HOME="$work" AW_HOOKS_DIR="$work/hooks" ANTIGRAVITY_HOOKS_FILE="$work/hooks.json"
export AW_JUDGE_BIN="$work/missing"
echo '{"aw:done-gate":{},"aw:external-write-guard":{},"aw:turn-origin":{}}' > "$work/original"
cp "$work/original" "$ANTIGRAVITY_HOOKS_FILE"
for hook in done-gate external-write-guard; do
  case "$hook" in
    done-gate) plan="done-gate (Stop)" ;;
    external-write-guard) plan="external-write-guard (PreToolUse), turn-origin (PreInvocation)" ;;
  esac
  out="$(AW_DRY_RUN=1 AW_JUDGE_BIN="${1:-/bin/bash}" bash "$ROOT/scripts/install-$hook.sh" --provider antigravity)"
  [[ "$out" == *"would install $plan for antigravity in $ANTIGRAVITY_HOOKS_FILE" ]] || { echo "FAIL: $out"; exit 1; }
  cmp "$work/original" "$ANTIGRAVITY_HOOKS_FILE"
  test ! -e "$AW_HOOKS_DIR"
  out="$(AW_DRY_RUN=1 bash "$ROOT/scripts/install-$hook.sh" --provider antigravity --uninstall)"
  [[ "$out" == *"would remove $plan for antigravity in $ANTIGRAVITY_HOOKS_FILE" ]] || { echo "FAIL: $out"; exit 1; }
  cmp "$work/original" "$ANTIGRAVITY_HOOKS_FILE"
  test ! -e "$AW_HOOKS_DIR"
done

# Both hook installers run before fleet. Verify setup resumes with every provider.
export AW_STATE_DIR="$work/state" AW_NO_SYSTEM_INSTALL=1
export CLAUDE_SETTINGS_FILE="$work/claude/settings.json" CLAUDE_HOOKS_DIR="$work/claude/hooks"
export CODEX_HOOKS_FILE="$work/codex/hooks.json" CURSOR_HOOKS_FILE="$work/cursor/hooks.json"
out="$(bash "$ROOT/setup.sh" --providers claude,codex,cursor,antigravity --dry-run)"
for provider in claude codex cursor antigravity; do
  [[ "$out" == *"would run scripts/install-fleet.sh --provider $provider"* ]] || { echo "FAIL: missing $provider"; exit 1; }
done
cmp "$work/original" "$ANTIGRAVITY_HOOKS_FILE"
for file in "$CLAUDE_SETTINGS_FILE" "$CODEX_HOOKS_FILE" "$CURSOR_HOOKS_FILE" "$AW_HOOKS_DIR"; do
  test ! -e "$file" || { echo "FAIL: preview wrote $file"; exit 1; }
done
