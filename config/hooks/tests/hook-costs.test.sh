#!/usr/bin/env bash
# Hook cost records (issue 4256, docs/hooks/hook-costs.md): config/lib/hook-cost.sh, its call in the Codex and Cursor adapters
# (aw_adapter_run) and the Claude wrapper config/hooks/hook-run.sh.
#   - one record per adapter call, with the hook's rc and its stdout / stderr byte counts;
#   - a planted ghp_ token and the prompt text never reach hook-costs/;
#   - AW_JUDGE_CHILD writes nothing;
#   - the writer works with PATH empty (no exec on the write path);
#   - 8 parallel writers x 200 calls give 1600 parseable lines;
#   - 1 MiB of output passes the wrapper byte for byte and is counted;
#   - the wrapper keeps exit 0 / 1 / 2 / 127 and a safety hook's deny stderr;
#   - a .full marker stops writes, and the cap makes one;
#   - an unwritable folder, a FIFO or a symlink at the file path changes nothing.
#   - with every file write failing (a full TMPDIR) the wrapper still passes stdout, stderr and the exit code;
#   - TERM and INT sent to the wrapper reach the hook, alone and through a real watchdog hook (sindri-tasks.sh);
#   - a 4 MiB piped payload is read in blocks;
#   - an old bare Claude hook line becomes the wrapped one on reinstall, one entry.
#   - a hook its own watchdog ended (failopen cause `timeout`) gets "wd":1 on its record, through the wrapper and an adapter.
#   - the marker's two sides agree under a UTF-8 locale, through a symlinked hook-costs folder and with PATH empty at the rm.
# Runs on a temp HOME and AW_STATE_DIR; never touches the real state dir or a provider config.
# Run: bash config/hooks/tests/hook-costs.test.sh
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOKS="$(cd "$DIR/.." && pwd)"
ROOT="$(cd "$HOOKS/../.." && pwd)"
LIB="$ROOT/config/lib/hook-cost.sh"
fail=0
pass=0
failed=0
skipped=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; pass=$((pass + 1)); else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; failed=$((failed + 1))
  fi
}

WORK="$(mktemp -d)" && [ -n "$WORK" ] || exit 1
trap 'chmod -R u+rwX "$WORK" 2> /dev/null; rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$WORK/state"
unset AW_JUDGE_CHILD AW_HOOK_COST_DISABLE AW_HOOK_COST_MAX_BYTES AW_HOOK_PROVIDER AW_PROVIDER AW_HOOK_CAPTURE_DIR TMUX TMUX_PANE AW_SINDRI_CHILD AW_HOOK_WD_INNER AW_HOOK_WD_TMP AW_SINDRI_TASKS_BUDGET_MS
for v in $(compgen -e | grep '^AW_META_'); do unset "$v"; done
COSTS="$AW_STATE_DIR/hook-costs"

# bounded <secs> <cmd...>: run with a watchdog (a FIFO open must never hang a hook); 142 when it had to be killed.
bounded() {
  local secs="$1" p i=0; shift
  "$@" &
  p=$!
  while kill -0 "$p" 2> /dev/null; do
    if [ "$i" -ge $((secs * 20)) ]; then kill -9 "$p" 2> /dev/null; wait "$p" 2> /dev/null; return 142; fi
    sleep 0.05; i=$((i + 1))
  done
  wait "$p"
}

# An installed-style hooks dir: hooks, adapters/, lib/ (failopen, hook-cost, VERSION).
H="$WORK/hooks"
mkdir -p "$H/adapters" "$H/lib"
cp "$HOOKS"/*.sh "$H/"
cp "$HOOKS/adapters/"*.sh "$H/adapters/"
cp "$ROOT/config/lib/failopen.sh" "$H/lib/failopen.sh"
[ -f "$LIB" ] && cp "$LIB" "$H/lib/hook-cost.sh"
printf 'testver1\n' > "$H/lib/VERSION"

# emit.sh <out-bytes> <err-bytes> <rc>: reads stdin, prints that many o's to stdout and e's to stderr, exits rc.
cat > "$H/emit.sh" <<'EOF'
#!/usr/bin/env bash
cat > /dev/null
o="${1:-0}" e="${2:-0}" r="${3:-0}"
[ "$o" -gt 0 ] && printf "%${o}s" "" | tr ' ' o
[ "$e" -gt 0 ] && printf "%${e}s" "" | tr ' ' e >&2
exit "$r"
EOF
# catf.sh <out-file> <err-file> <rc> <stdin-copy>: prints the files as they are, keeps a copy of its stdin.
cat > "$H/catf.sh" <<'EOF'
#!/usr/bin/env bash
cat > "$4"
cat "$1"
cat "$2" >&2
exit "$3"
EOF
chmod +x "$H"/*.sh "$H/adapters/"*.sh

TOKEN="ghp_$(printf 'Z%.0s' {1..36})"
PROMPT="please summarise the zebra migration plan"
codex_payload() { # codex_payload <sid> <event>
  printf '{"hook_event_name":"%s","session_id":"%s","cwd":"%s","tool_name":"Bash","tool_input":{"command":"echo %s"},"prompt":"%s"}' \
    "$2" "$1" "$WORK" "$TOKEN" "$PROMPT"
}
cursor_payload() { # cursor_payload <conversation id> <event>
  printf '{"hook_event_name":"%s","conversation_id":"%s","generation_id":"g1","workspace_roots":["%s"],"command":"echo %s","prompt":"%s"}' \
    "$2" "$1" "$WORK" "$TOKEN" "$PROMPT"
}
claude_payload() { # claude_payload <sid> <event>
  printf '{"hook_event_name":"%s","session_id":"%s","cwd":"%s","prompt":"%s %s"}' "$2" "$1" "$WORK" "$PROMPT" "$TOKEN"
}
# field <file> <jq path>: the field of the file's only line ("lines=N" when it does not hold exactly one).
field() {
  local n; n="$(wc -l < "$1" 2> /dev/null | tr -d ' ')"
  [ "${n:-0}" = 1 ] || { echo "lines=${n:-0}"; return; }
  jq -r "$2 | tostring" "$1" 2> /dev/null || echo unparsable
}

# --- 1. Codex adapter: one record per call, rc / out / err of the canonical script ---
codex_payload sess-cx1 PreToolUse | bash "$H/adapters/codex.sh" "$H/emit.sh" 5 3 2 > /dev/null 2>&1
F="$COSTS/sess-cx1.jsonl"
check "codex: one record" "$(field "$F" .v)" "1"
check "codex: hook from the script name" "$(field "$F" .hook)" "emit"
check "codex: provider" "$(field "$F" .provider)" "codex"
check "codex: event" "$(field "$F" .event)" "PreToolUse"
check "codex: sid" "$(field "$F" .sid)" "sess-cx1"
check "codex: rc of the hook (before the adapter maps it)" "$(field "$F" .rc)" "2"
check "codex: out bytes" "$(field "$F" .out)" "5"
check "codex: err bytes" "$(field "$F" .err)" "3"
# us needs a clock finer than a second: with no EPOCHREALTIME (bash 3.2, macOS /bin/bash) t0 is unknown and us is null by design.
if [ -n "${EPOCHREALTIME:-}" ]; then us_type=number; else us_type=null; fi
check "codex: us is a whole number (null without EPOCHREALTIME)" "$(field "$F" '.us | type')" "$us_type"
check "codex: ts is a whole number" "$(field "$F" '(.ts | floor) == .ts')" "true"
check "codex: hv from lib/VERSION" "$(field "$F" .hv)" "testver1"
check "codex: file is 0600" "$(stat -c %a "$F" 2> /dev/null || stat -f %Lp "$F" 2> /dev/null)" "600"
check "codex: folder is 0700" "$(stat -c %a "$COSTS" 2> /dev/null || stat -f %Lp "$COSTS" 2> /dev/null)" "700"
codex_payload sess-cx1 PreToolUse | bash "$H/adapters/codex.sh" "$H/emit.sh" 0 0 0 > /dev/null 2>&1
check "codex: a second call, a second line" "$(wc -l < "$F" 2> /dev/null | tr -d ' ')" "2"
# The owner tag, when the host passes it as argv, names the hook.
codex_payload sess-cx2 Stop | bash "$H/adapters/codex.sh" "$H/emit.sh" 0 0 0 '#' aw:emit-stop > /dev/null 2>&1
check "codex: hook from the # aw: tag" "$(field "$COSTS/sess-cx2.jsonl" .hook)" "emit-stop"

# --- 2. Cursor adapter ---
cursor_payload sess-cu1 beforeShellExecution | bash "$H/adapters/cursor.sh" "$H/emit.sh" 4 6 0 > /dev/null 2>&1
F="$COSTS/sess-cu1.jsonl"
check "cursor: one record" "$(field "$F" .provider)" "cursor"
check "cursor: sid from conversation_id" "$(field "$F" .sid)" "sess-cu1"
check "cursor: rc / out / err" "$(field "$F" '[.rc, .out, .err] | map(tostring) | join(",")')" "0,4,6"

# --- 3. Claude wrapper: passthrough and a record ---
claude_payload sess-cl1 UserPromptSubmit > "$WORK/in.json"
out="$(bash "$H/hook-run.sh" aw:emit-tag "$H/emit.sh" 7 4 1 < "$WORK/in.json" 2> "$WORK/err")"; rc=$?
check "wrapper: exit 1 kept" "$rc" "1"
check "wrapper: stdout passed through" "$out" "ooooooo"
check "wrapper: stderr passed through" "$(cat "$WORK/err")" "eeee"
F="$COSTS/sess-cl1.jsonl"
check "wrapper: hook from the id argument" "$(field "$F" .hook)" "emit-tag"
check "wrapper: provider claude" "$(field "$F" .provider)" "claude"
check "wrapper: event" "$(field "$F" .event)" "UserPromptSubmit"
check "wrapper: rc / out / err" "$(field "$F" '[.rc, .out, .err] | map(tostring) | join(",")')" "1,7,4"
check "wrapper: hv" "$(field "$F" .hv)" "testver1"
out="$(bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 0 0 0 < "$WORK/in.json" 2> /dev/null)"; rc=$?
check "wrapper: exit 0 kept" "$rc" "0"
bash "$H/hook-run.sh" aw:missing "$H/no-such-hook.sh" < "$WORK/in.json" > /dev/null 2>&1; rc=$?
check "wrapper: a missing script still exits 127" "$rc" "127"
# A deny: block-destructive through the wrapper gives the same exit and stderr as bare.
printf '{"hook_event_name":"PreToolUse","session_id":"sess-cl2","tool_name":"Bash","tool_input":{"command":"rm -rf /tmp/x"}}' > "$WORK/rm.json"
bash "$H/block-destructive.sh" < "$WORK/rm.json" > "$WORK/bare.o" 2> "$WORK/bare.e"; bare_rc=$?
bash "$H/hook-run.sh" aw:block-destructive "$H/block-destructive.sh" < "$WORK/rm.json" > "$WORK/wrap.o" 2> "$WORK/wrap.e"; wrap_rc=$?
check "wrapper: deny exit 2 kept" "$wrap_rc:$bare_rc" "2:2"
check "wrapper: deny stderr identical" "$(cmp -s "$WORK/bare.e" "$WORK/wrap.e" && echo same)" "same"
check "wrapper: deny stdout identical" "$(cmp -s "$WORK/bare.o" "$WORK/wrap.o" && echo same)" "same"
check "wrapper: deny recorded" "$(field "$COSTS/sess-cl2.jsonl" '[.hook, .rc] | map(tostring) | join(",")')" "block-destructive,2"
# Script arguments pass through.
printf 'a b' > "$WORK/arg.o"; : > "$WORK/arg.e"
out="$(bash "$H/hook-run.sh" aw:catf "$H/catf.sh" "$WORK/arg.o" "$WORK/arg.e" 0 "$WORK/arg.stdin" < "$WORK/in.json")"
check "wrapper: script arguments pass through" "$out" "a b"
check "wrapper: the script reads the payload on stdin" "$(jq -r .session_id "$WORK/arg.stdin" 2> /dev/null)" "sess-cl1"

# --- 4. 1 MiB of output: byte for byte, and counted ---
{
  i=0
  while [ $i -lt 4096 ]; do printf 'line %04d caf\303\251 \t tab  spaces  ' "$i"; i=$((i + 1)); done
} > "$WORK/big.seed"
for i in 1 2 3 4 5 6 7 8 9 10; do cat "$WORK/big.seed"; done > "$WORK/big.rep"
head -c 1048575 "$WORK/big.rep" > "$WORK/big.o"; printf '\n' >> "$WORK/big.o"
head -c 70000 "$WORK/big.o" > "$WORK/big.e"; printf '\n\n' >> "$WORK/big.e"
bash "$H/hook-run.sh" aw:big "$H/catf.sh" "$WORK/big.o" "$WORK/big.e" 0 "$WORK/big.stdin" < "$WORK/in.json" > "$WORK/big.got.o" 2> "$WORK/big.got.e"; rc=$?
check "1 MiB: exit 0" "$rc" "0"
check "1 MiB: stdout byte-identical" "$(cmp -s "$WORK/big.o" "$WORK/big.got.o" && echo same)" "same"
check "1 MiB: stderr byte-identical (trailing newlines kept)" "$(cmp -s "$WORK/big.e" "$WORK/big.got.e" && echo same)" "same"
check "1 MiB: out counted in bytes" "$(jq -r 'select(.hook == "big") | .out' "$F" 2> /dev/null)" "1048576"
check "1 MiB: err counted in bytes" "$(jq -r 'select(.hook == "big") | .err' "$F" 2> /dev/null)" "70002"

# --- 5. Never stored: the token and the prompt ---
claude_payload sess-sec UserPromptSubmit | bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 1 1 0 > /dev/null 2>&1
codex_payload sess-sec UserPromptSubmit | bash "$H/adapters/codex.sh" "$H/emit.sh" 1 1 0 > /dev/null 2>&1
cursor_payload sess-sec beforeSubmitPrompt | bash "$H/adapters/cursor.sh" "$H/emit.sh" 1 1 0 > /dev/null 2>&1
check "secrets: the three calls were recorded" "$(wc -l < "$COSTS/sess-sec.jsonl" 2> /dev/null | tr -d ' ')" "3"
check "secrets: no ghp_ token under hook-costs/" "$(grep -rl 'ghp_' "$COSTS" 2> /dev/null | wc -l | tr -d ' ')" "0"
check "secrets: no prompt text under hook-costs/" "$(grep -rl 'zebra' "$COSTS" 2> /dev/null | wc -l | tr -d ' ')" "0"
check "secrets: no cwd under hook-costs/" "$(grep -rlF "$WORK" "$COSTS" 2> /dev/null | wc -l | tr -d ' ')" "0"

# --- 6. AW_JUDGE_CHILD writes nothing ---
claude_payload sess-jc UserPromptSubmit | AW_JUDGE_CHILD=1 bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 1 1 0 > /dev/null 2>&1
codex_payload sess-jc PreToolUse | AW_JUDGE_CHILD=1 bash "$H/adapters/codex.sh" "$H/emit.sh" 1 1 0 > /dev/null 2>&1
check "judge child: nothing recorded" "$([ -e "$COSTS/sess-jc.jsonl" ] && echo written || echo none)" "none"
claude_payload sess-off UserPromptSubmit | AW_HOOK_COST_DISABLE=1 bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 1 1 0 > /dev/null 2>&1
check "AW_HOOK_COST_DISABLE=1: nothing recorded" "$([ -e "$COSTS/sess-off.jsonl" ] && echo written || echo none)" "none"

# --- 7. No sid -> _nosid.jsonl ---
printf '{"hook_event_name":"Stop","session_id":"../../etc"}' | bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 0 0 0 > /dev/null 2>&1
check "bad sid: goes to _nosid.jsonl with sid null" "$(field "$COSTS/_nosid.jsonl" .sid)" "null"
check "bad sid: no file named after it anywhere" "$(find "$WORK" -name 'etc*' | wc -l | tr -d ' ')" "0"

# --- 8. PATH empty: the write path forks nothing ---
bash -c '. "$1" && PATH="" && aw_hook_cost_record nofork Stop sess-path 0 "${EPOCHREALTIME:-}" 1 2' _ "$LIB" > /dev/null 2>&1
check "PATH empty: the record is written" "$(field "$COSTS/sess-path.jsonl" '[.hook, .rc, .out, .err] | map(tostring) | join(",")')" "nofork,0,1,2"

# --- 9. 8 parallel writers x 200 calls ---
pids=()
for w in 1 2 3 4 5 6 7 8; do
  bash -c '. "$1" || exit 1; i=0; while [ $i -lt 200 ]; do aw_hook_cost_record "writer-$2" PreToolUse sess-par "$i" "${EPOCHREALTIME:-}" "$i" 0; i=$((i + 1)); done' _ "$LIB" "$w" &
  pids+=("$!")
done
for p in "${pids[@]}"; do wait "$p"; done
check "parallel: 1600 lines" "$(wc -l < "$COSTS/sess-par.jsonl" 2> /dev/null | tr -d ' ')" "1600"
check "parallel: 1600 parseable records" "$(jq -c 'select(.v == 1)' "$COSTS/sess-par.jsonl" 2> /dev/null | wc -l | tr -d ' ')" "1600"
check "parallel: 200 per writer" "$(jq -r .hook "$COSTS/sess-par.jsonl" 2> /dev/null | sort | uniq -c | awk '{print $1}' | sort -u | tr '\n' ' ')" "200 "

# --- 10. The size cap: a .full marker stops writes, and the cap makes one ---
: > "$COSTS/sess-full.jsonl.full"
claude_payload sess-full Stop | bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 0 0 0 > /dev/null 2>&1
check ".full: no write past the marker" "$([ -e "$COSTS/sess-full.jsonl" ] && echo written || echo none)" "none"
bash -c '. "$1" || exit 1; i=0; while [ $i -lt 1000 ]; do aw_hook_cost_record cap Stop sess-cap 0 "" 0 0; i=$((i + 1)); done' _ "$LIB" > /dev/null 2>&1
AW_HOOK_COST_MAX_BYTES=200 bash -c '. "$1" || exit 1; i=0; while [ $i -lt 1000 ]; do aw_hook_cost_record cap Stop sess-cap2 0 "" 0 0; i=$((i + 1)); done' _ "$LIB" > /dev/null 2>&1
check "cap: past AW_HOOK_COST_MAX_BYTES the marker appears" "$([ -f "$COSTS/sess-cap2.jsonl.full" ] && echo marked || echo none)" "marked"
n="$(wc -l < "$COSTS/sess-cap2.jsonl" 2> /dev/null | tr -d ' ')"
check "cap: writes stopped well before 1000 calls" "$([ "${n:-1000}" -lt 1000 ] && echo stopped || echo "all $n")" "stopped"
check "cap: unmarked file under the default cap" "$([ -e "$COSTS/sess-cap.jsonl.full" ] && echo marked || echo none)" "none"
# Null us when there is no start time: unknown, never 0.
check "us: null without a start time" "$(head -1 "$COSTS/sess-cap.jsonl" 2> /dev/null | jq -r .us 2> /dev/null)" "null"

# --- 11. Unwritable folder, FIFO, symlink: the hook's result never changes, nothing is written ---
# baseline_vs <label> <sid>: the wrapper's rc / stdout / stderr equal the bare hook's, under a watchdog.
baseline_vs() {
  claude_payload "$2" Stop > "$WORK/p.json"
  bash "$H/emit.sh" 3 2 1 < "$WORK/p.json" > "$WORK/b.o" 2> "$WORK/b.e"; local brc=$?
  bounded 10 bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 3 2 1 < "$WORK/p.json" > "$WORK/w.o" 2> "$WORK/w.e"; local wrc=$?
  check "$1: wrapper rc unchanged (no hang)" "$wrc" "$brc"
  check "$1: wrapper output unchanged" "$(cmp -s "$WORK/b.o" "$WORK/w.o" && cmp -s "$WORK/b.e" "$WORK/w.e" && echo same)" "same"
  codex_payload "$2" Stop > "$WORK/p.json"
  bounded 10 bash "$H/adapters/codex.sh" "$H/emit.sh" 3 2 1 < "$WORK/p.json" > /dev/null 2>&1; local arc=$?
  check "$1: adapter finishes (no hang)" "$([ "$arc" != 142 ] && echo done || echo hung)" "done"
}
mkfifo "$COSTS/sess-fifo.jsonl"
baseline_vs "FIFO" sess-fifo
check "FIFO: still a FIFO, never replaced" "$([ -p "$COSTS/sess-fifo.jsonl" ] && echo fifo || echo other)" "fifo"
: > "$WORK/target"
ln -s "$WORK/target" "$COSTS/sess-link.jsonl"
baseline_vs "symlink" sess-link
check "symlink: the target is untouched" "$(wc -c < "$WORK/target" | tr -d ' ')" "0"
mkdir -p "$WORK/ro-state/hook-costs"; chmod 500 "$WORK/ro-state/hook-costs"
if [ "$(id -u)" != 0 ]; then
  AW_STATE_DIR="$WORK/ro-state" baseline_vs "unwritable folder" sess-ro
  check "unwritable folder: nothing written" "$(ls -A "$WORK/ro-state/hook-costs" | wc -l | tr -d ' ')" "0"
else
  echo "skip - unwritable folder (running as root)"; skipped=$((skipped + 1))
fi
# A state dir that can't be made: the wrapper still passes everything through.
: > "$WORK/not-a-dir"
AW_STATE_DIR="$WORK/not-a-dir" baseline_vs "state dir is a file" sess-nd

# --- 12. Retention: a SessionStart record, or the day's first record, sweeps files older than 14 days ---
: > "$COSTS/old-sess.jsonl"; : > "$COSTS/old-sess.jsonl.full"; : > "$COSTS/new-sess.jsonl"
touch -t 202001010000 "$COSTS/old-sess.jsonl" "$COSTS/old-sess.jsonl.full"
today=$(($(date +%s) / 86400))
rm -f "$COSTS"/.swept.*; : > "$COSTS/.swept.$today"
claude_payload sess-cl1 PreToolUse | bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 0 0 0 > /dev/null 2>&1
check "sweep: a per-tool record never sweeps once the day was swept" "$([ -e "$COSTS/old-sess.jsonl" ] && echo kept || echo gone)" "kept"
claude_payload sess-cl1 SessionStart | bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 0 0 0 > /dev/null 2>&1
check "sweep: SessionStart removes a 14-day-old file and marker" "$([ -e "$COSTS/old-sess.jsonl" ] || [ -e "$COSTS/old-sess.jsonl.full" ] && echo kept || echo gone)" "gone"
check "sweep: a fresh file stays" "$([ -e "$COSTS/new-sess.jsonl" ] && echo kept || echo gone)" "kept"
# A box whose sessions run for weeks: the day's first record of any event sweeps once and stamps the day (issue 4621).
: > "$COSTS/old-sess.jsonl"; touch -t 202001010000 "$COSTS/old-sess.jsonl"
rm -f "$COSTS"/.swept.*; : > "$COSTS/.swept.$((today - 1))"
claude_payload sess-cl1 PreToolUse | bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 0 0 0 > /dev/null 2>&1
check "sweep: the day's first per-tool record removes a 14-day-old file" "$([ -e "$COSTS/old-sess.jsonl" ] && echo kept || echo gone)" "gone"
check "sweep: the day's stamp replaces yesterday's" "$(cd "$COSTS" && ls -A | grep '^\.swept\.' | tr '\n' ' ')" ".swept.$today "
: > "$COSTS/old-sess.jsonl"; touch -t 202001010000 "$COSTS/old-sess.jsonl"
claude_payload sess-cl1 PreToolUse | bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 0 0 0 > /dev/null 2>&1
check "sweep: the day's second per-tool record does not sweep" "$([ -e "$COSTS/old-sess.jsonl" ] && echo kept || echo gone)" "kept"
rm -f "$COSTS/old-sess.jsonl"

# --- 13. AW_HOOK_CALL: <sid>:<pid>:<t0>, exported to the hook only while records are on ---
# envdump.sh <file>: reads stdin, writes the AW_HOOK_CALL it sees ("<unset>" when it has none).
cat > "$H/envdump.sh" <<'EOF'
#!/usr/bin/env bash
cat > /dev/null
printf '%s' "${AW_HOOK_CALL-<unset>}" > "$1"
EOF
chmod +x "$H/envdump.sh"
RE_CALL='^[A-Za-z0-9._-]{1,128}:[1-9][0-9]{0,9}:[0-9]{1,20}(\.[0-9]{1,9})?$'
call_ok() { [[ $1 =~ $RE_CALL ]] && echo match || echo "no match: $1"; }
# rec_call <file>: the call field of the file's last record.
rec_call() { tail -1 "$1" 2> /dev/null | jq -r '.call // "<none>"' 2> /dev/null; }

claude_payload sess-hc1 Stop | bash "$H/hook-run.sh" aw:envdump "$H/envdump.sh" "$WORK/hc.claude" > /dev/null 2>&1
got="$(cat "$WORK/hc.claude" 2> /dev/null)"
check "AW_HOOK_CALL wrapper: the shape the judge accepts" "$(call_ok "$got")" "match"
check "AW_HOOK_CALL wrapper: starts with the session id" "${got%%:*}" "sess-hc1"
check "AW_HOOK_CALL wrapper: the record carries the same call" "$(rec_call "$COSTS/sess-hc1.jsonl")" "$got"
check "AW_HOOK_CALL wrapper: the record's call field joins on sid" "$(tail -1 "$COSTS/sess-hc1.jsonl" 2> /dev/null | jq -r '(.call | split(":")[0]) == .sid')" "true"

printf '{"hook_event_name":"Stop"}' | bash "$H/hook-run.sh" aw:envdump "$H/envdump.sh" "$WORK/hc.nosid" > /dev/null 2>&1
got="$(cat "$WORK/hc.nosid" 2> /dev/null)"
check "AW_HOOK_CALL no session id: _nosid" "${got%%:*}" "_nosid"
check "AW_HOOK_CALL no session id: shape" "$(call_ok "$got")" "match"
printf '{"hook_event_name":"Stop","session_id":"../../etc"}' | bash "$H/hook-run.sh" aw:envdump "$H/envdump.sh" "$WORK/hc.badsid" > /dev/null 2>&1
check "AW_HOOK_CALL bad session id: _nosid" "$(cut -d: -f1 "$WORK/hc.badsid" 2> /dev/null)" "_nosid"

for prov in codex cursor; do
  if [ "$prov" = codex ]; then codex_payload "sess-hc-$prov" Stop; else cursor_payload "sess-hc-$prov" stop; fi \
    | bash "$H/adapters/$prov.sh" "$H/envdump.sh" "$WORK/hc.$prov" > /dev/null 2>&1
  got="$(cat "$WORK/hc.$prov" 2> /dev/null)"
  check "AW_HOOK_CALL $prov adapter: the child sees the shape" "$(call_ok "$got")" "match"
  check "AW_HOOK_CALL $prov adapter: starts with the session id" "${got%%:*}" "sess-hc-$prov"
  check "AW_HOOK_CALL $prov adapter: the record carries the same call" "$(rec_call "$COSTS/sess-hc-$prov.jsonl")" "$got"
done

# Off: records disabled, a judge child, a lib that isn't installed. An AW_HOOK_CALL the caller had is not passed on.
claude_payload sess-hc2 Stop | AW_HOOK_CALL=stale:1:1 AW_HOOK_COST_DISABLE=1 bash "$H/hook-run.sh" aw:envdump "$H/envdump.sh" "$WORK/hc.off1" > /dev/null 2>&1
check "AW_HOOK_CALL wrapper: unset with AW_HOOK_COST_DISABLE=1" "$(cat "$WORK/hc.off1" 2> /dev/null)" "<unset>"
claude_payload sess-hc2 Stop | AW_HOOK_CALL=stale:1:1 AW_JUDGE_CHILD=1 bash "$H/hook-run.sh" aw:envdump "$H/envdump.sh" "$WORK/hc.off2" > /dev/null 2>&1
check "AW_HOOK_CALL wrapper: unset with AW_JUDGE_CHILD set" "$(cat "$WORK/hc.off2" 2> /dev/null)" "<unset>"
codex_payload sess-hc2 Stop | AW_HOOK_CALL=stale:1:1 AW_HOOK_COST_DISABLE=1 bash "$H/adapters/codex.sh" "$H/envdump.sh" "$WORK/hc.off3" > /dev/null 2>&1
check "AW_HOOK_CALL codex adapter: unset with AW_HOOK_COST_DISABLE=1" "$(cat "$WORK/hc.off3" 2> /dev/null)" "<unset>"
cursor_payload sess-hc2 stop | AW_HOOK_CALL=stale:1:1 AW_JUDGE_CHILD=1 bash "$H/adapters/cursor.sh" "$H/envdump.sh" "$WORK/hc.off4" > /dev/null 2>&1
check "AW_HOOK_CALL cursor adapter: unset with AW_JUDGE_CHILD set" "$(cat "$WORK/hc.off4" 2> /dev/null)" "<unset>"
H2="$WORK/hooks-nolib"; mkdir -p "$H2/adapters" "$H2/lib"
cp "$H"/*.sh "$H2/"; cp "$H/adapters/"*.sh "$H2/adapters/"; cp "$H/lib/failopen.sh" "$H2/lib/"
claude_payload sess-hc3 Stop | AW_HOOK_CALL=stale:1:1 bash "$H2/hook-run.sh" aw:envdump "$H2/envdump.sh" "$WORK/hc.nolib" > /dev/null 2>&1
check "AW_HOOK_CALL wrapper: unset when the record lib is missing" "$(cat "$WORK/hc.nolib" 2> /dev/null)" "<unset>"

# The value itself: a comma from EPOCHREALTIME becomes a dot, whole seconds stay whole, a bad sid becomes _nosid.
hc() { bash -c '. "$1" && aw_hook_cost_call "$2" "$3" && printf "%s|%s" "$AW_HOOK_CALL" "$$"' _ "$LIB" "$1" "$2" 2> /dev/null; }
out="$(hc sess-v 1795510634,123456)"
check "aw_hook_cost_call: a comma becomes a dot" "${out%|*}" "sess-v:${out#*|}:1795510634.123456"
out="$(hc sess-v 1795510634)"
check "aw_hook_cost_call: whole seconds stay whole" "${out%|*}" "sess-v:${out#*|}:1795510634"
out="$(hc 'bad sid!' 1795510634.5)"
check "aw_hook_cost_call: a bad sid is _nosid" "${out%|*}" "_nosid:${out#*|}:1795510634.5"
out="$(hc sess-v '')"
check "aw_hook_cost_call: no start time falls back to the clock" "$(call_ok "${out%|*}")" "match"
out="$(hc sess-v 'garbage')"
check "aw_hook_cost_call: an unreadable start time falls back to the clock" "$(call_ok "${out%|*}")" "match"
if LC_ALL=de_DE.UTF-8 bash -c '[[ $EPOCHREALTIME == *,* ]]' 2> /dev/null; then
  claude_payload sess-hc4 Stop | LC_ALL=de_DE.UTF-8 bash "$H/hook-run.sh" aw:envdump "$H/envdump.sh" "$WORK/hc.de" > /dev/null 2>&1
  check "AW_HOOK_CALL under a comma locale: a dot, never a comma" "$(call_ok "$(cat "$WORK/hc.de" 2> /dev/null)")" "match"
else
  echo "skip - no locale here prints EPOCHREALTIME with a comma (the unit row above covers it)"; skipped=$((skipped + 1))
fi

# --- 14. The safety command lines don't change (Claude's hand-built group, Codex's adapter lines) ---
CDI="$WORK/claude-install"; mkdir -p "$CDI"; echo '{}' > "$CDI/settings.json"
env CLAUDE_DIR="$CDI" bash "$ROOT/providers/claude/install-hooks.sh" > /dev/null 2>&1
check "safety: Claude Bash group unchanged" "$(jq -c '[.hooks.PreToolUse[] | select(.matcher=="Bash") | .hooks[].command]' "$CDI/settings.json")" \
  '["~/.claude/hooks/block-destructive.sh","~/.claude/hooks/block-push-main.sh","~/.claude/hooks/block-worktree-add.sh","~/.claude/hooks/detect-secrets.sh","~/.claude/hooks/rtk-rewrite.sh"]'
CXH="$WORK/codex-home"; CXS="$WORK/codex-hooks"; mkdir -p "$CXH"
env CODEX_HOME="$CXH" AW_HOOKS_DIR="$CXS" bash "$ROOT/providers/codex/install-hooks.sh" > /dev/null 2>&1
check "safety: Codex lines are adapter + script only" "$(jq -r '[.hooks.PreToolUse[].hooks[].command | select(test("# aw:(block-destructive|block-push-main|block-worktree-add|detect-secrets)$"))] | join("\n")' "$CXH/hooks.json")" \
  "$(printf "'%s' '%s' # aw:%s\n" "$CXS/adapters/codex.sh" "$CXS/block-destructive.sh" block-destructive "$CXS/adapters/codex.sh" "$CXS/block-push-main.sh" block-push-main "$CXS/adapters/codex.sh" "$CXS/block-worktree-add.sh" block-worktree-add "$CXS/adapters/codex.sh" "$CXS/detect-secrets.sh" detect-secrets)"
check "safety: no command names AW_HOOK_CALL or the wrapper" "$(cat "$CDI/settings.json" "$CXH/hooks.json" | grep -c 'AW_HOOK_CALL\|hook-run')" "0"

# --- 15. A capture that can't be written (a full TMPDIR): the hook's output and exit code still pass (issue 4621) ---
# nofile <out> <err> <cmd...>: run the command where every write to a regular file fails (file size limit 0, SIGXFSZ
# ignored, so a write returns an error as on a full disk); its stdout and stderr leave through pipes. Prints the exit code.
nofile() {
  local o="$1" e="$2"; shift 2
  { { ( trap '' XFSZ; ulimit -f 0; exec "$@" ) 2>&3 3>&- 4>&-; echo "$?" >&4; } | cat > "$o"; } 3>&1 4> "$WORK/nf.rc" | cat > "$e"
  cat "$WORK/nf.rc"
}
# count-stdin.sh: prints how many bytes it read on stdin (a done-gate block is JSON on stdout with exit 0).
cat > "$H/count-stdin.sh" <<'EOF'
#!/usr/bin/env bash
n="$(wc -c)"
printf '{"decision":"block","stdin":%s}' "${n//[^0-9]/}"
EOF
chmod +x "$H/count-stdin.sh"
claude_payload sess-nf Stop > "$WORK/nf.json"
rc="$(nofile "$WORK/nf.o" "$WORK/nf.e" bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 7 4 3 < "$WORK/nf.json")"
check "no file writes: exit code kept" "$rc" "3"
check "no file writes: stdout still passes" "$(cat "$WORK/nf.o")" "ooooooo"
check "no file writes: stderr still passes" "$(cat "$WORK/nf.e")" "eeee"
{ claude_payload sess-nf Stop | head -c 60; head -c 200000 "$WORK/big.o" | tr -d '"\\'; printf '"}'; } > "$WORK/nf.big.json"
want="$(wc -c < "$WORK/nf.big.json" | tr -d ' ')"
rc="$(nofile "$WORK/nf.o" "$WORK/nf.e" bash "$H/hook-run.sh" aw:count "$H/count-stdin.sh" < "$WORK/nf.big.json")"
check "no file writes: a block (JSON on stdout, exit 0) comes out, with a 200 KB payload read whole" "$rc:$(cat "$WORK/nf.o")" "0:{\"decision\":\"block\",\"stdin\":$want}"
check "no file writes: the wrapper prints nothing of its own" "$(wc -c < "$WORK/nf.e" | tr -d ' ')" "0"
# A TMPDIR that is a file, or missing: the same output, and the record still counts the bytes.
: > "$WORK/tmp-is-a-file"
for t in "$WORK/tmp-is-a-file" "$WORK/no-such-tmp"; do
  claude_payload "sess-tmp-${t##*/}" Stop > "$WORK/p.json"
  out="$(TMPDIR="$t" bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 7 4 3 < "$WORK/p.json" 2> "$WORK/err")"; rc=$?
  check "TMPDIR ${t##*/}: rc / stdout / stderr kept" "$rc:$out:$(cat "$WORK/err")" "3:ooooooo:eeee"
  check "TMPDIR ${t##*/}: recorded with byte counts" "$(field "$COSTS/sess-tmp-${t##*/}.jsonl" '[.rc, .out, .err] | map(tostring) | join(",")')" "3,7,4"
done
# The hook's stdin is the payload byte for byte (no newline added).
printf 'a b' > "$WORK/arg.o"; : > "$WORK/arg.e"
bash "$H/hook-run.sh" aw:catf "$H/catf.sh" "$WORK/arg.o" "$WORK/arg.e" 0 "$WORK/exact.stdin" < "$WORK/in.json" > /dev/null 2>&1
check "wrapper: the script's stdin is the payload byte for byte" "$(cmp -s "$WORK/in.json" "$WORK/exact.stdin" && echo same)" "same"

# bash 3.2 (macOS /bin/bash) starts a process substitution with INT ignored, so an INT never reaches a hook's trap there.
bash_old=0; [ "${BASH_VERSINFO[0]}" -ge 4 ] || bash_old=1
# --- 16. TERM and INT reach the wrapped hook (the host's timeout kill), and nothing stays in TMPDIR (issue 4621) ---
# sig.sh <mark> [trap]: waits on a 60 s sleep. With "trap": on TERM it ends the sleep, writes "term" to <mark>, prints
# "bye" and exits 7; on INT the same with "int" and exit 9. Without: no trap, so the signal ends it. Pids in <mark>.pids.
cat > "$H/sig.sh" <<'EOF2'
#!/usr/bin/env bash
cat > /dev/null
sleep 60 > /dev/null 2>&1 &
c=$!
if [ "${2:-}" = trap ]; then
  trap 'kill "$c" 2> /dev/null; printf term > "$1"; printf bye; exit 7' TERM
  trap 'kill "$c" 2> /dev/null; printf int > "$1"; printf bye; exit 9' INT
fi
printf '%s %s\n' "$$" "$c" > "$1.pids"
wait "$c"
EOF2
chmod +x "$H/sig.sh"
mkdir -p "$WORK/tmpd"
# signal_wrapped <name> <signal> [trap]: start the wrapped sig.sh, send <signal> to the wrapper's pid once the hook
# waits, and give the wrapper 20 s to end. Sets sw_rc (142: it had to be killed) and sw_secs; leaves no process behind.
signal_wrapped() {
  local m="$WORK/sig.$1" wp i=0 hp sp
  claude_payload "sess-sig-$1" Stop > "$WORK/p.json"
  # perl resets INT first: a bash background job starts with INT ignored, and then nothing below it could trap INT.
  TMPDIR="$WORK/tmpd" perl -e '$SIG{INT} = "DEFAULT"; exec @ARGV' bash "$H/hook-run.sh" aw:sig "$H/sig.sh" "$m" ${3:+"$3"} < "$WORK/p.json" > "$m.o" 2> "$m.e" &
  wp=$!
  while [ ! -s "$m.pids" ] && [ "$i" -lt 200 ]; do sleep 0.05; i=$((i + 1)); done
  read -r hp sp < "$m.pids"
  local t0=$SECONDS
  kill "-$2" "$wp" 2> /dev/null
  i=0
  while kill -0 "$wp" 2> /dev/null; do
    if [ "$i" -ge 400 ]; then kill -9 "$wp" 2> /dev/null; wait "$wp" 2> /dev/null; sw_rc=142; break; fi
    sleep 0.05; i=$((i + 1))
  done
  if [ "$i" -lt 400 ]; then wait "$wp" 2> /dev/null; sw_rc=$?; fi
  sw_secs=$((SECONDS - t0))
  sleep 0.2
  sw_hook="$(kill -0 "$hp" 2> /dev/null && echo alive || echo gone)"
  kill -9 "$hp" 2> /dev/null
  kill -9 "$sp" 2> /dev/null
}
if command -v perl > /dev/null 2>&1; then
  signal_wrapped term TERM trap
  check "TERM: the hook's own TERM trap ran" "$(cat "$WORK/sig.term" 2> /dev/null)" "term"
  check "TERM: the wrapper exits with what the hook returned" "$sw_rc" "7"
  check "TERM: what the hook printed in its trap passes" "$(cat "$WORK/sig.term.o" 2> /dev/null)" "bye"
  check "TERM: the wrapper ends with the hook, not after its 60 s" "$([ "$sw_secs" -lt 20 ] && echo fast || echo "$sw_secs s")" "fast"
  check "TERM: the call is recorded with the hook's exit code" "$(field "$COSTS/sess-sig-term.jsonl" '[.hook, .rc] | map(tostring) | join(",")')" "sig,7"
  if [ "$bash_old" = 1 ]; then
    echo "skip - INT: the hook's own INT trap (bash 3.2 starts a process substitution with INT ignored; docs/hooks/hook-costs.md Limits)"; skipped=$((skipped + 1))
  else
    signal_wrapped int INT trap
    check "INT: the hook's own INT trap ran, exit code kept" "$(cat "$WORK/sig.int" 2> /dev/null):$sw_rc" "int:9"
  fi
  signal_wrapped plain TERM
  check "TERM, a hook with no trap: it dies of the signal" "$sw_hook" "gone"
  check "TERM, a hook with no trap: exit 143" "$sw_rc" "143"
  check "TMPDIR: the wrapper leaves no file behind" "$(ls -A "$WORK/tmpd" | wc -l | tr -d ' ')" "0"
else
  echo "skip - signals through the wrapper (no perl to start it with INT at its default)"; skipped=$((skipped + 1))
fi

# --- 16a. A second TERM while the first is still being answered changes nothing: the hook's exit code and one record ---
# deny-term.sh <mark>: waits on a 30 s sleep (pid in <mark>.pid); on TERM it exits 2.
cat > "$H/deny-term.sh" <<'EOF2'
#!/usr/bin/env bash
trap 'echo trapped >&2; exit 2' TERM
cat > /dev/null
sleep 30 > /dev/null 2>&1 &
printf '%s\n' "$!" > "$1.pid"
wait
EOF2
chmod +x "$H/deny-term.sh"
for gap in 0.005 0.03; do
  m="$WORK/tt.$gap"
  claude_payload "sess-tt-$gap" Stop > "$WORK/p.json"
  bash "$H/hook-run.sh" aw:denyterm "$H/deny-term.sh" "$m" < "$WORK/p.json" > /dev/null 2>&1 &
  wp=$!; i=0
  while [ ! -s "$m.pid" ] && [ "$i" -lt 200 ]; do sleep 0.05; i=$((i + 1)); done
  sleep 0.1
  kill -TERM "$wp" 2> /dev/null; sleep "$gap"; kill -TERM "$wp" 2> /dev/null
  wait "$wp" 2> /dev/null; rc=$?
  kill "$(cat "$m.pid" 2> /dev/null)" 2> /dev/null
  check "two TERMs ${gap} s apart: the hook's exit 2 is kept" "$rc" "2"
  check "two TERMs ${gap} s apart: one record" "$(jq -r .rc "$COSTS/sess-tt-$gap.jsonl" 2> /dev/null | tr '\n' ',')" "2,"
done

# --- 16b. The hook has exited, a background child still holds its stdout: TERM and INT end the wrapper (issue 4621) ---
# orphan.sh <mark>: starts a 6 s sleep that keeps the hook's stdout open, records its pid in <mark>.pid, exits 0 at once.
cat > "$H/orphan.sh" <<'EOF2'
#!/usr/bin/env bash
cat > /dev/null
sleep 6 &
printf '%s\n' "$!" > "$1.pid"
echo x
exit 0
EOF2
chmod +x "$H/orphan.sh"
# orphan_signal <name> <signal>: sets or_rc (142: the wrapper had to be killed) and or_ms (milliseconds from the signal).
orphan_signal() {
  local m="$WORK/or.$1" wp i=0 sp
  claude_payload "sess-or-$1" Stop > "$WORK/p.json"
  TMPDIR="$WORK/tmpd" perl -e '$SIG{INT} = "DEFAULT"; exec @ARGV' bash "$H/hook-run.sh" aw:orphan "$H/orphan.sh" "$m" < "$WORK/p.json" > "$m.o" 2> "$m.e" &
  wp=$!
  while [ ! -s "$m.pid" ] && [ "$i" -lt 200 ]; do sleep 0.05; i=$((i + 1)); done
  sp="$(cat "$m.pid" 2> /dev/null)"
  sleep 0.5
  local a="${EPOCHREALTIME/[.,]/}"
  kill "-$2" "$wp" 2> /dev/null
  i=0
  while kill -0 "$wp" 2> /dev/null; do
    if [ "$i" -ge 200 ]; then kill -9 "$wp" 2> /dev/null; wait "$wp" 2> /dev/null; or_rc=142; break; fi
    sleep 0.05; i=$((i + 1))
  done
  if [ "$i" -lt 200 ]; then wait "$wp" 2> /dev/null; or_rc=$?; fi
  or_ms=$(( (${EPOCHREALTIME/[.,]/} - a) / 1000 ))
  [ -z "$sp" ] || kill "$sp" 2> /dev/null
}
if command -v perl > /dev/null 2>&1 && [ -n "${EPOCHREALTIME:-}" ]; then
  orphan_signal term TERM
  check "orphan child, TERM: exit 143" "$or_rc" "143"
  check "orphan child, TERM: the wrapper ends well before the child's 6 s" "$([ "$or_ms" -lt 3000 ] && echo fast || echo "$or_ms ms")" "fast"
  check "orphan child, TERM: the call is recorded" "$(field "$COSTS/sess-or-term.jsonl" '[.hook, .rc] | map(tostring) | join(",")')" "orphan,143"
  orphan_signal int INT
  check "orphan child, INT: exit 130" "$or_rc" "130"
  check "orphan child, INT: the wrapper ends well before the child's 6 s" "$([ "$or_ms" -lt 3000 ] && echo fast || echo "$or_ms ms")" "fast"
else
  echo "skip - orphan child signals (no perl or EPOCHREALTIME)"; skipped=$((skipped + 1))
fi

# --- 16b. A closed stdin is an empty payload: the hook runs, and the wrapper adds nothing to stderr (issue 4621) ---
bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 3 0 0 0<&- > "$WORK/cs.o" 2> "$WORK/cs.e"; rc=$?
check "closed stdin: exit code and stdout pass, stderr stays empty" "$rc:$(cat "$WORK/cs.o"):$(wc -c < "$WORK/cs.e" | tr -d ' ')" "0:ooo:0"

# --- 17. A large piped stdin payload is read in blocks, not byte by byte (issue 4621) ---
# The bound is a ratio measured in the same run, so a loaded box can't flake it: the wrapped call on a 4 MiB payload
# takes less than one byte-by-byte bash read of that payload (the old read, which alone made the old wrapper slower
# than this bound; the block read is about 4x under it).
if [ -n "${EPOCHREALTIME:-}" ] && { [ "${BASH_VERSINFO[0]}" -gt 4 ] || { [ "${BASH_VERSINFO[0]}" = 4 ] && [ "${BASH_VERSINFO[1]}" -ge 1 ]; }; }; then
  { claude_payload sess-bigin PostToolUse | head -c 60; i=0; while [ $i -lt 4 ]; do tr -d '"\\' < "$WORK/big.o"; i=$((i + 1)); done; printf '"}'; } > "$WORK/bigin.json"
  # best_us <cmd...>: the fastest of 3 runs with the payload on a pipe, in microseconds.
  best_us() {
    local best="" a b d n=0
    while [ $n -lt 3 ]; do
      a="${EPOCHREALTIME/[.,]/}"; cat "$WORK/bigin.json" | "$@" > /dev/null 2>&1; b="${EPOCHREALTIME/[.,]/}"
      d=$((b - a)); if [ -z "$best" ] || [ "$d" -lt "$best" ]; then best="$d"; fi
      n=$((n + 1))
    done
    echo "$best"
  }
  ref="$(best_us bash -c 'IFS= read -r -d "" x')"
  got="$(best_us bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 0 0 0)"
  check "4 MiB stdin: the wrapped call takes less than a byte-by-byte read of it" "$([ "$got" -lt "$ref" ] && echo fast || echo "slow: $got us against $ref us")" "fast"
  cat "$WORK/bigin.json" | bash "$H/hook-run.sh" aw:catf "$H/catf.sh" "$WORK/arg.o" "$WORK/arg.e" 0 "$WORK/bigin.stdin" > /dev/null 2>&1
  check "4 MiB stdin: the script reads it byte for byte" "$(cmp -s "$WORK/bigin.json" "$WORK/bigin.stdin" && echo same)" "same"
  check "4 MiB stdin: recorded under its session and event" "$(tail -1 "$COSTS/sess-bigin.jsonl" 2> /dev/null | jq -r '[.hook, .event] | join(",")')" "catf,PostToolUse"
else
  echo "skip - large stdin timing (needs EPOCHREALTIME and read -N, bash 5)"; skipped=$((skipped + 1))
fi

# --- 18. A real watchdog hook through the wrapper: sindri-tasks.sh with a git that hangs (issue 4621) ---
# The hook runs itself as a child with a watchdog (HOOK-WATCHDOG, #3778). git writes its pid, then becomes a 30 s sleep.
[ -f "$ROOT/config/lib/kill-tree.sh" ] && cp "$ROOT/config/lib/kill-tree.sh" "$H/lib/kill-tree.sh"
HANG="$WORK/hangbin"; mkdir -p "$HANG"
printf '#!/bin/sh\necho "$$" > "%s/git.pid"\nexec sleep 30\n' "$HANG" > "$HANG/git"; chmod +x "$HANG/git"
# gone <pid file>: "gone" once the pid in the file is no longer running (waits up to 2 s), else "alive"; kills it then.
gone() {
  local p i=0; p="$(cat "$1" 2> /dev/null)"
  [ -n "$p" ] || { echo "no pid"; return; }
  while kill -0 "$p" 2> /dev/null && [ "$i" -lt 40 ]; do sleep 0.05; i=$((i + 1)); done
  if kill -0 "$p" 2> /dev/null; then echo alive; kill -9 "$p" 2> /dev/null; else echo gone; fi
}
# (a) The hook's own budget ends it: the wrapped call is as silent as the bare one and returns at the budget.
printf '{"hook_event_name":"UserPromptSubmit","session_id":"sess-wd1","prompt":"hi"}' > "$WORK/wd.json"
t0=$SECONDS
PATH="$HANG:$PATH" AW_SINDRI_TASKS_BUDGET_MS=600 bash "$H/hook-run.sh" aw:sindri-tasks "$H/sindri-tasks.sh" < "$WORK/wd.json" > "$WORK/wd.o" 2> "$WORK/wd.e"; rc=$?
check "watchdog hook, budget spent: exit 0 through the wrapper" "$rc" "0"
check "watchdog hook, budget spent: silent" "$(cat "$WORK/wd.o" "$WORK/wd.e" | wc -c | tr -d ' ')" "0"
check "watchdog hook, budget spent: back well before git's 30 s" "$([ $((SECONDS - t0)) -lt 15 ] && echo fast || echo slow)" "fast"
check "watchdog hook, budget spent: the hanging git is gone" "$(gone "$HANG/git.pid")" "gone"
check "watchdog hook, budget spent: recorded" "$(field "$COSTS/sess-wd1.jsonl" '[.hook, .event, .rc, .out] | map(tostring) | join(",")')" "sindri-tasks,UserPromptSubmit,0,0"
# The hook exits 0 after its watchdog's kill, so only "wd":1 tells the record from a slow clean call (issue 4630).
check "watchdog hook, budget spent: the record says wd 1" "$(field "$COSTS/sess-wd1.jsonl" '.wd')" "1"
check "watchdog hook, budget spent: the marker is gone" "$(ls -A "$COSTS/wd" 2> /dev/null | wc -l | tr -d ' ')" "0"
# (b) The host's timeout: TERM to the wrapper reaches the hook, whose TERM trap ends its script and the git under it.
: > "$HANG/git.pid"
printf '{"hook_event_name":"UserPromptSubmit","session_id":"sess-wd2","prompt":"hi"}' > "$WORK/wd.json"
PATH="$HANG:$PATH" AW_SINDRI_TASKS_BUDGET_MS=25000 bash "$H/hook-run.sh" aw:sindri-tasks "$H/sindri-tasks.sh" < "$WORK/wd.json" > "$WORK/wd.o" 2> "$WORK/wd.e" &
wp=$!
i=0; while [ ! -s "$HANG/git.pid" ] && [ "$i" -lt 200 ]; do sleep 0.05; i=$((i + 1)); done
t0=$SECONDS
kill -TERM "$wp" 2> /dev/null
i=0; rc=""
while kill -0 "$wp" 2> /dev/null; do
  if [ "$i" -ge 300 ]; then kill -9 "$wp" 2> /dev/null; rc=142; break; fi
  sleep 0.05; i=$((i + 1))
done
wait "$wp" 2> /dev/null; rc="${rc:-$?}"
check "watchdog hook, TERM: the wrapper exits 0 as the hook's TERM trap does" "$rc" "0"
check "watchdog hook, TERM: back at once, not at the 25 s budget" "$([ $((SECONDS - t0)) -lt 15 ] && echo fast || echo slow)" "fast"
check "watchdog hook, TERM: the hanging git is gone" "$(gone "$HANG/git.pid")" "gone"
check "watchdog hook, TERM: silent" "$(cat "$WORK/wd.o" "$WORK/wd.e" | wc -c | tr -d ' ')" "0"
check "watchdog hook, TERM: the host's kill is no watchdog kill, the record has no wd" "$(field "$COSTS/sess-wd2.jsonl" 'has("wd")')" "false"

# (c) INT to the wrapper (a host that interrupts at its timeout): the hook's trap ends it and its mktemp -d dir goes too.
: > "$HANG/git.pid"
mkdir -p "$WORK/wdtmp"
printf '{"hook_event_name":"UserPromptSubmit","session_id":"sess-wd3","prompt":"hi"}' > "$WORK/wd.json"
if [ "$bash_old" = 1 ]; then
  echo "skip - watchdog hook INT (bash 3.2 starts a process substitution with INT ignored)"; skipped=$((skipped + 1))
elif command -v perl > /dev/null 2>&1; then
  TMPDIR="$WORK/wdtmp" PATH="$HANG:$PATH" AW_SINDRI_TASKS_BUDGET_MS=25000 perl -e '$SIG{INT} = "DEFAULT"; exec @ARGV' bash "$H/hook-run.sh" aw:sindri-tasks "$H/sindri-tasks.sh" < "$WORK/wd.json" > "$WORK/wd.o" 2> "$WORK/wd.e" &
  wp=$!
  i=0; while [ ! -s "$HANG/git.pid" ] && [ "$i" -lt 200 ]; do sleep 0.05; i=$((i + 1)); done
  t0=$SECONDS
  kill -INT "$wp" 2> /dev/null
  i=0; rc=""
  while kill -0 "$wp" 2> /dev/null; do
    if [ "$i" -ge 300 ]; then kill -9 "$wp" 2> /dev/null; rc=142; break; fi
    sleep 0.05; i=$((i + 1))
  done
  wait "$wp" 2> /dev/null; rc="${rc:-$?}"
  check "watchdog hook, INT: the wrapper exits 0 as the hook's trap does" "$rc" "0"
  check "watchdog hook, INT: back at once, not at the 25 s budget" "$([ $((SECONDS - t0)) -lt 15 ] && echo fast || echo slow)" "fast"
  check "watchdog hook, INT: the hanging git is gone" "$(gone "$HANG/git.pid")" "gone"
  check "watchdog hook, INT: no temp dir left in TMPDIR" "$(ls -A "$WORK/wdtmp" | wc -l | tr -d ' ')" "0"
  kill -9 "$(cat "$HANG/git.pid" 2> /dev/null)" 2> /dev/null
else
  echo "skip - watchdog hook INT (no perl)"; skipped=$((skipped + 1))
fi

# --- 19. An old bare hook line becomes the wrapped one on reinstall: one entry, where it stood (issue 4621) ---
CDU="$WORK/claude-upgrade"; mkdir -p "$CDU/hooks"
jq -n --arg bare "$CDU/hooks/sindri-tasks.sh # aw:sindri-tasks" '{hooks: {UserPromptSubmit: [
  {hooks: [{type: "command", command: "/opt/other/first.sh"}]},
  {hooks: [{type: "command", command: $bare, timeout: 4}]},
  {hooks: [{type: "command", command: "/opt/other/last.sh"}]}]}}' > "$CDU/settings.json"
env CLAUDE_SETTINGS_FILE="$CDU/settings.json" CLAUDE_HOOKS_DIR="$CDU/hooks" bash "$ROOT/scripts/install-sindri-hooks.sh" > /dev/null 2>&1
check "upgrade: the bare line is now the wrapped one, between the two foreign hooks" "$(jq -r '[.hooks.UserPromptSubmit[].hooks[].command] | join("\n")' "$CDU/settings.json")" \
  "$(printf '%s\n%s\n%s' /opt/other/first.sh "$CDU/hooks/hook-run.sh aw:sindri-tasks $CDU/hooks/sindri-tasks.sh # aw:sindri-tasks" /opt/other/last.sh)"
check "upgrade: one aw:sindri-tasks entry in the whole file" "$(jq '[.. | .command? // empty | select(endswith("# aw:sindri-tasks"))] | length' "$CDU/settings.json")" "1"
env CLAUDE_SETTINGS_FILE="$CDU/settings.json" CLAUDE_HOOKS_DIR="$CDU/hooks" bash "$ROOT/scripts/install-sindri-hooks.sh" > /dev/null 2>&1
check "upgrade: a second install changes nothing" "$(jq '[.. | .command? // empty | select(endswith("# aw:sindri-tasks"))] | length' "$CDU/settings.json")" "1"
# The upgraded line runs: the wrapper it names is installed beside the hook.
printf '{"hook_event_name":"UserPromptSubmit","session_id":"sess-up","prompt":"hi"}' \
  | sh -c "$(jq -r '.hooks.UserPromptSubmit[].hooks[] | select(.command | endswith("# aw:sindri-tasks")) | .command' "$CDU/settings.json")" > /dev/null 2>&1; rc=$?
check "upgrade: the wrapped line runs and records" "$rc:$(field "$COSTS/sess-up.jsonl" .hook)" "0:sindri-tasks"

# --- 20. Watchdog kills: `aw_failopen <hook> timeout` marks the call, the record says "wd":1 (issue 4630) ---
# wdhook.sh <cause>: a hook that logs one fail-open cause the way the watchdog hooks do, then exits 0.
cat > "$H/wdhook.sh" <<'EOF'
#!/usr/bin/env bash
cat > /dev/null
( set +eu; . "$(dirname "${BASH_SOURCE[0]}")/lib/failopen.sh" && aw_failopen wdhook "$1" ) > /dev/null 2>&1 || true
exit 0
EOF
chmod +x "$H/wdhook.sh"
wd_left() { ls -A "$COSTS/wd" 2> /dev/null | wc -l | tr -d ' '; }
claude_payload sess-k1 Stop | bash "$H/hook-run.sh" aw:wdhook "$H/wdhook.sh" timeout > /dev/null 2>&1
check "wd: a timeout cause through the wrapper gives wd 1" "$(field "$COSTS/sess-k1.jsonl" '[.hook, .rc, .wd] | map(tostring) | join(",")')" "wdhook,0,1"
check "wd: v stays 1 and call keeps its shape" "$(field "$COSTS/sess-k1.jsonl" '[.v, (.call | test("^sess-k1:[0-9]+:[0-9.]+$"))] | map(tostring) | join(",")')" "1,true"
check "wd: the marker is removed with the record" "$(wd_left)" "0"
check "wd: the marker folder is 0700" "$(stat -c %a "$COSTS/wd" 2> /dev/null || stat -f %Lp "$COSTS/wd")" "700"
claude_payload sess-k2 Stop | bash "$H/hook-run.sh" aw:wdhook "$H/wdhook.sh" judge-exit-1 > /dev/null 2>&1
check "wd: another fail-open cause leaves no wd field" "$(field "$COSTS/sess-k2.jsonl" 'has("wd")')" "false"
claude_payload sess-k3 Stop | bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 0 0 0 > /dev/null 2>&1
check "wd: a clean call has no wd field" "$(field "$COSTS/sess-k3.jsonl" 'has("wd")')" "false"
codex_payload sess-k4 Stop | bash "$H/adapters/codex.sh" "$H/wdhook.sh" timeout > /dev/null 2>&1
check "wd: the Codex adapter records wd 1 too" "$(field "$COSTS/sess-k4.jsonl" '[.provider, .wd] | map(tostring) | join(",")')" "codex,1"
# No AW_HOOK_CALL (a bare hook, or records off): no marker, and the failopen row is still written.
wd_rows() { grep -c '"hook":"wdhook","cause":"timeout"' "$AW_STATE_DIR/logs/failopen.log" 2> /dev/null; }
before="$(wd_rows)"
claude_payload sess-k5 Stop | env -u AW_HOOK_CALL bash "$H/wdhook.sh" timeout > /dev/null 2>&1
claude_payload sess-k5 Stop | AW_HOOK_COST_DISABLE=1 bash "$H/hook-run.sh" aw:wdhook "$H/wdhook.sh" timeout > /dev/null 2>&1
check "wd: no call id, no marker" "$(wd_left)" "0"
check "wd: the failopen timeout rows are still logged" "$(($(wd_rows) - ${before:-0}))" "2"
# A call id of another shape names no file.
claude_payload sess-k5 Stop | AW_HOOK_CALL='../../x' bash "$H/wdhook.sh" timeout > /dev/null 2>&1
check "wd: a call id of another shape writes nothing" "$(wd_left)$([ -e "$AW_STATE_DIR/x" ] && echo escaped)" "0"
for bad in 'a/b:1:1.5' '..:1:1.5/..' $'sess-k5:1:1.5\n' $'sess\nk5:1:1.5' 'sess-k5:0:1.5' 'sess-k5:1' ' sess-k5:1:1.5'; do
  claude_payload sess-k5 Stop | AW_HOOK_CALL="$bad" bash "$H/wdhook.sh" timeout > /dev/null 2>&1
done
check "wd: a slash, a newline, a zero pid, a missing part or a space writes nothing" "$(wd_left)" "0"
# Records off for the session (its .full marker): no marker, though the call still has its id.
: > "$COSTS/sess-k9.jsonl.full"; : > "$COSTS/_nosid.jsonl.full"
claude_payload sess-k9 Stop | AW_HOOK_CALL='sess-k9:12:1.5' bash "$H/wdhook.sh" timeout > /dev/null 2>&1
claude_payload sess-k9 Stop | AW_HOOK_CALL='_nosid:12:1.5' bash "$H/wdhook.sh" timeout > /dev/null 2>&1
check "wd: a session past its .full marker gets no marker" "$(wd_left)" "0"
rm -f "$COSTS/sess-k9.jsonl.full" "$COSTS/_nosid.jsonl.full" "$COSTS/wd/sess-k9:12:1.5" "$COSTS/wd/_nosid:12:1.5"
# No state folder to name (HOME and AW_STATE_DIR unset or empty): nothing is written, and the hook's result is the same.
out="$(cd "$WORK" && claude_payload sess-k5 Stop | env -u HOME -u AW_STATE_DIR AW_HOOK_CALL='sess-k5:12:1.5' bash "$H/wdhook.sh" timeout 2>&1)"; rc=$?
out2="$(cd "$WORK" && claude_payload sess-k5 Stop | env HOME= AW_STATE_DIR= AW_HOOK_CALL='sess-k5:12:1.5' bash "$H/wdhook.sh" timeout 2>&1)"; rc2=$?
check "wd: HOME and AW_STATE_DIR unset or empty: exit 0, silent, nothing written" "$rc:$rc2:${#out}:${#out2}:$(wd_left):$([ -e /hook-costs ] || [ -e "$WORK/hook-costs" ] && echo stray)" "0:0:0:0:0:"
# An unwritable hook-costs folder: the marker fails, the hook's exit code and output stay.
rmdir "$COSTS/wd"; chmod 500 "$COSTS"
out="$(claude_payload sess-k5 Stop | AW_HOOK_CALL='sess-k5:12:1.5' bash -c 'set -eu; . "$1/lib/failopen.sh"; aw_failopen wdhook timeout; echo done' _ "$H" 2>&1)"; rc=$?
chmod 700 "$COSTS"; mkdir -p "$COSTS/wd"; rm -f "$COSTS/wd/sess-k5:12:1.5"
check "wd: under set -eu with the marker unwritable the caller goes on, silent" "$rc:$out" "0:done"
# A symlink at the marker folder is never followed.
mv "$COSTS/wd" "$WORK/wd-real"; mkdir -p "$WORK/wd-else"; ln -s "$WORK/wd-else" "$COSTS/wd"
claude_payload sess-k6 Stop | bash "$H/hook-run.sh" aw:wdhook "$H/wdhook.sh" timeout > /dev/null 2>&1
check "wd: a symlinked marker folder gets no file and the record no wd" "$(ls -A "$WORK/wd-else" | wc -l | tr -d ' '):$(field "$COSTS/sess-k6.jsonl" 'has("wd")')" "0:false"
rm -f "$COSTS/wd"; mv "$WORK/wd-real" "$COSTS/wd"
# A marker whose record was never written is swept after 14 days, by a session's start or the day's first record.
: > "$COSTS/wd/sess-old:1:1.5"; touch -t 202001010000 "$COSTS/wd/sess-old:1:1.5"
: > "$COSTS/wd/sess-new:1:1.5"
claude_payload sess-k7 Stop | bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 0 0 0 > /dev/null 2>&1
check "wd: a per-tool call sweeps no marker" "$(wd_left)" "2"
claude_payload sess-k8 SessionStart | bash "$H/hook-run.sh" aw:emit "$H/emit.sh" 0 0 0 > /dev/null 2>&1
check "wd: SessionStart sweeps the marker older than 14 days" "$(ls -A "$COSTS/wd" | tr '\n' ' ')" "sess-new:1:1.5 "
rm -f "$COSTS/wd/sess-new:1:1.5"

# --- 21. The marker's two sides agree: the locale, a symlinked hook-costs folder, PATH empty at the rm (issue 4630) ---
# 21a. Both sides check the call id under LC_ALL=C. A UTF-8 locale takes "é" for a letter of [A-Za-z]: the write side
#      then made a marker the read side (always LC_ALL=C) never matched, and it waited for the 14-day sweep.
U8=""
for l in $(locale -a 2> /dev/null | grep -iE '^[a-z]{2}_[A-Z]{2}\.utf-?8$'); do
  if [ "$(LC_ALL="$l" bash -c 'echo ok' 2>&1)" = ok ]; then U8="$l"; break; fi
done
if [ -n "$U8" ]; then
  claude_payload sess-u1 Stop | LC_ALL="$U8" bash "$H/hook-run.sh" aw:wdhook "$H/wdhook.sh" timeout > /dev/null 2>&1
  check "locale: an ASCII session id under a UTF-8 locale gets wd 1" "$(field "$COSTS/sess-u1.jsonl" '[.sid, .wd] | map(tostring) | join(",")')" "sess-u1,1"
  check "locale: its marker is removed" "$(wd_left)" "0"
  rm -f "$COSTS/_nosid.jsonl"
  claude_payload 'sess-é1' Stop | LC_ALL="$U8" bash "$H/hook-run.sh" aw:wdhook "$H/wdhook.sh" timeout > /dev/null 2>&1
  check "locale: a non-ASCII session id is _nosid on both sides, and the record gets wd 1" \
    "$(field "$COSTS/_nosid.jsonl" '[.sid, (.call | split(":")[0]), .wd] | map(tostring) | join(",")')" "null,_nosid,1"
  check "locale: a non-ASCII session id leaves no marker behind" "$(wd_left)" "0"
  claude_payload sess-u2 Stop | LC_ALL="$U8" AW_HOOK_CALL='sess-é2:12:1.5' bash "$H/wdhook.sh" timeout > /dev/null 2>&1
  check "locale: a non-ASCII call id writes no marker under a UTF-8 locale" "$(wd_left)" "0"
  out="$(LC_ALL="$U8" bash -c '. "$1"; aw_hook_cost_call "sess-é3" 1795510634.5; printf "%s|%s|%s" "${AW_HOOK_CALL%%:*}" "${LC_ALL:-unset}" "$2"' _ "$LIB" "$U8" 2>&1)"
  check "locale: aw_hook_cost_call refuses a non-ASCII sid and leaves the caller's LC_ALL as it was" "$out" "_nosid|$U8|$U8"
  out="$(env -u LC_ALL LANG="$U8" bash -c '. "$1"; aw_hook_cost_call "sess-é3" 1795510634.5; printf "%s|%s" "${AW_HOOK_CALL%%:*}" "${LC_ALL-unset}"' _ "$LIB" 2>&1)"
  check "locale: with LC_ALL unset it stays unset" "$out" "_nosid|unset"
  rm -f "$COSTS/wd/"* 2> /dev/null
else
  echo "skip - the marker under a UTF-8 locale (no xx_XX.UTF-8 locale on this box)"; skipped=$((skipped + 1))
fi

# A caller's LC_ALL that names no locale of the box: putting it back must not print bash's setlocale warning again.
out="$(LC_ALL=xx_YY.UTF-8 bash -c '. "$1"; aw_hook_cost_call sess-u4 1795510634.5 2> "$2"; printf "%s|%s" "${AW_HOOK_CALL%%:*}" "$LC_ALL"' _ "$LIB" "$WORK/lc.err" 2> /dev/null)"
check "locale: an LC_ALL the box does not have is put back with no warning" "$out|$(wc -c < "$WORK/lc.err" | tr -d ' ')" "sess-u4|xx_YY.UTF-8|0"

# 21b. A symlinked hook-costs folder: the record writer follows it, so the marker follows it too.
LSTATE="$WORK/state-link"; mkdir -p "$LSTATE" "$WORK/costs-real"; ln -s "$WORK/costs-real" "$LSTATE/hook-costs"
claude_payload sess-l1 Stop | AW_STATE_DIR="$LSTATE" bash "$H/hook-run.sh" aw:wdhook "$H/wdhook.sh" timeout > /dev/null 2>&1
check "symlinked hook-costs: the record is written through the link and says wd 1" "$(field "$WORK/costs-real/sess-l1.jsonl" '[.hook, .wd] | map(tostring) | join(",")')" "wdhook,1"
check "symlinked hook-costs: the marker is removed" "$(ls -A "$WORK/costs-real/wd" 2> /dev/null | wc -l | tr -d ' ')" "0"
check "symlinked hook-costs: the link is still a link" "$([ -L "$LSTATE/hook-costs" ] && echo link || echo other)" "link"
# A link that points nowhere: the writer writes nothing, and the marker side never makes the target.
DSTATE="$WORK/state-dangling"; mkdir -p "$DSTATE"; ln -s "$WORK/costs-none" "$DSTATE/hook-costs"
claude_payload sess-l2 Stop | AW_STATE_DIR="$DSTATE" bash "$H/hook-run.sh" aw:wdhook "$H/wdhook.sh" timeout > /dev/null 2>&1; rc=$?
check "dangling hook-costs link: exit 0 and the target is never made" "$rc:$([ -e "$WORK/costs-none" ] && echo made || echo none)" "0:none"

# 21c. PATH empty when the record is written: the `rm` of the marker can't run. The record still says wd 1; the marker
#      stays for the 14-day sweep and marks no other call (a call id is never used twice).
mkdir -p "$COSTS/wd"; : > "$COSTS/wd/sess-np:12:1.5"
bash -c '. "$1" && PATH="" && aw_hook_cost_record wdhook Stop sess-np 0 "" 0 0 "sess-np:12:1.5"; echo "rc=$?"' _ "$LIB" > "$WORK/np.out" 2>&1
check "PATH empty at the marker rm: the writer returns 0 and prints nothing" "$(cat "$WORK/np.out")" "rc=0"
check "PATH empty at the marker rm: the record says wd 1" "$(field "$COSTS/sess-np.jsonl" '[.hook, .rc, .wd] | map(tostring) | join(",")')" "wdhook,0,1"
bash -c '. "$1" && aw_hook_cost_record wdhook Stop sess-np 0 "" 0 0 "sess-np:13:1.5"' _ "$LIB" > /dev/null 2>&1
check "PATH empty at the marker rm: the marker left behind marks no other call" "$(tail -n 1 "$COSTS/sess-np.jsonl" | jq -r 'has("wd")')" "false"
rm -f "$COSTS/wd/sess-np:12:1.5"

echo "$pass passed, $skipped skipped, $failed failed"
exit "$fail"
