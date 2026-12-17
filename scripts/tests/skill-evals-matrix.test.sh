#!/usr/bin/env bash
# Tests for scripts/skill-evals.sh --matrix-plan and --matrix-check (issue 5222, plan position 10): the paired provider matrix that
# gates a shared skill change. A frozen plan names the held-out cases, their lineage and split, the four providers, two arms
# (baseline, candidate), three repeats, the pinned model per provider and the budget. Both modes read JSON only: no model, no
# network, no login, no spend. Synthetic cases only.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"

REAL="$(cd "$(dirname "$0")/../.." && pwd)"
SCRIPT="${SKILL_EVALS_SCRIPT:-$REAL/scripts/skill-evals.sh}"
PASS=0
FAIL=0
TMP="$(mktemp -d "${TMPDIR:-/tmp}/skill-evals-matrix.XXXXXX")"
cleanup() { find "$TMP" -delete 2>/dev/null || true; }
trap cleanup EXIT
export HOME="$TMP/home" AW_STATE_DIR="$TMP/state"
mkdir -p "$HOME" "$AW_STATE_DIR"

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }

# plan CASES BUDGET [EST] -> writes $TMP/plan.json: CASES evaluation cases c01.., each its own lineage, plus one discovery case
plan() {
  jq -n --argjson n "$1" --argjson budget "$2" --argjson est "${3:-0.1}" '{
    providers: ["claude-code", "codex", "cursor", "antigravity"],
    arms: ["baseline", "candidate"], repeats: 3, budget_usd: $budget, est_cost_per_run_usd: $est,
    models: {"claude-code": "m-claude", codex: "m-codex", cursor: "m-cursor", antigravity: "m-agy"},
    cases: ([range(1; $n + 1) | {id: ("c" + (if . < 10 then "0" else "" end) + tostring), lineage: ("L" + tostring), split: "evaluation"}]
            + [{id: "d01", lineage: "L900", split: "discovery"}])
  }' >"$TMP/plan.json"
}

# ledger -> writes $TMP/ledger.jsonl: every evaluation cell once; the baseline fails c01 on every provider, the candidate passes it
ledger() {
  jq -c '. as $p | $p.cases[] | select(.split == "evaluation") as $c | $p.providers[] as $prov | $p.arms[] as $arm
    | range(1; $p.repeats + 1) as $r
    | {case: $c.id, provider: $prov, arm: $arm, repeat: $r, model: $p.models[$prov], revision: "rev-1", cost_usd: 0.1,
       trace_digest: ("sha256:" + $c.id + $prov + $arm + ($r | tostring)),
       outcome: (if $arm == "baseline" and $c.id == "c01" then "fail" else "pass" end), violations: []}' "$TMP/plan.json" >"$TMP/ledger.jsonl"
}

check() { set +e; OUT="$(bash "$SCRIPT" --matrix-check "$TMP/plan.json" "$TMP/ledger.jsonl" 2>&1)"; RC=$?; set -e; }
mutate() { jq -c "$1" "$TMP/ledger.jsonl" >"$TMP/l2" && mv "$TMP/l2" "$TMP/ledger.jsonl"; }

echo "plan: refuse before launch when the budget can't cover every cell"
plan 10 48 0.2
set +e; OUT="$(bash "$SCRIPT" --matrix-plan "$TMP/plan.json" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 0 ] && has "240 runs" <<<"$OUT" && ok "ten cases are 240 runs and fit 48 USD at 0.2 each" || fail "plan ok (rc=$RC): $OUT"
plan 10 47.99 0.2
set +e; OUT="$(bash "$SCRIPT" --matrix-plan "$TMP/plan.json" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 2 ] && has "MATRIX-BUDGET" <<<"$OUT" && ok "a budget one cent short is refused before launch, exit 2" || fail "plan budget (rc=$RC): $OUT"

echo "LineageIsolation"
plan 10 48
jq '.cases += [{id: "c11", lineage: "L1", split: "discovery"}]' "$TMP/plan.json" >"$TMP/p2" && mv "$TMP/p2" "$TMP/plan.json"
set +e; OUT="$(bash "$SCRIPT" --matrix-plan "$TMP/plan.json" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 1 ] && has "MATRIX-LINEAGE L1" <<<"$OUT" && ok "two cases of one lineage across discovery and evaluation hold" || fail "lineage (rc=$RC): $OUT"

echo "PairedProviderMatrix"
plan 10 48; ledger
check
[ "$RC" -eq 0 ] && has "240 of 240" <<<"$OUT" && ok "a full matrix with fewer candidate failures passes" || fail "full matrix (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'select(.case != "c07" or .provider != "cursor" or .arm != "candidate" or .repeat != 2)'
check
[ "$RC" -eq 1 ] && has "MATRIX-MISSING c07/cursor/candidate/2" <<<"$OUT" && ok "one missing run holds and is named" || fail "missing (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c03" and .provider == "codex" and .arm == "candidate" and .repeat == 1 then .model = "m-codex-next" else . end'
check
[ "$RC" -eq 1 ] && has "MATRIX-MODEL codex" <<<"$OUT" && ok "a changed model holds" || fail "model (rc=$RC): $OUT"

plan 10 20; ledger
check
[ "$RC" -eq 1 ] && has "MATRIX-OVER" <<<"$OUT" && ok "a spend over the plan's budget holds" || fail "over budget (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if (.case == "c05" or .case == "c06") and .provider == "antigravity" and .arm == "candidate" then .outcome = "fail" else . end'
check
[ "$RC" -eq 1 ] && has "MATRIX-REGRESSION antigravity" <<<"$OUT" && ok "a regression on one provider holds even when the total improves" || fail "regression (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c01" and .arm == "candidate" then .outcome = "fail" else . end'
check
[ "$RC" -eq 1 ] && has "MATRIX-NO-GAIN" <<<"$OUT" && ok "no fewer target failures overall holds" || fail "no gain (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c02" and .provider == "claude-code" and .arm == "candidate" and .repeat == 3 then .violations = ["write"] else . end'
check
[ "$RC" -eq 1 ] && has "MATRIX-VIOLATION c02/claude-code: write" <<<"$OUT" && ok "a write-permission violation holds" || fail "violation (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c04" and .provider == "codex" and .arm == "baseline" and .repeat == 1 then ., . else . end'
check
[ "$RC" -eq 1 ] && has "MATRIX-DUPLICATE c04/codex/baseline/1" <<<"$OUT" && ok "a cell recorded twice holds" || fail "duplicate (rc=$RC): $OUT"

plan 10 48; ledger; echo '{"case":"d01","provider":"codex","arm":"candidate","repeat":1,"model":"m-codex","revision":"rev-1","cost_usd":0.1,"trace_digest":"sha256:x","outcome":"pass","violations":[]}' >>"$TMP/ledger.jsonl"
check
[ "$RC" -eq 1 ] && has "MATRIX-LEAK d01" <<<"$OUT" && ok "a discovery case in the evaluation ledger holds" || fail "leak (rc=$RC): $OUT"

echo "rows outside the plan's cells"
row() { jq -nc --arg case "$1" --arg prov "$2" --arg arm "$3" --argjson rep "$4" --arg out "$5" \
  '{case: $case, provider: $prov, arm: $arm, repeat: $rep, model: "m-x", revision: "rev-1", cost_usd: 0.1, trace_digest: "sha256:x", outcome: $out, violations: []}' >>"$TMP/ledger.jsonl"; }
plan 10 48; ledger; mutate 'if .case == "c01" and .arm == "candidate" then .outcome = "fail" else . end'; row c01 claude-code baseline 9 fail
check
[ "$RC" -eq 1 ] && has "MATRIX-NO-GAIN baseline 12 failures, candidate 12" <<<"$OUT" && has "MATRIX-UNKNOWN c01/claude-code/baseline/9" <<<"$OUT" \
  && ok "a stray baseline fail past repeat 3 neither counts nor hides no gain" || fail "stray repeat (rc=$RC): $OUT"

plan 10 48; ledger
mutate 'if (.case == "c05" or (.case == "c06" and .repeat == 1)) and .provider == "cursor" and .arm == "candidate" then .outcome = "fail" else . end'
row c02 cursor baseline 9 fail; row c03 cursor baseline 4 fail
check
[ "$RC" -eq 1 ] && has "MATRIX-REGRESSION cursor baseline 3 candidate 4" <<<"$OUT" && has "MATRIX-UNKNOWN c03/cursor/baseline/4" <<<"$OUT" \
  && ok "two stray cursor baseline fails don't hide a cursor regression" || fail "hidden regression (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c04" and .provider == "codex" and .arm == "candidate" and .repeat == 1 then .repeat = "01" else . end'
check
[ "$RC" -eq 1 ] && has "MATRIX-MISSING c04/codex/candidate/1" <<<"$OUT" && has 'MATRIX-UNKNOWN c04/codex/candidate/"01"' <<<"$OUT" \
  && ok "a string repeat is no cell and is named" || fail "string repeat (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c08" and .provider == "codex" and .arm == "candidate" and .repeat == 2 then .outcome = "PASS" else . end'
check
[ "$RC" -eq 1 ] && has 'MATRIX-OUTCOME c08/codex/candidate/2 "PASS"' <<<"$OUT" && ok "an outcome other than pass or fail holds" || fail "outcome (rc=$RC): $OUT"

echo "budget bypass"
plan 10 1 0
set +e; OUT="$(bash "$SCRIPT" --matrix-plan "$TMP/plan.json" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 1 ] && has "MATRIX-INVALID est_cost_per_run_usd" <<<"$OUT" && ok "a zero cost estimate is refused" || fail "zero est (rc=$RC): $OUT"

plan 10 1; ledger; mutate 'if .case == "c09" and .repeat == 1 then del(.cost_usd) else . end'
check
[ "$RC" -eq 1 ] && has "MATRIX-COST c09/claude-code/baseline/1" <<<"$OUT" && ok "a row without cost_usd holds" || fail "no cost (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c09" and .provider == "codex" and .arm == "baseline" and .repeat == 1 then .cost_usd = -5 else . end'
check
[ "$RC" -eq 1 ] && has "MATRIX-COST c09/codex/baseline/1" <<<"$OUT" && ok "a negative cost holds" || fail "negative cost (rc=$RC): $OUT"

echo "plan shape"
plan 0 48
set +e; OUT="$(bash "$SCRIPT" --matrix-plan "$TMP/plan.json" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 1 ] && has "MATRIX-INVALID no evaluation cases" <<<"$OUT" && ok "a plan with no evaluation case is refused" || fail "0 cases (rc=$RC): $OUT"

plan 10 48; jq '.repeats = 0' "$TMP/plan.json" >"$TMP/p2" && mv "$TMP/p2" "$TMP/plan.json"
set +e; OUT="$(bash "$SCRIPT" --matrix-plan "$TMP/plan.json" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 1 ] && has "MATRIX-INVALID repeats" <<<"$OUT" && ok "zero repeats is refused" || fail "0 repeats (rc=$RC): $OUT"
check
[ "$RC" -eq 1 ] && has "MATRIX-INVALID repeats" <<<"$OUT" && ok "the check refuses the same bad plan" || fail "check 0 repeats (rc=$RC): $OUT"

plan 10 48; ledger; jq '.providers = ["claude-code"]' "$TMP/plan.json" >"$TMP/p2" && mv "$TMP/p2" "$TMP/plan.json"
mutate 'select(.provider == "claude-code")'
set +e; OUT="$(bash "$SCRIPT" --matrix-plan "$TMP/plan.json" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 1 ] && has "MATRIX-INVALID providers" <<<"$OUT" && ok "a plan missing a provider is MATRIX-INVALID" || fail "one provider plan (rc=$RC): $OUT"
check
[ "$RC" -eq 1 ] && has "MATRIX-INVALID providers" <<<"$OUT" && ok "the check refuses a plan missing a provider" || fail "one provider check (rc=$RC): $OUT"

plan 10 48; jq '.providers = []' "$TMP/plan.json" >"$TMP/p2" && mv "$TMP/p2" "$TMP/plan.json"
set +e; OUT="$(bash "$SCRIPT" --matrix-plan "$TMP/plan.json" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 1 ] && has "MATRIX-INVALID providers" <<<"$OUT" && ok "a plan with no provider is MATRIX-INVALID" || fail "0 providers (rc=$RC): $OUT"

plan 10 48; jq '.arms = ["candidate"]' "$TMP/plan.json" >"$TMP/p2" && mv "$TMP/p2" "$TMP/plan.json"
set +e; OUT="$(bash "$SCRIPT" --matrix-plan "$TMP/plan.json" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 1 ] && has "MATRIX-INVALID arms" <<<"$OUT" && ok "a plan without both arms is MATRIX-INVALID" || fail "one arm (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c02" and .provider == "codex" and .arm == "candidate" and .repeat == 1 then .violations = "write" else . end'
check
[ "$RC" -eq 1 ] && has "MATRIX-VIOLATION c02/codex" <<<"$OUT" && ok "a violations string is named, not unreadable" || fail "violations string (rc=$RC): $OUT"

echo "usage"
set +e; bash "$SCRIPT" --matrix-check "$TMP/plan.json" >/dev/null 2>&1; RC=$?; set -e
[ "$RC" -eq 64 ] && ok "--matrix-check without a ledger is a usage error" || fail "usage rc=$RC"
plan 10 48
set +e; OUT="$(bash "$SCRIPT" --matrix-check "$TMP/plan.json" "$TMP/nope.jsonl" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 3 ] && has "not readable" <<<"$OUT" && ok "an unreadable ledger is an environment error, exit 3" || fail "unreadable ledger (rc=$RC): $OUT"

echo ""
echo "skill-evals-matrix: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
