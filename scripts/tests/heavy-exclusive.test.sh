#!/usr/bin/env bash
# While a benchmark holds <locks>/heavy-exclusive.lock, scripts/heavy.sh starts no job in a shared pool (specs/tla/HeavyExclusive).
# Run: bash scripts/tests/heavy-exclusive.test.sh
set -uo pipefail
unset TMUX
for v in $(compgen -e | grep -E '^AW_(HEAVY|SESSION_HEAVY|META_LANE)'); do unset "$v"; done   # this suite may itself run under a heavy job
unset DOTNET_PROCESSOR_COUNT MSBUILDDISABLENODEREUSE
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
. "$DIR/../lib/test-portable.sh"   # timeout for macOS (no GNU timeout)
HEAVY="$DIR/../heavy.sh"
fail=0

check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

WORK="$(mktemp -d)"
sleep 300 & live=$!
cleanup() { kill "$live" 2>/dev/null; rm -rf -- "$WORK"; }
trap cleanup EXIT

# a `dotnet` that does nothing, named by its path: the wrapper puts the real one first on PATH
mkdir -p "$WORK/bin"
printf '#!/usr/bin/env bash\nexit 0\n' > "$WORK/bin/dotnet"
chmod +x "$WORK/bin/dotnet"

scratch() { T="$WORK/$1"; mkdir -p "$T/locks"; BARRIER="$T/locks/heavy-exclusive.lock"; }
raise() { mkdir -p "$BARRIER"; echo "$1 2027-01-02T00:00:00Z sindri proof" > "$BARRIER/owner"; }

# run <args...>: the wrapper's exit code (124 = still waiting at 4 s)
run() {
  local rc=0
  timeout 4 env AW_STATE_DIR="$T" AW_HEAVY_SESSION_PID="$live" AW_HEAVY_RUN_MAX=0 AW_HEAVY_MIN_FREE_MB=0 \
    PATH="$WORK/bin:$PATH" bash "$HEAVY" "$@" > /dev/null 2> "$T/said" || rc=$?
  echo "$rc"
}

for pool in "box-wide:--expensive true" "build:--light $WORK/bin/dotnet build a.csproj" "test:--light $WORK/bin/dotnet test --project tests/A" "format:--light $WORK/bin/dotnet format a.csproj"; do
  name="${pool%%:*}"; read -r -a args <<< "${pool#*:}"
  scratch "$name"; raise "$live"
  check "$name: a job waits while a benchmark is measured" "$(run "${args[@]}")" "124"
  check "$name: and says why, once" "$(grep -c 'while a benchmark is measured' "$T/said")" "1"
  check "$name: it holds no slot while it waits" "$(find "$T/locks" -maxdepth 1 -name '*.lock*' ! -name 'heavy-exclusive.lock' | wc -l | tr -d ' ')" "0"
  rm -rf "$BARRIER"
  check "$name: it runs once the benchmark is over" "$(run "${args[@]}")" "0"
done

scratch meta; raise "$live"
check "a meta job passes the barrier" "$(AW_HEAVY_PRIORITY=meta run --expensive true)" "0"

scratch dead; raise 999999
check "the barrier of a benchmark that died is taken away" "$(run --expensive true)" "0"
check "and its folder is gone" "$([ -d "$BARRIER" ] && echo there || echo gone)" "gone"

# The race of the first design (specs/tla/HeavyExclusive/gaps/LookOnlyBeforeTake.cfg): the barrier goes up between the look and the
# mkdir. This mkdir raises it just before it makes the slot.
scratch race
REAL_MKDIR="$(command -v mkdir)"
cat > "$WORK/bin/mkdir" <<SHIM
#!/usr/bin/env bash
case "\$*" in
  *heavy-job.lock) "$REAL_MKDIR" -p "$BARRIER"; echo "$live now sindri proof" > "$BARRIER/owner" ;;
esac
exec "$REAL_MKDIR" "\$@"
SHIM
chmod +x "$WORK/bin/mkdir"
check "a barrier that goes up after the look still keeps the job away" "$(run --expensive true)" "124"
check "and the job gave its slot back" "$([ -d "$T/locks/heavy-job.lock" ] && echo held || echo free)" "free"
rm "$WORK/bin/mkdir"

exit "$fail"
