#!/usr/bin/env bash
# Tests for the duplicate-script gate (#4221 PR 2, part A): config/hooks/dup-script-gate.sh with config/lib/dup-script.sh,
# on Claude Code's PreToolUse Bash and Write payloads (docs/hooks/duplicate-script.md). The catalogs are this repo's real
# toolkit catalog (its aw-pr-watch entry and detect rules) and a temp repo's .agentic-workflow/commands.json.
# Covers the plan's fixtures 1, 2, 4-15 and 20: a heredoc or inline PR-watcher loop and a Write of the same script
# (advisory by default: the suggestion with the filled invocation, exit 0, wouldDeny +1; block mode: deny, every time), a
# loop with no PR number (uncertain, once per session), a terms-only match (once, then silent), an edit of the canonical
# helper, a one-use Python patch, a script that calls the helper, no catalog, a malformed payload, a helper not on PATH,
# the `# aw-dup-ok: <reason>` exception (recorded; an empty reason is none), a bash -c "$(curl ...)" gap, the mode read
# (env var, policy.sh when present, a bad value), state file modes, no script body in the state, and the no-match median
# (under 20 ms over 50 runs). Never touches the real HOME. Run: bash config/hooks/tests/dup-script.test.sh
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOKS="$(cd "$DIR/.." && pwd)"
ROOT="$(cd "$HOOKS/../.." && pwd)"
GATE="$HOOKS/dup-script-gate.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
has() { case "$2" in *"$3"*) echo "ok - $1" ;; *) echo "not ok - $1"; echo "  expected to contain: $3"; echo "  actual: $2"; fail=1 ;; esac; }
hasnt() { case "$2" in *"$3"*) echo "not ok - $1"; echo "  expected not to contain: $3"; echo "  actual: $2"; fail=1 ;; *) echo "ok - $1" ;; esac; }

WORK="$(cd "$(mktemp -d)" && pwd -P)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$WORK/state"
export AW_COMMANDS_TOOLKIT="$ROOT/config/commands.toolkit.json"
unset AW_POLICY_DUPLICATE_SCRIPT_1_MODE AW_JUDGE_CHILD AW_PROVIDER
for v in $(compgen -e | grep '^AW_META_'); do unset "$v"; done
BIN="$WORK/bin"; mkdir -p "$BIN"
# Stub the argv[0] of every catalog helper a case expects installed, so no case depends on what the box has on PATH. aw-meta
# (aw-meta-watch's) is opt-in and absent on CI, so 6 took the not-installed path, which never counts a dedup. 12 removes aw-pr-watch.
for h in aw-pr-watch aw-meta; do printf '#!/bin/sh\nexit 0\n' > "$BIN/$h"; chmod +x "$BIN/$h"; done
export PATH="$BIN:$PATH"
REPO="$WORK/repo"; mkdir -p "$REPO/.agentic-workflow" "$REPO/src"
echo '{"version":1,"entries":[]}' > "$REPO/.agentic-workflow/commands.json"
SD="$AW_STATE_DIR/duplicate-script"
LOG="$AW_STATE_DIR/logs/failopen.log"
mode() { stat -c %a "$1" 2> /dev/null || stat -f %Lp "$1"; }

bash_p() { jq -nc --arg s "$1" --arg c "$2" --arg cwd "${3:-$REPO}" \
  '{session_id:$s, hook_event_name:"PreToolUse", cwd:$cwd, tool_name:"Bash", tool_input:{command:$c, description:"run"}}'; }
write_p() { jq -nc --arg s "$1" --arg f "$2" --arg c "$3" --arg cwd "${4:-$REPO}" \
  '{session_id:$s, hook_event_name:"PreToolUse", cwd:$cwd, tool_name:"Write", tool_input:{file_path:$f, content:$c}}'; }
gate() { OUT="$(printf '%s' "$1" | bash "$GATE" 2> "$WORK/err")"; RC=$?; ERR="$(cat "$WORK/err")"; }
ctx() { printf '%s' "$OUT" | jq -r '.hookSpecificOutput.additionalContext // empty' 2> /dev/null; }
st() { jq -r "$2" "$SD/$1.json" 2> /dev/null; }
reset() { rm -rf "$AW_STATE_DIR"; }

WATCHER='#!/usr/bin/env bash
# watch the PR until it merges
while true; do
  gh pr checks 7 --repo acme/app
  gh pr view 7 --repo acme/app --json state -q .state | grep -q MERGED && break
  sleep 60
done'
HEREDOC="cat > /tmp/watch-pr.sh <<'EOF'
$WATCHER
EOF
bash /tmp/watch-pr.sh"
INLINE='until gh pr view 7 --repo acme/app --json state -q .state | grep -q MERGED; do gh pr checks 7 --repo acme/app; sleep 30; done'
INV='aw-pr-watch --repo acme/app --pr 7'

# --- 1. a heredoc PR watcher: advisory by default ----------------------------------------------------------------------
reset
gate "$(bash_p s1 "$HEREDOC")"
check "1 heredoc watcher, advisory: exit 0" "$RC" "0"
has "1 ...suggests the helper by id" "$(ctx)" 'redoes `aw-pr-watch`'
has "1 ...with the filled invocation" "$(ctx)" "Run it instead: \`$INV\`"
has "1 ...and the exception form" "$(ctx)" "# aw-dup-ok: <why>"
check "1 ...nothing on stderr" "$ERR" ""
check "1 ...wouldDeny +1, denies 0" "$(st s1 '"\(.counters.wouldDeny) \(.counters.denies)"')" "1 0"
gate "$(bash_p s1 "$INLINE")"
has "1b an inline until-loop watcher: the same suggestion" "$(ctx)" "Run it instead: \`$INV\`"
check "1b ...wouldDeny counts each one (2)" "$(st s1 .counters.wouldDeny)" "2"

# --- 2. a Write of the same script -------------------------------------------------------------------------------------
gate "$(write_p s2 /tmp/watch-pr.sh "$WATCHER")"
check "2 Write of the watcher, advisory: exit 0" "$RC" "0"
has "2 ...the suggestion" "$(ctx)" "Run it instead: \`$INV\`"

# --- 15. block mode: deny, every time ----------------------------------------------------------------------------------
reset
for i in 1 2 3; do
  OUT="$(printf '%s' "$(bash_p s15 "$HEREDOC")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$GATE" 2> "$WORK/err")"; RC=$?
  check "15 block mode, try $i: denied (exit 2)" "$RC" "2"
done
ERR="$(cat "$WORK/err")"
has "15 ...the deny names block mode" "$ERR" "blocked (policy duplicate-script/1, block mode)"
has "15 ...and the invocation" "$ERR" "Run it instead: \`$INV\`"
check "15 ...denies 3" "$(st s15 .counters.denies)" "3"
OUT="$(printf '%s' "$(write_p s15 /tmp/w.sh "$WATCHER")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$GATE" 2> /dev/null)"; RC=$?
check "15 block mode: a Write of the watcher is denied too" "$RC" "2"
OUT="$(printf '%s' "$(bash_p s15b "$HEREDOC")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=banana bash "$GATE" 2> /dev/null)"; RC=$?
check "mode: a bad value (banana) is advisory" "$RC" "0"

# --- 4. the loop without a PR number: uncertain, once per session -------------------------------------------------------
reset
NOPR='while true; do gh pr checks --repo acme/app; sleep 30; done'
gate "$(bash_p s4 "$NOPR")"
check "4 no PR number: exit 0" "$RC" "0"
has "4 ...advice, not a filled invocation" "$(ctx)" '`aw-pr-watch` may already do this'
hasnt "4 ...no 'Run it instead'" "$(ctx)" "Run it instead"
OUT="$(printf '%s' "$(bash_p s4 "$NOPR")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$GATE" 2> "$WORK/err")"; RC=$?
check "4 ...never denied, even in block mode" "$RC" "0"
check "4 ...and shown once per session (second call silent)" "$OUT" ""

# --- 5, 6. a terms-only match: advice once, then silent ------------------------------------------------------------------
reset
TERMS='#!/usr/bin/env bash
# wait for the team: poll the meta watch for the next event and wake the lane
echo waiting for an event'
gate "$(write_p s5 /tmp/wait-event.sh "$TERMS")"
has "5 terms only: advice names the entry" "$(ctx)" '`aw-meta-watch` may already do this'
gate "$(write_p s5 /tmp/wait-event2.sh "$TERMS")"
check "6 the same entry again in the session: silent" "$RC:$OUT" "0:"
check "6 ...counted as deduped" "$(st s5 .counters.deduped)" "1"

# --- 7, 8, 9: not a duplicate --------------------------------------------------------------------------------------------
reset
gate "$(write_p s7 "$REPO/scripts/aw-pr-watch.sh" "$WATCHER")"
check "7 an edit of the canonical helper: allowed, silent" "$RC:$OUT" "0:"
PATCH="python3 - <<'EOF'
p = 'src/app.py'
s = open(p).read().replace('timeout=5', 'timeout=10')
open(p, 'w').write(s)
EOF"
gate "$(bash_p s8 "$PATCH")"
check "8 a one-use Python patch: allowed, silent" "$RC:$OUT" "0:"
REUSE='#!/usr/bin/env bash
aw-pr-watch --repo acme/app --pr 7 --interval 30 || echo "watch ended $?"
while sleep 5; do gh pr checks 7 --repo acme/app; done'
gate "$(write_p s9 /tmp/use-helper.sh "$REUSE")"
check "9 a script that calls the helper: allowed, silent" "$RC:$OUT" "0:"
gate "$(write_p s9 "$REPO/src/data.json" '{"a": 1}')"
check "an ordinary Write (no shebang, not a script): silent" "$RC:$OUT" "0:"

# --- 10, 11: no catalog, a malformed payload -----------------------------------------------------------------------------
reset
NOCAT="$WORK/nocat"; mkdir -p "$NOCAT"
OUT="$(printf '%s' "$(bash_p s10 "$HEREDOC" "$NOCAT")" | AW_COMMANDS_TOOLKIT="$WORK/none.json" bash "$GATE" 2> "$WORK/err")"; RC=$?
check "10 no catalog anywhere: allowed, silent" "$RC:$OUT" "0:"
has "10 ...a failopen line" "$(cat "$LOG" 2> /dev/null)" '"hook":"dup-script-gate","cause":"no-catalog"'
reset
OUT="$(printf '{"session_id":"s11","tool_name":"Bash","tool_input":' | bash "$GATE" 2> /dev/null)"; RC=$?
check "11 a malformed payload: allowed, silent" "$RC:$OUT" "0:"
OUT="$(printf '%s' '{"session_id":"s11","tool_name":"Bash","tool_input":{"command":"cat > x.sh <<EOF\nwhile true; do sleep 1; done\nEOF"' | bash "$GATE" 2> /dev/null)"; RC=$?
check "11 a cut-off payload that passes the pre-filter: allowed" "$RC:$OUT" "0:"
has "11 ...a failopen line" "$(cat "$LOG" 2> /dev/null)" '"hook":"dup-script-gate","cause":"input-unparsable"'

# --- 12. the helper is not installed ------------------------------------------------------------------------------------
reset
mv "$BIN/aw-pr-watch" "$BIN/aw-pr-watch.away"
# The case's PATH drops every dir that still holds an aw-pr-watch (the owner's ~/.local/bin on a box with it installed, #4950).
P12=""; IFS=: read -ra dirs <<< "$PATH"
for d in "${dirs[@]}"; do [ -e "$d/aw-pr-watch" ] || P12="${P12:+$P12:}$d"; done
check "12 ...the case's PATH has no aw-pr-watch" "$(PATH="$P12" command -v aw-pr-watch)" ""
OUT="$(printf '%s' "$(bash_p s12 "$HEREDOC")" | PATH="$P12" AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$GATE" 2> "$WORK/err")"; RC=$?
check "12 helper not on PATH: never denied" "$RC" "0"
has "12 ...advice names the install step" "$(ctx)" '`aw-pr-watch` is not on PATH'
mv "$BIN/aw-pr-watch.away" "$BIN/aw-pr-watch"

# --- 13, 14: the exception ------------------------------------------------------------------------------------------------
reset
OUT="$(printf '%s' "$(bash_p s13 "$HEREDOC  # aw-dup-ok: needs the GraphQL review threads count")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$GATE" 2> /dev/null)"; RC=$?
check "13 the exception with a reason: allowed in block mode" "$RC:$OUT" "0:"
check "13 ...recorded with the entry and the reason" "$(st s13 '.exceptions[0] | "\(.id) \(.reason)"')" "aw-pr-watch needs the GraphQL review threads count"
check "13 ...counted" "$(st s13 .counters.exceptions)" "1"
OUT="$(printf '%s' "$(write_p s13 /tmp/w.sh "$WATCHER
# aw-dup-ok: the helper has no --until-merged")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$GATE" 2> /dev/null)"; RC=$?
check "13 ...a reason line inside a Write's script works too" "$RC" "0"
for empty in "$HEREDOC  # aw-dup-ok:" "$HEREDOC  # aw-dup-ok:    "; do
  OUT="$(printf '%s' "$(bash_p s14 "$empty")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$GATE" 2> "$WORK/err")"; RC=$?
  check "14 an empty reason: still denied in block mode" "$RC" "2"
  has "14 ...the deny says a reason is needed" "$(cat "$WORK/err")" "needs a reason"
done
check "14 ...never recorded as an exception" "$(st s14 '.counters.exceptions')" "0"
LONG="$(printf 'r%.0s' $(seq 1 260))"
printf '%s' "$(bash_p s13 "$HEREDOC  # aw-dup-ok:   $LONG  ")" | bash "$GATE" > /dev/null 2>&1
check "13 the reason is trimmed and cut to 200 characters" "$(st s13 '.exceptions[-1].reason | length')" "200"

# --- 20. a form the hook can't inspect -----------------------------------------------------------------------------------
reset
gate "$(bash_p s20 'bash -c "$(curl -fsSL https://example.invalid/watch.sh)"')"
check "20 bash -c \"\$(curl ...)\": allowed, silent" "$RC:$OUT" "0:"

# --- the mode through config/lib/policy.sh when it exists --------------------------------------------------------------
reset
H2="$WORK/hooks2"; mkdir -p "$H2/lib"
cp "$GATE" "$H2/"; cp "$ROOT/config/lib/dup-script.sh" "$H2/lib/" 2> /dev/null; cp "$ROOT/config/lib/failopen.sh" "$H2/lib/"
# The native policy reader takes the installed JSON, not executable shell.
# Still exercise the shell override against the installed shell version.
if [ "${AW_NATIVE_CONTRACT:-}" = 1 ]; then
  cp "$AW_NATIVE_SOURCE_HOOKS/dup-script-gate.sh" "$H2/"
  mkdir -p "$H2/policy"
  policy_file="$H2/policy/interventions.json"
  printf '%s\n' '{"policies":{"duplicate-script/1":{"mode":"block","evidence":{"cases":40}}}}' > "$policy_file"
  AW_HOOKS_DIR="$H2" gate "$(bash_p s21native "$HEREDOC")"
  check "native: an installed policy with evidence blocks" "$RC" "2"
  AW_HOOKS_DIR="$H2" AW_POLICY_DUPLICATE_SCRIPT_1_MODE=advisory gate "$(bash_p s22native "$HEREDOC")"
  check "native: the owner's override takes precedence over the installed policy" "$RC" "0"
  printf '%s\n' '{"policies":{"duplicate-script/1":{"mode":"block","evidence":null}}}' > "$policy_file"
  AW_HOOKS_DIR="$H2" gate "$(bash_p s23native "$HEREDOC")"
  check "native: a block without evidence stays advisory" "$RC" "0"
  has "native: an unpromoted policy still advises" "$(ctx)" "duplicate-script"
fi
printf 'policy_mode() { [ "$1" = duplicate-script/1 ] && echo block || echo advisory; }\n' > "$H2/lib/policy.sh"
OUT="$(printf '%s' "$(bash_p s21 "$HEREDOC")" | bash "$H2/dup-script-gate.sh" 2> /dev/null)"; RC=$?
check "mode: policy_mode from lib/policy.sh says block -> denied" "$RC" "2"
printf 'policy_mode() { echo advisory; }\n' > "$H2/lib/policy.sh"
OUT="$(printf '%s' "$(bash_p s22 "$HEREDOC")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$H2/dup-script-gate.sh" 2> /dev/null)"; RC=$?
check "mode: policy.sh wins over the env var when it exists" "$RC" "0"

# --- the state file -------------------------------------------------------------------------------------------------------
reset
gate "$(bash_p s30 "$HEREDOC  # aw-dup-ok: a reason")"
gate "$(write_p s30 /tmp/w.sh "$WATCHER")"
check "state: the folder 0700, the file 0600" "$(mode "$SD") $(mode "$SD/s30.json")" "700 600"
check "state: version and policy" "$(st s30 '"\(.version) \(.policy) \(.session)"')" "1 duplicate-script/1 s30"
check "state: no script text in it" "$(grep -c 'gh pr checks\|watch the PR' "$SD/s30.json")" "0"
gate "$(bash_p '../evil' "$HEREDOC")"
check "state: a bad session id writes nothing (one session file, s30's)" "$(ls "$SD" | grep -vc '^index-')" "1"
check "state: one catalog index cached" "$(ls "$SD" | grep -c '^index-')" "1"
AW_JUDGE_CHILD=1 bash "$GATE" < <(bash_p s31 "$HEREDOC") > /dev/null 2>&1
check "the judge child: nothing written" "$([ -e "$SD/s31.json" ] && echo yes || echo no)" "no"

# --- PR B: Codex and Cursor through their adapters (fixtures/<provider>/, plan fixtures 16-19) --------------------------
FIX="$DIR/fixtures"
CODEX="$HOOKS/adapters/codex.sh" CURSOR="$HOOKS/adapters/cursor.sh"
reset
OUT="$(bash "$CODEX" "$GATE" < "$FIX/codex/pretooluse-exec-watcher.json" 2> "$WORK/err")"; RC=$?
check "16 codex shell watcher, advisory: exit 0" "$RC" "0"
has "16 ...the suggestion as additionalContext" "$(ctx)" "Run it instead: \`$INV\`"
check "16 ...recorded under the codex provider" "$(st codex-dup-1 '"\(.provider) \(.counters.wouldDeny)"')" "codex 1"
OUT="$(AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$CODEX" "$GATE" < "$FIX/codex/pretooluse-exec-watcher.json" 2> "$WORK/err")"; RC=$?
check "16 codex shell watcher, block mode: denied (exit 2)" "$RC" "2"
has "16 ...the reason on stderr" "$(cat "$WORK/err")" "Run it instead: \`$INV\`"

OUT="$(bash "$CODEX" "$GATE" < "$FIX/codex/pretooluse-apply-patch-watcher.json" 2> "$WORK/err")"; RC=$?
check "17 codex apply_patch Add File watcher: exit 0" "$RC" "0"
has "17 ...the suggestion" "$(ctx)" "Run it instead: \`$INV\`"
OUT="$(AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$CODEX" "$GATE" < "$FIX/codex/pretooluse-apply-patch-watcher.json" 2> "$WORK/err")"; RC=$?
check "17 ...block mode: advice only on this host (exit 0)" "$RC" "0"
has "17 ...and the advice says why it isn't blocked" "$(ctx)" "advice only for apply_patch"
OUT="$(bash "$CODEX" "$GATE" < "$FIX/codex/pretooluse-apply-patch-source.json" 2> /dev/null)"; RC=$?
check "17 codex apply_patch of a source file: silent" "$RC:$OUT" "0:"

OUT="$(bash "$CURSOR" "$GATE" < "$FIX/cursor/pretooluse-shell-watcher.json" 2> /dev/null)"
check "18 cursor Shell watcher, advisory: allow" "$(jq -r .permission <<< "$OUT")" "allow"
has "18 ...the suggestion as agent_message" "$(jq -r '.agent_message // empty' <<< "$OUT")" "Run it instead: \`$INV\`"
OUT="$(AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$CURSOR" "$GATE" < "$FIX/cursor/pretooluse-shell-watcher.json" 2> /dev/null)"
check "18 cursor Shell watcher, block mode: deny" "$(jq -r .permission <<< "$OUT")" "deny"
has "18 ...with the reason" "$(jq -r .agent_message <<< "$OUT")" "Run it instead: \`$INV\`"
OUT="$(AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$CURSOR" "$GATE" < "$FIX/cursor/pretooluse-write-watcher.json" 2> /dev/null)"
check "19 cursor Write (fields unverified), block mode: allow" "$(jq -r .permission <<< "$OUT")" "allow"
has "19 ...advice only on this host" "$(jq -r '.agent_message // empty' <<< "$OUT")" "advice only for Write on cursor"
OUT="$(printf '%s' '{"conversation_id":"cursor-bad","hook_event_name":"preToolUse","tool_name":"Shell","tool_input":"{not json"}' | bash "$CURSOR" "$GATE" 2> /dev/null)"
check "11 cursor, a preToolUse with broken tool_input: allow" "$(jq -r .permission <<< "$OUT" 2> /dev/null)" "allow"
OUT="$(printf 'not json' | bash "$CODEX" "$GATE" 2> /dev/null)"; RC=$?
check "11 codex, malformed payload: allowed, silent" "$RC:$OUT" "0:"
# A 200 KB command, built from a file (an --arg that size is over the exec limit): the gate reads it from stdin.
{ printf '#!/usr/bin/env bash\nwhile true; do gh pr checks 7 --repo acme/app; sleep 60; done\n# '; head -c 200000 /dev/zero | tr '\0' x; } > "$WORK/big.txt"
jq -nc --rawfile c "$WORK/big.txt" '{session_id:"dup-big",hook_event_name:"PreToolUse",cwd:"/tmp",tool_name:"Bash",tool_input:{command:$c}}' > "$WORK/big.json"
OUT="$(AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$GATE" < "$WORK/big.json" 2> "$WORK/err")"; RC=$?
check "a 200 KB command: still read, denied in block mode" "$RC" "2"

# --- PR B: the installer --------------------------------------------------------------------------------------------------
INST="$ROOT/scripts/install-dup-script-guard.sh"
IH="$WORK/ihome"; mkdir -p "$IH/.claude" "$IH/.codex" "$IH/.cursor"; echo '{}' > "$IH/.claude/settings.json"
for p in claude codex cursor; do
  out="$(HOME="$IH" AW_STATE_DIR="$WORK/istate" bash "$INST" --provider "$p" 2>&1)"; rc=$?
  check "install $p: exit 0" "$rc" "0"
done
check "install claude: PreToolUse Bash|Write entry" "$(jq -r '.hooks.PreToolUse[] | select(.hooks[].command | test("aw:dup-script-gate")) | .matcher' "$IH/.claude/settings.json")" "Bash|Write"
check "install claude: the gate and its libs" "$(for f in dup-script-gate.sh lib/dup-script.sh lib/failopen.sh; do [ -f "$IH/.claude/hooks/$f" ] && echo y; done | wc -l | tr -d ' ')" "3"
check "install codex: PreToolUse .* through the adapter" "$(jq -r '.hooks.PreToolUse[] | select(.hooks[].command | test("aw:dup-script-gate")) | "\(.matcher) \(.hooks[0].command | test("adapters/codex.sh"))"' "$IH/.codex/hooks.json")" ".* true"
check "install cursor: preToolUse only (not beforeShellExecution)" "$(jq -r '[.hooks | to_entries[] | select(any(.value[]; .command | test("aw:dup-script-gate"))) | .key] | join(",")' "$IH/.cursor/hooks.json")" "preToolUse"
check "install: the libs beside the shared hooks" "$([ -f "$WORK/istate/hooks/lib/dup-script.sh" ] && echo y)" "y"
HOME="$IH" AW_STATE_DIR="$WORK/istate" bash "$INST" --provider claude > /dev/null 2>&1
check "install claude twice: one entry" "$(jq '[.hooks.PreToolUse[] | select(.hooks[].command | test("aw:dup-script-gate"))] | length' "$IH/.claude/settings.json")" "1"
out="$(HOME="$IH" AW_STATE_DIR="$WORK/istate" AW_DRY_RUN=1 bash "$INST" --provider codex 2>&1)"
has "install --dry-run: says what it would do" "$out" "[dry-run] would install dup-script-gate"
for p in claude codex cursor; do HOME="$IH" AW_STATE_DIR="$WORK/istate" bash "$INST" --provider "$p" --uninstall > /dev/null 2>&1; done
check "uninstall: no entry left anywhere" "$(cat "$IH/.claude/settings.json" "$IH/.codex/hooks.json" "$IH/.cursor/hooks.json" | grep -c 'aw:dup-script-gate')" "0"
check "the fresh-box native dispatcher includes the gate once" "$(jq '[.hooks.PreToolUse[].hooks[].command | select(endswith("# aw:native") and contains(",dup-script-gate,"))] | length' "$ROOT/config/settings.json")" "1"

# --- review nits on PR A (#4309) ------------------------------------------------------------------------------------------
# 1 - a heredoc that only feeds a commit message or a PR / issue body is text, not a script: no advice.
reset
COMMIT_HD="git commit -q -m \"\$(cat <<'EOF'
fix: the pr checks and ci status line on the review page

Watch the merged pr: checks, review status and ci.
EOF
)\""
gate "$(bash_p n1 "$COMMIT_HD")"
check "nit 1: a commit-message heredoc (-m) with pr/ci/checks/review words: silent" "$RC:$OUT" "0:"
PR_HD="gh pr create --title 'pr checks' --body \"\$(cat <<'EOF'
Adds the pr checks, ci status and review rows; watch the merged state.
EOF
)\""
gate "$(bash_p n1 "$PR_HD")"
check "nit 1: a PR body heredoc (--body): silent" "$RC:$OUT" "0:"
gate "$(bash_p n1 "gh issue comment 7 --body-file - <<'EOF'
pr checks, ci status, review: watch the merged pr
EOF")"
check "nit 1: an issue comment heredoc (--body-file -): silent" "$RC:$OUT" "0:"
gate "$(bash_p n1 "git commit -F - <<'EOF'
pr checks ci status review watch
EOF")"
check "nit 1: a commit message heredoc (-F -): silent" "$RC:$OUT" "0:"
gate "$(bash_p n1 "$HEREDOC")"
has "nit 1: a heredoc that writes a script still gets the suggestion" "$(ctx)" "Run it instead: \`$INV\`"
# 2 - off is silent; uncertain advice follows the mode.
reset
for c in "$HEREDOC" "$NOPR"; do
  OUT="$(printf '%s' "$(bash_p n2 "$c")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=off bash "$GATE" 2> "$WORK/err")"; RC=$?
  check "nit 2: mode off: silent (${c:0:12}...)" "$RC:$OUT:$(cat "$WORK/err")" "0::"
done
check "nit 2: mode off: nothing counted" "$([ -e "$SD/n2.json" ] && st n2 '.counters | add' || echo 0)" "0"
mv "$BIN/aw-pr-watch" "$BIN/aw-pr-watch.away"
OUT="$(printf '%s' "$(bash_p n2b "$NOPR")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=off bash "$GATE" 2> /dev/null)"
check "nit 2: mode off: no install hint either" "$OUT" ""
# 4 - the install hint on an uncertain match says "may already do this".
OUT="$(printf '%s' "$(bash_p n4 "$NOPR")" | bash "$GATE" 2> /dev/null)"
has "nit 4: an uncertain match's install hint: 'may already do this'" "$(ctx)" '`aw-pr-watch` may already do this'
hasnt "nit 4: ...never 'does this'" "$(ctx)" '`aw-pr-watch` does this'
mv "$BIN/aw-pr-watch.away" "$BIN/aw-pr-watch"
# 3 - the mode comes from config/lib/policy.sh (on main since #4299): its state-file source works, and the installer ships it.
reset
mkdir -p "$AW_STATE_DIR/policy"; echo block > "$AW_STATE_DIR/policy/duplicate-script-1.mode"
gate "$(bash_p n3 "$HEREDOC")"
check "nit 3: \$AW_STATE_DIR/policy/duplicate-script-1.mode = block (policy.sh): denied" "$RC" "2"
check "nit 3: interventions.json lists duplicate-script/1, advisory, no evidence" "$(jq -r '.policies["duplicate-script/1"] | "\(.mode) \(.evidence)"' "$ROOT/config/policy/interventions.json")" "advisory null"
H3="$WORK/hooks3"; mkdir -p "$H3/lib"; cp "$GATE" "$H3/"; cp "$ROOT/config/lib/dup-script.sh" "$ROOT/config/lib/failopen.sh" "$H3/lib/"
rm -f "$AW_STATE_DIR/policy/duplicate-script-1.mode"
OUT="$(printf '%s' "$(bash_p n3b "$HEREDOC")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=block bash "$H3/dup-script-gate.sh" 2> /dev/null)"; RC=$?
check "nit 3: an older install without lib/policy.sh: the env var still reads (block)" "$RC" "2"
OUT="$(printf '%s' "$(bash_p n3c "$HEREDOC")" | AW_POLICY_DUPLICATE_SCRIPT_1_MODE=off bash "$H3/dup-script-gate.sh" 2> /dev/null)"; RC=$?
check "nit 3: ...and off is silent there too" "$RC:$OUT" "0:"
IH3="$WORK/ihome3"; mkdir -p "$IH3/.claude"; echo '{}' > "$IH3/.claude/settings.json"
HOME="$IH3" AW_STATE_DIR="$WORK/istate3" bash "$ROOT/scripts/install-dup-script-guard.sh" --provider claude > /dev/null 2>&1
check "nit 3: the installer ships lib/policy.sh and policy/interventions.json" "$([ -f "$IH3/.claude/hooks/lib/policy.sh" ] && [ -f "$IH3/.claude/hooks/policy/interventions.json" ] && echo y)" "y"

# --- latency of the no-match path ----------------------------------------------------------------------------------------
reset
bash_p s40 'git status --short' > "$WORK/plain.json"
ns() { if [ -n "${EPOCHREALTIME:-}" ]; then echo "${EPOCHREALTIME/./}"; else perl -MTime::HiRes=time -e 'printf "%d\n", time * 1e6'; fi; }
if [ "${AW_NATIVE_CONTRACT:-}" = 1 ]; then
  . "$HOOKS/tests/time-native.sh"
  time_native_hook "dup-script-gate" "$WORK/plain.json" "$WORK/times" || exit 1
else
  : > "$WORK/times"
  for i in $(seq 1 50); do a=$(ns); bash "$GATE" < "$WORK/plain.json" > /dev/null 2>&1; b=$(ns); echo $((b - a)) >> "$WORK/times"; done
fi
MED="$(sort -n "$WORK/times" | sed -n 25p)"
echo "# no-match median: $((MED / 1000)).$(((MED % 1000) / 100)) ms over 50 runs"
check "latency: the no-match median is under 20 ms" "$([ "$MED" -lt 20000 ] && echo yes || echo "no ($MED us)")" "yes"
check "latency: the no-match path wrote nothing" "$([ -e "$SD" ] && echo yes || echo no)" "no"

exit "$fail"
