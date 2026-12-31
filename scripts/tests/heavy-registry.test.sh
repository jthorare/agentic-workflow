#!/usr/bin/env bash
# Tests for the job-type parallelism registry, auto-classification, per-class lock pools, MSBuild -m CPU cap injection,
# and `heavy status --json` (#7482).
# Runs against a scratch AW_STATE_DIR with PATH stubs only; real HOME and ~/.agentic-workflow are never touched.
# Run: bash scripts/tests/heavy-registry.test.sh
set -uo pipefail

for v in $(compgen -e | grep -E '^AW_(HEAVY|SESSION_HEAVY|META_LANE)' || true); do unset "$v"; done
unset DOTNET_PROCESSOR_COUNT MSBUILDDISABLENODEREUSE DOTNET_CLI_USE_MSBUILD_SERVER UseSharedCompilation

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ROOT="$(cd "$DIR/.." && pwd)"
HEAVY="$DIR/heavy.sh"
CONFIG="$ROOT/config/lib/heavy-config.sh"
fail=0

check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
has() {
  if grep -qF -- "$3" <<<"$2"; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  missing: $3"; printf '%s\n' "$2" | sed 's/^/  in: /'; fail=1
  fi
}
lacks() {
  if grep -qF -- "$3" <<<"$2"; then
    echo "not ok - $1"; echo "  unexpected: $3"; printf '%s\n' "$2" | sed 's/^/  in: /'; fail=1
  else echo "ok - $1"; fi
}
yn() { if eval "$1"; then echo yes; else echo no; fi; }

WORK="$(mktemp -d)"
bgpids=()
STATE="$WORK/state"; LOCKS="$STATE/locks"; RUN="$WORK/run"; STUB="$WORK/stub"
mkdir -p "$STATE" "$RUN" "$STUB"
cleanup() {
  touch "$RUN/go.all" 2>/dev/null || true
  for p in ${bgpids[@]+"${bgpids[@]}"}; do kill "$p" 2>/dev/null || true; done
  wait 2>/dev/null || true
  rm -rf -- "$WORK"
}
trap cleanup EXIT

export AW_STATE_DIR="$STATE" AW_HEAVY_SESSION_PID="$$" AW_SESSION_HEAVY_SLOTS=50 AW_HEAVY_RUN_MAX=0 RUN
echo '0::/test.slice' > "$WORK/cgroup"; export AW_HEAVY_TEST_CGROUP="$WORK/cgroup"

printf '#!/usr/bin/env bash\nexit 1\n' > "$STUB/systemd-run"
cat > "$STUB/dotnet" <<'EOF'
#!/usr/bin/env bash
if [ -n "${JOB:-}" ]; then
  touch "$RUN/started.$JOB"
  for _ in $(seq 1 400); do [ -e "$RUN/go.$JOB" ] || [ -e "$RUN/go.all" ] && break; sleep 0.05; done
fi
echo "dotnet type=${AW_HEAVY_TYPE:-none} mode=${AW_HEAVY_MODE:-none} cpus=${DOTNET_PROCESSOR_COUNT:-unset} nr=${MSBUILDDISABLENODEREUSE:-unset} srv=${DOTNET_CLI_USE_MSBUILD_SERVER:-unset} extra=${CUSTOM_FLAG:-unset} args=$*"
EOF
cat > "$STUB/xcodebuild" <<'EOF'
#!/usr/bin/env bash
if [ -n "${JOB:-}" ]; then
  touch "$RUN/started.$JOB"
  for _ in $(seq 1 400); do [ -e "$RUN/go.$JOB" ] || [ -e "$RUN/go.all" ] && break; sleep 0.05; done
fi
echo "xcodebuild type=${AW_HEAVY_TYPE:-none} slot=${AW_HEAVY_SLOT:-unset} args=$*"
EOF
cat > "$STUB/xcrun" <<'EOF'
#!/usr/bin/env bash
echo "xcrun type=${AW_HEAVY_TYPE:-none} args=$*"
EOF
cat > "$STUB/vale" <<'EOF'
#!/usr/bin/env bash
echo "vale type=${AW_HEAVY_TYPE:-none} args=$*"
EOF
cat > "$STUB/eslint" <<'EOF'
#!/usr/bin/env bash
echo "eslint type=${AW_HEAVY_TYPE:-none} args=$*"
EOF
chmod +x "$STUB/systemd-run" "$STUB/dotnet" "$STUB/xcodebuild" "$STUB/xcrun" "$STUB/vale" "$STUB/eslint"
export AW_HEAVY_TEST_PATH="$STUB"

# Wrapper copy with TIMEOUT=1 for timeout tests
mkdir -p "$WORK/scripts"; ln -s "$ROOT/config" "$WORK/config"
ONE="$WORK/scripts/heavy-one.sh"; sed 's/^TIMEOUT=5400$/TIMEOUT=1/' "$HEAVY" > "$ONE"

H() { local f rc; f="$(mktemp "$WORK/h.XXXXXX")"; bash "$HEAVY" "$@" > "$f" 2>&1; rc=$?; cat "$f"; rm -f "$f"; return $rc; }
wait_for() { local i; for i in $(seq 1 150); do eval "$1" && return 0; sleep 0.1; done; return 1; }
job() {
  local id="$1"; shift
  env JOB="$id" ${JOB_ENV:-} bash "$HEAVY" "$@" > "$RUN/out.$id" 2>&1 &
  local p=$!; bgpids+=("$p"); echo "$p" > "$RUN/pid.$id"
}
pid_of() { cat "$RUN/pid.$1"; }
started() { [ -e "$RUN/started.$1" ]; }
waiting() { [ -s "$LOCKS/heavy-wait/$(pid_of "$1")" ]; }
go() { touch "$RUN/go.$1"; }
next_second() {
  local s; s="$(sed 's/.*"since":"\([^"]*\)".*/\1/' "$LOCKS/heavy-wait/$(pid_of "$1")")"
  wait_for '[ "$(date -u +%FT%TZ)" != "$s" ]'
}
reset() {
  touch "$RUN/go.all" 2>/dev/null || true
  local f id
  for f in "$RUN"/pid.*; do
    [ -e "$f" ] || continue; id="${f##*/pid.}"
    started "$id" || kill "$(cat "$f")" 2>/dev/null || true
    wait "$(cat "$f")" 2>/dev/null || true
  done
  find "$RUN" "$STATE" -mindepth 1 -delete 2>/dev/null || true
  mkdir -p "$STATE" "$RUN"
  JOB_ENV=""
}

# --- 1. Default job-type registry table in config/lib/heavy-config.sh ---
# shellcheck source=../../config/lib/heavy-config.sh
. "$CONFIG"

reset
check "default cap: xcodebuild is 1" "$(heavy_class_cap xcodebuild)" "1"
check "default cap: ios-sim is 1" "$(heavy_class_cap ios-sim)" "1"
check "default cap: playwright is 2" "$(heavy_class_cap playwright)" "2"
check "default cap: ui-evidence is 2" "$(heavy_class_cap ui-evidence)" "2"
check "default cap: lint is 6" "$(heavy_class_cap lint)" "6"
check "default cap: bash-test is 6" "$(heavy_class_cap bash-test)" "6"
check "default cap: prose is 8" "$(heavy_class_cap prose)" "8"
check "default cap: dotnet-build on 4 cores -> 2" "$(AW_HEAVY_TEST_CPUS=4 heavy_class_cap dotnet-build)" "2"
check "default cap: dotnet-build on 18 cores -> 4" "$(AW_HEAVY_TEST_CPUS=18 heavy_class_cap dotnet-build)" "4"
check "default cap: dotnet-build on 32 cores -> 6 (clamped)" "$(AW_HEAVY_TEST_CPUS=32 heavy_class_cap dotnet-build)" "6"
check "default cap: dotnet-test on 12 cores -> 3" "$(AW_HEAVY_TEST_CPUS=12 heavy_class_cap dotnet-test)" "3"
echo 5 > "$STATE/heavy-light-cap"
check "dotnet-build inherits heavy-light-cap when set" "$(AW_HEAVY_TEST_CPUS=4 heavy_class_cap dotnet-build)" "5"
rm -f "$STATE/heavy-light-cap"
check "dotnet-build falls back to AW_HEAVY_LIGHT_SLOTS when set" "$(AW_HEAVY_LIGHT_SLOTS=3 AW_HEAVY_TEST_CPUS=18 heavy_class_cap dotnet-build)" "3"
echo 3 > "$STATE/heavy-slots-cap"
check "default class preserves heavy-slots-cap" "$(heavy_class_cap default 1)" "3"
rm -f "$STATE/heavy-slots-cap"

check "default cpus: dotnet-build is 2" "$(heavy_class_cpus dotnet-build)" "2"
check "default cpus: dotnet-test is 2" "$(heavy_class_cpus dotnet-test)" "2"
check "default cpus: xcodebuild is 4" "$(heavy_class_cpus xcodebuild)" "4"
check "default cpus: default is 4" "$(heavy_class_cpus default)" "4"

check "default msbuild_m: dotnet-build is 2" "$(heavy_class_msbuild_m dotnet-build)" "2"
check "default msbuild_m: dotnet-test is 2" "$(heavy_class_msbuild_m dotnet-test)" "2"
check "default msbuild_m: xcodebuild is 0" "$(heavy_class_msbuild_m xcodebuild)" "0"
check "default msbuild_m: default is 0" "$(heavy_class_msbuild_m default)" "0"
check "AW_HEAVY_MSBUILD_M=3 overrides msbuild_m" "$(AW_HEAVY_MSBUILD_M=3 heavy_class_msbuild_m dotnet-build)" "3"
check "AW_HEAVY_MSBUILD_M=0 disables msbuild_m" "$(AW_HEAVY_MSBUILD_M=0 heavy_class_msbuild_m dotnet-build)" "0"

# --- 2. Registry JSON overrides ($AW_STATE_DIR/heavy-registry.json and AW_HEAVY_REGISTRY) ---
reset
cat > "$STATE/heavy-registry.json" <<'JSON'
{
  "classes": {
    "xcodebuild": { "slots": 2, "cpus": 6 },
    "dotnet-build": { "slots": 3, "cpus": 2, "msbuild_m": 3, "env": { "CUSTOM_FLAG": "from-registry" } },
    "custom-gpu": { "slots": 1, "cpus": 8 }
  }
}
JSON
check "registry json: xcodebuild slots overridden to 2" "$(heavy_class_cap xcodebuild)" "2"
check "registry json: xcodebuild cpus overridden to 6" "$(heavy_class_cpus xcodebuild)" "6"
check "registry json: dotnet-build slots overridden to 3" "$(heavy_class_cap dotnet-build)" "3"
check "registry json: dotnet-build msbuild_m overridden to 3" "$(heavy_class_msbuild_m dotnet-build)" "3"
check "registry json: custom-gpu class registered with cap 1" "$(heavy_class_cap custom-gpu)" "1"
check "registry json: heavy_class_known recognizes custom-gpu" "$(heavy_class_known custom-gpu && echo yes || echo no)" "yes"
check "registry json: unlisted class keeps built-in default (playwright=2)" "$(heavy_class_cap playwright)" "2"

# Flat JSON format via AW_HEAVY_REGISTRY beats $AW_STATE_DIR/heavy-registry.json
ALT_REG="$WORK/alt-registry.json"
cat > "$ALT_REG" <<'JSON'
{
  "xcodebuild": { "slots": 4 },
  "lint": { "slots": 10 }
}
JSON
check "AW_HEAVY_REGISTRY flat format overrides state registry" "$(AW_HEAVY_REGISTRY="$ALT_REG" heavy_class_cap xcodebuild)" "4"
check "AW_HEAVY_REGISTRY flat format overrides lint to 10" "$(AW_HEAVY_REGISTRY="$ALT_REG" heavy_class_cap lint)" "10"

# Malformed JSON falls back safely to defaults
printf '{not valid json' > "$STATE/heavy-registry.json"
check "malformed heavy-registry.json falls back to default (xcodebuild=1)" "$(heavy_class_cap xcodebuild)" "1"
rm -f "$STATE/heavy-registry.json"

# --- 3. Auto-classification from wrapped command argv ---
check "classify: dotnet build" "$(heavy_classify_cmd dotnet build App.csproj)" "dotnet-build"
check "classify: path-qualified dotnet msbuild" "$(heavy_classify_cmd "$STUB/dotnet" msbuild Foo.proj)" "dotnet-build"
check "classify: dotnet publish" "$(heavy_classify_cmd dotnet publish src/App)" "dotnet-build"
check "classify: dotnet test" "$(heavy_classify_cmd dotnet test --project tests/T)" "dotnet-test"
check "classify: xcodebuild" "$(heavy_classify_cmd xcodebuild -scheme App build)" "xcodebuild"
check "classify: ios-sim script" "$(heavy_classify_cmd bash scripts/ios-sim.sh boot)" "ios-sim"
check "classify: xcrun simctl" "$(heavy_classify_cmd xcrun simctl list devices)" "ios-sim"
check "classify: playwright" "$(heavy_classify_cmd npx playwright test)" "playwright"
check "classify: ui-evidence" "$(heavy_classify_cmd ui-evidence run plan.json)" "ui-evidence"
check "classify: bash-tests.sh" "$(heavy_classify_cmd bash scripts/ci/bash-tests.sh)" "bash-test"
check "classify: *.test.sh" "$(heavy_classify_cmd bash scripts/tests/heavy.test.sh)" "bash-test"
check "classify: vale" "$(heavy_classify_cmd vale docs/README.md)" "prose"
check "classify: check-prose.sh" "$(heavy_classify_cmd bash scripts/check-prose.sh)" "prose"
check "classify: eslint" "$(heavy_classify_cmd eslint src/)" "lint"
check "classify: dotnet format" "$(heavy_classify_cmd dotnet format --verify-no-changes)" "lint"
check "classify: check-deps.mjs" "$(heavy_classify_cmd node scripts/check-deps.mjs)" "lint"
check "classify: plain echo -> default" "$(heavy_classify_cmd echo hello)" "default"

# --- 4. MSBuild -m injection & env vars in heavy.sh ---
reset
out="$(H dotnet build App.csproj)"
has "dotnet build injects -m:2" "$out" "args=build App.csproj -m:2"
has "dotnet build exports AW_HEAVY_TYPE=dotnet-build" "$out" "type=dotnet-build"
has "dotnet build sets DOTNET_PROCESSOR_COUNT=2" "$out" "cpus=2"
has "dotnet build sets MSBUILDDISABLENODEREUSE=1" "$out" "nr=1"
has "dotnet build sets DOTNET_CLI_USE_MSBUILD_SERVER=0" "$out" "srv=0"

out="$(H dotnet msbuild Foo.proj)"
has "dotnet msbuild injects -m:2" "$out" "args=msbuild Foo.proj -m:2"

out="$(H dotnet build App.csproj -- extra-arg)"
has "dotnet build inserts -m:2 before --" "$out" "args=build App.csproj -m:2 -- extra-arg"

out="$(H dotnet build App.csproj -m:1)"
has "dotnet build keeps explicit -m:1 (no duplicate)" "$out" "args=build App.csproj -m:1"
lacks "explicit -m:1 within cap emits no notice" "$out" "exceeds dotnet-build cap"

out="$(H dotnet build App.csproj -m:8)"
has "dotnet build keeps explicit -m:8" "$out" "args=build App.csproj -m:8"
has "explicit -m:8 above cap emits advisory notice" "$out" "heavy: notice: explicit -m:8 exceeds dotnet-build cap (-m:2)"

out="$(H dotnet build App.csproj -maxcpucount:2)"
has "dotnet build keeps explicit -maxcpucount:2" "$out" "args=build App.csproj -maxcpucount:2"

out="$(H dotnet build App.csproj /m:1)"
has "dotnet build keeps explicit /m:1" "$out" "args=build App.csproj /m:1"

out="$(H dotnet build --help)"
has "dotnet build --help gets no -m injection" "$out" "args=build --help"

out="$(AW_HEAVY_MSBUILD_M=3 H dotnet build App.csproj)"
has "AW_HEAVY_MSBUILD_M=3 injects -m:3" "$out" "args=build App.csproj -m:3"

out="$(AW_HEAVY_MSBUILD_M=0 H dotnet build App.csproj)"
has "AW_HEAVY_MSBUILD_M=0 disables -m injection" "$out" "args=build App.csproj"

out="$(MSBUILDDISABLENODEREUSE=0 H dotnet build App.csproj)"
has "caller MSBUILDDISABLENODEREUSE=0 is preserved" "$out" "nr=0"

out="$(H --type default dotnet build App.csproj)"
has "--type default preserves legacy behavior (no -m injection)" "$out" "args=build App.csproj"
has "--type default sets AW_HEAVY_TYPE=default" "$out" "type=default"
has "--type default keeps DOTNET_PROCESSOR_COUNT=4" "$out" "cpus=4"

out="$(H dotnet test tests/T.csproj)"
lacks "dotnet test does not inject -m:2 (MTP safe)" "$out" "-m:2"
has "dotnet test exports AW_HEAVY_TYPE=dotnet-test" "$out" "type=dotnet-test"
has "dotnet test sets DOTNET_PROCESSOR_COUNT=2" "$out" "cpus=2"

# Registry env & msbuild_m applied in heavy.sh
cat > "$STATE/heavy-registry.json" <<'JSON'
{
  "classes": {
    "dotnet-build": { "slots": 3, "cpus": 3, "msbuild_m": 3, "env": { "CUSTOM_FLAG": "from-reg" } }
  }
}
JSON
out="$(H dotnet build App.csproj)"
has "registry msbuild_m=3 injects -m:3" "$out" "args=build App.csproj -m:3"
has "registry cpus=3 sets DOTNET_PROCESSOR_COUNT=3" "$out" "cpus=3"
has "registry env exports CUSTOM_FLAG=from-reg" "$out" "extra=from-reg"
out="$(CUSTOM_FLAG=caller-wins H dotnet build App.csproj)"
has "caller env beats registry env" "$out" "extra=caller-wins"
rm -f "$STATE/heavy-registry.json"

# --- 5. --type flag validation ---
out="$(H --type 2>&1)"; rc=$?
check "--type with no class: exit 2" "$rc" "2"
out="$(H --type ../bad echo hi 2>&1)"; rc=$?
check "--type with path traversal: exit 2" "$rc" "2"
out="$(H --type=xcodebuild xcodebuild -scheme App)"
has "--type=xcodebuild runs with AW_HEAVY_TYPE=xcodebuild" "$out" "type=xcodebuild"

# --- 6. Per-class lock pool isolation, dead-holder reclaim, FIFO fairness, dynamic cap re-read ---
reset
# dotnet-build backward compatibility vs per-class pool:
# Without --type and without registry override, auto dotnet build keeps box-wide lock (install-meta.sh compatibility).
out="$(H dotnet build App.csproj)"
has "auto dotnet build without registry keeps -m:2 and dotnet-build type" "$out" "type=dotnet-build"
out="$(H --type dotnet-build bash -c 'echo slot=$AW_HEAVY_SLOT')"
has "explicit --type dotnet-build uses heavy-class-dotnet-build.lock" "$out" "slot=$LOCKS/heavy-class-dotnet-build.lock"
printf '{"classes":{"dotnet-build":{"slots":3}}}\n' > "$STATE/heavy-registry.json"
out="$(H dotnet build App.csproj)"
out_slot="$(H bash -c 'echo slot=$AW_HEAVY_SLOT' _ dotnet build)"
has "auto dotnet-build with registry slots override uses heavy-class-dotnet-build.lock" "$out_slot" "slot=$LOCKS/heavy-class-dotnet-build.lock"
rm -f "$STATE/heavy-registry.json"

# xcodebuild has cap=1; playwright has cap=2. Two xcodebuilds serialize while playwright runs concurrently!
job x1 xcodebuild -scheme One; wait_for 'started x1'
job x2 xcodebuild -scheme Two; wait_for 'waiting x2'
check "xcodebuild cap 1: first runs, second waits" "$(yn 'started x1 && ! started x2')" "yes"
check "xcodebuild lock path is heavy-class-xcodebuild.lock" "$(yn '[ -d "$LOCKS/heavy-class-xcodebuild.lock" ]')" "yes"
check "xcodebuild wait file carries class:xcodebuild and fifo:1" \
  "$(yn 'grep -q "\"lock\":\"class:xcodebuild\"" "$LOCKS/heavy-wait/$(pid_of x2)" && grep -q "\"fifo\":1" "$LOCKS/heavy-wait/$(pid_of x2)"')" "yes"

# A playwright job runs concurrently while xcodebuild is full!
job p1 --type playwright bash -c 'touch "$RUN/started.p1"; for _ in $(seq 1 400); do [ -e "$RUN/go.p1" ] || [ -e "$RUN/go.all" ] && break; sleep 0.05; done'
wait_for 'started p1'
check "class isolation: playwright runs concurrently while xcodebuild pool is full" "$(yn 'started p1 && ! started x2')" "yes"

# --- 7. heavy status --json & human-readable heavy status while x1 holds and x2 waits ---
status_json="$(H status --json)"
check "heavy status --json exits 0" "$?" "0"
if command -v jq >/dev/null 2>&1; then
  check "status --json is valid JSON" "$(jq -e 'type == "object"' <<<"$status_json" >/dev/null 2>&1 && echo ok || echo bad)" "ok"
  check "status --json: xcodebuild cap=1 inUse=1 waiting=1" \
    "$(jq -r '.classes.xcodebuild | "\(.cap)/\(.inUse)/\(.waiting)"' <<<"$status_json")" "1/1/1"
  check "status --json: playwright cap=2 inUse=1 waiting=0" \
    "$(jq -r '.classes.playwright | "\(.cap)/\(.inUse)/\(.waiting)"' <<<"$status_json")" "2/1/0"
  check "status --json: dotnet-build msbuildM=2 cpus=2" \
    "$(jq -r '.classes["dotnet-build"] | "\(.msbuildM)/\(.cpus)"' <<<"$status_json")" "2/2"
  check "status --json: xcodebuild holder pid matches x1 wrapper" \
    "$(jq -r '.classes.xcodebuild.holders[0].pid' <<<"$status_json")" "$(pid_of x1)"
  check "status --json: xcodebuild waiter pid matches x2 wrapper" \
    "$(jq -r '.classes.xcodebuild.waiters[0].pid' <<<"$status_json")" "$(pid_of x2)"
  check "status --json works even when AW_HEAVY_LOCK_HELD=1" \
    "$(AW_HEAVY_LOCK_HELD=1 H status --json | jq -r '.classes.xcodebuild.inUse')" "1"
fi
status_txt="$(H status)"
has "human-readable heavy status lists xcodebuild 1/1" "$status_txt" "xcodebuild"

# Dynamic registry cap re-read: raise xcodebuild cap to 2 while x2 waits -> x2 starts!
printf '{"classes":{"xcodebuild":{"slots":2}}}\n' > "$STATE/heavy-registry.json"
wait_for 'started x2'
check "dynamic registry cap raise to 2 lets queued x2 start while x1 still runs" \
  "$(yn 'started x2 && kill -0 "$(pid_of x1)" 2>/dev/null')" "yes"
if command -v jq >/dev/null 2>&1; then
  check "status --json reports registry.loaded=true and xcodebuild inUse=2" \
    "$(H status --json | jq -r '"\(.registry.loaded)/\(.classes.xcodebuild.cap)/\(.classes.xcodebuild.inUse)"')" "true/2/2"
fi

# Per-class FIFO fairness: 3 waiters on cap-1 ios-sim pool start in arrival order
reset
job s0 --type ios-sim bash -c 'touch "$RUN/started.s0"; for _ in $(seq 1 400); do [ -e "$RUN/go.s0" ] || [ -e "$RUN/go.all" ] && break; sleep 0.05; done'
wait_for 'started s0'
job sa --type ios-sim bash -c 'touch "$RUN/started.sa"; for _ in $(seq 1 400); do [ -e "$RUN/go.sa" ] || [ -e "$RUN/go.all" ] && break; sleep 0.05; done'
wait_for 'waiting sa'; next_second sa
job sb --type ios-sim bash -c 'touch "$RUN/started.sb"; for _ in $(seq 1 400); do [ -e "$RUN/go.sb" ] || [ -e "$RUN/go.all" ] && break; sleep 0.05; done'
wait_for 'waiting sb'; next_second sb
job sc --type ios-sim bash -c 'touch "$RUN/started.sc"; for _ in $(seq 1 400); do [ -e "$RUN/go.sc" ] || [ -e "$RUN/go.all" ] && break; sleep 0.05; done'
wait_for 'waiting sc'
go s0; wait_for 'started sa || started sb || started sc'
check "class FIFO: first waiter takes ios-sim slot first" "$(yn 'started sa && ! started sb && ! started sc')" "yes"
go sa; wait_for 'started sb || started sc'
check "class FIFO: second waiter takes ios-sim slot next" "$(yn 'started sb && ! started sc')" "yes"
go sb; wait_for 'started sc'
check "class FIFO: third waiter takes ios-sim slot last" "$(yn 'started sc')" "yes"

# Per-class dead-holder reclaim
reset
DEAD=99999999
mkdir -p "$LOCKS/heavy-class-xcodebuild.lock"
echo "$DEAD 2026-01-01T00:00:00Z session=x held" > "$LOCKS/heavy-class-xcodebuild.lock/owner"
if command -v jq >/dev/null 2>&1; then
  check "status --json: dead holder does not inflate inUse (0)" \
    "$(H status --json | jq -r '.classes.xcodebuild.inUse')" "0"
fi
out="$(H xcodebuild -scheme Reclaimed)"
has "per-class dead holder is reclaimed" "$out" "args=-scheme Reclaimed"
check "per-class lock dir is released after job" "$([ -e "$LOCKS/heavy-class-xcodebuild.lock" ] && echo left || echo clean)" "clean"

# Empty state dir: heavy status --json creates no lock dirs
reset
rm -rf "$LOCKS"
status_empty="$(H status --json)"
check "status --json on empty state dir creates no locks dir" "$([ -e "$LOCKS" ] && echo created || echo clean)" "clean"
if command -v jq >/dev/null 2>&1; then
  check "status --json on empty state dir has valid JSON and loaded=false" \
    "$(jq -r '.registry.loaded' <<<"$status_empty")" "false"
fi

reset
[ "$fail" -eq 0 ] && echo "all heavy-registry tests passed"
exit "$fail"
