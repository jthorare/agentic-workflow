#!/usr/bin/env bash
# skills/_shared/scripts/review-threads.sh and readiness-observe.sh (issue 5222, position 04).
# review-threads.sh: prChampion and addressReview read reviewThreads(first:100) with no cursor, so an open thread past
# the 100th was never seen and the PR looked clean. The script reads every page and fails when a read fails.
# readiness-observe.sh: prChampion and shipRelease print Sindri's readiness decision next to their own gates. Observe
# only: it never gates, never writes to the PR, and a missing or failing sindri is one 'unavailable' line, exit 0.
# Runs on bash 3.2 (the macos-15 runner).
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
THREADS="$ROOT/skills/_shared/scripts/review-threads.sh"
OBSERVE="$ROOT/skills/_shared/scripts/readiness-observe.sh"
T="$(mktemp -d "${TMPDIR:-/tmp}/aw-pr-review-reads.XXXXXX")"
trap 'rm -rf "$T"' EXIT
passes=0; fails=0
ok()  { passes=$((passes + 1)); echo "PASS: $1"; }
bad() { fails=$((fails + 1)); echo "FAIL: $1"; }
expect() { if [ "$2" = "$3" ]; then ok "$1"; else bad "$1: got '$2', want '$3'"; fi; }

BIN="$T/bin"; mkdir -p "$BIN"
# Stub gh: records every call; 'api graphql' prints $T/gh-pages.json (an array of pages, as --slurp does) or fails.
cat > "$BIN/gh" <<'EOF'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "$STUB_DIR/gh-calls.txt"
[ -n "${GH_FAIL:-}" ] && { echo "HTTP 502" >&2; exit 1; }
cat "$STUB_DIR/gh-pages.json"
EOF
# Stub sindri: prints $STUB_DIR/sindri-out.txt, exits $SINDRI_EXIT.
cat > "$BIN/sindri" <<'EOF'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "$STUB_DIR/sindri-calls.txt"
cat "$STUB_DIR/sindri-out.txt"
exit "${SINDRI_EXIT:-0}"
EOF
chmod +x "$BIN/gh" "$BIN/sindri"
export STUB_DIR="$T" PATH="$BIN:$PATH"

# --- review-threads.sh ---------------------------------------------------------------------------
# Page 1: 100 resolved threads. Page 2: one open thread, the 101st.
node() { printf '{"id":"T%s","isResolved":%s,"isOutdated":false,"path":"a.txt","line":1,"originalLine":1,"comments":{"totalCount":1,"nodes":[{"databaseId":%s,"body":"b","createdAt":"2026-12-01T00:00:00Z","author":{"__typename":"User","login":"someone"}}]}}' "$1" "$2" "$1"; }
page() { printf '{"data":{"repository":{"pullRequest":{"reviewThreads":{"pageInfo":{"hasNextPage":%s,"endCursor":"c%s"},"nodes":[%s]}}}}}' "$1" "$2" "$3"; }
first=""; i=1
while [ "$i" -le 100 ]; do first="$first${first:+,}$(node "$i" true)"; i=$((i + 1)); done
printf '[%s,%s]' "$(page true 1 "$first")" "$(page false 2 "$(node 101 false)")" > "$T/gh-pages.json"

out="$(bash "$THREADS" acme/widgets 7 2> "$T/err")"; code=$?
expect "two pages read: exit 0" "$code" "0"
expect "all 101 threads come back" "$(printf '%s' "$out" | jq length)" "101"
expect "the open thread past 100 is in the list" "$(printf '%s' "$out" | jq -r '[.[] | select(.isResolved | not) | .id] | join(",")')" "T101"
call="$(cat "$T/gh-calls.txt")"
case "$call" in *"--paginate"*"--slurp"*) ok "gh pages with --paginate --slurp" ;; *) bad "gh pages with --paginate --slurp: $call" ;; esac
case "$call" in *'$endCursor'*pageInfo*hasNextPage*endCursor*) ok "the query carries the cursor and pageInfo" ;; *) bad "the query carries the cursor and pageInfo: $call" ;; esac
case "$call" in *"owner=acme"*"name=widgets"*"number=7"*) ok "owner, name and number are passed as variables" ;; *) bad "owner, name and number are passed as variables: $call" ;; esac

GH_FAIL=1 bash "$THREADS" acme/widgets 7 > "$T/failed.out" 2> "$T/err"; code=$?
expect "a failed read is exit 1" "$code" "1"
expect "a failed read prints no list (never an empty one)" "$(cat "$T/failed.out")" ""
bash "$THREADS" acme 7 > /dev/null 2>&1; expect "a repo without owner/name is usage, exit 2" "$?" "2"
bash "$THREADS" acme/widgets x > /dev/null 2>&1; expect "a non-number PR is usage, exit 2" "$?" "2"

# --- readiness-observe.sh ------------------------------------------------------------------------
: > "$T/gh-calls.txt"
LINK="https://github.com/acme/widgets/pull/7"
HELD='{"decision":{"ready":false,"head":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","holds":[{"code":"REVIEW-RECEIPT-UNAVAILABLE"},{"code":"THREADS-UNRESOLVED"}]},"recorded":true}'
printf '%s' "$HELD" > "$T/sindri-out.txt"
line="$(SINDRI_EXIT=1 bash "$OBSERVE" "$LINK" "$T/obs/7-readiness.json")"; code=$?
expect "held prints the codes" "$line" "readiness (observe): held at aaaaaaa: REVIEW-RECEIPT-UNAVAILABLE, THREADS-UNRESOLVED"
expect "held is still exit 0 (observe only)" "$code" "0"
expect "the decision is saved" "$(jq -r .decision.ready "$T/obs/7-readiness.json")" "false"
expect "sindri was asked once, with --json" "$(cat "$T/sindri-calls.txt")" "review readiness $LINK --json"

printf '%s' '{"decision":{"ready":true,"head":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb","holds":[]},"recorded":false}' > "$T/sindri-out.txt"
expect "ready prints ready" "$(SINDRI_EXIT=0 bash "$OBSERVE" "$LINK" "$T/obs/r.json")" "readiness (observe): ready at bbbbbbb"

printf 'SND-FORGE-002 AW-FORGE-002: host is not in the forge hosts' > "$T/sindri-out.txt"
line="$(SINDRI_EXIT=2 bash "$OBSERVE" "$LINK" "$T/obs/e.json" 2>&1)"; code=$?
expect "a sindri error is one unavailable line" "$line" "readiness (observe): unavailable (sindri exit 2)"
expect "a sindri error is exit 0" "$code" "0"

NOSINDRI="$T/nosindri"; mkdir -p "$NOSINDRI"; for t in bash jq cat mkdir head cut tr sed dirname printf; do p="$(command -v "$t")"; [ -n "$p" ] && ln -sf "$p" "$NOSINDRI/$t"; done
line="$(PATH="$NOSINDRI" bash "$OBSERVE" "$LINK" "$T/obs/n.json" 2>&1)"; code=$?
expect "no sindri on PATH is one unavailable line" "$line" "readiness (observe): unavailable (sindri not installed)"
expect "no sindri is exit 0" "$code" "0"
expect "observing never calls gh" "$(wc -l < "$T/gh-calls.txt" | tr -d ' ')" "0"

# --- the skills call the scripts and no longer cap at 100 --------------------------------------
for s in prChampion addressReview; do
  f="$ROOT/skills/$s/SKILL.md"
  if grep -q 'reviewThreads(first:100)' "$f"; then bad "$s no longer reads reviewThreads(first:100)"; else ok "$s no longer reads reviewThreads(first:100)"; fi
  if grep -q 'scripts/review-threads.sh' "$f"; then ok "$s calls review-threads.sh"; else bad "$s calls review-threads.sh"; fi
done
for s in prChampion shipRelease; do
  if grep -q 'scripts/readiness-observe.sh' "$ROOT/skills/$s/SKILL.md"; then ok "$s calls readiness-observe.sh"; else bad "$s calls readiness-observe.sh"; fi
done

echo "pr-review-reads: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
