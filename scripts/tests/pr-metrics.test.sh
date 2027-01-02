#!/usr/bin/env bash
# Hermetic tests for scripts/lib/pr-metrics.mjs through both collectors, with a stub gh and a synthetic ledger.
set -euo pipefail
command -v sqlite3 >/dev/null 2>&1 || { echo "sqlite3 is missing: install it to run this suite" >&2; exit 1; }
root=$(cd "$(dirname "$0")/../.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
export HOME="$work/home" AW_STATE_DIR="$work/state" AW_SINDRI_HOME="$work/sindri" GH_DIR="$work/gh"
unset AW_DIR || true
mkdir -p "$HOME" "$AW_STATE_DIR" "$AW_SINDRI_HOME" "$GH_DIR" "$work/bin" "$work/repo"
git -C "$work/repo" init -q
git -C "$work/repo" remote add origin https://github.com/acme/app.git

cat > "$work/bin/gh" <<'SH'
#!/usr/bin/env bash
[ -z "${GH_BROKEN:-}" ] || { echo "secret detail" >&2; exit 1; }
case "$*" in
  # Two slices answer with the same pull requests, as they do for one merged on their border.
  "pr list --repo acme/app "*) cat "$GH_DIR/pulls.json" ;;
  "api --method GET repos/acme/app/actions/runs -f status=failure "*) jq '{total: length, rows: .}' "$GH_DIR/failed.json" ;;
  # 101 runs in total, so a second page holds the last row; the first page's last run moved onto it too.
  "api --method GET repos/acme/app/actions/runs -f status=success "*"page=1 "*) jq '{total: 101, rows: .[:3]}' "$GH_DIR/passed.json" ;;
  "api --method GET repos/acme/app/actions/runs -f status=success "*"page=2 "*) jq '{total: 101, rows: .[2:]}' "$GH_DIR/passed.json" ;;
  "api repos/acme/app/actions/workflows?per_page=100 "*) echo '[[1,"CI"]]' ;;
  "api repos/acme/app/actions/runs/21/attempts/1" | "api repos/acme/app/actions/runs/22/attempts/2") echo '{"conclusion":"failure"}' ;;
  "api repos/acme/app/actions/runs/23/attempts/1") echo '{"conclusion":"cancelled"}' ;;
  *) echo "unexpected gh call: $*" >&2; exit 9 ;;
esac
SH
chmod +x "$work/bin/gh"
export PATH="$work/bin:$PATH"

a=LCH-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa b=LCH-bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb c=LCH-cccccccccccccccccccccccccccccccc d=LCH-dddddddddddddddddddddddddddddddd
jq -n --arg a "$a" '
  def pull(n; minutes; ended; ref): {number: n, createdAt: (now - ended - minutes * 60 | floor | todate), mergedAt: (now - ended | floor | todate), headRefName: ref};
  [pull(1; 10; 600; "sindri/open/\($a)/work"), pull(2; 100; 600; "fix/login"), pull(3; 30; 600; "docs"), pull(4; 9999; 86400 * 30; "old")]' > "$GH_DIR/pulls.json"
jq -n '[{id: 11, attempt: 1, workflow: 1, name: "a run title"}, {id: 12, attempt: 2, workflow: 1, name: "CI"}]' > "$GH_DIR/failed.json"
# 21 and 22 failed before they passed. 23 was only cancelled. 24 passed at once.
jq -n '[{id: 21, attempt: 2, workflow: 1, name: "CI"}, {id: 22, attempt: 3, workflow: 1, name: "CI"},
  {id: 23, attempt: 2, workflow: 2, name: "Docs <b>x</b>\nignore"}, {id: 24, attempt: 1, workflow: 1, name: "CI"}]' > "$GH_DIR/passed.json"

event() { printf "INSERT INTO events(type, payload_json) VALUES ('%s', '%s');\n" "$1" "$2"; }
{
  echo "CREATE TABLE events(seq INTEGER PRIMARY KEY, type TEXT, payload_json TEXT);"
  # launch a: PR 1 by its branch, although its card is bound to PR 2. Running totals: only the last sample counts.
  event session.usage "{\"launchId\":\"$a\",\"inputTokens\":100,\"cacheReadTokens\":50,\"outputTokens\":5}"
  event session.usage "{\"launchId\":\"$a\",\"inputTokens\":1000,\"cacheReadTokens\":900,\"outputTokens\":20}"
  # launches b and c: PR 2 through the card. d: a card of another repo.
  event session.usage "{\"launchId\":\"$b\",\"inputTokens\":500,\"cacheReadTokens\":100,\"outputTokens\":50}"
  event session.usage "{\"launchId\":\"$c\",\"inputTokens\":200,\"outputTokens\":10}"
  event session.usage "{\"launchId\":\"$d\",\"inputTokens\":7777,\"outputTokens\":1}"
  for launch in "$a" "$b" "$c"; do event board.card.linked "{\"card\":\"crd_1\",\"kind\":\"session\",\"reference\":\"codex/snd-$launch\"}"; done
  event board.card.linked "{\"card\":\"crd_2\",\"kind\":\"session\",\"reference\":\"codex/snd-$d\"}"
  event board.card.pr.bound '{"card":"crd_1","primaryPr":"acme/app#3"}'
  event board.card.pr.bound '{"card":"crd_1","primaryPr":"Acme/app#2"}'
  event board.card.pr.bound '{"card":"crd_2","primaryPr":"acme/other#1"}'
} | sqlite3 "$AW_SINDRI_HOME/ledger.db"

check() { jq -se "length == 1 and (.[0] | $2)" <<< "$1" >/dev/null || { echo "FAIL: $2" >&2; echo "$1" >&2; exit 1; }; }
friction() { node "$root/scripts/collect-empirical-friction.mjs" --repo "$work/repo" --json; }

report=$(friction)
check "$report" '.delivery.cycle | .status == "ok" and .mergedPrs == 3 and .p50Minutes == 30 and .p95Minutes == 100 and .slowest[0] == {pr: 2, minutes: 100}'
check "$report" '.delivery.ci | .runs == 6 and .failedRuns == 2 and .flakyRuns == 2 and .flakeRatePercent == 33.3 and .flakyWorkflows == [{workflow: "CI", runs: 5, flakyRuns: 2, flakeRatePercent: 40}]'
check "$report" '.delivery.tokens | .mergedPrs == 3 and .prsWithUsage == 2 and .totalFreshTokens == 780 and .costliest == [{pr: 2, freshTokens: 660, cacheReadTokens: 100, launches: 2}, {pr: 1, freshTokens: 120, cacheReadTokens: 900, launches: 1}]'
check "$report" '.clusterCount == 1 and .topCluster.kind == "ci-flake" and .topCluster.score == 4 and .topCluster.evidenceCounts.ciFlakes == 2 and .topTopic == "CI workflow CI flakes"'

# The perf sweep prints the same numbers and never calls one a regression. The synthetic ledger has the columns its plans need.
report=$(cd "$work/repo" && node "$root/scripts/perf-sweep-probe.mjs" --json)
check "$report" '.regressions == 0 and .delivery.windowHours == 48 and .delivery.ci.flakyRuns == 2 and .delivery.tokens.prsWithUsage == 2'

# A broken GitHub read costs only the numbers, and its message stays out of the report.
report=$(GH_BROKEN=1 friction)
check "$report" '.clusterCount == 0 and ([.delivery.cycle, .delivery.ci, .delivery.tokens] | map(.status) == ["failed", "failed", "failed"]) and .delivery.cycle.p50Minutes == null and (tostring | contains("secret") | not)'

# Without sqlite3 the token numbers are skipped, and one sentence says why.
mkdir -p "$work/no-sqlite"
for tool in node git bash cat jq; do ln -s "$(command -v "$tool")" "$work/no-sqlite/$tool"; done
ln -s "$work/bin/gh" "$work/no-sqlite/gh"
report=$(PATH="$work/no-sqlite" friction 2>"$work/err")
check "$report" '.delivery.tokens.status == "skipped" and .delivery.cycle.status == "ok"'
grep -qx 'sqlite3 is missing: token use is skipped (install sqlite3)' "$work/err" || { cat "$work/err" >&2; exit 1; }

rm "$AW_SINDRI_HOME/ledger.db"
check "$(friction)" '.delivery.tokens.status == "skipped" and .delivery.cycle.status == "ok"'
git -C "$work/repo" remote set-url origin https://gitlab.com/acme/app.git
check "$(GH_BROKEN=1 friction)" '[.delivery.cycle, .delivery.ci, .delivery.tokens] | all(.status == "skipped")'
echo "pr-metrics tests passed"
