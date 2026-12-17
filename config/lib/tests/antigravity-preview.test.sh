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
