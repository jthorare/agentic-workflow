#!/usr/bin/env bash
# Exercise the CLI with synthetic waits, live WAL files and a stub Release build.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
export HOME="$work/home" AW_STATE_DIR="$work/state" AW_SINDRI_HOME="$work/sindri home" TMPDIR="$work/tmp dir"
mkdir -p "$HOME" "$AW_STATE_DIR/locks" "$AW_SINDRI_HOME" "$TMPDIR" "$work/scripts/ci"
cp "$root/scripts/perf-sweep-probe.mjs" "$work/scripts/"
cd "$work"
probe() { node scripts/perf-sweep-probe.mjs --json "$@"; }
check() { jq -se "length == 1 and (.[0] | $1)" >/dev/null; }

probe | check '.regressions == 0 and .sampleCount == 0 and .heavyWaitP95Sec == 0 and .sqliteStatus == "skipped" and .laneOverBudget == 0'
log="$AW_STATE_DIR/locks/heavy-waited.log"
: > "$log"
probe --skip-lane-budgets | check '.sampleCount == 0 and .heavyWaitMaxSec == 0'
now=$(date +%s)
{
  echo "$((now-180000)) $((now-174000)) /private/stale"
  echo "$now $((now-1)) /private/backwards"
  echo "not a wait"
  for ((i=1; i<=18; i++)); do echo "$((now-i)) $now /private/repo"; done
  echo "$((now-120)) $now /private/repo"
  echo "$((now-500)) $now /private/secret/my repo"
} > "$log"
report=$(probe)
check '.windowHours == 48 and .sampleCount == 20 and .heavyWaitP50Sec == 10 and .heavyWaitP95Sec == 120 and .heavyWaitMaxSec == 500 and .regressions == 0' <<< "$report"
[[ "$report" == *'my repo'* && "$report" != *private* && "$report" != *secret* ]]
echo "$((now-121)) $now /private/repo" >> "$log"
probe | check '.heavyWaitP95Sec == 121 and .regressions == 1'
probe --state-dir "$work/empty" --sindri-home "$work/empty" | check '.sampleCount == 0 and .sqliteStatus == "skipped"'
: > "$log"

# Keep both connections open. A plain copy misses the schema and index changes in the WAL.
python3 - <<'PY'
import json, os, sqlite3, subprocess
from pathlib import Path

home = Path(os.environ["AW_SINDRI_HOME"])
def open_db(name):
    db = sqlite3.connect(home / name, isolation_level=None)
    assert db.execute("PRAGMA journal_mode=WAL").fetchone()[0] == "wal"
    return db

def probe():
    result = subprocess.check_output(["node", "scripts/perf-sweep-probe.mjs", "--json"], timeout=10)
    assert not list(Path(os.environ["TMPDIR"]).glob("perf-sweep-*"))
    return json.loads(result)

ledger = open_db("ledger.db")
ledger.execute("CREATE TABLE events(seq INTEGER PRIMARY KEY, type TEXT)")
views = open_db("views.db")
for table in ("view_board_cards", "view_board_bindings"):
    views.execute(f"CREATE TABLE {table}(key TEXT PRIMARY KEY, board TEXT)")
    views.execute(f"CREATE INDEX {table}_board ON {table}(board)")
report = probe()
assert report["sqliteStatus"] == "checked" and report["fullTableScans"] == report["regressions"] == 0, report
views.execute("DROP INDEX view_board_bindings_board")
report = probe()
assert report["regressions"] == report["fullTableScans"] == 1, report
assert "view_board_bindings" in str(report["details"]), report
ledger.execute("DROP TABLE events")
result = subprocess.run(["node", "scripts/perf-sweep-probe.mjs", "--json"], capture_output=True)
assert result.returncode != 0 and not result.stdout and result.stderr
assert not list(Path(os.environ["TMPDIR"]).glob("perf-sweep-*"))
PY

export AW_SINDRI_HOME="$work/absent"
cat > scripts/heavy.sh <<'SH'
#!/usr/bin/env bash
set -eu
[ "$1" = --expensive ]
shift
if [ "$1" = dotnet ]; then
  [ "$*" = "dotnet build AgenticWorkflow.slnx -c Release" ]
  echo "build noise"
  touch built
  exit "${BUILD_STATUS:-0}"
fi
exec "$@"
SH
chmod +x scripts/heavy.sh
cat > scripts/ci/lane-budgets.mjs <<'JS'
import { existsSync } from "node:fs";
if (!existsSync("built")) process.exit(2);
console.log("warning: LANE-PKG-001 Sindri unit lane: 12 s, limit 10 s (spec §4b.5). measure with: /private/test");
console.log("::warning title=Over the lane budget::LANE-PKG-001 (Aw.Architecture.Tests) integration lane: 62 s, limit 60 s");
console.log("lane budgets: 2 of 10 package lanes over budget (a warning), every test passed");
process.exitCode = Number(process.env.LANE_STATUS || 0);
JS
probe | check '.laneOverBudget == 0'
[ ! -e built ]
probe --with-lane-budgets | check '
  .laneOverBudget == 2 and .regressions == 2 and
  .details.lanes == [
    "LANE-PKG-001 Sindri unit lane: 12 s, limit 10 s",
    "LANE-PKG-001 (Aw.Architecture.Tests) integration lane: 62 s, limit 60 s"
  ] and (tostring | contains("/private") | not)'
if BUILD_STATUS=1 probe --with-lane-budgets >output 2>err; then exit 1; fi
[ ! -s output ] && [ -s err ] || exit 1
if LANE_STATUS=1 probe --with-lane-budgets >output 2>err; then exit 1; fi
[ ! -s output ] && [ -s err ] || exit 1
echo "perf-sweep-probe tests passed"
