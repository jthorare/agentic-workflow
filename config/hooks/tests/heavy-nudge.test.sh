#!/usr/bin/env bash
# Tests for config/hooks/heavy-nudge.sh and scripts/install-heavy-nudge.sh (#7482):
# advisory PreToolUse Bash nudge for raw dotnet/xcodebuild/ios-sim/playwright/ui-evidence commands
# and excessive/bare MSBuild -m flags. Always exits 0, never answers permissionDecision allow, never rewrites input.
# Run: bash config/hooks/tests/heavy-nudge.test.sh
set -uo pipefail

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$DIR/../../.." && pwd)"
HOOK="$ROOT/config/hooks/heavy-nudge.sh"
INST="$ROOT/scripts/install-heavy-nudge.sh"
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
unset AW_JUDGE_CHILD AW_HEAVY_NUDGE_DISABLE AW_HEAVY_LOCK_HELD AW_HEAVY_REGISTRY AW_HEAVY_MSBUILD_M \
  CLAUDE_SETTINGS_FILE CLAUDE_HOOKS_DIR CODEX_HOOKS_FILE CURSOR_HOOKS_FILE AW_HOOKS_DIR AW_DRY_RUN

run_hook() {
  local tool="$1" cmd="$2"; shift 2
  local payload
  payload="$(jq -nc --arg t "$tool" --arg c "$cmd" '{hook_event_name:"PreToolUse",tool_name:$t,tool_input:{command:$c}}')"
  out="$(printf '%s' "$payload" | env "$@" bash "$HOOK" 2>"$WORK/err")"; rc=$?
  ctx="$(printf '%s' "$out" | jq -r '.hookSpecificOutput.additionalContext // empty' 2>/dev/null || true)"
}

# --- 1. Raw commands get advisory nudges and exit 0 ---
run_hook Bash "dotnet build AgenticWorkflow.slnx -warnaserror"
check "raw dotnet build exits 0 (advisory)" "$rc" "0"
has "raw dotnet build suggests heavy" "$ctx" "heavy --type dotnet-build"
has "raw dotnet build mentions -m:2 cap" "$ctx" "-m:2"
lacks "hook never outputs permissionDecision" "$out" "permissionDecision"
lacks "hook never outputs updatedInput" "$out" "updatedInput"

run_hook Bash "dotnet build src/Evidence/Aw.Evidence.Host/Aw.Evidence.Host.csproj"
has "raw Aw.Evidence dotnet build nudges dotnet-build (not ui-evidence)" "$ctx" "heavy --type dotnet-build"

run_hook Bash "dotnet run --project src/App/App.csproj"
has "raw dotnet run nudges dotnet-build" "$ctx" "heavy --type dotnet-build"

run_hook Bash "dotnet test --project tests/Aw.Sindri.Tests"
check "raw dotnet test exits 0" "$rc" "0"
has "raw dotnet test suggests heavy --type dotnet-test" "$ctx" "heavy --type dotnet-test"

run_hook Bash "dotnet test --filter playwright"
has "raw dotnet test --filter playwright nudges dotnet-test (not playwright)" "$ctx" "heavy --type dotnet-test"

run_hook Bash "xcodebuild -scheme App -destination 'platform=iOS Simulator' build"
check "raw xcodebuild exits 0" "$rc" "0"
has "raw xcodebuild suggests heavy --type xcodebuild" "$ctx" "heavy --type xcodebuild"

run_hook Bash "xcrun simctl boot ABCD-1234"
check "raw xcrun simctl exits 0" "$rc" "0"
has "raw xcrun simctl suggests heavy --type ios-sim" "$ctx" "heavy --type ios-sim"

run_hook Bash "bash scripts/ios-sim.sh boot"
has "raw bash scripts/ios-sim.sh suggests heavy --type ios-sim" "$ctx" "heavy --type ios-sim"

run_hook Bash "npx playwright test"
check "raw playwright exits 0" "$rc" "0"
has "raw playwright suggests heavy --type playwright" "$ctx" "heavy --type playwright"

run_hook Bash "ui-evidence run plan.json"
check "raw ui-evidence exits 0" "$rc" "0"
has "raw ui-evidence suggests heavy --type ui-evidence" "$ctx" "heavy --type ui-evidence"

# Compound command: wrapped first command followed by raw second command
run_hook Bash "heavy dotnet build A.csproj && dotnet build B.csproj"
has "compound command catches raw second dotnet build" "$ctx" "heavy --type dotnet-build"

# --- 2. Wrapped commands stay silent unless explicit -m exceeds cap or is bare -m ---
run_hook Bash "heavy dotnet build -warnaserror"
check "wrapped heavy dotnet build exits 0 and stays silent" "$rc:$out" "0:"

run_hook Bash "heavy --light dotnet test --project tests/Aw.Sindri.Tests"
check "wrapped heavy --light dotnet test stays silent" "$rc:$out" "0:"

run_hook Bash "bash scripts/heavy.sh --type xcodebuild xcodebuild -scheme App build"
check "wrapped scripts/heavy.sh xcodebuild stays silent" "$rc:$out" "0:"

run_hook Bash "heavy dotnet build App.csproj -m:2"
check "wrapped dotnet build with -m:2 (within cap) stays silent" "$rc:$out" "0:"

run_hook Bash "heavy dotnet build App.csproj -- -m:16"
check "wrapped dotnet build with -m:16 after -- stays silent" "$rc:$out" "0:"

run_hook Bash "heavy dotnet build App.csproj -m:16"
check "wrapped dotnet build with -m:16 exits 0" "$rc" "0"
has "wrapped dotnet build with -m:16 nudges about exceeding -m:2 cap" "$ctx" "-m:16 exceeds the dotnet-build MSBuild cap (-m:2)"

run_hook Bash "heavy dotnet build App.csproj -m 16"
has "wrapped dotnet build with space-separated -m 16 nudges" "$ctx" "-m 16 exceeds the dotnet-build MSBuild cap (-m:2)"

run_hook Bash "heavy dotnet build App.csproj --maxcpucount=16"
has "wrapped dotnet build with --maxcpucount=16 nudges" "$ctx" "--maxcpucount=16 exceeds the dotnet-build MSBuild cap (-m:2)"

run_hook Bash "heavy dotnet build App.csproj -m"
has "wrapped dotnet build with bare -m nudges" "$ctx" "bare -m uses unbounded MSBuild parallelism"

# Registry override raises allowed -m cap to 4
printf '{"classes":{"dotnet-build":{"msbuild_m":4}}}\n' > "$WORK/reg.json"
run_hook Bash "heavy dotnet build App.csproj -m:4" AW_HEAVY_REGISTRY="$WORK/reg.json"
check "registry msbuild_m=4 allows -m:4 silently" "$rc:$out" "0:"
run_hook Bash "heavy dotnet build App.csproj -m:8" AW_HEAVY_REGISTRY="$WORK/reg.json"
has "registry msbuild_m=4 nudges on -m:8" "$ctx" "-m:8 exceeds the dotnet-build MSBuild cap (-m:4)"

# --- 3. Negative controls: routine repo commands never false-positive ---
for safe in \
  "git status" \
  "ls -la" \
  "dotnet --version" \
  "dotnet --info" \
  "dotnet clean" \
  "xcodebuild -version" \
  'git commit -m "fix playwright flake"' \
  "git grep -n ios-sim scripts/" \
  "cat scripts/ios-sim.sh" \
  "ls -la skills/ui-evidence" \
  "git log --grep=ui-evidence -n 5" \
  'echo "run dotnet build first"' \
  'echo "a && dotnet build x"'; do
  run_hook Bash "$safe"
  check "negative control '$safe' stays silent" "$rc:$out" "0:"
done

run_hook Read "dotnet build App.csproj"
check "non-Bash tool stays silent" "$rc:$out" "0:"

run_hook Bash "dotnet build App.csproj" AW_HEAVY_NUDGE_DISABLE=1
check "AW_HEAVY_NUDGE_DISABLE=1 silences hook" "$rc:$out" "0:"

run_hook Bash "dotnet build App.csproj" AW_HEAVY_LOCK_HELD=1
check "AW_HEAVY_LOCK_HELD=1 silences hook" "$rc:$out" "0:"

run_hook Bash "dotnet build App.csproj" AW_JUDGE_CHILD=1
check "AW_JUDGE_CHILD=1 silences hook" "$rc:$out" "0:"

# --- 4. 200 KB payload test (.agents/rules/hooks-protocol.md) ---
{ printf 'dotnet build App.csproj\n# '; head -c 210000 /dev/zero | tr '\0' x; } > "$WORK/big.cmd"
jq -nc --rawfile c "$WORK/big.cmd" '{hook_event_name:"PreToolUse",tool_name:"Bash",tool_input:{command:$c}}' > "$WORK/big.payload"
out_big="$(bash "$HOOK" < "$WORK/big.payload" 2>"$WORK/big.err")"; rc_big=$?
ctx_big="$(printf '%s' "$out_big" | jq -r '.hookSpecificOutput.additionalContext // empty' 2>/dev/null || true)"
check "200 KB payload exits 0" "$rc_big" "0"
has "200 KB payload still detects dotnet build" "$ctx_big" "heavy --type dotnet-build"

# --- 5. Fast path: non-matching command with empty PATH forks nothing and exits 0 ---
out="$(printf '{"tool_name":"Bash","tool_input":{"command":"git status"}}' | PATH="" "$BASH" "$HOOK" 2>&1)"; rc=$?
check "fast path with empty PATH exits 0 silently" "$rc:$out" "0:"

# --- 6. Lever installer scripts/install-heavy-nudge.sh across claude, codex, cursor ---
IH="$WORK/inst-home"; mkdir -p "$IH/.claude" "$IH/.codex" "$IH/.cursor" "$WORK/inst-state"
echo '{}' > "$IH/.claude/settings.json"
echo '{}' > "$IH/.codex/hooks.json"
echo '{"version":1}' > "$IH/.cursor/hooks.json"

HOME="$IH" AW_STATE_DIR="$WORK/inst-state" bash "$INST" --provider claude >/dev/null 2>&1
check "installer claude: hook and lib/heavy-config.sh staged" \
  "$([ -x "$IH/.claude/hooks/heavy-nudge.sh" ] && [ -f "$IH/.claude/hooks/lib/heavy-config.sh" ] && echo ok || echo missing)" "ok"
check "installer claude: registered aw:heavy-nudge on PreToolUse Bash" \
  "$(jq -r '[.hooks.PreToolUse[] | select(.matcher=="Bash") | .hooks[].command | select(endswith("# aw:heavy-nudge"))] | length' "$IH/.claude/settings.json")" "1"
# Installed copy reads heavy-registry.json via staged lib/heavy-config.sh
printf '{"classes":{"dotnet-build":{"msbuild_m":4}}}\n' > "$WORK/inst-state/heavy-registry.json"
inst_out="$(printf '{"tool_name":"Bash","tool_input":{"command":"heavy dotnet build X.csproj -m:4"}}' | AW_STATE_DIR="$WORK/inst-state" bash "$IH/.claude/hooks/heavy-nudge.sh")"
check "installed claude hook reads staged heavy-config.sh (allows -m:4)" "$inst_out" ""
HOME="$IH" AW_STATE_DIR="$WORK/inst-state" bash "$INST" --provider claude --uninstall >/dev/null 2>&1
check "installer claude: uninstall removes aw:heavy-nudge" \
  "$(jq -r '[.. | .command? // empty | select(endswith("# aw:heavy-nudge"))] | length' "$IH/.claude/settings.json")" "0"

HOME="$IH" AW_STATE_DIR="$WORK/inst-state" bash "$INST" --provider codex >/dev/null 2>&1
check "installer codex: registered aw:heavy-nudge and staged lib/heavy-config.sh" \
  "$([ -f "$WORK/inst-state/hooks/lib/heavy-config.sh" ] && jq -r '[.. | .command? // empty | select(endswith("# aw:heavy-nudge"))] | length' "$IH/.codex/hooks.json")" "1"
HOME="$IH" AW_STATE_DIR="$WORK/inst-state" bash "$INST" --provider codex --uninstall >/dev/null 2>&1
check "installer codex: uninstall removes aw:heavy-nudge" \
  "$(jq -r '[.. | .command? // empty | select(endswith("# aw:heavy-nudge"))] | length' "$IH/.codex/hooks.json")" "0"

HOME="$IH" AW_STATE_DIR="$WORK/inst-state" bash "$INST" --provider cursor >/dev/null 2>&1
check "installer cursor: registered aw:heavy-nudge on preToolUse Shell" \
  "$(jq -r '[.hooks.preToolUse[] | select(.matcher=="Shell" and (.command | endswith("# aw:heavy-nudge")))] | length' "$IH/.cursor/hooks.json")" "1"
HOME="$IH" AW_STATE_DIR="$WORK/inst-state" bash "$INST" --provider cursor --uninstall >/dev/null 2>&1
check "installer cursor: uninstall removes aw:heavy-nudge" \
  "$(jq -r '[.. | .command? // empty | select(endswith("# aw:heavy-nudge"))] | length' "$IH/.cursor/hooks.json")" "0"

[ "$fail" -eq 0 ] && echo "all heavy-nudge tests passed"
exit "$fail"
