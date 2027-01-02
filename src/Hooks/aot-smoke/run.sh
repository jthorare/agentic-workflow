#!/usr/bin/env bash
# NativeAOT smoke and cold-startup benchmark for aw-hook (src/Hooks/Aw.Hooks.Host):
#   1. Publishes aw-hook with PublishAot for the host RID on a temp copy of sources (so committed lock files stay RID-free).
#   2. Fails on any trim/AOT warning (IL2xxx/IL3xxx).
#   3. Verifies direct symlink invocation (no bash wrapper).
#   4. Benchmarks 20 cold invocations of `aw-hook pre-tool-use --provider claude` and asserts median < 15 ms.
#   5. Verifies golden parity across Claude, Codex, Cursor, and Antigravity (including failopen.log and hook-costs).
#   6. Runs `aw-hook install` for the four agents and then the command it registered.
#   7. Asserts that each of the 33 migrated hooks needs under 25 ms of its own CPU time at p95, and prints the end-to-end wall
#      time beside it (latency.py).
set -euo pipefail
export AW_LOG_LEVEL=none

here="$(cd "$(dirname "$0")" && pwd)"
out="$here/../../../artifacts/aot-hooks-smoke"
mkdir -p "$out"

root="$(cd "$here/../../.." && pwd)"
tree="$out/tree"
[ ! -d "$tree" ] || find "$tree" -delete
mkdir -p "$tree"
git -C "$root" ls-files -z --cached --others --exclude-standard -- \
  global.json nuget.config .editorconfig 'Directory.*' 'BannedSymbols*.txt' CodeMetricsConfig.txt \
  src/Aw.Kernel src/Aw.Kernel.Telemetry src/Redaction src/Aw.Analyzers src/Hooks \
  | (cd "$root" && tar --null -T - -cf -) | tar -xf - -C "$tree"

rid="$(dotnet --info | awk '/^ *RID:/ {print $2; exit}')"
dotnet publish "$tree/src/Hooks/Aw.Hooks.Host/Aw.Hooks.Host.csproj" -c Release -r "$rid" -p:RestoreLockedMode=false \
  -o "$out/bin" </dev/null >"$out/publish.log" 2>&1 || { tail -25 "$out/publish.log" >&2; exit 1; }
if grep -qE 'IL[23][0-9]{3}' "$out/publish.log"; then
  grep -E 'IL[23][0-9]{3}' "$out/publish.log" >&2
  exit 1
fi

work="$(cd "$(mktemp -d "$out/run.XXXXXX")" && pwd -P)"
trap 'find "$work" -delete 2>/dev/null || true' EXIT
export HOME="$work/home" AW_STATE_DIR="$work/state"
mkdir -p "$HOME" "$AW_STATE_DIR"
unset AW_JUDGE_CHILD AW_HOOK_COST_DISABLE AW_SANDBOX

bin="$out/bin/aw-hook"
[ -x "$bin" ] || { echo "aot-hooks-smoke: binary missing at $bin" >&2; exit 1; }
ln -s "$bin" "$work/aw-hook"
[ -L "$work/aw-hook" ] || { echo "aot-hooks-smoke: expected direct symlink" >&2; exit 1; }
hook_bin="$work/aw-hook"

fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

# --- 1. Cold-startup median benchmark over 20 runs (< 15 ms net above /usr/bin/true) ---
payload='{"hook_event_name":"PreToolUse","session_id":"bench-1","tool_name":"Bash","tool_input":{"command":"ls"}}'
# Warm filesystem page cache once before measuring 20 cold process starts
printf '%s' "$payload" | "$hook_bin" pre-tool-use --provider claude >/dev/null
bench_line="$(python3 - "$hook_bin" "$payload" <<'PY'
import statistics, subprocess, sys, time
bin_path, payload = sys.argv[1], sys.argv[2].encode()
base_times = []
for _ in range(20):
    t0 = time.perf_counter()
    subprocess.run(["/usr/bin/true"], stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=True)
    base_times.append((time.perf_counter() - t0) * 1000.0)
times = []
for _ in range(20):
    t0 = time.perf_counter()
    p = subprocess.run([bin_path, "pre-tool-use", "--provider", "claude"], input=payload, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    dt = (time.perf_counter() - t0) * 1000.0
    if p.returncode != 0 or p.stdout != b"":
        sys.stderr.write(f"unexpected rc={p.returncode} out={p.stdout!r}\n")
        sys.exit(1)
    times.append(dt)
raw_med = statistics.median(times)
base_med = statistics.median(base_times)
net_med = max(0.0, raw_med - base_med)
sys.stderr.write(
    f"aot-hooks-smoke: 20 cold runs raw_median={raw_med:.2f} ms "
    f"(min={min(times):.2f} ms, max={max(times):.2f} ms), "
    f"/usr/bin/true={base_med:.2f} ms, net_median={net_med:.2f} ms\n"
)
print(f"{raw_med:.2f} {base_med:.2f} {net_med:.2f}")
PY
)"
read -r median_ms base_ms net_ms <<< "$bench_line"
under="$(python3 -c "import sys; print('yes' if float(sys.argv[1]) < 15.0 else 'no')" "$net_ms")"
check "cold startup net median < 15 ms (net ${net_ms} ms, raw ${median_ms} ms, /usr/bin/true ${base_ms} ms)" "$under" "yes"

# --- 2. Four-provider golden parity ---
# Claude: neutral allow = empty stdout + exit 0; a denied command = exit 2 + stderr
rc=0; cl_allow="$(printf '%s' "$payload" | "$hook_bin" pre-tool-use --provider claude)" || rc=$?
check "claude neutral allow: exit 0 and empty stdout" "$rc:$cl_allow" "0:"
rc=0; cl_deny="$(printf '{"hook_event_name":"PreToolUse","session_id":"s-cl","tool_name":"Bash","tool_input":{"command":"rm -rf /"}}' \
  | "$hook_bin" pre-tool-use --provider claude --only block-destructive 2>"$work/cl.err")" || rc=$?
check "claude deny: exit 2 and empty stdout" "$rc:$cl_deny" "2:"
check "claude deny: stderr mentions BLOCKED" "$(grep -c 'BLOCKED' "$work/cl.err" || true)" "1"

# Codex: exec_command argv normalized + exit 2 on stderr
rc=0; cx_deny="$(printf '{"hook_event_name":"PreToolUse","session_id":"s-cx","tool_name":"exec_command","tool_input":{"cmd":["git","reset","--hard"]}}' \
  | "$hook_bin" pre-tool-use --provider codex --only block-destructive 2>"$work/cx.err")" || rc=$?
check "codex deny: exit 2 and empty stdout" "$rc:$cx_deny" "2:"
check "codex deny: stderr mentions git reset --hard" "$(grep -c 'git reset --hard' "$work/cx.err" || true)" "1"

# Cursor: beforeShellExecution allow & deny JSON
rc=0; cu_allow="$(printf '{"hook_event_name":"beforeShellExecution","conversation_id":"s-cu","command":"ls","workspace_roots":["/tmp"]}' \
  | "$hook_bin" pre-tool-use --provider cursor)" || rc=$?
check "cursor allow: exit 0 and allow JSON" "$rc:$cu_allow" '0:{"permission":"allow"}'
rc=0; cu_deny="$(printf '{"hook_event_name":"beforeShellExecution","conversation_id":"s-cu","command":"rm -rf /","workspace_roots":["/tmp"]}' \
  | "$hook_bin" pre-tool-use --provider cursor --only block-destructive)" || rc=$?
check "cursor deny: exit 0 and permission deny" "$rc:$(printf '%s' "$cu_deny" | jq -r .permission)" "0:deny"

# Antigravity: PreToolUse explicit allow, PreInvocation > 0 short-circuit, deny
rc=0; ag_allow="$(printf '{"conversationId":"s-ag","cwd":"/tmp","hookEventName":"PreToolUse","toolCall":{"id":"1","name":"run_command","args":{"CommandLine":"ls"}}}' \
  | "$hook_bin" pre-tool-use --provider antigravity)" || rc=$?
check "antigravity allow: explicit decision allow" "$rc:$ag_allow" '0:{"decision":"allow"}'
rc=0; ag_skip="$(printf '{"conversationId":"s-ag","cwd":"/tmp","hookEventName":"PreInvocation","invocationNum":2,"lastUserInput":"hi"}' \
  | "$hook_bin" pre-invocation --provider antigravity)" || rc=$?
check "antigravity PreInvocation > 0: short-circuit {}" "$rc:$ag_skip" "0:{}"
rc=0; ag_deny="$(printf '{"conversationId":"s-ag","cwd":"/tmp","hookEventName":"PreToolUse","toolCall":{"id":"1","name":"run_command","args":{"CommandLine":"rm -rf /"}}}' \
  | "$hook_bin" pre-tool-use --provider antigravity --only block-destructive)" || rc=$?
check "antigravity deny: decision deny" "$rc:$(printf '%s' "$ag_deny" | jq -r .decision)" "0:deny"

# Fail-open on malformed JSON writes 0600 allowlisted row and exits 0 safely
rc=0; ag_bad="$(printf 'not json secret-xyz' | "$hook_bin" pre-tool-use --provider antigravity)" || rc=$?
check "malformed JSON fail-open: antigravity allow" "$rc:$ag_bad" '0:{"decision":"allow"}'
check "failopen.log written without raw payload" "$(grep -c 'secret-xyz' "$AW_STATE_DIR/logs/failopen.log" || true)" "0"
check "failopen.log has allowlisted cause" "$(grep -c '"cause":"input-unparsable"' "$AW_STATE_DIR/logs/failopen.log" || true)" "1"
check "hook-costs recorded for bench-1" "$([ -s "$AW_STATE_DIR/hook-costs/bench-1.jsonl" ] && echo yes || echo no)" "yes"

# --- 3. 'aw-hook install' writes every agent's file, and the command it wrote runs ---
rc=0; AW_HOOK_BIN="$hook_bin" "$hook_bin" install --provider claude,codex,cursor,antigravity >"$work/install.out" 2>&1 || rc=$?
check "install: exit 0 for four agents" "$rc" "0"
entry="$(jq -r '.hooks.PreToolUse[].hooks[].command | select(endswith("# aw:native"))' "$HOME/.claude/settings.json")"
rc=0; printf '%s' '{"hook_event_name":"PreToolUse","tool_name":"Bash","tool_input":{"command":"git reset --hard"}}' | bash -c "$entry" >/dev/null 2>&1 || rc=$?
check "install: the registered Claude command denies" "$rc" "2"

# --- 4. The time of every migrated hook ---
rc=0; python3 "$here/latency.py" "$bin" --samples 20 || rc=$?
check "latency: all 33 hooks do their work, each under 25 ms of its own CPU time at p95" "$rc" "0"

[ "$fail" = 0 ] || exit 1
echo "aot-hooks-smoke: native binary passed ($(du -h "$bin" | cut -f1) aw-hook, median ${median_ms} ms)"
