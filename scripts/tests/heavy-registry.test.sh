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
echo "dotnet type=${AW_HEAVY_TYPE:-none} mode=${AW_HEAVY_MODE:-none} slot=${AW_HEAVY_SLOT:-unset} cpus=${DOTNET_PROCESSOR_COUNT:-unset} nr=${MSBUILDDISABLENODEREUSE:-unset} srv=${DOTNET_CLI_USE_MSBUILD_SERVER:-unset} extra=${CUSTOM_FLAG:-unset} args=$*"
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

H() { local f rc; f="$(mktemp "$WORK/h.XXXXXX")"; bash "$HEAVY" "$@" > "$f" 2>&1; rc=$?; cat "$f"; rm -f "$f"; return $rc; }
wait_for() { local i; for i in $(seq 1 150); do eval "$1" && return 0; sleep 0.1; done; return 1; }
job() {
  local id="$1"; shift
  env JOB="$id" ${JOB_ENV:-} bash "$HEAVY" "$@" > "$RUN/out.$id" 2>&1 &
  local p=$!; bgpids+=("$p"); echo "$p" > "$RUN/pid.$id"
}
pid_of() { cat "$RUN/pid.$1"; }
pid_start_of() {
  local p="$1" l f
  if [ -r "/proc/$p/stat" ]; then
    l="$(cat "/proc/$p/stat")"; read -r -a f <<< "${l##*) }"; printf '%s' "${f[19]:-}"
  else
    l="$(ps -o lstart= -p "$p" 2>/dev/null)"; read -r -a f <<< "$l"; (IFS=_; printf '%s' "${f[*]-}")
  fi
}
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

# --- 1. Default job-type registry table via heavy status --json and heavy-config.sh ---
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
# default class ignores JSON default.slots so status and box-wide enforcement stay consistent
printf '{"classes":{"default":{"slots":9}}}\n' > "$STATE/heavy-registry.json"
check "default class ignores JSON default.slots (stays at heavy-slots-cap=3)" "$(H status --json | jq -r '.classes.default.cap')" "3"
rm -f "$STATE/heavy-slots-cap" "$STATE/heavy-registry.json"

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

# --- 2. Registry JSON overrides ($AW_STATE_DIR/heavy-registry.json, AW_HEAVY_REGISTRY, python3 fallback, malformed keys) ---
reset
cat > "$STATE/heavy-registry.json" <<'JSON'
{
  "classes": {
    "xcodebuild": { "slots": 2, "cpus": 6 },
    "dotnet-build": {
      "slots": 3,
      "cpus": 3,
      "msbuild_m": 3,
      "env": {
        "CUSTOM_FLAG": "from-registry",
        "MSBUILDDISABLENODEREUSE": "0",
        "BAD-KEY": "nope",
        "1FOO": "nope",
        "NESTED_OBJ": {"a": 1}
      }
    },
    "custom-gpu": { "slots": 1, "cpus": 8 },
    "bad/class": { "slots": 5 }
  }
}
JSON
sj="$(H status --json)"
check "registry json (via heavy status): xcodebuild slots=2 cpus=6" "$(jq -r '.classes.xcodebuild | "\(.cap)/\(.cpus)"' <<<"$sj")" "2/6"
check "registry json (via heavy status): dotnet-build slots=3 cpus=3 msbuildM=3" "$(jq -r '.classes["dotnet-build"] | "\(.cap)/\(.cpus)/\(.msbuildM)"' <<<"$sj")" "3/3/3"
check "registry json (via heavy status): custom-gpu registered with cap=1 cpus=8" "$(jq -r '.classes["custom-gpu"] | "\(.cap)/\(.cpus)"' <<<"$sj")" "1/8"
check "registry json: invalid class name 'bad/class' is filtered out of status --json" "$(jq -r '.classes | has("bad/class")' <<<"$sj")" "false"
check "registry json: unlisted class keeps built-in default (playwright=2)" "$(jq -r '.classes.playwright.cap' <<<"$sj")" "2"

out="$(H dotnet build App.csproj)"
has "registry msbuild_m=3 injects -m:3" "$out" "args=build App.csproj -m:3"
has "registry cpus=3 sets DOTNET_PROCESSOR_COUNT=3" "$out" "cpus=3"
has "registry env exports CUSTOM_FLAG=from-registry" "$out" "extra=from-registry"
has "registry env can override built-in MSBUILDDISABLENODEREUSE=0 when caller unset" "$out" "nr=0"
out="$(CUSTOM_FLAG=caller-wins MSBUILDDISABLENODEREUSE=1 H dotnet build App.csproj)"
has "caller env beats registry env (CUSTOM_FLAG)" "$out" "extra=caller-wins"
has "caller env beats registry env (MSBUILDDISABLENODEREUSE)" "$out" "nr=1"
# Ensure malformed env keys never leak or break export
out_bad="$(H --type dotnet-build bash -c 'env | grep -E "^(BAD-KEY|1FOO|NESTED_OBJ)=" | wc -l | tr -d " "')"
check "malformed registry env keys and non-scalar values are ignored" "$out_bad" "0"

# python3 fallback when jq is absent from PATH (tested end-to-end through scripts/heavy.sh!)
if command -v python3 >/dev/null 2>&1; then
  NOJQ="$WORK/nojq"; mkdir -p "$NOJQ"
  IFS=: read -r -a _pdirs <<< "$PATH"
  for _d in "${_pdirs[@]}"; do
    [ -d "$_d" ] || continue
    for _t in "$_d"/*; do
      _n="${_t##*/}"
      [ "$_n" = jq ] && continue
      if [ -x "$_t" ] && [ ! -d "$_t" ] && [ ! -e "$NOJQ/$_n" ]; then ln -s "$_t" "$NOJQ/$_n"; fi
    done
  done
  sj_py="$(PATH="$NOJQ" bash "$HEAVY" status --json)"
  check "python3 fallback (no jq): valid JSON with loaded=true and dotnet-build cap=3 msbuildM=3" \
    "$(jq -r '"\(.registry.loaded)/\(.classes["dotnet-build"].cap)/\(.classes["dotnet-build"].msbuildM)/\(.classes["custom-gpu"].cap)"' <<<"$sj_py")" "true/3/3/1"
  out_py="$(PATH="$NOJQ" bash "$HEAVY" dotnet build App.csproj)"
  has "python3 fallback (no jq): heavy.sh injects -m:3 and CUSTOM_FLAG=from-registry" "$out_py" "extra=from-registry args=build App.csproj -m:3"
fi

# Flat JSON format via AW_HEAVY_REGISTRY beats $AW_STATE_DIR/heavy-registry.json
ALT_REG="$WORK/alt-registry.json"
cat > "$ALT_REG" <<'JSON'
{
  "xcodebuild": { "slots": 4 },
  "lint": { "slots": 10 }
}
JSON
check "AW_HEAVY_REGISTRY flat format overrides state registry (via heavy status)" \
  "$(AW_HEAVY_REGISTRY="$ALT_REG" H status --json | jq -r '"\(.classes.xcodebuild.cap)/\(.classes.lint.cap)"')" "4/10"

# Malformed JSON falls back safely to defaults (via heavy.sh)
printf '{not valid json' > "$STATE/heavy-registry.json"
check "malformed heavy-registry.json falls back to default (loaded=false, xcodebuild=1)" \
  "$(H status --json | jq -r '"\(.registry.loaded)/\(.classes.xcodebuild.cap)"')" "false/1"
rm -f "$STATE/heavy-registry.json"

# --- 2b. Registry cache invalidation: same-second equal-length edit, symlink target edit, torn-read recovery, multi-zero rejection ---
reset
printf '{"classes":{"xcodebuild":{"slots":2}}}\n' > "$STATE/heavy-registry.json"
check "cache same-second: initial cap is 2" "$(heavy_registry_refresh; heavy_class_cap xcodebuild)" "2"
# Same-second, identical 39-byte edit in the SAME shell process (must not stay stale!)
heavy_registry_refresh >/dev/null 2>&1 || true
check "cache same-second (in-process): before edit cap=2" "$(heavy_class_cap xcodebuild)" "2"
printf '{"classes":{"xcodebuild":{"slots":1}}}\n' > "$STATE/heavy-registry.json"
check "cache same-second (in-process): equal-length edit immediately sees cap=1" "$(heavy_class_cap xcodebuild)" "1"
# Torn-read recovery: corrupt write is NEVER cached; subsequent valid write is picked up immediately
printf '{"classes":{"xcodebuild":{"slots":' > "$STATE/heavy-registry.json"
check "cache torn-read: invalid JSON falls back to built-in cap 1" "$(heavy_class_cap xcodebuild)" "1"
printf '{"classes":{"xcodebuild":{"slots":3}}}\n' > "$STATE/heavy-registry.json"
check "cache torn-read: subsequent valid write immediately recovers cap=3" "$(heavy_class_cap xcodebuild)" "3"
# Symlinked heavy-registry.json follows target edits
SYM_TARGET="$WORK/reg-target.json"
printf '{"classes":{"xcodebuild":{"slots":2}}}\n' > "$SYM_TARGET"
rm -f "$STATE/heavy-registry.json"
ln -s "$SYM_TARGET" "$STATE/heavy-registry.json"
heavy_registry_refresh >/dev/null 2>&1 || true
check "cache symlink: initial target cap=2" "$(heavy_class_cap xcodebuild)" "2"
printf '{"classes":{"xcodebuild":{"slots":4}}}\n' > "$SYM_TARGET"
check "cache symlink: editing symlink target immediately sees cap=4" "$(heavy_class_cap xcodebuild)" "4"
# Multi-zero strings ("00") are rejected in caps and cpus
printf '{"classes":{"xcodebuild":{"slots":"00","cpus":"00"}}}\n' > "$SYM_TARGET"
check "multi-zero cap '00' falls back to built-in default (1)" "$(heavy_class_cap xcodebuild)" "1"
check "multi-zero cpus '00' falls back to built-in default (4)" "$(heavy_class_cpus xcodebuild)" "4"
echo "00" > "$STATE/heavy-slots-cap"
check "heavy-slots-cap '00' falls back to default (1)" "$(heavy_cap 1)" "1"
rm -f "$STATE/heavy-registry.json" "$STATE/heavy-slots-cap" "$SYM_TARGET"

# --- 3. Auto-classification & regression checks (Aw.Evidence, dotnet format, slnx, bare build, --no-build, verify-changed) ---
check "classify: dotnet build App.csproj" "$(heavy_classify_cmd dotnet build App.csproj)" "dotnet-build"
check "classify: bare dotnet build -warnaserror -> default (box-wide memory-guarded)" \
  "$(heavy_classify_cmd dotnet build -warnaserror)" "default"
check "classify: path-qualified dotnet msbuild Foo.proj" "$(heavy_classify_cmd "$STUB/dotnet" msbuild Foo.proj)" "dotnet-build"
check "classify: bare dotnet msbuild -> default" "$(heavy_classify_cmd dotnet msbuild)" "default"
check "classify: dotnet build Aw.Evidence -> dotnet-build (not ui-evidence)" \
  "$(heavy_classify_cmd dotnet build src/Evidence/Aw.Evidence.Host/Aw.Evidence.Host.csproj)" "dotnet-build"
check "classify: dotnet test Aw.Evidence.Tests -> dotnet-test (not ui-evidence)" \
  "$(heavy_classify_cmd dotnet test --project tests/Aw.Evidence.Tests)" "dotnet-test"
check "classify: dotnet test --project tests/T --filter playwright -> dotnet-test (not playwright)" \
  "$(heavy_classify_cmd dotnet test --project tests/T --filter playwright)" "dotnet-test"
check "classify: dotnet test --solution AgenticWorkflow.slnx -> default" \
  "$(heavy_classify_cmd dotnet test --solution AgenticWorkflow.slnx --filter-trait Lane=unit)" "default"
check "classify: bare dotnet test -> default" "$(heavy_classify_cmd dotnet test)" "default"
check "classify: dotnet test --no-build --project tests/Aw.Kernel.Tests -> default (session-only light)" \
  "$(heavy_classify_cmd dotnet test --no-build --project tests/Aw.Kernel.Tests)" "default"
check "classify: dotnet run Aw.Evidence -> ui-evidence" \
  "$(heavy_classify_cmd dotnet run --project src/Evidence/Aw.Evidence.Host)" "ui-evidence"
check "classify: dotnet run other -> dotnet-build" \
  "$(heavy_classify_cmd dotnet run --project src/App/App.csproj)" "dotnet-build"
check "classify: bash skills/ui-evidence/.../locks.test.sh -> bash-test (not ui-evidence)" \
  "$(heavy_classify_cmd bash skills/ui-evidence/scripts/lib/tests/locks.test.sh)" "bash-test"
check "classify: dotnet build AgenticWorkflow.slnx -> default (box-wide memory-guarded)" \
  "$(heavy_classify_cmd dotnet build AgenticWorkflow.slnx -warnaserror)" "default"
check "classify: dotnet publish -> default (box-wide memory-guarded)" \
  "$(heavy_classify_cmd dotnet publish src/Meta/Aw.Meta.Host/Aw.Meta.Host.csproj)" "default"
check "classify: dotnet pack -> default (box-wide memory-guarded)" \
  "$(heavy_classify_cmd dotnet pack src/Toolkit/Aw.Sindri.Toolkit.csproj)" "default"
check "classify: dotnet format -> default (box-wide memory-guarded)" \
  "$(heavy_classify_cmd dotnet format --verify-no-changes)" "default"
check "classify: bash scripts/verify-changed.sh -> default (session-only, no lint lock)" \
  "$(heavy_classify_cmd bash scripts/verify-changed.sh)" "default"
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
check "classify: check-deps.mjs" "$(heavy_classify_cmd node scripts/check-deps.mjs)" "lint"
check "classify: plain echo -> default" "$(heavy_classify_cmd echo hello)" "default"

# --- 4. MSBuild -m injection & env vars in heavy.sh ---
reset
out="$(H dotnet build App.csproj)"
has "dotnet build injects -m:2" "$out" "args=build App.csproj -m:2"
has "dotnet build exports AW_HEAVY_TYPE=dotnet-build" "$out" "type=dotnet-build"
has "dotnet build takes heavy-class-dotnet-build.lock" "$out" "slot=$LOCKS/heavy-class-dotnet-build.lock"
has "dotnet build sets DOTNET_PROCESSOR_COUNT=2" "$out" "cpus=2"
has "dotnet build sets MSBUILDDISABLENODEREUSE=1" "$out" "nr=1"
has "dotnet build sets DOTNET_CLI_USE_MSBUILD_SERVER=0" "$out" "srv=0"

out="$(H dotnet build src/Evidence/Aw.Evidence.Host/Aw.Evidence.Host.csproj)"
has "Aw.Evidence dotnet build gets dotnet-build class and -m:2" "$out" "type=dotnet-build"
has "Aw.Evidence dotnet build injects -m:2" "$out" "Aw.Evidence.Host.csproj -m:2"

out="$(H dotnet build AgenticWorkflow.slnx -warnaserror)"
has "whole-solution build keeps box-wide heavy-job.lock" "$out" "slot=$LOCKS/heavy-job.lock"
has "whole-solution build keeps DOTNET_PROCESSOR_COUNT=2" "$out" "cpus=2"
has "whole-solution build still injects -m:2" "$out" "args=build AgenticWorkflow.slnx -warnaserror -m:2"

out="$(H dotnet build -warnaserror)"
has "bare dotnet build -warnaserror routes to default heavy-job.lock" "$out" "type=default"
has "bare dotnet build -warnaserror takes heavy-job.lock" "$out" "slot=$LOCKS/heavy-job.lock"
has "bare dotnet build -warnaserror keeps DOTNET_PROCESSOR_COUNT=2" "$out" "cpus=2"
has "bare dotnet build -warnaserror still injects -m:2" "$out" "args=build -warnaserror -m:2"

out="$(H dotnet test --no-build --project tests/Aw.Kernel.Tests)"
has "dotnet test --no-build stays mode=light" "$out" "mode=light"
has "dotnet test --no-build stays session-only (AW_HEAVY_SLOT unset)" "$out" "slot=unset"

out="$(H dotnet publish src/Meta/Aw.Meta.Host/Aw.Meta.Host.csproj)"
has "dotnet publish keeps box-wide heavy-job.lock" "$out" "slot=$LOCKS/heavy-job.lock"
has "dotnet publish keeps DOTNET_PROCESSOR_COUNT=2" "$out" "cpus=2"
has "dotnet publish still injects -m:2" "$out" "Aw.Meta.Host.csproj -m:2"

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

out="$(H dotnet build App.csproj -m 8)"
has "dotnet build keeps explicit space-separated -m 8" "$out" "args=build App.csproj -m 8"
has "explicit space-separated -m 8 above cap emits advisory notice" "$out" "heavy: notice: explicit -m 8 exceeds dotnet-build cap (-m:2)"

out="$(H dotnet build App.csproj -m)"
has "dotnet build keeps explicit bare -m" "$out" "args=build App.csproj -m"
has "explicit bare -m emits unbounded parallelism notice" "$out" "heavy: notice: explicit -m uses unbounded MSBuild parallelism"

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

# --- 5. --type flag validation ---
out="$(H --type 2>&1)"; rc=$?
check "--type with no class: exit 2" "$rc" "2"
out="$(H --type ../bad echo hi 2>&1)"; rc=$?
check "--type with path traversal: exit 2" "$rc" "2"
out="$(H --type=xcodebuild xcodebuild -scheme App)"
has "--type=xcodebuild runs with AW_HEAVY_TYPE=xcodebuild" "$out" "type=xcodebuild"

# --- 6. TLC safety invariants: no dotnet split-brain, custom-class fallback revert, cap-lowering re-check ---
reset
# 6a. No split-brain: auto `heavy dotnet build` and `heavy --type dotnet-build dotnet build` share one pool!
printf '{"classes":{"dotnet-build":{"slots":1}}}\n' > "$STATE/heavy-registry.json"
job d1 dotnet build One.csproj; wait_for 'started d1'
job d2 --type dotnet-build dotnet build Two.csproj; wait_for 'waiting d2'
check "no split-brain: auto dotnet build and --type dotnet-build share heavy-class-dotnet-build.lock (cap 1)" \
  "$(yn 'started d1 && ! started d2')" "yes"
go d1; wait_for 'started d2'
check "no split-brain: second starts once first releases" "$(yn 'started d2')" "yes"

# 6b. Custom-class fallback revert (TLC CustomFallbackCapRespected):
# Removing custom-gpu from heavy-registry.json while jobs wait reverts cap to GIVEN_SLOTS=1!
reset
printf '{"classes":{"custom-gpu":{"slots":2}}}\n' > "$STATE/heavy-registry.json"
mkdir -p "$LOCKS/heavy-class-custom-gpu.lock" "$LOCKS/heavy-class-custom-gpu.lock.2"
echo "$$ 2026-01-01T00:00:00Z session=x held" > "$LOCKS/heavy-class-custom-gpu.lock/owner"
echo "$$ 2026-01-01T00:00:00Z session=x held" > "$LOCKS/heavy-class-custom-gpu.lock.2/owner"
JOB_ENV="AW_HEAVY_SLOTS=1"
job cg1 --type custom-gpu bash -c 'touch "$RUN/started.cg1"; for _ in $(seq 1 400); do [ -e "$RUN/go.cg1" ] || [ -e "$RUN/go.all" ] && break; sleep 0.05; done'
wait_for 'waiting cg1'
# Now remove custom-gpu from registry (reverts to fallback GIVEN_SLOTS=1) and free slot 2 only!
rm -f "$STATE/heavy-registry.json"
rm -rf "$LOCKS/heavy-class-custom-gpu.lock.2"
sleep 1.5
check "custom-class revert: removing custom-gpu reverts waiting job to fallback cap 1 (stays off slot 2)" \
  "$(yn '! started cg1 && [ ! -d "$LOCKS/heavy-class-custom-gpu.lock.2" ]')" "yes"
rm -rf "$LOCKS/heavy-class-custom-gpu.lock"
wait_for 'started cg1'
check "custom-class revert: job takes slot 1 once slot 1 frees" "$(yn 'started cg1')" "yes"

# 6c. Take-then-check cap lowering mid-acquire (slot_still_allowed class:*), including same-second equal-length edit!
# An mkdir shim lowers xcodebuild cap from 2 to 1 (identical 39-byte length, same second) right before mkdir of slot 2!
reset
printf '{"classes":{"xcodebuild":{"slots":2}}}\n' > "$STATE/heavy-registry.json"
mkdir -p "$LOCKS/heavy-class-xcodebuild.lock"
echo "$$ 2026-01-01T00:00:00Z session=x held" > "$LOCKS/heavy-class-xcodebuild.lock/owner"
SHIM_LOWER="$WORK/shim-lower"; mkdir -p "$SHIM_LOWER"
cat > "$SHIM_LOWER/mkdir" <<'SHIM'
#!/usr/bin/env bash
case "${@: -1}" in *.lock.2) printf '{"classes":{"xcodebuild":{"slots":1}}}\n' > "$AW_STATE_DIR/heavy-registry.json" ;; esac
exec /bin/mkdir "$@"
SHIM
chmod +x "$SHIM_LOWER/mkdir"
JOB_ENV="AW_HEAVY_TEST_PATH=$SHIM_LOWER:$STUB"
job xl1 xcodebuild -scheme Lowered
wait_for 'waiting xl1'; sleep 1.5
check "slot_still_allowed class:*: same-second equal-length cap drop to 1 gives slot 2 back and keeps waiting" \
  "$(yn '! started xl1 && [ ! -d "$LOCKS/heavy-class-xcodebuild.lock.2" ]')" "yes"
rm -rf "$LOCKS/heavy-class-xcodebuild.lock"
wait_for 'started xl1'
check "slot_still_allowed class:*: starts once slot 1 is free" "$(yn 'started xl1')" "yes"

# 6e. Compile-pool memory floor (mem_ok) + shared compile-pool ceiling + boxwide_starved hold on dotnet-build/dotnet-test:
reset
# mem_ok blocks dotnet-build slot 2 when free RAM is below AW_HEAVY_MIN_FREE_MB, while slot 1 still starts!
printf '{"classes":{"dotnet-build":{"slots":2}}}\n' > "$STATE/heavy-registry.json"
JOB_ENV="AW_HEAVY_MIN_FREE_MB=999999999"
job mb1 dotnet build One.csproj; wait_for 'started mb1'
job mb2 dotnet build Two.csproj; wait_for 'waiting mb2'; sleep 1.5
check "compile-pool mem_ok: slot 1 runs, slot 2 blocked when free RAM below floor" \
  "$(yn 'started mb1 && ! started mb2 && [ ! -d "$LOCKS/heavy-class-dotnet-build.lock.2" ]')" "yes"
go mb1; wait_for 'started mb2'
check "compile-pool mem_ok: waiting build takes slot 1 once slot 1 frees" "$(yn 'started mb2')" "yes"

# Shared compile-pool ceiling: with heavy-light-cap=2, 1 dotnet-build + 1 dotnet-test already hit shared_cap=2,
# so a second dotnet-build (slot 2) waits until one of the compile pools releases!
reset
echo 2 > "$STATE/heavy-light-cap"
JOB_ENV="AW_HEAVY_MIN_FREE_MB=0 AW_HEAVY_MIN_FREE_HIGH_MB=0"
job cp1 dotnet build One.csproj; wait_for 'started cp1'
job cp2 dotnet test --project tests/T.csproj; wait_for 'started cp2'
job cp3 dotnet build Two.csproj; wait_for 'waiting cp3'; sleep 1.5
check "shared compile-pool cap: dotnet-build slot 2 blocked while dotnet-build + dotnet-test already fill shared cap 2" \
  "$(yn 'started cp1 && started cp2 && ! started cp3 && [ ! -d "$LOCKS/heavy-class-dotnet-build.lock.2" ]')" "yes"
go cp2; wait_for 'started cp3'
check "shared compile-pool cap: dotnet-build slot 2 starts once dotnet-test releases" \
  "$(yn 'started cp3 && [ -d "$LOCKS/heavy-class-dotnet-build.lock.2" ]')" "yes"

# Shared compile-pool take-then-check recheck (slot_still_allowed class:dotnet-build/dotnet-test):
# An mkdir shim plants a live dotnet-test slot right before mkdir of dotnet-build.lock.2 under heavy-light-cap=2,
# proving slot_still_allowed gives slot 2 back instead of admitting a 3rd concurrent compile over shared_cap=2!
reset
echo 2 > "$STATE/heavy-light-cap"
mkdir -p "$LOCKS/heavy-class-dotnet-build.lock"
echo "$$ 2026-01-01T00:00:00Z session=x held" > "$LOCKS/heavy-class-dotnet-build.lock/owner"
SHIM_SHARED="$WORK/shim-shared"; mkdir -p "$SHIM_SHARED"
cat > "$SHIM_SHARED/mkdir" <<'SHIM'
#!/usr/bin/env bash
case "${@: -1}" in
  *heavy-class-dotnet-build.lock.2)
    if [ ! -e "$AW_STATE_DIR/shim-shared-fired" ]; then
      : > "$AW_STATE_DIR/shim-shared-fired"
      /bin/mkdir -p "$AW_STATE_DIR/locks/heavy-class-dotnet-test.lock"
      echo "$SHIM_LIVE_PID 2026-01-01T00:00:00Z session=x held" > "$AW_STATE_DIR/locks/heavy-class-dotnet-test.lock/owner"
    fi ;;
esac
exec /bin/mkdir "$@"
SHIM
chmod +x "$SHIM_SHARED/mkdir"
JOB_ENV="AW_HEAVY_TEST_PATH=$SHIM_SHARED:$STUB AW_HEAVY_MIN_FREE_MB=0 AW_HEAVY_MIN_FREE_HIGH_MB=0 SHIM_LIVE_PID=$$"
job sc1 dotnet build Race.csproj
wait_for '[ -e "$STATE/shim-shared-fired" ] && waiting sc1'; sleep 1.5
check "slot_still_allowed shared compile cap: gives slot 2 back when dotnet-test starts mid-acquire" \
  "$(yn '! started sc1 && [ ! -d "$LOCKS/heavy-class-dotnet-build.lock.2" ]')" "yes"
rm -rf "$LOCKS/heavy-class-dotnet-test.lock"
wait_for 'started sc1'
check "slot_still_allowed shared compile cap: takes slot 2 once dotnet-test frees" \
  "$(yn 'started sc1 && [ -d "$LOCKS/heavy-class-dotnet-build.lock.2" ]')" "yes"

# Abandoned compile slot reclaim (TLC CompilePoolGuardFixed abandoned-slot):
# Neither an aged empty dir (> 2 min) nor leftover owner.reclaim.<dead_pid> on slot 2 may block reclaim_slot!
reset
echo 2 > "$STATE/heavy-light-cap"
mkdir -p "$LOCKS/heavy-class-dotnet-build.lock" "$LOCKS/heavy-class-dotnet-build.lock.2"
echo "$$ 2026-01-01T00:00:00Z session=x held" > "$LOCKS/heavy-class-dotnet-build.lock/owner"
touch -t 202601010000 "$LOCKS/heavy-class-dotnet-build.lock.2"
out_ab1="$(AW_HEAVY_MIN_FREE_MB=0 AW_HEAVY_MIN_FREE_HIGH_MB=0 H dotnet build AgedEmpty.csproj)"
has "abandoned aged empty compile slot 2 is reclaimed (not counted live)" "$out_ab1" "slot=$LOCKS/heavy-class-dotnet-build.lock.2"
mkdir -p "$LOCKS/heavy-class-dotnet-build.lock.2"
echo "99999999 2026-01-01T00:00:00Z session=x dead" > "$LOCKS/heavy-class-dotnet-build.lock.2/owner.reclaim.99999999"
out_ab2="$(AW_HEAVY_MIN_FREE_MB=0 AW_HEAVY_MIN_FREE_HIGH_MB=0 H dotnet build DeadReclaim.csproj)"
has "abandoned owner.reclaim.<dead> compile slot 2 is reclaimed (not counted live)" "$out_ab2" "slot=$LOCKS/heavy-class-dotnet-build.lock.2"
mkdir -p "$LOCKS/heavy-class-dotnet-build.lock.2"
echo "99999999 1" > "$LOCKS/heavy-class-dotnet-build.lock.2/job"
out_ab3="$(AW_HEAVY_MIN_FREE_MB=0 AW_HEAVY_MIN_FREE_HIGH_MB=0 H dotnet build DeadLegacyJob.csproj)"
has "abandoned legacy dead job record on compile slot 2 is reclaimed (not counted live)" "$out_ab3" "slot=$LOCKS/heavy-class-dotnet-build.lock.2"

# Compile-pool k>1 admission mutex (_admit_lock / heavy-compile-admit.lock):
# Live admission lock holds k=2 back until released, and a dead admission lock is reclaimed cleanly!
reset
echo 2 > "$STATE/heavy-light-cap"
mkdir -p "$LOCKS/heavy-class-dotnet-build.lock" "$LOCKS/heavy-compile-admit.lock"
echo "$$ 2026-01-01T00:00:00Z session=x held" > "$LOCKS/heavy-class-dotnet-build.lock/owner"
echo "$$ admit" > "$LOCKS/heavy-compile-admit.lock/owner"
JOB_ENV="AW_HEAVY_MIN_FREE_MB=0 AW_HEAVY_MIN_FREE_HIGH_MB=0"
job ad1 dotnet build AdmitWait.csproj
wait_for 'waiting ad1'; sleep 1.5
check "admit lock: live heavy-compile-admit.lock holds k=2 compile job back" \
  "$(yn '! started ad1 && [ ! -d "$LOCKS/heavy-class-dotnet-build.lock.2" ]')" "yes"
rm -rf "$LOCKS/heavy-compile-admit.lock"
wait_for 'started ad1'
check "admit lock: releasing heavy-compile-admit.lock lets k=2 compile job take slot 2" \
  "$(yn 'started ad1 && [ -d "$LOCKS/heavy-class-dotnet-build.lock.2" ]')" "yes"
go ad1; wait "$(pid_of ad1)" 2>/dev/null || true
mkdir -p "$LOCKS/heavy-compile-admit.lock"
echo "99999999 admit" > "$LOCKS/heavy-compile-admit.lock/owner"
out_ad2="$(AW_HEAVY_MIN_FREE_MB=0 AW_HEAVY_MIN_FREE_HIGH_MB=0 H dotnet build AdmitReclaim.csproj)"
has "admit lock: dead heavy-compile-admit.lock is reclaimed and job takes slot 2" "$out_ad2" "slot=$LOCKS/heavy-class-dotnet-build.lock.2"
check "admit lock: heavy-compile-admit.lock is released after acquire" "$([ ! -d "$LOCKS/heavy-compile-admit.lock" ] && echo clean || echo left)" "clean"

# boxwide_starved hold: while a live box-wide waiter is blocked on slot 2's memory floor, dotnet-build holds back!
reset
echo 2 > "$STATE/heavy-slots-cap"
mkdir -p "$LOCKS/heavy-job.lock" "$LOCKS/heavy-wait"
echo "$$ 2026-01-01T00:00:00Z session=x held" > "$LOCKS/heavy-job.lock/owner"
sleep 60 & bw_live=$!; bgpids+=("$bw_live")
_bst="$(pid_start_of "$bw_live")"
printf '{"pid":%s,"session":%s,"lock":"box-wide","since":"2026-01-01T00:00:00Z","start":"%s","slots":2,"argv":["dotnet","build"],"cwd":"/","fifo":1}\n' \
  "$bw_live" "$$" "$_bst" > "$LOCKS/heavy-wait/$bw_live"
JOB_ENV="AW_HEAVY_MIN_FREE_MB=999999999"
job bh1 dotnet build Held.csproj
wait_for 'waiting bh1'; sleep 1.5
check "compile-pool boxwide_starved: dotnet-build holds back while box-wide waiter is starved of memory" \
  "$(yn '! started bh1')" "yes"
has "compile-pool boxwide_starved: emits hold note" "$(cat "$RUN/out.bh1")" "heavy: holding this build back: box-wide job $bw_live"
rm -f "$LOCKS/heavy-wait/$bw_live"
wait_for 'started bh1'
check "compile-pool boxwide_starved: resumes once box-wide waiter clears" "$(yn 'started bh1')" "yes"
kill "$bw_live" 2>/dev/null || true

# 6d. Per-class older_peer cap re-read ($k > $PEER_SLOTS on 2-slot class):
# An older waiter wrote slots:1 while registry raises playwright cap to 2 -> older waiter can take slot 2 too, so newer job stands back!
reset
printf '{"classes":{"playwright":{"slots":2}}}\n' > "$STATE/heavy-registry.json"
sleep 60 & live=$!; bgpids+=("$live")
mkdir -p "$LOCKS/heavy-wait"
_st="$(pid_start_of "$live")"
printf '{"pid":%s,"session":%s,"lock":"class:playwright","since":"2026-01-01T00:00:00Z","start":"%s","slots":1,"argv":["x"],"cwd":"/","fifo":1}\n' \
  "$live" "$$" "$_st" > "$LOCKS/heavy-wait/$live"
mkdir -p "$LOCKS/heavy-class-playwright.lock"
echo "$live 2026-01-01T00:00:00Z session=x held" > "$LOCKS/heavy-class-playwright.lock/owner"
job pf1 --type playwright bash -c 'touch "$RUN/started.pf1"; for _ in $(seq 1 400); do [ -e "$RUN/go.pf1" ] || [ -e "$RUN/go.all" ] && break; sleep 0.05; done'
wait_for 'waiting pf1'; sleep 1.5
check "older_peer class:*: older 1-slot waiter with registry cap 2 holds slot 2 back" "$(yn '! started pf1')" "yes"
rm -f "$LOCKS/heavy-wait/$live"
wait_for 'started pf1'
check "older_peer class:*: once older waiter leaves, job takes slot 2" "$(yn 'started pf1 && [ -d "$LOCKS/heavy-class-playwright.lock.2" ]')" "yes"
kill "$live" 2>/dev/null || true

# --- 7. Per-class isolation, heavy status --json, dynamic raise, FIFO, dead-holder reclaim ---
reset
job x1 xcodebuild -scheme One; wait_for 'started x1'
job x2 xcodebuild -scheme Two; wait_for 'waiting x2'
check "xcodebuild cap 1: first runs, second waits" "$(yn 'started x1 && ! started x2')" "yes"
check "xcodebuild lock path is heavy-class-xcodebuild.lock" "$(yn '[ -d "$LOCKS/heavy-class-xcodebuild.lock" ]')" "yes"
check "xcodebuild wait file carries class:xcodebuild and fifo:1" \
  "$(yn 'grep -q "\"lock\":\"class:xcodebuild\"" "$LOCKS/heavy-wait/$(pid_of x2)" && grep -q "\"fifo\":1" "$LOCKS/heavy-wait/$(pid_of x2)"')" "yes"

job p1 --type playwright bash -c 'touch "$RUN/started.p1"; for _ in $(seq 1 400); do [ -e "$RUN/go.p1" ] || [ -e "$RUN/go.all" ] && break; sleep 0.05; done'
wait_for 'started p1'
check "class isolation: playwright runs concurrently while xcodebuild pool is full" "$(yn 'started p1 && ! started x2')" "yes"

# Plant a stray invalid-named lock dir to prove status --json ignores it safely
mkdir -p "$LOCKS/heavy-class-bad name.lock"
status_json="$(H status --json)"
check "heavy status --json exits 0" "$?" "0"
if command -v jq >/dev/null 2>&1; then
  check "status --json is valid JSON" "$(jq -e 'type == "object"' <<<"$status_json" >/dev/null 2>&1 && echo ok || echo bad)" "ok"
  check "status --json ignores invalid lock dir name" "$(jq -r '.classes | has("bad name")' <<<"$status_json")" "false"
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
rmdir "$LOCKS/heavy-class-bad name.lock" 2>/dev/null || true
status_txt="$(H status)"
has "human-readable heavy status lists xcodebuild" "$status_txt" "xcodebuild"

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
