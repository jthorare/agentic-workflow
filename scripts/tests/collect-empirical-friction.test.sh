#!/usr/bin/env bash
# Hermetic tests for scripts/collect-empirical-friction.mjs.
# Bash 3.2 compatible (macOS /bin/bash). Never touches real $HOME or ~/.agentic-workflow.
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
COLLECTOR="$HERE/../collect-empirical-friction.mjs"
PASS=0
FAIL=0

TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/collect-friction-test.XXXXXX")"
trap 'rm -rf "$TMPROOT"' EXIT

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
printf '{"reviewed_at":"%s","reviewers":[{"agent":"r","issues":[{"path":"src/auth/login.ts","summary":"from symlink"}]}]}\n' "$NOW_ISO" > "$TMPROOT/outside-review.json"
ln -s "$TMPROOT/outside-review.json" "$FULL/reviews/204.json"

# Heavy waits: 2 recent for my-app, 1 stale (>48h), 1 for another repo.
printf '%s %s %s\n' "$((NOW_SEC - 300))" "$((NOW_SEC - 240))" "$FULL/my-app" > "$FULL/state/locks/heavy-waited.log"
printf '%s %s %s\n' "$((NOW_SEC - 200))" "$((NOW_SEC - 170))" "$HOME/$FAKE_GH_HEAVY/my-app" >> "$FULL/state/locks/heavy-waited.log"
printf '%s %s %s\n' "$((NOW_SEC - 200000))" "$((NOW_SEC - 199900))" "$FULL/my-app" >> "$FULL/state/locks/heavy-waited.log"
printf '%s %s %s\n' "$((NOW_SEC - 100))" "$((NOW_SEC - 50))" "$TMPROOT/other-repo" >> "$FULL/state/locks/heavy-waited.log"

# WAL-mode SQLite views.db with uncheckpointed WAL rows (wal_autocheckpoint=0).
sqlite3 -noinit "$FULL/sindri/views.db" <<SQL >/dev/null
PRAGMA journal_mode=WAL;
PRAGMA wal_autocheckpoint=0;
CREATE TABLE view_workflow_runs (
  key TEXT PRIMARY KEY,
  row_json TEXT NOT NULL,
  seq INTEGER NOT NULL
);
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

# Verify WAL file exists on disk (proving WAL mode was active).
if [ -f "$FULL/sindri/views.db-wal" ]; then ok "WAL views.db-wal exists before .backup"
else fail "expected views.db-wal to exist"; fi

OUT1="$(node "$COLLECTOR" --repo "$FULL/my-app" --reviews-dir "$FULL/reviews" --state-dir "$FULL/state" --sindri-home "$FULL/sindri" --json)"
OUT2="$(node "$COLLECTOR" --repo "$FULL/my-app" --reviews-dir "$FULL/reviews" --state-dir "$FULL/state" --sindri-home "$FULL/sindri" --json)"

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

echo "results: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
