#!/usr/bin/env bash
# Hermetic tests for scripts/collect-longitudinal-trends.mjs: a scratch repo with dated commits, a live WAL views.db,
# synthetic lock waits and reviews. Bash 3.2 compatible. Never touches the real $HOME or ~/.agentic-workflow.
set -euo pipefail
command -v sqlite3 >/dev/null 2>&1 || { echo "sqlite3 is missing: install it to run this suite" >&2; exit 1; }
root=$(cd "$(dirname "$0")/../.." && pwd)
work=$(mktemp -d "${TMPDIR:-/tmp}/trends-test.XXXXXX")
holder=""
cleanup() {
  [ -z "$holder" ] || { kill "$holder" 2>/dev/null || true; wait "$holder" 2>/dev/null || true; }
  rm -rf "$work"
}
trap cleanup EXIT
work=$(cd "$work" && pwd -P)
mkdir -p "$work/home" "$work/state/locks" "$work/sindri" "$work/reviews" "$work/tmp"
export HOME="$work/home" AW_STATE_DIR="$work/state" AW_SINDRI_HOME="$work/sindri" TMPDIR="$work/tmp"
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_SYSTEM=/dev/null
unset AW_DIR || true

pass=0; failed=0
ok() { pass=$((pass + 1)); echo "  ok   $1"; }
bad() { failed=$((failed + 1)); echo "  FAIL $1"; }
# check <name> <json> <jq condition>
check() {
  if printf '%s' "$2" | jq -e "$3" >/dev/null 2>&1; then ok "$1"
  else bad "$1: $3"; printf '%s' "$2" | jq -c "${4:-.signals}" 2>/dev/null | head -c 1500 | sed 's/^/       | /' || true; fi
}
collect() { node "$root/scripts/collect-longitudinal-trends.mjs" --repo "$repo" --reviews-dir "$work/reviews" --json "$@"; }
epoch_iso() { node -e 'console.log(new Date(Date.now() - Number(process.argv[1]) * 3600e3).toISOString())' "$1"; }

repo="$work/src-root/demo-app"
mkdir -p "$repo"
git -C "$repo" init -q
git -C "$repo" config user.name "Test Dev"
git -C "$repo" config user.email "secret-author@corp.internal"
# commit <hours ago> <subject>: commits everything in the work tree
commit() {
  local at; at=$(epoch_iso "$1")
  git -C "$repo" add -A
  GIT_AUTHOR_DATE="$at" GIT_COMMITTER_DATE="$at" git -C "$repo" commit -q --allow-empty -m "$2"
}
skill() { mkdir -p "$repo/skills/$1"; printf '%s\n' "$2" > "$repo/skills/$1/SKILL.md"; }

echo "== an empty machine =="
git -C "$repo" commit -q --allow-empty -m "feat: start" --date "$(epoch_iso 1)"
out=$(AW_STATE_DIR="$work/none" AW_SINDRI_HOME="$work/none" node "$root/scripts/collect-longitudinal-trends.mjs" --repo "$repo" --reviews-dir "$work/none" --json)
check "missing sources are skipped, not errors" "$out" '.sources | .git.status == "ok" and .sindri.status == "skipped" and .heavy.status == "skipped" and .reviews.status == "skipped"' .sources
check "no data gives no signals" "$out" '.signalCount == 0 and .topSignalId == null and .signals == []'
out=$(node "$root/scripts/collect-longitudinal-trends.mjs" --repo "$work/tmp" --json)
check "a folder without git is skipped" "$out" '.sources.git.status == "skipped" and .autonomy.throughput == null and .guidance == null' .sources

echo "== flags =="
refuses() { local rc=0; collect "$@" >"$work/o" 2>"$work/e" || rc=$?; if [ "$rc" = 2 ] && [ ! -s "$work/o" ] && [ -s "$work/e" ]; then ok "exit 2: $*"; else bad "exit 2: $* (rc $rc)"; fi; }
refuses --days 0
refuses --days 9999
refuses --days 1 --delta-hours 24
refuses --delta-hours x
refuses --nope
if grep -q '^usage:' <<< "$(collect --help)"; then ok "--help"; else bad "--help"; fi

echo "== full fixture =="
rm -rf "$repo/.git"; git -C "$repo" init -q
git -C "$repo" config user.name "Test Dev"; git -C "$repo" config user.email "secret-author@corp.internal"
mkdir -p "$repo/.agents/rules" "$repo/src/Auth" "$repo/docs"
printf 'map\n' > "$repo/AGENTS.md"
printf -- '---\nglobs:\n  - "src/**/*.{cs,ts}"\n---\n# Code rule\n' > "$repo/.agents/rules/code.md"
printf -- '---\nglobs:\n  - "docs/*"\n---\n# Docs rule\n' > "$repo/.agents/rules/docs.md"
skill alpha "uses beta"; skill beta "b"; skill self-only "self-only says self-only"
commit 1200 "feat: before the window"
for i in 1 2 3 4; do echo "$i" > "$repo/src/Auth/Login.cs"; commit $((600 - i)) "fix: login $i (#$i)"; done
echo r > "$repo/src/Auth/Login.cs"; commit 100 'Revert "fix: login 4" (#5)'
echo w > "$repo/docs/a.md"; commit 90 "fix: the revert watch skips a closed card"
echo x > "$repo/docs/a.md"; commit 80 "feat: a rollback flag for the board"
head -c 11000 /dev/zero | tr '\0' 'a' > "$repo/AGENTS.md"
head -c 26000 /dev/zero | tr '\0' 'b' > "$repo/skills/beta/SKILL.md"
echo "the self-only skill is listed here" > "$repo/docs/list.md"
commit 30 "docs: more guidance"
echo y > "$repo/src/Auth/Login.cs"; commit 2 "fix(auth): login again (#6)"
git -C "$repo" checkout -q -b side HEAD~1; echo z > "$repo/src/Auth/Side.cs"; commit 2 "feat: side"
git -C "$repo" checkout -q -; at=$(epoch_iso 1)
GIT_AUTHOR_DATE="$at" GIT_COMMITTER_DATE="$at" git -C "$repo" merge -q --no-ff side -m "Merge pull request #7 from org/side"

now=$(date +%s)
tree="$repo/.claude/worktrees/wf-build-gate-2-99-fix"
{
  echo "$((now - 7200)) $((now - 3600)) $tree"            # 1 h inside session A
  echo "$((now - 5400)) $((now - 3600)) $tree/src	light	project-build"   # parallel wait in the same session: not counted twice
  echo "$((now - 90000)) $((now - 89990)) $repo"          # the period before
  echo "$((now - 600)) $((now - 300)) /private/secret-client/other-app"
  echo "not a wait"
} > "$work/state/locks/heavy-waited.log"

AKIA_FAKE="AKIA$(printf 'Q%.0s' 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16)"
review() { # <file> <hours ago> <pr> <issues json>
  printf '{"pr":%s,"reviewed_at":"%s","reviewers":[{"issues":%s}]}' "$3" "$(epoch_iso "$2")" "$4" > "$work/reviews/$1"
}
twelve=$(node -e 'console.log(JSON.stringify(Array.from({length:12},(_,i)=>({id:"f"+i,path:"src/Auth/Login.cs",severity:i<3?"blocking":"issue",summary:"s"+i}))))')
review 1.json 5 1 "$twelve"
review 1-again.json 3 1 "$twelve"      # the same findings reviewed again
review 2.json 600 2 '[{"id":"old","path":"docs/a.md","summary":"old"},{"id":"x","path":"../../etc/passwd","summary":"out"}]'
review 3.json 2000 3 '[{"id":"ancient","path":"src/Auth/Login.cs","summary":"outside the window"}]'
review 1-deps.json 1 1 "$twelve"       # auxiliary
echo '{"reviewers":' > "$work/reviews/broken.json"

# A writer keeps its connection and an open read transaction, so the rows stay in the WAL. After the collector ran it
# writes again with no busy timeout: a lock left behind by the collector would fail that write.
cat > "$work/hold.py" <<'PY'
import json, os, sqlite3, sys, time
home, repo, tree, secret = sys.argv[1:5]
now = time.time()
iso = lambda hours: time.strftime("%Y-%m-%dT%H:%M:%S.0000000Z", time.gmtime(now - hours * 3600))
db = sqlite3.connect(os.path.join(home, "views.db"), isolation_level=None, timeout=0)
assert db.execute("PRAGMA journal_mode=WAL").fetchone()[0] == "wal"
db.execute("PRAGMA wal_autocheckpoint=0")
for t in ("view_workflow_runs", "view_launches"):
    db.execute(f"CREATE TABLE {t}(key TEXT PRIMARY KEY, row_json TEXT NOT NULL, seq INTEGER NOT NULL)")
reader = sqlite3.connect(os.path.join(home, "views.db"), isolation_level=None)
reader.execute("BEGIN"); reader.execute("SELECT count(*) FROM view_launches").fetchone()
def put(table, key, **row):
    db.execute(f"INSERT INTO {table} VALUES(?, ?, 1)", (key, json.dumps(row)))
def run(n, slug, status, start, end, error=None, revision=1):
    put("view_workflow_runs", f"{slug}@{revision}:{n}", revision=revision, status=status, startedAt=iso(start), endedAt=None if end is None else iso(end), error=error)
n = 0
for hours in (240, 200, 60, 4):                                        # survived more than 7 days
    n += 1; run(n, "build-gate", "failed", hours + 1, hours, f"SND-CODE-004 at {repo} me@corp.internal {secret}")
for hours in (700, 300):                                               # long gone: not recurring any more
    n += 1; run(n, "old-flow", "failed", hours + 1, hours, "GRAPH-RUN-009")
for hours in (230, 50):                                                # failed for 7 days, then revision 2 replaced it
    n += 1; run(n, "fixed-flow", "failed", hours + 1, hours, "SND-OLD-001")
n += 1; run(n, "fixed-flow", "succeeded", 41, 40, None, 2)
for hours in (20, 10, 9, 8, 7, 6):
    n += 1; run(n, "new-flow", "failed", hours + 1, hours, "SND-STEP-001")
for hours in (5, 3, 30):
    n += 1; run(n, "build-gate", "succeeded", hours + 1, hours)
run(98, "hung-flow", "running", 50, None)
run(99, "fresh-flow", "running", 1, None)
put("view_launches", "A", repo="demo-app", state="started", outcomeAt=iso(4), ended={"at": iso(0), "reason": "exit"}, folder=tree)
put("view_launches", "B", repo=None, state="started", outcomeAt=iso(4), ended=None, folder=repo + "/.claude/worktrees/b", ownerWait={"at": iso(2)})
put("view_launches", "C", repo="secret-client", state="started", outcomeAt=iso(9), ended=None, folder="/private/secret-client/x")
put("view_launches", "D", repo=None, state="started", outcomeAt=iso(9), ended=None, folder=None)
put("view_launches", "E", repo="demo-app", state="failed", outcomeAt=iso(9), ended=None, folder=tree)
open(home + "/ready", "w").close()
deadline = time.time() + 60
while not os.path.exists(home + "/write") and time.time() < deadline: time.sleep(0.02)
run(100, "late", "succeeded", 1, 1)
open(home + "/wrote", "w").close()
while time.time() < deadline: time.sleep(0.05)
PY
python3 "$work/hold.py" "$work/sindri" "$repo" "$tree" "$AKIA_FAKE" </dev/null >"$work/hold.log" 2>&1 &
holder=$!
await() { local n=0; while [ ! -e "$1" ] && [ "$n" -lt 200 ] && kill -0 "$holder" 2>/dev/null; do sleep 0.05; n=$((n + 1)); done; [ -e "$1" ]; }
if await "$work/sindri/ready" && [ -s "$work/sindri/views.db-wal" ]; then ok "rows are still in the WAL"; else bad "WAL fixture"; cat "$work/hold.log"; fi

out=$(collect --days 30 --delta-hours 24)
touch "$work/sindri/write"
if await "$work/sindri/wrote"; then ok "the live writer still writes"; else bad "the live writer was blocked"; cat "$work/hold.log"; fi
if [ -z "$(ls -A "$work/tmp")" ]; then ok "no snapshot is left behind"; else bad "left in TMPDIR: $(ls "$work/tmp")"; fi

check "one compact JSON object under 32 KB" "$out" 'type == "object" and .schemaVersion == 1 and .windowDays == 30 and .deltaHours == 24 and (tostring | length) < 32000' .schemaVersion
check "sources are read" "$out" '[.sources[].status] == ["ok","ok","ok","ok"]' .sources

echo "-- autonomy"
t=.autonomy.throughput
check "commits leave merges and older ones out" "$out" "$t.window.commits == 10" "$t"
check "pull requests from squash and merge commits" "$out" "$t.window.mergedPrs == 7" "$t"
check "a revert is a subject that starts as one" "$out" "$t.window.reverts == 1 and $t.window.hotfixes == 0" "$t"
check "halves, weeks and the 24h delta" "$out" "$t.firstHalf.reverts == 0 and $t.secondHalf.reverts == 1 and ($t.weekly.commits | length) == 4 and $t.delta.commits == {current:2, previous:1, change:1}" "$t"
s=.autonomy.sessions
check "only started sessions of this repo" "$out" "$s.delta.sessions.current == 2 and $s.delta.sessionHours.current == 8 and .sources.sindri.sessionsWithoutRepo == 1" "$s"
check "owner and lock waits; parallel waits count once" "$out" "$s.delta.ownerWaitPct.current == 25 and $s.delta.heavyWaitPct.current == 12.5 and $s.delta.workingOrIdlePct.current == 62.5" "$s"
check "a 30-day lock share is unknown, not zero" "$out" "$s.window.heavyWaitPct == null and $s.window.workingOrIdlePct == null" "$s"
r=.autonomy.workflowRuns
check "runs, failures and the delta" "$out" "$r.window.ended == 18 and $r.window.failed == 14 and $r.delta.failed == {current:7, previous:0, change:7}" "$r"
check "only the run that is over 24h old is stuck" "$out" "$r.stuck.count == 1 and $r.stuck.workflows == [\"hung-flow\"]" "$r"

echo "-- guidance"
g=.guidance
check "growth against the start of the window" "$out" "$g.totals.agents.tokensEst == 2750 and $g.totals.agents.tokensGrowth == 2749 and $g.totals.agents.tokensChange == 0 and $g.totals.skills.files == 3" "$g.totals"
check "files over their limit" "$out" "$g.oversized.count == 2 and ([$g.oversized.top[].file] | sort) == [\"AGENTS.md\",\"skills/beta/SKILL.md\"]" "$g.oversized"
check "own files and docs are no reference" "$out" "$g.unreferencedSkills.names == [\"alpha\",\"self-only\"]" "$g.unreferencedSkills"
check "findings per rule area" "$out" "($g.rules[] | select(.rule == \"code\")) | .findings == 12 and .secondHalf == 12 and .firstHalf == 0 and .stillHigh" "$g.rules"
check "a rule with few findings is not high" "$out" "($g.rules[] | select(.rule == \"docs\")) | .findings == 1 and .firstHalf == 1 and (.stillHigh | not)" "$g.rules"

echo "-- structural drag"
d=.structuralDrag
check "repeated, old and outside findings are dropped" "$out" "$d.reviewFindings.window == 13 and $d.reviewFindings.blocking == 3 and $d.reviewFindings.delta == {current:12, previous:0, change:12}" "$d.reviewFindings"
check "the hotspot joins churn, reverts and findings" "$out" "$d.files[0] == {path:\"src/Auth/Login.cs\", commits:6, fixes:5, reverts:1, findings:12, score:26.4} and $d.directories[0].path == \"src/Auth\"" "$d.files"
check "a failure that survived 7 days, unless a newer revision replaced it" "$out" "($d.recurringFailures | length) == 1 and ($d.recurringFailures[0] | .workflow == \"build-gate\" and .code == \"SND-CODE-004\" and .failures == 4 and .successesSince == 1)" "$d.recurringFailures"
check "lock waits of this repo and the rest" "$out" "$d.heavyWaits.delta.waits == {current:2, previous:1, change:1} and $d.heavyWaits.delta.p95Sec.current == 3600 and $d.heavyWaits.otherRepos.waits == 1 and $d.heavyWaits.peakWaiters == 2" "$d.heavyWaits"
check "lock waits per pool and kind of command" "$out" "$d.heavyWaits.commands == [{pool:null, command:null, waits:1, waitHours:1}, {pool:\"light\", command:\"project-build\", waits:1, waitHours:0.5}]" "$d.heavyWaits"
check "workflow worktrees group by step" "$out" "[$d.heavyWaits.top[].where] | index(\"build-gate / fix\") != null" "$d.heavyWaits"

echo "-- signals"
for kind in heavy-wait-share owner-wait-share workflow-failure-rate stuck-runs guidance-growth oversized-guidance unreferenced-skills rule-not-holding hotspot recurring-failure; do
  check "signal $kind" "$out" "any(.signals[]; .kind == \"$kind\")" '[.signals[].kind]'
done
check "high severity first" "$out" '[.signals[].severity | {high:0,medium:1,low:2}[.]] | . == sort'
check "signals are counted and the first one is named" "$out" '(.signals | length) == 12 and .signalCount == 12 and .topSignalId == .signals[0].id'
again=$(collect --days 30 --delta-hours 24)
if [ "$(printf '%s' "$out" | jq -c '[.signals[].id]')" = "$(printf '%s' "$again" | jq -c '[.signals[].id]')" ]; then ok "a second run gives the same ids"; else bad "ids changed between runs"; fi

sed "s/\"reviewed_at\":\"[^\"]*\"/\"reviewed_at\":\"$(epoch_iso 370)\"/" "$work/reviews/2.json" > "$work/reviews/late.json"
mv "$work/reviews/2.json" "$work/2.json"
short=$(collect --days 30 --delta-hours 24)
check "an archive that starts at the end of the first half says nothing about it" "$short" 'all(.guidance.rules[]; .firstHalf == null) and (.signals[] | select(.kind == "rule-not-holding") | .severity) == "medium"' .guidance.rules
mv "$work/2.json" "$work/reviews/2.json"; rm "$work/reviews/late.json"

echo "-- no leaks"
for text in "$work" secret-client secret-author corp.internal "$AKIA_FAKE" /etc/passwd; do
  case "$out" in *"$text"*) bad "leaks $text" ;; *) ok "no $(basename "$text")" ;; esac
done

echo "== other windows and a broken database =="
out=$(collect --days 90 --delta-hours 48)
check "the 90-day window reaches the older review" "$out" '.structuralDrag.reviewFindings.window == 14 and .windowDays == 90' .structuralDrag.reviewFindings
check "the period before 48h has no lock data" "$out" '.structuralDrag.heavyWaits.delta.waits.previous == null and .autonomy.sessions.delta.heavyWaitPct.previous == null' .structuralDrag.heavyWaits.delta
mkdir -p "$work/no-sqlite"
for tool in node git; do ln -s "$(command -v "$tool")" "$work/no-sqlite/$tool"; done
out=$(PATH="$work/no-sqlite" collect 2>"$work/err")
check "without sqlite3 the other sources still report" "$out" '.sources.sindri.status == "unreadable" and .sources.git.status == "ok"' .sources
if grep -q '^sqlite3 is missing: ' "$work/err"; then ok "a missing sqlite3 is named"; else bad "sqlite3 not named: $(head -c 300 "$work/err")"; fi
mkdir -p "$work/broken"; echo "not a database, but long enough to be read as one" > "$work/broken/views.db"
out=$(AW_SINDRI_HOME="$work/broken" collect)
check "a broken database leaves the other sources" "$out" '.sources.sindri.status == "unreadable" and .autonomy.workflowRuns == null and .sources.git.status == "ok"' .sources

echo "== worst-case size =="
long=$(printf 'n%.0s' $(seq 1 150))
for i in $(seq 10 40); do
  mkdir -p "$repo/$long/$long$i/$long"; echo "$i" > "$repo/$long/$long$i/$long/$long.cs"
  mkdir -p "$repo/skills/skill-$long$i"; head -c 27000 /dev/zero | tr '\0' 'c' > "$repo/skills/skill-$long$i/SKILL.md"
  printf -- '---\nglobs:\n  - "**/*.cs"\n---\n' > "$repo/.agents/rules/$long$i.md"
  echo "$((now - i * 60)) $now $repo/$long$i" >> "$work/state/locks/heavy-waited.log"
done
commit 1 "feat: long names"
out=$(collect --days 90)
check "long names and many files stay under 32 KB" "$out" '(tostring | length) < 32000 and .guidance.oversized.count == 33' '(tostring | length)'

echo "results: $pass passed, $failed failed"
[ "$failed" = 0 ]
