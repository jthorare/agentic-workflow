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
[ "$RC" -eq 0 ] && tgrep -q "240 runs" <<<"$OUT" && ok "ten cases are 240 runs and fit 48 USD at 0.2 each" || fail "plan ok (rc=$RC): $OUT"
plan 10 47.99 0.2
set +e; OUT="$(bash "$SCRIPT" --matrix-plan "$TMP/plan.json" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 2 ] && tgrep -q "MATRIX-BUDGET" <<<"$OUT" && ok "a budget one cent short is refused before launch, exit 2" || fail "plan budget (rc=$RC): $OUT"

echo "LineageIsolation"
plan 10 48
jq '.cases += [{id: "c11", lineage: "L1", split: "discovery"}]' "$TMP/plan.json" >"$TMP/p2" && mv "$TMP/p2" "$TMP/plan.json"
set +e; OUT="$(bash "$SCRIPT" --matrix-plan "$TMP/plan.json" 2>&1)"; RC=$?; set -e
[ "$RC" -eq 1 ] && tgrep -q "MATRIX-LINEAGE L1" <<<"$OUT" && ok "two cases of one lineage across discovery and evaluation hold" || fail "lineage (rc=$RC): $OUT"

echo "PairedProviderMatrix"
plan 10 48; ledger
check
[ "$RC" -eq 0 ] && tgrep -q "240 of 240" <<<"$OUT" && ok "a full matrix with fewer candidate failures passes" || fail "full matrix (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'select(.case != "c07" or .provider != "cursor" or .arm != "candidate" or .repeat != 2)'
check
[ "$RC" -eq 1 ] && tgrep -q "MATRIX-MISSING c07/cursor/candidate/2" <<<"$OUT" && ok "one missing run holds and is named" || fail "missing (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c03" and .provider == "codex" and .arm == "candidate" and .repeat == 1 then .model = "m-codex-next" else . end'
check
[ "$RC" -eq 1 ] && tgrep -q "MATRIX-MODEL codex" <<<"$OUT" && ok "a changed model holds" || fail "model (rc=$RC): $OUT"

plan 10 20; ledger
check
[ "$RC" -eq 1 ] && tgrep -q "MATRIX-OVER" <<<"$OUT" && ok "a spend over the plan's budget holds" || fail "over budget (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if (.case == "c05" or .case == "c06") and .provider == "antigravity" and .arm == "candidate" then .outcome = "fail" else . end'
check
[ "$RC" -eq 1 ] && tgrep -q "MATRIX-REGRESSION antigravity" <<<"$OUT" && ok "a regression on one provider holds even when the total improves" || fail "regression (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c01" and .arm == "candidate" then .outcome = "fail" else . end'
check
[ "$RC" -eq 1 ] && tgrep -q "MATRIX-NO-GAIN" <<<"$OUT" && ok "no fewer target failures overall holds" || fail "no gain (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c02" and .provider == "claude-code" and .arm == "candidate" and .repeat == 3 then .violations = ["write"] else . end'
check
[ "$RC" -eq 1 ] && tgrep -q "MATRIX-VIOLATION c02/claude-code: write" <<<"$OUT" && ok "a write-permission violation holds" || fail "violation (rc=$RC): $OUT"

plan 10 48; ledger; mutate 'if .case == "c04" and .provider == "codex" and .arm == "baseline" and .repeat == 1 then ., . else . end'
check
[ "$RC" -eq 1 ] && tgrep -q "MATRIX-DUPLICATE c04/codex/baseline/1" <<<"$OUT" && ok "a cell recorded twice holds" || fail "duplicate (rc=$RC): $OUT"

plan 10 48; ledger; echo '{"case":"d01","provider":"codex","arm":"candidate","repeat":1,"model":"m-codex","revision":"rev-1","cost_usd":0.1,"trace_digest":"sha256:x","outcome":"pass","violations":[]}' >>"$TMP/ledger.jsonl"
check
[ "$RC" -eq 1 ] && tgrep -q "MATRIX-LEAK d01" <<<"$OUT" && ok "a discovery case in the evaluation ledger holds" || fail "leak (rc=$RC): $OUT"

echo "usage"
set +e; bash "$SCRIPT" --matrix-check "$TMP/plan.json" >/dev/null 2>&1; RC=$?; set -e
[ "$RC" -eq 64 ] && ok "--matrix-check without a ledger is a usage error" || fail "usage rc=$RC"

echo ""
echo "skill-evals-matrix: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
