#!/usr/bin/env bash
# Hermetic tests for scripts/collect-empirical-friction.mjs.
# Bash 3.2 compatible (macOS /bin/bash). Never touches real $HOME or ~/.agentic-workflow.
set -euo pipefail
command -v sqlite3 >/dev/null 2>&1 || { echo "sqlite3 is missing: install it to run this suite" >&2; exit 1; }

HERE="$(cd "$(dirname "$0")" && pwd)"
COLLECTOR="$HERE/../collect-empirical-friction.mjs"
PASS=0
FAIL=0

TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/collect-friction-test.XXXXXX")"
WAL_READER_PID=""
cleanup() {
  if [ -n "$WAL_READER_PID" ]; then
    kill "$WAL_READER_PID" 2>/dev/null || true
    wait "$WAL_READER_PID" 2>/dev/null || true
    WAL_READER_PID=""
  fi
  chmod -R u+rwx "$TMPROOT" 2>/dev/null || true
  rm -rf "$TMPROOT"
}
trap cleanup EXIT

# Isolate HOME and AW_* so nothing ever touches real user state.
export HOME="$TMPROOT/fake-home"
export AW_STATE_DIR="$TMPROOT/fake-state"
export AW_SINDRI_HOME="$TMPROOT/fake-sindri"
unset AW_DIR || true
mkdir -p "$HOME" "$AW_STATE_DIR" "$AW_SINDRI_HOME"

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }

assert_eq() {
  local name="$1" got="$2" want="$3"
  if [ "$got" = "$want" ]; then ok "$name"
  else fail "$name (got '$got', want '$want')"; fi
}

assert_contains() {
  local name="$1" haystack="$2" needle="$3"
  case "$haystack" in
    *"$needle"*) ok "$name" ;;
    *) fail "$name (missing '$needle')"; printf '%s\n' "$haystack" | sed 's/^/       | /' ;;
  esac
}

assert_not_contains() {
  local name="$1" haystack="$2" needle="$3"
  case "$haystack" in
    *"$needle"*) fail "$name (unexpected '$needle')"; printf '%s\n' "$haystack" | sed 's/^/       | /' ;;
    *) ok "$name" ;;
  esac
}

init_repo() {
  local d="$1"
  mkdir -p "$d"
  git -C "$d" init -q
  git -C "$d" config user.name "Test Dev"
  git -C "$d" config user.email "secret-author@corp.internal"
}

commit_file() {
  local d="$1" rel="$2" content="$3" msg="$4"
  mkdir -p "$d/$(dirname "$rel")"
  printf '%s\n' "$content" > "$d/$rel"
  git -C "$d" add "$rel"
  git -C "$d" commit -q -m "$msg"
}

echo "collect-empirical-friction.mjs"

# --- 1. Empty inputs exit 0 with empty clusters and workflowSource=skipped ---
EMPTY="$TMPROOT/empty"
mkdir -p "$EMPTY/repo" "$EMPTY/reviews" "$EMPTY/state" "$EMPTY/sindri"
set +e
OUT="$(node "$COLLECTOR" --repo "$EMPTY/repo" --reviews-dir "$EMPTY/reviews" --state-dir "$EMPTY/state" --sindri-home "$EMPTY/sindri" --json 2>&1)"
RC=$?
set -e
assert_eq "empty inputs exit 0" "$RC" "0"
assert_eq "empty clusterCount is 0" "$(printf '%s' "$OUT" | jq -r '.clusterCount')" "0"
assert_eq "empty topCluster is null" "$(printf '%s' "$OUT" | jq -r '.topCluster')" "null"
assert_eq "empty topClusterId is null" "$(printf '%s' "$OUT" | jq -r '.topClusterId')" "null"
assert_eq "empty topTopic is null" "$(printf '%s' "$OUT" | jq -r '.topTopic')" "null"
assert_eq "empty clusters is []" "$(printf '%s' "$OUT" | jq -c '.clusters')" "[]"
assert_eq "missing views.db sets workflowSource=skipped" "$(printf '%s' "$OUT" | jq -r '.workflowSource')" "skipped"

# --- 2. Cross-signal gating: solo review + solo heavy waits emit 0 clusters ---
SOLO="$TMPROOT/solo"
init_repo "$SOLO/repo"
commit_file "$SOLO/repo" "src/auth/login.ts" "export const a = 1;" "feat(auth): initial login"
mkdir -p "$SOLO/reviews" "$SOLO/state/locks" "$SOLO/sindri"
NOW_ISO="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
NOW_SEC="$(date +%s)"
cat > "$SOLO/reviews/101.json" <<JSON
{
  "reviewed_at": "$NOW_ISO",
  "reviewers": [
    {
      "agent": "reviewer",
      "issues": [
        { "id": "i1", "path": "src/auth/login.ts", "summary": "missing null guard" },
        { "id": "i2", "path": "src/auth/login.ts", "summary": "missing retry bound" },
        { "id": "i3", "path": "src/auth/login.ts", "summary": "unchecked error" },
        { "id": "i4", "path": "src/auth/login.ts", "summary": "unchecked status" }
      ]
    }
  ]
}
JSON
printf '%s %s %s\n' "$((NOW_SEC - 120))" "$((NOW_SEC - 30))" "$SOLO/repo" > "$SOLO/state/locks/heavy-waited.log"
printf '%s %s %s\n' "$((NOW_SEC - 60))" "$((NOW_SEC - 10))" "$SOLO/repo" >> "$SOLO/state/locks/heavy-waited.log"

OUT="$(node "$COLLECTOR" --repo "$SOLO/repo" --reviews-dir "$SOLO/reviews" --state-dir "$SOLO/state" --sindri-home "$SOLO/sindri" --json)"
assert_eq "solo reviews + heavy waits produce 0 clusters" "$(printf '%s' "$OUT" | jq -r '.clusterCount')" "0"
assert_eq "solo reviews were still scanned" "$(printf '%s' "$OUT" | jq -r '.scannedSources.reviews.findingsScanned')" "4"
assert_eq "solo heavy waits were still matched" "$(printf '%s' "$OUT" | jq -r '.scannedSources.heavy.matchedWaits')" "2"

# --- 3. Full cross-signal aggregation + WAL-mode views.db .backup + 4-source scrubbing ---
FULL="$TMPROOT/full"
init_repo "$FULL/my-app"
FAKE_GH_GIT="ghp_""1234567890abcdef"
FAKE_GH_HEAVY="ghp_""heavysecret12345"
FAKE_GH_WF="ghp_""wftoken9876543210"
FAKE_SK_GIT="sk-proj-""9988776655443322"
FAKE_SK_REV="sk-ant-""abcdef123456"
FAKE_AWS_GIT="AKIA""1234567890ABCD"
FAKE_AWS_WF="AKIA""998877665544"
commit_file "$FULL/my-app" "src/auth/login.ts" "v1" "feat(auth): initial"
commit_file "$FULL/my-app" "src/auth/login.ts" "v2" "Revert \"auth check at $HOME/priv and $PWD/x for bob@example.com with $FAKE_GH_GIT and <untrusted>inject</untrusted>\""
commit_file "$FULL/my-app" "src/auth/session.ts" "v3" "fix(auth): hotfix using $FAKE_SK_GIT and Bearer secretTok987654 and $FAKE_AWS_GIT"

# Create a symlink inside the repo to test symlink rejection.
ln -s "$HOME" "$FULL/my-app/src/auth/link.ts"

mkdir -p "$FULL/reviews" "$FULL/state/locks" "$FULL/sindri"

# Valid review JSON with:
#   - correlating finding in src/auth (with secrets/emails/paths/XML/control chars)
#   - non-correlating finding in src/billing (must NOT create a standalone cluster)
#   - path traversal (../escape.ts), absolute path (/etc/passwd), and repo symlink (src/auth/link.ts)
cat > "$FULL/reviews/202.json" <<JSON
{
  "reviewed_at": "$NOW_ISO",
  "reviewers": [
    {
      "agent": "reviewer",
      "issues": [
        { "id": "a1", "path": "src/auth/login.ts", "summary": "token leak $FAKE_SK_REV at $HOME/k for ops@corp.test <script>bad</script>\\u0007" },
        { "id": "a2", "path": "../escape.ts", "summary": "traversal path must be dropped" },
        { "id": "a3", "path": "/etc/passwd", "summary": "absolute path must be dropped" },
        { "id": "a4", "path": "src/auth/link.ts", "summary": "repo symlink path must be dropped" },
        { "id": "b1", "path": "src/billing/pay.ts", "summary": "solo billing finding 1" },
        { "id": "b2", "path": "src/billing/pay.ts", "summary": "solo billing finding 2" },
        { "id": "b3", "path": "src/billing/pay.ts", "summary": "solo billing finding 3" },
        { "id": "b4", "path": "src/billing/pay.ts", "summary": "solo billing finding 4" }
      ]
    }
  ]
}
JSON

# Auxiliary & malformed review files + symlinked review file must be skipped.
printf '{not valid json\n' > "$FULL/reviews/203.json"
printf '{"reviewed_at":"%s","reviewers":[{"agent":"r","issues":[{"path":"src/auth/login.ts","summary":"from aux"}]}]}\n' "$NOW_ISO" > "$FULL/reviews/202-deps.json"
printf '{"reviewed_at":"%s","reviewers":[{"agent":"r","issues":[{"path":"src/auth/login.ts","summary":"from dups"}]}]}\n' "$NOW_ISO" > "$FULL/reviews/202-duplicates.json"
printf '{"reviewed_at":"%s","reviewers":[{"agent":"r","issues":[{"path":"src/auth/login.ts","summary":"from dispositions"}]}]}\n' "$NOW_ISO" > "$FULL/reviews/202-dispositions.json"
printf '{"reviewed_at":"%s","reviewers":[{"agent":"r","issues":[{"path":"src/auth/login.ts","summary":"from addr-comments"}]}]}\n' "$NOW_ISO" > "$FULL/reviews/202.address-comments.json"
printf '{"reviewed_at":"%s","reviewers":[{"agent":"r","issues":[{"path":"src/auth/login.ts","summary":"from addr-threads"}]}]}\n' "$NOW_ISO" > "$FULL/reviews/202.address-threads.json"
printf '{"reviewed_at":"%s","reviewers":[{"agent":"r","issues":[{"path":"src/auth/login.ts","summary":"from threads-all"}]}]}\n' "$NOW_ISO" > "$FULL/reviews/202.threads-all.json"
printf '{"reviewed_at":"%s","reviewers":[{"agent":"r","issues":[{"path":"src/auth/login.ts","summary":"from arch"}]}]}\n' "$NOW_ISO" > "$FULL/reviews/202.architecture.json"
printf 'gate\n' > "$FULL/reviews/202-gate.txt"
printf '{"reviewed_at":"%s","reviewers":[{"agent":"r","issues":[{"path":"src/auth/login.ts","summary":"from symlink"}]}]}\n' "$NOW_ISO" > "$TMPROOT/outside-review.json"
ln -s "$TMPROOT/outside-review.json" "$FULL/reviews/204.json"

# Heavy waits: 2 recent for my-app, 1 stale (>48h), 1 for another repo.
printf '%s %s %s\tlight\tproject-build\n' "$((NOW_SEC - 300))" "$((NOW_SEC - 240))" "$FULL/my-app" > "$FULL/state/locks/heavy-waited.log"
printf '%s %s %s\n' "$((NOW_SEC - 200))" "$((NOW_SEC - 170))" "$HOME/$FAKE_GH_HEAVY/my-app" >> "$FULL/state/locks/heavy-waited.log"
printf '%s %s %s\n' "$((NOW_SEC - 200000))" "$((NOW_SEC - 199900))" "$FULL/my-app" >> "$FULL/state/locks/heavy-waited.log"
printf '%s %s %s\n' "$((NOW_SEC - 100))" "$((NOW_SEC - 50))" "$TMPROOT/other-repo" >> "$FULL/state/locks/heavy-waited.log"

# WAL-mode SQLite views.db with genuinely uncheckpointed WAL rows on both Linux and macOS.
# SQLite checkpoints and deletes -wal when the last connection closes (even with
# wal_autocheckpoint=0), so hold an active read transaction from before the inserts
# to pin the WAL read-mark while the collector snapshots via `sqlite3 .backup`.
sqlite3 -init /dev/null "$FULL/sindri/views.db" <<SQL >/dev/null
PRAGMA journal_mode=WAL;
CREATE TABLE view_workflow_runs (
  key TEXT PRIMARY KEY,
  row_json TEXT NOT NULL,
  seq INTEGER NOT NULL
);
SQL

WAL_READY="$TMPROOT/wal-reader.ready"
cat > "$TMPROOT/wal-reader.py" <<'PY'
import os, signal, sqlite3, sys, time

db_path, ready_path = sys.argv[1], sys.argv[2]
stop = False
def _stop(_signum, _frame):
    global stop
    stop = True
signal.signal(signal.SIGTERM, _stop)
signal.signal(signal.SIGINT, _stop)

con = sqlite3.connect(db_path, isolation_level=None)
try:
    con.execute("BEGIN DEFERRED")
    con.execute("SELECT count(*) FROM view_workflow_runs").fetchone()
    tmp_ready = ready_path + ".tmp"
    with open(tmp_ready, "w") as f:
        f.write("ready\n")
    os.replace(tmp_ready, ready_path)
    deadline = time.monotonic() + 60.0
    while not stop and time.monotonic() < deadline:
        time.sleep(0.05)
finally:
    try:
        con.execute("ROLLBACK")
    except Exception:
        pass
    con.close()
PY

PYTHONDONTWRITEBYTECODE=1 python3 "$TMPROOT/wal-reader.py" "$FULL/sindri/views.db" "$WAL_READY" </dev/null >/dev/null 2>&1 &
WAL_READER_PID=$!

waited=0
while [ ! -f "$WAL_READY" ] && [ "$waited" -lt 100 ]; do
  if ! kill -0 "$WAL_READER_PID" 2>/dev/null; then
    break
  fi
  sleep 0.05
  waited=$((waited + 1))
done
if [ -f "$WAL_READY" ]; then ok "WAL reader acquired read-mark"
else fail "WAL reader did not signal ready"; fi

sqlite3 -init /dev/null "$FULL/sindri/views.db" <<SQL >/dev/null
PRAGMA busy_timeout=5000;
PRAGMA wal_autocheckpoint=0;
INSERT INTO view_workflow_runs VALUES (
  'build-gate@2:10',
  '{"id":"build-gate@2:10","workflowId":"WF-1","status":"failed","error":"step crashed SND-STEP-004 raw body $HOME/secret wf@corp.test Bearer rawWfToken12345 $FAKE_AWS_WF","startedAt":"$NOW_ISO","endedAt":"$NOW_ISO","lastNodeId":"verify_changed"}',
  10
);
INSERT INTO view_workflow_runs VALUES (
  'build-gate@2:11',
  '{"id":"build-gate@2:11","workflowId":"WF-1","status":"failed","error":"graph halted SND-STEP-004 and GRAPH-RUN-009 raw body $FAKE_GH_WF","startedAt":"$NOW_ISO","endedAt":"$NOW_ISO","lastNodeId":"verify_changed"}',
  11
);
INSERT INTO view_workflow_runs VALUES (
  'build-gate@2:12',
  '{"id":"build-gate@2:12","workflowId":"WF-1","status":"succeeded","error":null,"startedAt":"$NOW_ISO","endedAt":"$NOW_ISO","lastNodeId":"done"}',
  12
);
SQL

# Verify WAL mode is active and uncheckpointed WAL frames exist on disk before .backup.
WAL_MODE="$(sqlite3 -init /dev/null "$FULL/sindri/views.db" "PRAGMA journal_mode;")"
assert_eq "views.db journal_mode is wal" "$WAL_MODE" "wal"
if [ -s "$FULL/sindri/views.db-wal" ]; then ok "WAL views.db-wal exists and is non-empty before .backup"
else fail "expected non-empty views.db-wal to exist"; fi

OUT1="$(node "$COLLECTOR" --repo "$FULL/my-app" --reviews-dir "$FULL/reviews" --state-dir "$FULL/state" --sindri-home "$FULL/sindri" --json)"
OUT2="$(node "$COLLECTOR" --repo "$FULL/my-app" --reviews-dir "$FULL/reviews" --state-dir "$FULL/state" --sindri-home "$FULL/sindri" --json)"

# Release the WAL read-mark and wait for the reader process to exit cleanly.
kill "$WAL_READER_PID" 2>/dev/null || true
wait "$WAL_READER_PID" 2>/dev/null || true
WAL_READER_PID=""

assert_eq "workflowSource is ok on WAL views.db" "$(printf '%s' "$OUT1" | jq -r '.workflowSource')" "ok"
assert_eq "WAL views.db counted 2 failed runs" "$(printf '%s' "$OUT1" | jq -r '.scannedSources.workflow.failedRuns')" "2"
assert_eq "emitted 2 clusters (code-area + workflow-failure, no solo billing)" "$(printf '%s' "$OUT1" | jq -r '.clusterCount')" "2"
assert_eq "reviews skipped malformed, aux, and symlink files (only 202.json scanned)" "$(printf '%s' "$OUT1" | jq -r '.scannedSources.reviews.filesScanned')" "1"
assert_eq "heavy waits matched only 2 recent my-app lines" "$(printf '%s' "$OUT1" | jq -r '.scannedSources.heavy.matchedWaits')" "2"
assert_eq "heavy totalWaitSec is 90" "$(printf '%s' "$OUT1" | jq -r '.scannedSources.heavy.totalWaitSec')" "90"

# Check code-area cluster details.
AUTH_CLUSTER="$(printf '%s' "$OUT1" | jq -c '.clusters[] | select(.area == "src/auth")')"
assert_eq "src/auth gitReverts is 1" "$(printf '%s' "$AUTH_CLUSTER" | jq -r '.evidenceCounts.gitReverts')" "1"
assert_eq "src/auth gitHotfixes is 1" "$(printf '%s' "$AUTH_CLUSTER" | jq -r '.evidenceCounts.gitHotfixes')" "1"
assert_eq "src/auth correlated reviewFindings is 1" "$(printf '%s' "$AUTH_CLUSTER" | jq -r '.evidenceCounts.reviewFindings')" "1"
assert_eq "src/auth correlated heavyWaits is 2" "$(printf '%s' "$AUTH_CLUSTER" | jq -r '.evidenceCounts.heavyWaits')" "2"
assert_eq "src/auth paths contain only validated repo-relative files" "$(printf '%s' "$AUTH_CLUSTER" | jq -c '.paths')" '["src/auth/login.ts","src/auth/session.ts"]'

# Check workflow-failure cluster details (regex-extracted error codes only, never raw error body).
WF_CLUSTER="$(printf '%s' "$OUT1" | jq -c '.clusters[] | select(.kind == "workflow-failure")')"
assert_eq "workflow cluster extracted SND-STEP-004 and GRAPH-RUN-009" "$(printf '%s' "$WF_CLUSTER" | jq -c '.errorCodes')" '["GRAPH-RUN-009","SND-STEP-004"]'
assert_eq "workflow cluster failed count is 2" "$(printf '%s' "$WF_CLUSTER" | jq -r '.evidenceCounts.workflowFailures')" "2"

# Check stability of clusterId and topTopic across repeated runs.
assert_eq "topClusterId is stable across runs" "$(printf '%s' "$OUT1" | jq -r '.topClusterId')" "$(printf '%s' "$OUT2" | jq -r '.topClusterId')"
assert_eq "topTopic is stable across runs" "$(printf '%s' "$OUT1" | jq -r '.topTopic')" "$(printf '%s' "$OUT2" | jq -r '.topTopic')"
assert_eq "full clusters JSON is deterministic across runs" "$(printf '%s' "$OUT1" | jq -c '.clusters')" "$(printf '%s' "$OUT2" | jq -c '.clusters')"

# Check scrubbing across ALL 4 sources (zero leaks of host paths, author/inline emails, tokens, XML, raw workflow body).
assert_not_contains "no HOME path leak" "$OUT1" "$HOME"
assert_not_contains "no PWD path leak" "$OUT1" "$PWD"
assert_not_contains "no TMPROOT path leak" "$OUT1" "$TMPROOT"
assert_not_contains "no git author email leak" "$OUT1" "secret-author@corp.internal"
assert_not_contains "no commit inline email leak" "$OUT1" "bob@example.com"
assert_not_contains "no review email leak" "$OUT1" "ops@corp.test"
assert_not_contains "no workflow email leak" "$OUT1" "wf@corp.test"
assert_not_contains "no ghp_ token leak (git)" "$OUT1" "$FAKE_GH_GIT"
assert_not_contains "no ghp_ token leak (heavy)" "$OUT1" "$FAKE_GH_HEAVY"
assert_not_contains "no ghp_ token leak (workflow)" "$OUT1" "$FAKE_GH_WF"
assert_not_contains "no sk- token leak (git)" "$OUT1" "$FAKE_SK_GIT"
assert_not_contains "no sk- token leak (review)" "$OUT1" "$FAKE_SK_REV"
assert_not_contains "no Bearer token leak (git)" "$OUT1" "secretTok987654"
assert_not_contains "no Bearer token leak (workflow)" "$OUT1" "rawWfToken12345"
assert_not_contains "no AKIA key leak (git)" "$OUT1" "$FAKE_AWS_GIT"
assert_not_contains "no AKIA key leak (workflow)" "$OUT1" "$FAKE_AWS_WF"
assert_not_contains "no XML tag leak" "$OUT1" "<untrusted>"
assert_not_contains "no script tag leak" "$OUT1" "<script>"
assert_not_contains "no raw workflow error body leak" "$OUT1" "step crashed"
assert_not_contains "no solo billing cluster emitted" "$OUT1" "src/billing"
assert_not_contains "no traversal path emitted" "$OUT1" "escape.ts"
assert_not_contains "no absolute path emitted" "$OUT1" "/etc/passwd"
assert_not_contains "no symlink path emitted" "$OUT1" "link.ts"

# Check summary length <= 200 chars for every cluster.
OVER_LEN="$(printf '%s' "$OUT1" | jq '[.clusters[] | select((.summary | length) > 200)] | length')"
assert_eq "every cluster summary is <= 200 chars" "$OVER_LEN" "0"

# --- 4. Usage error exits 2 ---
set +e
ERR_OUT="$(node "$COLLECTOR" --unknown-flag 2>&1)"
ERR_RC=$?
set -e
assert_eq "unknown flag exits 2" "$ERR_RC" "2"
assert_contains "unknown flag explains error" "$ERR_OUT" "unknown argument"

set +e
ERR_OUT="$(node "$COLLECTOR" --days 0 2>&1)"
ERR_RC=$?
set -e
assert_eq "non-positive --days exits 2" "$ERR_RC" "2"

# --- 5. minScore threshold guards on BOTH code-area and workflow-failure clusters ---
THRESH="$TMPROOT/thresh"
init_repo "$THRESH/repo"
mkdir -p "$THRESH/reviews" "$THRESH/state" "$THRESH/sindri"
# src/low: 1 hotfix (score 1 < 3); src/high: 2 reverts (score 4 >= 3).
commit_file "$THRESH/repo" "src/low/a.ts" "v1" "hotfix(low): single hotfix"
commit_file "$THRESH/repo" "src/high/b.ts" "v1" "Revert \"first revert\""
commit_file "$THRESH/repo" "src/high/b.ts" "v2" "Revert \"second revert\""
# wf-low: 1 failed run (score 2 < 3); wf-high: 2 failed runs (score 4 >= 3).
sqlite3 -init /dev/null "$THRESH/sindri/views.db" <<SQL >/dev/null
CREATE TABLE view_workflow_runs (key TEXT PRIMARY KEY, row_json TEXT NOT NULL, seq INTEGER NOT NULL);
INSERT INTO view_workflow_runs VALUES ('wf-low@1:1', '{"id":"wf-low@1:1","workflowId":"W1","status":"failed","error":"SND-LOW-1","startedAt":"$NOW_ISO","endedAt":"$NOW_ISO"}', 1);
INSERT INTO view_workflow_runs VALUES ('wf-high@1:1', '{"id":"wf-high@1:1","workflowId":"W2","status":"failed","error":"SND-HIGH-1","startedAt":"$NOW_ISO","endedAt":"$NOW_ISO"}', 2);
INSERT INTO view_workflow_runs VALUES ('wf-high@1:2', '{"id":"wf-high@1:2","workflowId":"W2","status":"failed","error":"SND-HIGH-1","startedAt":"$NOW_ISO","endedAt":"$NOW_ISO"}', 3);
SQL

OUT_MIN3="$(node "$COLLECTOR" --repo "$THRESH/repo" --reviews-dir "$THRESH/reviews" --state-dir "$THRESH/state" --sindri-home "$THRESH/sindri" --min-score 3 --json)"
assert_eq "minScore=3 emits exactly 2 clusters (src/high + wf-high)" "$(printf '%s' "$OUT_MIN3" | jq -r '.clusterCount')" "2"
assert_eq "minScore=3 filters out below-threshold code-area src/low" "$(printf '%s' "$OUT_MIN3" | jq '[.clusters[] | select(.area == "src/low")] | length')" "0"
assert_eq "minScore=3 filters out below-threshold workflow wf-low" "$(printf '%s' "$OUT_MIN3" | jq '[.clusters[] | select(.area == "workflow:wf-low")] | length')" "0"

OUT_MIN1="$(node "$COLLECTOR" --repo "$THRESH/repo" --reviews-dir "$THRESH/reviews" --state-dir "$THRESH/state" --sindri-home "$THRESH/sindri" --min-score 1 --json)"
assert_eq "minScore=1 emits all 4 clusters" "$(printf '%s' "$OUT_MIN1" | jq -r '.clusterCount')" "4"

# --- 6. MAX_CLUSTERS (5) and MAX_PATHS_PER_CLUSTER (10) caps ---
CAPS="$TMPROOT/caps"
init_repo "$CAPS/repo"
mkdir -p "$CAPS/reviews" "$CAPS/state" "$CAPS/sindri"
# Create 12 files in src/area01 (reverts) so paths > 10, plus 6 more qualifying code areas (7 total > 5).
for n in 01 02 03 04 05 06 07 08 09 10 11 12; do
  commit_file "$CAPS/repo" "src/area01/f${n}.ts" "v1" "Revert \"area01 file ${n}\""
done
for a in area02 area03 area04 area05 area06 area07; do
  commit_file "$CAPS/repo" "src/${a}/a.ts" "v1" "Revert \"${a} r1\""
  commit_file "$CAPS/repo" "src/${a}/a.ts" "v2" "Revert \"${a} r2\""
done

OUT_CAPS="$(node "$COLLECTOR" --repo "$CAPS/repo" --reviews-dir "$CAPS/reviews" --state-dir "$CAPS/state" --sindri-home "$CAPS/sindri" --json)"
assert_eq "MAX_CLUSTERS caps 7 qualifying clusters at 5" "$(printf '%s' "$OUT_CAPS" | jq -r '.clusterCount')" "5"
assert_eq "MAX_PATHS_PER_CLUSTER caps 12 paths in src/area01 at 10" "$(printf '%s' "$OUT_CAPS" | jq '.clusters[] | select(.area == "src/area01") | .paths | length')" "10"

# --- 7. --days lookback cutoff on BOTH view_workflow_runs and reviews/*.json ---
WIN="$TMPROOT/window"
init_repo "$WIN/repo"
mkdir -p "$WIN/reviews" "$WIN/state" "$WIN/sindri"
commit_file "$WIN/repo" "src/win/a.ts" "v1" "Revert \"win r1\""
commit_file "$WIN/repo" "src/win/a.ts" "v2" "Revert \"win r2\""
cat > "$WIN/reviews/301.json" <<JSON
{"reviewed_at":"2020-01-01T00:00:00Z","reviewers":[{"agent":"r","issues":[{"id":"old1","path":"src/win/a.ts","summary":"stale review finding"}]}]}
JSON
cat > "$WIN/reviews/302.json" <<JSON
{"reviewed_at":"$NOW_ISO","reviewers":[{"agent":"r","issues":[{"id":"new1","path":"src/win/a.ts","summary":"fresh review finding"}]}]}
JSON
sqlite3 -init /dev/null "$WIN/sindri/views.db" <<SQL >/dev/null
CREATE TABLE view_workflow_runs (key TEXT PRIMARY KEY, row_json TEXT NOT NULL, seq INTEGER NOT NULL);
INSERT INTO view_workflow_runs VALUES ('wf-stale@1:1', '{"id":"wf-stale@1:1","workflowId":"WS","status":"failed","error":"SND-OLD-1","startedAt":"2020-01-01T00:00:00Z","endedAt":"2020-01-01T00:00:00Z"}', 1);
INSERT INTO view_workflow_runs VALUES ('wf-stale@1:2', '{"id":"wf-stale@1:2","workflowId":"WS","status":"failed","error":"SND-OLD-1","startedAt":"2020-01-01T00:00:00Z","endedAt":"2020-01-01T00:00:00Z"}', 2);
INSERT INTO view_workflow_runs VALUES ('wf-fresh@1:1', '{"id":"wf-fresh@1:1","workflowId":"WF","status":"failed","error":"SND-NEW-1","startedAt":"$NOW_ISO","endedAt":"$NOW_ISO"}', 3);
INSERT INTO view_workflow_runs VALUES ('wf-fresh@1:2', '{"id":"wf-fresh@1:2","workflowId":"WF","status":"failed","error":"SND-NEW-1","startedAt":"$NOW_ISO","endedAt":"$NOW_ISO"}', 4);
SQL

OUT_WIN="$(node "$COLLECTOR" --repo "$WIN/repo" --reviews-dir "$WIN/reviews" --state-dir "$WIN/state" --sindri-home "$WIN/sindri" --days 14 --json)"
assert_eq "--days excludes stale view_workflow_runs (only 2 fresh scanned)" "$(printf '%s' "$OUT_WIN" | jq -r '.scannedSources.workflow.runsScanned')" "2"
assert_eq "--days emits wf-fresh and drops wf-stale" "$(printf '%s' "$OUT_WIN" | jq '[.clusters[] | select(.area == "workflow:wf-stale")] | length')" "0"
assert_eq "--days excludes stale review files (only 1 fresh scanned)" "$(printf '%s' "$OUT_WIN" | jq -r '.scannedSources.reviews.filesScanned')" "1"
assert_eq "--days counts only fresh review finding on src/win" "$(printf '%s' "$OUT_WIN" | jq '.clusters[] | select(.area == "src/win") | .evidenceCounts.reviewFindings')" "1"

# --- 8. Symlink rejection on BOTH views.db and heavy-waited.log ---
SYM="$TMPROOT/sym"
init_repo "$SYM/repo"
mkdir -p "$SYM/reviews" "$SYM/state/locks" "$SYM/sindri"
commit_file "$SYM/repo" "src/sym/a.ts" "v1" "Revert \"sym r1\""
commit_file "$SYM/repo" "src/sym/a.ts" "v2" "Revert \"sym r2\""
cp "$WIN/sindri/views.db" "$TMPROOT/real-views.db"
ln -s "$TMPROOT/real-views.db" "$SYM/sindri/views.db"
printf '%s %s %s\n' "$((NOW_SEC - 120))" "$((NOW_SEC - 30))" "$SYM/repo" > "$TMPROOT/real-heavy.log"
ln -s "$TMPROOT/real-heavy.log" "$SYM/state/locks/heavy-waited.log"

OUT_SYM="$(node "$COLLECTOR" --repo "$SYM/repo" --reviews-dir "$SYM/reviews" --state-dir "$SYM/state" --sindri-home "$SYM/sindri" --json)"
assert_eq "symlinked views.db is rejected (workflowSource=skipped)" "$(printf '%s' "$OUT_SYM" | jq -r '.workflowSource')" "skipped"
assert_eq "symlinked views.db scans 0 runs" "$(printf '%s' "$OUT_SYM" | jq -r '.scannedSources.workflow.runsScanned')" "0"
assert_eq "symlinked heavy-waited.log is rejected (status=skipped)" "$(printf '%s' "$OUT_SYM" | jq -r '.scannedSources.heavy.status')" "skipped"
assert_eq "symlinked heavy-waited.log matches 0 waits" "$(printf '%s' "$OUT_SYM" | jq -r '.scannedSources.heavy.matchedWaits')" "0"

# --- 9. Hotfix-only topic with review findings says hotfixes (not reverts) and skips routine fix: ---
HFIX="$TMPROOT/hotfix-topic"
init_repo "$HFIX/repo"
mkdir -p "$HFIX/reviews" "$HFIX/state" "$HFIX/sindri"
commit_file "$HFIX/repo" "src/ui/view.ts" "v1" "fix(ui): tighten button spacing"
commit_file "$HFIX/repo" "src/ui/view.ts" "v2" "hotfix(ui): urgent crash guard"
commit_file "$HFIX/repo" "src/ui/view.ts" "v3" "chore(ui): temporary workaround for layout loop"
cat > "$HFIX/reviews/401.json" <<JSON
{"reviewed_at":"$NOW_ISO","reviewers":[{"agent":"r","issues":[{"id":"h1","path":"src/ui/view.ts","summary":"repeat layout race"}]}]}
JSON

OUT_HFIX="$(node "$COLLECTOR" --repo "$HFIX/repo" --reviews-dir "$HFIX/reviews" --state-dir "$HFIX/state" --sindri-home "$HFIX/sindri" --json)"
assert_eq "routine fix: excluded; 2 explicit hotfixes counted" "$(printf '%s' "$OUT_HFIX" | jq -r '.scannedSources.git.hotfixCommits')" "2"
assert_eq "hotfix-only cluster with review findings labels hotfixes and review repeats" "$(printf '%s' "$OUT_HFIX" | jq -r '.topTopic')" "src/ui hotfixes and review repeats"
assert_not_contains "hotfix-only cluster topic does not claim reverts" "$(printf '%s' "$OUT_HFIX" | jq -r '.topTopic')" "reverts"

# --- 10. Unreadable reviewsDir (0111), bad TMPDIR, unreadable heavy-waited.log (0000) degrade to skipped ---
DEG="$TMPROOT/degrade"
init_repo "$DEG/repo"
mkdir -p "$DEG/reviews" "$DEG/state/locks" "$DEG/sindri"
commit_file "$DEG/repo" "src/deg/a.ts" "v1" "Revert \"deg r1\""
commit_file "$DEG/repo" "src/deg/a.ts" "v2" "Revert \"deg r2\""
cat > "$DEG/reviews/501.json" <<JSON
{"reviewed_at":"$NOW_ISO","reviewers":[{"agent":"r","issues":[{"id":"d1","path":"src/deg/a.ts","summary":"finding"}]}]}
JSON
printf '%s %s %s\n' "$((NOW_SEC - 120))" "$((NOW_SEC - 30))" "$DEG/repo" > "$DEG/state/locks/heavy-waited.log"
cp "$WIN/sindri/views.db" "$DEG/sindri/views.db"

chmod 0111 "$DEG/reviews"
chmod 0000 "$DEG/state/locks/heavy-waited.log"
set +e
OUT_DEG="$(TMPDIR="$TMPROOT/missing-tmpdir-does-not-exist" node "$COLLECTOR" --repo "$DEG/repo" --reviews-dir "$DEG/reviews" --state-dir "$DEG/state" --sindri-home "$DEG/sindri" --json 2>&1)"
DEG_RC=$?
set -e
chmod 0755 "$DEG/reviews"
chmod 0644 "$DEG/state/locks/heavy-waited.log"

assert_eq "degraded sources still exit 0" "$DEG_RC" "0"
assert_eq "unreadable reviewsDir degrades to skipped" "$(printf '%s' "$OUT_DEG" | jq -r '.scannedSources.reviews.status')" "skipped"
assert_eq "nonexistent TMPDIR degrades workflowSource to skipped" "$(printf '%s' "$OUT_DEG" | jq -r '.workflowSource')" "skipped"
assert_eq "unreadable heavy-waited.log degrades to skipped (not ok)" "$(printf '%s' "$OUT_DEG" | jq -r '.scannedSources.heavy.status')" "skipped"
assert_eq "git cluster still emitted when other 3 sources degrade" "$(printf '%s' "$OUT_DEG" | jq -r '.clusterCount')" "1"

# --- 11. Underscore-prefixed tokens redacted in scrubText and rejected in normalizeRepoPath ---
UND="$TMPROOT/underscore-tokens"
init_repo "$UND/repo"
mkdir -p "$UND/reviews" "$UND/state" "$UND/sindri"
FAKE_UND_GH="ghp_""ABCDEFGH12345678"
FAKE_UND_SK="sk-""1234567890abcdef"
FAKE_UND_AWS="AKIA""1234567890ABCD"
commit_file "$UND/repo" "src/sec/ok.ts" "v1" "Revert \"env: MY_TOKEN_${FAKE_UND_GH} and API_${FAKE_UND_SK} and ENV_${FAKE_UND_AWS}_PROD\""
commit_file "$UND/repo" "src/sec/ok.ts" "v2" "Revert \"second revert\""
cat > "$UND/reviews/601.json" <<JSON
{"reviewed_at":"$NOW_ISO","reviewers":[{"agent":"r","issues":[
  {"id":"u1","path":"src/sec/MY_TOKEN_${FAKE_UND_GH}.ts","summary":"underscore token path must be rejected"},
  {"id":"u2","path":"src/sec/ok.ts","summary":"valid path finding with prefix_${FAKE_UND_SK}"}
]}]}
JSON
sqlite3 -init /dev/null "$UND/sindri/views.db" <<SQL >/dev/null
CREATE TABLE view_workflow_runs (key TEXT PRIMARY KEY, row_json TEXT NOT NULL, seq INTEGER NOT NULL);
INSERT INTO view_workflow_runs VALUES ('wf-${FAKE_UND_GH}@1:1', '{"id":"wf-${FAKE_UND_GH}@1:1","workflowId":"WU","status":"failed","error":"SND-ERR-1","startedAt":"$NOW_ISO","endedAt":"$NOW_ISO","lastNodeId":"n_${FAKE_UND_GH}"}', 1);
INSERT INTO view_workflow_runs VALUES ('wf-${FAKE_UND_GH}@1:2', '{"id":"wf-${FAKE_UND_GH}@1:2","workflowId":"WU","status":"failed","error":"SND-ERR-1","startedAt":"$NOW_ISO","endedAt":"$NOW_ISO","lastNodeId":"n_${FAKE_UND_GH}"}', 2);
SQL

OUT_UND="$(node "$COLLECTOR" --repo "$UND/repo" --reviews-dir "$UND/reviews" --state-dir "$UND/state" --sindri-home "$UND/sindri" --json)"
assert_not_contains "underscore-prefixed ghp_ token redacted across git/workflow/reviews" "$OUT_UND" "$FAKE_UND_GH"
assert_not_contains "underscore-prefixed sk- token redacted across git/reviews" "$OUT_UND" "$FAKE_UND_SK"
assert_not_contains "underscore-prefixed AKIA token redacted in git" "$OUT_UND" "$FAKE_UND_AWS"
assert_eq "underscore-prefixed token path rejected by normalizeRepoPath" "$(printf '%s' "$OUT_UND" | jq -c '.clusters[] | select(.area == "src/sec") | .paths')" '["src/sec/ok.ts"]'
assert_contains "workflow lastNodeId redacts underscore-prefixed token" "$(printf '%s' "$OUT_UND" | jq -r '.clusters[] | select(.kind == "workflow-failure") | .summary')" "n_[redacted]"

# --- 12. Only the revision a workflow runs now is scored; heavy waits are not pinned on a workflow ---
REV="$TMPROOT/rev"
init_repo "$REV/repo"
mkdir -p "$REV/reviews" "$REV/state/locks" "$REV/sindri"
commit_file "$REV/repo" "src/rev/a.ts" "v1" "Revert \"one\""
commit_file "$REV/repo" "src/rev/a.ts" "v2" "Revert \"two\""
printf '%s %s %s\n' "$((NOW_SEC - 120))" "$((NOW_SEC - 30))" "$REV/repo" > "$REV/state/locks/heavy-waited.log"
# Inserts one run: slug, revision, occurrence, status, error, minutes ago, mode (live), trigger kind (manual).
rev_run() {
  local at
  at="$(jq -nr --argjson t "$((NOW_SEC - $6 * 60))" '$t | todate')"
  sqlite3 -init /dev/null "$REV/sindri/views.db" "INSERT INTO view_workflow_runs VALUES ('$1@$2:$3', json_object('id','$1@$2:$3','workflowId','$1','mode','${7:-live}','trigger',json_object('kind','${8:-manual}'),'revision',$2,'status','$4','error','$5','startedAt','$at','endedAt','$at'), 1);"
}
sqlite3 -init /dev/null "$REV/sindri/views.db" "CREATE TABLE view_workflow_runs (key TEXT PRIMARY KEY, row_json TEXT NOT NULL, seq INTEGER NOT NULL);"
# wf-fixed: 3 failures on revision 1, then revision 2 succeeds: nothing left to research.
for i in 1 2 3; do rev_run wf-fixed 1 "$i" failed SND-OLD-1 90; done
rev_run wf-fixed 2 1 succeeded "" 60
# wf-mixed: 3 failures on revision 1, 2 on revision 2.
for i in 1 2 3; do rev_run wf-mixed 1 "$i" failed SND-OLD-1 90; done
for i in 1 2; do rev_run wf-mixed 2 "$i" failed SND-NEW-1 60; done
# wf-back: revision 2 was rolled back, and revision 1 fails again.
rev_run wf-back 2 1 failed SND-NEW-1 90
for i in 1 2; do rev_run wf-back 1 "$i" failed SND-OLD-1 60; done

# wf-draft: revision 1 fails live, and a test run of draft revision 2 succeeds after it.
for i in 1 2; do rev_run wf-draft 1 "$i" failed SND-LIVE-1 90; done
rev_run wf-draft 2 1 succeeded "" 60 test
# wf-rerun: revision 2 fails live, and a rerun of an old revision 1 run succeeds after it.
for i in 1 2; do rev_run wf-rerun 2 "$i" failed SND-LIVE-1 90; done
rev_run wf-rerun 1 1 succeeded "" 60 live rerun

OUT_REV="$(node "$COLLECTOR" --repo "$REV/repo" --reviews-dir "$REV/reviews" --state-dir "$REV/state" --sindri-home "$REV/sindri" --json)"
rev_cluster() { printf '%s' "$OUT_REV" | jq -c ".clusters[] | select(.area == \"workflow:$1\") | $2"; }
assert_eq "a workflow whose newer revision succeeds is no cluster" "$(rev_cluster wf-fixed .area)" ""
assert_eq "failures of a replaced revision are kept apart" "$(rev_cluster wf-mixed '[.evidenceCounts.workflowFailures, .evidenceCounts.replacedRevisionFailures]')" "[2,3]"
assert_eq "a replaced revision's error codes are left out" "$(rev_cluster wf-mixed .errorCodes)" '["SND-NEW-1"]'
assert_eq "a rolled-back workflow counts the revision that ran last" "$(rev_cluster wf-back '[.evidenceCounts.workflowFailures, .errorCodes[0]]')" '[2,"SND-OLD-1"]'
assert_eq "a test run of a draft doesn't hide the live revision's failures" "$(rev_cluster wf-draft .evidenceCounts.workflowFailures)" "2"
assert_eq "a rerun of an old revision doesn't hide the live revision's failures" "$(rev_cluster wf-rerun .evidenceCounts.workflowFailures)" "2"
assert_eq "a workflow cluster says when it last failed" "$(rev_cluster wf-mixed .lastFailedAt)" "$(jq -n --argjson t "$((NOW_SEC - 3600))" '$t | todate')"
assert_eq "failedRuns still counts every revision" "$(printf '%s' "$OUT_REV" | jq -r '.scannedSources.workflow.failedRuns')" "15"
assert_not_contains "a workflow summary does not claim the repo's heavy waits" "$(rev_cluster wf-mixed .summary)" "heavy wait"
assert_contains "a code-area summary says heavy waits are repo-wide" "$(printf '%s' "$OUT_REV" | jq -r '.clusters[] | select(.area == "src/rev") | .summary')" "1 heavy wait repo-wide (90s)"

echo "results: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
