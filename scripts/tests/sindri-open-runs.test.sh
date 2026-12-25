#!/usr/bin/env bash
# Tests for scripts/lib/sindri-open-runs.sh (#1000 ask 4) against a stub `sindri` that prints a fixture and exits as a fixture
# file says: plane down (SND-API-001) is silent, unreadable output warns and goes on, no open runs is silent, open runs are
# listed with the line that they keep running (issue 6025: it never asks and never stops), and rows with launch null or {}
# don't count.
# Run: bash scripts/tests/sindri-open-runs.test.sh
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
has() { # $1 = name, $2 = text, $3 = needle
  case "$2" in *"$3"*) echo "ok - $1" ;; *) echo "not ok - $1"; echo "  missing: $3"; echo "  in:      $2"; fail=1 ;; esac
}
WORK="$(cd "$(mktemp -d "${TMPDIR:-/tmp}/sindri-open-runs.XXXXXX")" && pwd -P)"
trap 'rm -rf "$WORK"' EXIT
unset TMUX
for v in $(compgen -v | grep '^AW_META_LANE' || true); do unset "$v"; done

# The stub: prints $WORK/out (or, when $WORK/seq exists, out.<n> for its n-th call, else out.last) and exits with $WORK/rc.
STUB="$WORK/sindri"
cat > "$STUB" <<'STUBEOF'
#!/usr/bin/env bash
w="$(dirname "$0")"
if [ -f "$w/seq" ]; then
  n=$(( $(cat "$w/seq") + 1 )); echo "$n" > "$w/seq"
  f="$w/out.$n"; [ -f "$f" ] || f="$w/out.last"
else f="$w/out"; fi
cat "$f"
exit "$(cat "$w/rc" 2>/dev/null || echo 0)"
STUBEOF
chmod +x "$STUB"

RUNS='{"sessions":[{"ref":"claude/abc","state":"running","launch":{"instance":"ITM-1/line/3/scoping.1","state":"challenge","attempt":1}}],"recentlyEnded":[],"problems":[],"counts":{},"empty":null,"asOf":"2026-10-25T00:00:00Z"}'
NONE='{"sessions":[{"ref":"claude/n1","state":"running","launch":null},{"ref":"claude/n2","state":"idle","launch":{}}],"recentlyEnded":[],"problems":[],"counts":{},"empty":null,"asOf":"2026-10-25T00:00:00Z"}'

# Runs the guard in a subshell like the scripts that source it (set -euo pipefail), with no terminal; sets rc, err and stdout.
run_guard() {
  rc=0
  bash -c 'set -euo pipefail; source "$1"; r=0; sindri_open_runs_guard "$2" </dev/null || r=$?; exit $r' _ \
    "$DIR/lib/sindri-open-runs.sh" "$STUB" >"$WORK/cap.out" 2>"$WORK/cap.err" || rc=$?
  err="$(cat "$WORK/cap.err")"
  stdout="$(cat "$WORK/cap.out")"
}

echo "SND-API-001: control plane is not running" > "$WORK/out"; echo 1 > "$WORK/rc"
run_guard
check "plane down: rc 0" "$rc" 0
check "plane down: silent" "$err$stdout" ""

echo "not json at all" > "$WORK/out"; echo 0 > "$WORK/rc"
run_guard
check "unreadable output: rc 0" "$rc" 0
has "unreadable output: warns" "$err" "couldn't read the open agent runs"

echo "boom" > "$WORK/out"; echo 2 > "$WORK/rc"
run_guard
check "other failure: rc 0" "$rc" 0
has "other failure: warns" "$err" "couldn't read the open agent runs"

echo 0 > "$WORK/rc"
printf '%s\n' "$NONE" > "$WORK/out"
run_guard
check "launch null and {} don't count: rc 0" "$rc" 0
check "launch null and {} don't count: silent" "$err$stdout" ""

printf '%s\n' "$RUNS" > "$WORK/out"
run_guard
check "open runs: rc 0, the publish goes on" "$rc" 0
has "open runs: head line" "$err" "1 agent run(s) are open in Sindri; agents keep running when Sindri stops, and the next start watches them again:"
has "open runs: lists the ref and instance" "$err" "  claude/abc  ITM-1/line/3/scoping.1 · challenge  running"
has "open runs: names what does end" "$err" "a sandboxed session ends with the stop; 'sindri stop --agents' ends all of them"
check "open runs: nothing on stdout" "$stdout" ""

exit "$fail"
