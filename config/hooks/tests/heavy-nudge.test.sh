#!/usr/bin/env bash
# Tests for config/hooks/heavy-nudge.sh (#7482): advisory PreToolUse Bash nudge for raw dotnet/xcodebuild/ios-sim/playwright
# commands and excessive MSBuild -m flags. Always exits 0, never answers permissionDecision allow, never rewrites input.
# Run: bash config/hooks/tests/heavy-nudge.test.sh
set -uo pipefail

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$DIR/../../.." && pwd)"
HOOK="$ROOT/config/hooks/heavy-nudge.sh"
fail=0

check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
has() {
  if grep -qF -- "$3" <<<"$2"; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  missing: $3"; printf '%s\n' "$2" | sed 's/^/  in: /'; fail=1
  fi
}
lacks() {
  if grep -qF -- "$3" <<<"$2"; then
    echo "not ok - $1"; echo "  unexpected: $3"; printf '%s\n' "$2" | sed 's/^/  in: /'; fail=1
  else echo "ok - $1"; fi
}

WORK="$(mktemp -d)"
trap 'rm -rf -- "$WORK"' EXIT
export AW_STATE_DIR="$WORK/state"
mkdir -p "$AW_STATE_DIR"
unset AW_JUDGE_CHILD AW_HEAVY_NUDGE_DISABLE AW_HEAVY_LOCK_HELD AW_HEAVY_REGISTRY AW_HEAVY_MSBUILD_M

run_hook() {
  local tool="$1" cmd="$2"; shift 2
  local payload
  payload="$(jq -nc --arg t "$tool" --arg c "$cmd" '{hook_event_name:"PreToolUse",tool_name:$t,tool_input:{command:$c}}')"
  out="$(printf '%s' "$payload" | env "$@" bash "$HOOK" 2>"$WORK/err")"; rc=$?
  ctx="$(printf '%s' "$out" | jq -r '.hookSpecificOutput.additionalContext // empty' 2>/dev/null || true)"
}

# --- Raw commands get advisory nudges and exit 0 ---
run_hook Bash "dotnet build AgenticWorkflow.slnx -warnaserror"
check "raw dotnet build exits 0 (advisory)" "$rc" "0"
has "raw dotnet build suggests heavy --type dotnet-build" "$ctx" "heavy --type dotnet-build"
has "raw dotnet build mentions -m:2 cap" "$ctx" "-m:2"
lacks "hook never outputs permissionDecision" "$out" "permissionDecision"
lacks "hook never outputs updatedInput" "$out" "updatedInput"

run_hook Bash "dotnet test --project tests/Aw.Sindri.Tests"
check "raw dotnet test exits 0" "$rc" "0"
has "raw dotnet test suggests heavy --type dotnet-test" "$ctx" "heavy --type dotnet-test"

run_hook Bash "xcodebuild -scheme App -destination 'platform=iOS Simulator' build"
check "raw xcodebuild exits 0" "$rc" "0"
has "raw xcodebuild suggests heavy --type xcodebuild" "$ctx" "heavy --type xcodebuild"

run_hook Bash "xcrun simctl boot ABCD-1234"
check "raw xcrun simctl exits 0" "$rc" "0"
has "raw xcrun simctl suggests heavy --type ios-sim" "$ctx" "heavy --type ios-sim"

run_hook Bash "npx playwright test"
check "raw playwright exits 0" "$rc" "0"
has "raw playwright suggests heavy --type playwright" "$ctx" "heavy --type playwright"

run_hook Bash "ui-evidence run plan.json"
check "raw ui-evidence exits 0" "$rc" "0"
has "raw ui-evidence suggests heavy --type ui-evidence" "$ctx" "heavy --type ui-evidence"

# --- Wrapped commands stay silent unless explicit -m exceeds cap ---
run_hook Bash "heavy dotnet build -warnaserror"
check "wrapped heavy dotnet build exits 0 and stays silent" "$rc:$out" "0:"

run_hook Bash "heavy --light dotnet test --project tests/Aw.Sindri.Tests"
check "wrapped heavy --light dotnet test stays silent" "$rc:$out" "0:"

run_hook Bash "bash scripts/heavy.sh --type xcodebuild xcodebuild -scheme App build"
check "wrapped scripts/heavy.sh xcodebuild stays silent" "$rc:$out" "0:"

run_hook Bash "heavy dotnet build App.csproj -m:2"
check "wrapped dotnet build with -m:2 (within cap) stays silent" "$rc:$out" "0:"

run_hook Bash "heavy dotnet build App.csproj -m:16"
check "wrapped dotnet build with -m:16 exits 0" "$rc" "0"
has "wrapped dotnet build with -m:16 nudges about exceeding -m:2 cap" "$ctx" "-m:16 exceeds the dotnet-build MSBuild cap (-m:2)"

# Registry override raises allowed -m cap to 4
printf '{"classes":{"dotnet-build":{"msbuild_m":4}}}\n' > "$WORK/reg.json"
run_hook Bash "heavy dotnet build App.csproj -m:4" AW_HEAVY_REGISTRY="$WORK/reg.json"
check "registry msbuild_m=4 allows -m:4 silently" "$rc:$out" "0:"
run_hook Bash "heavy dotnet build App.csproj -m:8" AW_HEAVY_REGISTRY="$WORK/reg.json"
has "registry msbuild_m=4 nudges on -m:8" "$ctx" "-m:8 exceeds the dotnet-build MSBuild cap (-m:4)"

# --- Read-only / non-heavy commands and opt-out guards stay silent ---
for safe in "git status" "ls -la" "dotnet --version" "dotnet --info" "dotnet clean" "xcodebuild -version"; do
  run_hook Bash "$safe"
  check "safe command '$safe' stays silent" "$rc:$out" "0:"
done

run_hook Read "dotnet build App.csproj"
check "non-Bash tool stays silent" "$rc:$out" "0:"

run_hook Bash "dotnet build App.csproj" AW_HEAVY_NUDGE_DISABLE=1
check "AW_HEAVY_NUDGE_DISABLE=1 silences hook" "$rc:$out" "0:"

run_hook Bash "dotnet build App.csproj" AW_HEAVY_LOCK_HELD=1
check "AW_HEAVY_LOCK_HELD=1 silences hook" "$rc:$out" "0:"

run_hook Bash "dotnet build App.csproj" AW_JUDGE_CHILD=1
check "AW_JUDGE_CHILD=1 silences hook" "$rc:$out" "0:"

# Fast path: non-matching command with empty PATH forks nothing and exits 0
out="$(printf '{"tool_name":"Bash","tool_input":{"command":"git status"}}' | PATH="" "$BASH" "$HOOK" 2>&1)"; rc=$?
check "fast path with empty PATH exits 0 silently" "$rc:$out" "0:"

[ "$fail" -eq 0 ] && echo "all heavy-nudge tests passed"
exit "$fail"
