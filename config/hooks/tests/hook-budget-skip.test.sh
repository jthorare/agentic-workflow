#!/usr/bin/env bash
# The opt-in budget skip (issue 4256 PR 4, docs/hooks/hook-costs.md "Budget skip"): aw_hook_cost_skip in
# config/lib/hook-cost.sh, called by the Claude wrapper (config/hooks/hook-run.sh) and by aw_adapter_run (Codex, Cursor).
#   - prompt-sort is not advisory (done-gate reads the sort file it makes the judge write): a skip flag never stops it;
#   - an advisory hook whose over flag for this session starts with "enforce skip" is not run: exit 0, nothing printed,
#     one failopen `budget-skip` row, one cost record with "skip":1;
#   - no flag, a flag with no skip line, another session's flag, a symlink, AW_HOOK_SKIP_DISABLE=1: the hook runs;
#   - a hook on the mandatory list of config/policy/hook-budgets.json runs whatever the flag says, and so does any hook
#     that is not on its advisory list; the lib's list is that advisory list;
#   - the check forks nothing when there is no flag (PATH empty);
#   - records off (AW_HOOK_COST_DISABLE=1, AW_JUDGE_CHILD) means no skip; past a .full marker the skip applies, uncounted.
# Runs on a temp HOME and AW_STATE_DIR. Run: bash config/hooks/tests/hook-budget-skip.test.sh
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOKS="$(cd "$DIR/.." && pwd)"
ROOT="$(cd "$HOOKS/../.." && pwd)"
BUDGETS="$ROOT/config/policy/hook-budgets.json"
fail=0 pass=0 failed=0 skipped=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; pass=$((pass + 1)); else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; failed=$((failed + 1))
  fi
}

WORK="$(mktemp -d)"
trap 'rm -r -f "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$WORK/state"
unset AW_JUDGE_CHILD AW_HOOK_COST_DISABLE AW_HOOK_COST_MAX_BYTES AW_HOOK_PROVIDER AW_PROVIDER AW_HOOK_CAPTURE_DIR AW_LOG_DIR AW_HOOK_SKIP_DISABLE TMUX TMUX_PANE
for v in $(compgen -e | grep '^AW_META_\|^AW_HOOK_BUDGET_'); do unset "$v"; done
COSTS="$AW_STATE_DIR/hook-costs"
OVER="$AW_STATE_DIR/meta/hook-costs/over"
LOG="$AW_STATE_DIR/logs/failopen.log"
mkdir -p "$OVER"

# An installed-style hooks dir: hooks, adapters/, lib/.
H="$WORK/hooks"
mkdir -p "$H/adapters" "$H/lib" "$WORK/bin"
cp "$HOOKS"/*.sh "$H/"
cp "$HOOKS/adapters/"*.sh "$H/adapters/"
cp "$ROOT/config/lib/"*.sh "$H/lib/"
printf 'testver1\n' > "$H/lib/VERSION"
# mark.sh <marker> <rc>: leaves a marker, prints "ran" to stdout and "err" to stderr, exits rc.
cat > "$H/mark.sh" <<'EOS'
#!/usr/bin/env bash
cat > /dev/null
: > "$1"
printf 'ran'
printf 'err' >&2
exit "${2:-0}"
EOS
# A judge that leaves a marker and answers prompt-sort with a scaffold note.
cat > "$WORK/bin/judge" <<EOS
#!/usr/bin/env bash
cat > /dev/null
: > "$WORK/judge.ran"
printf '{"context":"SCAFFOLD"}\n'
EOS
chmod +x "$H"/*.sh "$H/adapters/"*.sh "$WORK/bin/judge"
export PATH="$WORK/bin:$PATH"

payload() { printf '{"hook_event_name":"%s","session_id":"%s","cwd":"%s","prompt":"sort this real prompt please"}' "$2" "$1" "$WORK"; }
flag() { printf '%s' "$3" > "$OVER/$1.$2"; }   # flag <sid> <hook> <text>
SKIP=$'enforce skip\ndurationMs 5000 4000\n'
last() { tail -n 1 "$COSTS/$1.jsonl" 2> /dev/null | jq -r "$2 | tostring" 2> /dev/null; }   # last <sid> <jq path>
rows() { local n; n="$(grep -c "\"hook\":\"$1\",\"cause\":\"budget-skip\",\"provider\":\"$2\"" "$LOG" 2> /dev/null)"; echo "${n:-0}"; }
lines() { local n=0; [ ! -f "$COSTS/$1.jsonl" ] || n="$(wc -l < "$COSTS/$1.jsonl" 2> /dev/null | tr -d ' ')"; echo "${n:-0}"; }
# tasks_run <sid> [VAR=value...]: an advisory hook (id aw:sindri-tasks, script mark.sh) through the Claude wrapper; sets rc,
# out, err and ran (yes/no: the script ran).
tasks_run() {
  local sid="$1"; shift
  rm -f "$WORK/m"
  out="$(payload "$sid" UserPromptSubmit | env "$@" bash "$H/hook-run.sh" aw:sindri-tasks "$H/mark.sh" "$WORK/m" 0 2> "$WORK/err")"; rc=$?
  err="$(cat "$WORK/err")"
  if [ -e "$WORK/m" ]; then ran=yes; else ran=no; fi
}
# sort_run <sid>: the real prompt-sort through the Claude wrapper; sets rc, out and ran (yes/no: the judge was called).
sort_run() {
  rm -f "$WORK/judge.ran"
  out="$(payload "$1" UserPromptSubmit | bash "$H/hook-run.sh" aw:prompt-sort "$H/prompt-sort.sh" 2> /dev/null)"; rc=$?
  if [ -e "$WORK/judge.ran" ]; then ran=yes; else ran=no; fi
}

# --- 1. No flag: the hook runs as before ---
tasks_run sess-a
check "no flag: the hook ran" "$ran rc=$rc out=$out err=$err" "yes rc=0 out=ran err=err"
check "no flag: the record has no skip" "$(last sess-a .skip)" "null"

# --- 2. A flag without the skip line (enforce is notice): still runs ---
flag sess-a sindri-tasks $'durationMs 5000 4000\n'
tasks_run sess-a
check "flag without the skip line: the hook still ran" "$ran rc=$rc out=$out" "yes rc=0 out=ran"
check "flag without the skip line: no failopen row" "$(rows sindri-tasks claude)" "0"

# --- 3. Over flag + enforce skip: exit 0, nothing printed, failopen budget-skip, a record marked skip ---
flag sess-a sindri-tasks "$SKIP"
before="$(lines sess-a)"
tasks_run sess-a
check "skip: exit 0, nothing on stdout or stderr, the hook did not run" "$ran rc=$rc out=[$out] err=[$err]" "no rc=0 out=[] err=[]"
check "skip: one failopen budget-skip row for sindri-tasks" "$(rows sindri-tasks claude)" "1"
check "skip: one more cost record" "$(($(lines sess-a) - before))" "1"
check "skip: the record is marked" "$(last sess-a '[.hook, .skip, .rc, .out, .err, .provider, .event]|join(" ")')" "sindri-tasks 1 0 0 0 claude UserPromptSubmit"
check "skip: the record is a v1 record with a call id" "$(last sess-a '[.v, (.call|type)]|join(" ")')" "1 string"

# --- 4. Per session, per hook ---
tasks_run sess-b
check "another session is not skipped" "$ran out=$out" "yes out=ran"
rm -f "$WORK/m2"; payload sess-a UserPromptSubmit | bash "$H/hook-run.sh" aw:sindri-nudge "$H/mark.sh" "$WORK/m2" 0 > /dev/null 2>&1
check "another hook of the session is not skipped" "$([ -e "$WORK/m2" ] && echo ran)" "ran"

# --- 5. The ways back ---
tasks_run sess-a AW_HOOK_SKIP_DISABLE=1
check "AW_HOOK_SKIP_DISABLE=1: the hook runs" "$ran out=$out" "yes out=ran"
mv "$OVER/sess-a.sindri-tasks" "$WORK/real-flag"; ln -s "$WORK/real-flag" "$OVER/sess-a.sindri-tasks"
tasks_run sess-a
check "a symlink at the flag's path is not read: the hook runs" "$ran" "yes"
rm -f "$OVER/sess-a.sindri-tasks"
tasks_run sess-a
check "flag removed: the hook runs again" "$ran out=$out" "yes out=ran"
flag _nosid sindri-tasks "$SKIP"
rm -f "$WORK/m"
printf '{"hook_event_name":"UserPromptSubmit","prompt":"sort this real prompt please"}' | bash "$H/hook-run.sh" aw:sindri-tasks "$H/mark.sh" "$WORK/m" 0 > /dev/null 2>&1
check "a call with no session id is never skipped" "$([ -e "$WORK/m" ] && echo ran)" "ran"

# --- 5b. prompt-sort is not advisory: `judge prompt-sort` writes the session's sort file, and done-gate reads its
# requirements from it, so a skipped prompt-sort would drop a gate's input. A skip flag changes nothing for it. ---
sort_run sess-p
check "prompt-sort, no flag: ran the judge" "$ran rc=$rc out=$out" "yes rc=0 out=SCAFFOLD"
flag sess-p prompt-sort "$SKIP"
sort_run sess-p
check "prompt-sort with a skip flag still runs the judge" "$ran rc=$rc out=$out skip=$(last sess-p .skip)" "yes rc=0 out=SCAFFOLD skip=null"
check "so far: one budget-skip row in the failopen log" "$(grep -c 'budget-skip' "$LOG" 2> /dev/null)" "1"

# --- 6. A mandatory hook is never skipped, whatever the flag says (the whole list of the checked-in file) ---
MANDATORY="$(jq -r '.mandatory[]' "$BUDGETS")"
ADVISORY="$(jq -r '.advisory // [] | .[]' "$BUDGETS")"
# Every hook script that can deny is on the list. "Can deny" is read from the scripts: an `exit 2` (the hosts' block), a
# permissionDecision deny or a decision block. A script's id is its name, but for the ones in ids_of.
ids_of() {
  case "$1" in
    trait-check) echo "trait-check-edit trait-check-stop" ;;   # one script, installed under two ids
    *) echo "$1" ;;
  esac
}
# Scan the installed source, not the launcher wrappers in the private native test checkout.
source_hooks="${AW_NATIVE_SOURCE_HOOKS:-$HOOKS}"
DENIERS="$(grep -lE '(^|[;&|[:space:]])exit 2([;[:space:]]|$)|permissionDecision\\?":\\?"deny|"decision"[^,}]*"block"' "$source_hooks"/*.sh | sed 's|.*/||; s|\.sh$||' | sort)"
check "the scan finds the hook scripts that can deny" "$(printf '%s\n' $DENIERS | grep -c .)" "13"
missing=""
for s in $DENIERS; do
  for h in $(ids_of "$s"); do
    case " $(printf '%s ' $MANDATORY)" in *" $h "*) ;; *) missing="$missing $h" ;; esac
  done
done
check "every hook script that can deny is on the mandatory list" "$missing" ""
for h in $MANDATORY turn-origin; do
  flag sess-m "$h" "$SKIP"
  rm -f "$WORK/m"
  out="$(payload sess-m PreToolUse | bash "$H/hook-run.sh" "aw:$h" "$H/mark.sh" "$WORK/m" 2 2> /dev/null)"; rc=$?
  check "claude wrapper: $h runs with a skip flag (deny kept)" "$([ -e "$WORK/m" ] && echo ran) rc=$rc out=$out skip=$(last sess-m .skip)" "ran rc=2 out=ran skip=null"
  rm -f "$WORK/m"
  payload sess-m PreToolUse | bash "$H/adapters/codex.sh" "$H/mark.sh" "$WORK/m" 2 '#' "aw:$h" > /dev/null 2>&1
  check "codex adapter: $h runs with a skip flag" "$([ -e "$WORK/m" ] && echo ran) rc=$(last sess-m .rc) skip=$(last sess-m .skip)" "ran rc=2 skip=null"
done
check "no mandatory hook got a failopen budget-skip row" "$(grep -c 'budget-skip' "$LOG" 2> /dev/null)" "1"
# The real safety hook, with a forged flag, still denies.
flag sess-m block-destructive "$SKIP"
printf '{"hook_event_name":"PreToolUse","session_id":"sess-m","tool_name":"Bash","tool_input":{"command":"git reset --hard HEAD~3"}}' \
  | bash "$H/hook-run.sh" aw:block-destructive "$H/block-destructive.sh" > /dev/null 2>&1; rc=$?
check "block-destructive with a skip flag still denies" "$rc" "2"

# --- 7. The lib's list is the checked-in advisory list, and shares nothing with the mandatory list ---
# shellcheck source=../../lib/hook-cost.sh
. "$H/lib/hook-cost.sh"
is_adv() { if declare -F aw_hook_cost_advisory > /dev/null && aw_hook_cost_advisory "$1"; then echo yes; else echo no; fi; }
check "the checked-in advisory list is the three hooks that only print context" "$(printf '%s\n' $ADVISORY | sort | tr '\n' ' ')" "judge-health sindri-nudge sindri-tasks "
check "lib: prompt-sort is not advisory" "$(is_adv prompt-sort)" "no"
for h in $ADVISORY; do check "lib: $h is advisory" "$(is_adv "$h")" "yes"; done
for h in $MANDATORY; do check "lib: $h (mandatory) is not advisory" "$(is_adv "$h")" "no"; done
ALL_IDS="$(grep -rhoE 'aw:[a-z][a-z0-9-]*' "$ROOT/scripts"/install-*.sh "$ROOT/providers"/*/install-hooks.sh "$ROOT/config/hooks/adapters/install-lib.sh" | sed 's/^aw://' | sort -u)"
others=""
for h in $ALL_IDS; do
  case " $(printf '%s ' $ADVISORY)" in *" $h "*) continue ;; esac
  [ "$(is_adv "$h")" = no ] || others="$others $h"
done
check "lib: no other installed hook id is advisory" "$others" ""
check "the advisory and mandatory lists share no hook" "$(comm -12 <(printf '%s\n' $ADVISORY | sort) <(printf '%s\n' $MANDATORY | sort) | wc -l | tr -d ' ')" "0"
check "the checked-in file turns skip on for no hook" "$(jq '[.hooks[] | select(has("enforce"))] | length' "$BUDGETS")" "0"

# --- 8. Codex adapter: an advisory hook with a skip flag is not run, and the adapter prints nothing ---
flag sess-c sindri-tasks "$SKIP"
rm -f "$WORK/m"
got="$(payload sess-c UserPromptSubmit | bash "$H/adapters/codex.sh" "$H/mark.sh" "$WORK/m" 0 '#' aw:sindri-tasks 2>&1)"; rc=$?
check "codex adapter: the skipped hook did not run" "$([ -e "$WORK/m" ] && echo ran || echo skipped) rc=$rc" "skipped rc=0"
check "codex adapter: prints nothing for the skipped hook" "[$got]" "[]"
check "codex adapter: the record is marked" "$(last sess-c '[.hook, .skip, .rc, .provider]|join(" ")')" "sindri-tasks 1 0 codex"
check "codex adapter: one failopen budget-skip row" "$(rows sindri-tasks codex)" "1"

# --- 9. The check forks nothing when there is no flag ---
check "PATH empty, no flag: not skipped, no error" \
  "$(PATH='' "$BASH" -c '. "$1/lib/hook-cost.sh"; aw_hook_cost_skip sindri-tasks Stop sess-none "" ""; echo "rc=$?"' _ "$H" 2>&1)" "rc=1"

# --- 10. Records off or full (issue 4630 item 13) ---
# AW_HOOK_COST_DISABLE=1 turns the whole feature off: no record, so no skip either, or `skip:N` would count too few.
flag sess-d sindri-tasks "$SKIP"
before_rows="$(rows sindri-tasks claude)"
tasks_run sess-d AW_HOOK_COST_DISABLE=1
check "AW_HOOK_COST_DISABLE=1: the flagged hook runs" "$ran rc=$rc out=$out" "yes rc=0 out=ran"
check "AW_HOOK_COST_DISABLE=1: no record and no budget-skip row" "$(lines sess-d) $(($(rows sindri-tasks claude) - before_rows))" "0 0"
rm -f "$WORK/m"
got="$(payload sess-d UserPromptSubmit | AW_HOOK_COST_DISABLE=1 bash "$H/adapters/codex.sh" "$H/mark.sh" "$WORK/m" 0 '#' aw:sindri-tasks 2> /dev/null)"
check "AW_HOOK_COST_DISABLE=1, codex adapter: the flagged hook runs" "$([ -e "$WORK/m" ] && echo ran || echo skipped)" "ran"
tasks_run sess-d AW_JUDGE_CHILD=1
check "AW_JUDGE_CHILD set (records off): the flagged hook runs" "$ran" "yes"
# A session past its .full marker: the skip still applies (the hook is over its budget), and the call is not counted:
# no record, one failopen budget-skip row.
mkdir -p "$COSTS"; : > "$COSTS/sess-d.jsonl.full"
tasks_run sess-d
check ".full marker: the flagged hook is still skipped" "$ran rc=$rc out=[$out] err=[$err]" "no rc=0 out=[] err=[]"
check ".full marker: no record, one budget-skip row" "$(lines sess-d) $(($(rows sindri-tasks claude) - before_rows))" "0 1"

echo "$pass passed, $skipped skipped, $failed failed"
exit "$fail"
