#!/usr/bin/env bash
# config/lib/heavy-config.sh — the one reader of the box's heavy-slot files and job-type parallelism registry (#2061, #7482),
# sourced by scripts/heavy.sh, and config/lib/locks.sh (aw-hook's heavy-nudge keeps the same rules in C#, src/Hooks/Aw.Hooks.Features/Protocol/Pipeline/HeavyCommands.cs). Wait loops refresh the files on every pass,
# so a cap lowered, a reserve raised, or a registry edit made while a job waits applies to its next look.
# Sindri reads the cap/reserve files in HeavyCap.cs.
#   $AW_STATE_DIR/heavy-slots-cap      the box-wide slot count (the owner's cap; wins over AW_HEAVY_SLOTS)
#   $AW_STATE_DIR/heavy-meta-reserve   how many of the lowest slots only AW_HEAVY_PRIORITY=meta jobs may take (at most slots - 1)
#   $AW_STATE_DIR/heavy-light-cap      the box-wide count of light slots: `heavy --light` jobs that compile (#3796; only heavy.sh reads it)
#   $AW_STATE_DIR/heavy-registry.json  optional JSON override of per-class slot caps, CPU limits, MSBuild -m cap, and env vars (#7482)
# $AW_STATE_DIR defaults to ~/.agentic-workflow. AW_HEAVY_REGISTRY overrides heavy-registry.json when set.
# Nothing here writes or exits; a missing or malformed file is "not set". Bash 3.2 compatible.

# heavy_cap <fallback>: the cap file's number when it is a whole number of 1 or more, else <fallback>.
heavy_cap() {
  local cap
  cap="$(cat "${AW_STATE_DIR:-$HOME/.agentic-workflow}/heavy-slots-cap" 2>/dev/null)"
  case $cap in
    ""|*[!0-9]*) printf '%s\n' "$1" ;;
    *) if [ "$((10#$cap))" -gt 0 ]; then printf '%s\n' "$((10#$cap))"; else printf '%s\n' "$1"; fi ;;
  esac
}

# heavy_light_cap <fallback>: the light cap file's number when it is a whole number of 1 or more, else <fallback>.
heavy_light_cap() {
  local cap
  cap="$(cat "${AW_STATE_DIR:-$HOME/.agentic-workflow}/heavy-light-cap" 2>/dev/null)"
  case $cap in
    ""|*[!0-9]*) printf '%s\n' "$1" ;;
    *) if [ "$((10#$cap))" -gt 0 ]; then printf '%s\n' "$((10#$cap))"; else printf '%s\n' "$1"; fi ;;
  esac
}

# heavy_reserve <slots>: the reserve file's number (0 when missing or not a whole number), at most <slots> - 1, so a
# non-meta job always has a slot (#2060, owner 2026-11-05; with 1 slot there is no reserve).
heavy_reserve() {
  local reserve
  reserve="$(cat "${AW_STATE_DIR:-$HOME/.agentic-workflow}/heavy-meta-reserve" 2>/dev/null)"
  case $reserve in ""|*[!0-9]*) reserve=0 ;; esac
  [ "$reserve" -gt "$(($1 - 1))" ] && reserve="$(($1 - 1))"
  printf '%s\n' "$reserve"
}

# heavy_cpu_count: host logical CPU count (positive integer; fallback 4). AW_HEAVY_TEST_CPUS overrides in tests.
heavy_cpu_count() {
  local n="${AW_HEAVY_TEST_CPUS:-}"
  case $n in ""|*[!0-9]*) n="" ;; *) [ "$((10#$n))" -gt 0 ] && n="$((10#$n))" || n="" ;; esac
  if [ -z "$n" ]; then
    n="$(nproc 2>/dev/null || sysctl -n hw.ncpu 2>/dev/null || getconf _NPROCESSORS_ONLN 2>/dev/null || echo 4)"
    case $n in ""|*[!0-9]*) n=4 ;; *) [ "$((10#$n))" -gt 0 ] && n="$((10#$n))" || n=4 ;; esac
  fi
  printf '%s\n' "$n"
}

# heavy_registry_file: path to the per-class parallelism registry JSON (AW_HEAVY_REGISTRY wins over $AW_STATE_DIR/heavy-registry.json).
heavy_registry_file() {
  if [ -n "${AW_HEAVY_REGISTRY:-}" ]; then
    printf '%s\n' "$AW_HEAVY_REGISTRY"
  else
    printf '%s\n' "${AW_STATE_DIR:-$HOME/.agentic-workflow}/heavy-registry.json"
  fi
}

# heavy_builtin_classes: built-in job classes, in display order.
heavy_builtin_classes() {
  printf '%s\n' dotnet-build dotnet-test xcodebuild ios-sim playwright ui-evidence lint bash-test prose default
}

# Single-pass in-memory registry snapshot cache: reads the file with pure-bash builtins (zero stat forks, follows
# symlinks, detects same-second equal-length edits) and parses via jq (or python3) only when bytes change. Failed/torn
# parses are never cached so the next pass re-reads cleanly. Subsequent lookups scan the snapshot with builtins only.
_HEAVY_REG_SNAP=""
_HEAVY_REG_VALID=0
_HEAVY_REG_KEY=""
_HEAVY_REG_BYTES=""
_HEAVY_REG_PINNED=0

# heavy_registry_refresh [force]: parse heavy_registry_file when missing from cache or modified on disk.
# Returns 0 when a valid JSON object registry is loaded, 1 otherwise.
heavy_registry_refresh() {
  local force="${1:-}" reg raw_bytes="" raw=""
  reg="$(heavy_registry_file)"
  if [ ! -f "$reg" ] || [ ! -r "$reg" ]; then
    _HEAVY_REG_SNAP=""; _HEAVY_REG_VALID=0; _HEAVY_REG_KEY=""; _HEAVY_REG_BYTES=""
    return 1
  fi
  { IFS= read -r -d '' raw_bytes || true; } 2>/dev/null < "$reg"
  if [ "$force" != force ] && [ "$_HEAVY_REG_VALID" = 1 ] && [ "$_HEAVY_REG_KEY" = "$reg" ] && [ "$_HEAVY_REG_BYTES" = "$raw_bytes" ]; then
    return 0
  fi
  if [ -n "$raw_bytes" ]; then
    if command -v jq >/dev/null 2>&1; then
      raw="$(printf '%s' "$raw_bytes" | jq -r '
        if type != "object" then error("not object") else . end
        | (if (.classes | type) == "object" then .classes else . end) as $t
        | "VALID",
          ($t | to_entries[]
            | select((.value | type) == "object" and (.key | test("^[A-Za-z0-9_.-]+$")))
            | .key as $k | .value as $v
            | (
                def sc(x): if (x | type) == "number" or (x | type) == "string" or (x | type) == "boolean"
                           then (x | tostring | gsub("[\t\r\n]"; "") | if . == "" then "-" else . end) else "-" end;
                "C\t\($k)\t\(sc($v.slots))\t\(sc($v.cpus))\t\(sc($v.msbuild_m))"
              ),
              (if ($v.env | type) == "object" then
                 $v.env | to_entries[]
                 | select((.key | test("^[A-Za-z_][A-Za-z0-9_]*$")) and ((.value | type) == "string" or (.value | type) == "number" or (.value | type) == "boolean"))
                 | "E\t\($k)\t\(.key)\t\(.value | tostring | gsub("[\r\n]"; ""))"
               else empty end)
          )
      ' 2>/dev/null)" || raw=""
    elif command -v python3 >/dev/null 2>&1; then
      raw="$(printf '%s' "$raw_bytes" | python3 -I -c '
import json, re, sys
try:
    data = json.load(sys.stdin)
except Exception:
    sys.exit(1)
if not isinstance(data, dict):
    sys.exit(1)
table = data.get("classes") if isinstance(data.get("classes"), dict) else data
def sc(val):
    if isinstance(val, bool):
        return "true" if val else "false"
    if isinstance(val, (int, float, str)):
        s = re.sub(r"[\t\r\n]", "", str(val))
        return s if s else "-"
    return "-"
print("VALID")
for k, v in table.items():
    if not isinstance(v, dict) or not re.match(r"^[A-Za-z0-9_.-]+$", str(k)):
        continue
    sl = sc(v.get("slots"))
    cp = sc(v.get("cpus"))
    mm = sc(v.get("msbuild_m"))
    print("C\t{}\t{}\t{}\t{}".format(k, sl, cp, mm))
    env = v.get("env")
    if isinstance(env, dict):
        for ek, ev in env.items():
            if re.match(r"^[A-Za-z_][A-Za-z0-9_]*$", str(ek)) and isinstance(ev, (str, int, float, bool)):
                s = ("true" if ev else "false") if isinstance(ev, bool) else re.sub(r"[\r\n]", "", str(ev))
                print(f"E\t{k}\t{ek}\t{s}")
' 2>/dev/null)" || raw=""
    fi
  fi
  case "$raw" in
    VALID|VALID$'\n'*)
      _HEAVY_REG_SNAP="${raw#VALID}"
      _HEAVY_REG_SNAP="${_HEAVY_REG_SNAP#$'\n'}"
      _HEAVY_REG_VALID=1
      _HEAVY_REG_KEY="$reg"
      _HEAVY_REG_BYTES="$raw_bytes"
      return 0 ;;
  esac
  _HEAVY_REG_SNAP=""; _HEAVY_REG_VALID=0; _HEAVY_REG_KEY=""; _HEAVY_REG_BYTES=""
  return 1
}

# _heavy_reg_ensure: refresh unless caller pinned the snapshot for the current pass (avoids re-reading per waiter).
_heavy_reg_ensure() {
  [ "$_HEAVY_REG_PINNED" = 1 ] && return 0
  heavy_registry_refresh >/dev/null 2>&1 || true
}

# _heavy_reg_field <class> <field_index>: field_index is 1=slots, 2=cpus, 3=msbuild_m; sets _HEAVY_REG_VAL.
_heavy_reg_field() {
  local want="$1" idx="$2" kind cls s c m
  _HEAVY_REG_VAL=""
  _heavy_reg_ensure
  [ "$_HEAVY_REG_VALID" = 1 ] && [ -n "$_HEAVY_REG_SNAP" ] || return 1
  while IFS=$'\t' read -r kind cls s c m; do
    [ "$kind" = C ] && [ "$cls" = "$want" ] || continue
    case "$idx" in
      1) [ "$s" = "-" ] || _HEAVY_REG_VAL="$s" ;;
      2) [ "$c" = "-" ] || _HEAVY_REG_VAL="$c" ;;
      3) [ "$m" = "-" ] || _HEAVY_REG_VAL="$m" ;;
    esac
    return 0
  done <<< "$_HEAVY_REG_SNAP"
  return 1
}

# heavy_registry_classes: all built-in classes plus any custom classes defined in the registry JSON (deduplicated, one per line).
heavy_registry_classes() {
  local seen=" " c kind cls _rest
  for c in $(heavy_builtin_classes); do
    printf '%s\n' "$c"
    seen="$seen$c "
  done
  _heavy_reg_ensure
  if [ "$_HEAVY_REG_VALID" = 1 ] && [ -n "$_HEAVY_REG_SNAP" ]; then
    while IFS=$'\t' read -r kind cls _rest; do
      [ "$kind" = C ] && [ -n "$cls" ] || continue
      case "$cls" in *[!A-Za-z0-9_.-]*) continue ;; esac
      case "$seen" in *" $cls "*) continue ;; esac
      printf '%s\n' "$cls"
      seen="$seen$cls "
    done <<< "$_HEAVY_REG_SNAP"
  fi
}

# _heavy_dotnet_default_cap: default slot cap for dotnet-build / dotnet-test.
# Reuses heavy_light_cap when $AW_STATE_DIR/heavy-light-cap is set, else AW_HEAVY_LIGHT_SLOTS, else clamp(cores / 4, 2, 6).
_heavy_dotnet_default_cap() {
  local cap cores
  cap="$(heavy_light_cap "")"
  if [ -n "$cap" ]; then printf '%s\n' "$cap"; return 0; fi
  cap="${AW_HEAVY_LIGHT_SLOTS:-}"
  case $cap in ""|*[!0-9]*) cap="" ;; *) [ "$((10#$cap))" -gt 0 ] && cap="$((10#$cap))" || cap="" ;; esac
  if [ -n "$cap" ]; then printf '%s\n' "$cap"; return 0; fi
  cores="$(heavy_cpu_count)"
  cap=$((cores / 4))
  [ "$cap" -lt 2 ] && cap=2
  [ "$cap" -gt 6 ] && cap=6
  printf '%s\n' "$cap"
}

# heavy_class_cap <class> [fallback]: slot cap for <class> (registry override > built-in default > fallback).
# `default` always delegates to heavy_cap so status and box-wide enforcement stay consistent with heavy-slots-cap.
heavy_class_cap() {
  local cls="${1:-default}" fb="${2:-}" ov=""
  if [ "$cls" = default ]; then
    case $fb in ""|*[!0-9]*) fb=1 ;; *) [ "$((10#$fb))" -gt 0 ] && fb="$((10#$fb))" || fb=1 ;; esac
    heavy_cap "$fb"
    return 0
  fi
  _heavy_reg_field "$cls" 1 && ov="$_HEAVY_REG_VAL"
  case $ov in ""|*[!0-9]*) ov="" ;; *) [ "$((10#$ov))" -gt 0 ] && ov="$((10#$ov))" || ov="" ;; esac
  if [ -n "$ov" ]; then printf '%s\n' "$ov"; return 0; fi
  case "$cls" in
    dotnet-build|dotnet-test) _heavy_dotnet_default_cap ;;
    xcodebuild|ios-sim) printf '1\n' ;;
    playwright|ui-evidence) printf '2\n' ;;
    lint|bash-test) printf '6\n' ;;
    prose) printf '8\n' ;;
    *)
      case $fb in ""|*[!0-9]*) fb=2 ;; *) [ "$((10#$fb))" -gt 0 ] && fb="$((10#$fb))" || fb=2 ;; esac
      printf '%s\n' "$fb" ;;
  esac
}

# heavy_class_cpus <class>: default DOTNET_PROCESSOR_COUNT for <class> (registry override > built-in default).
heavy_class_cpus() {
  local cls="${1:-default}" ov=""
  _heavy_reg_field "$cls" 2 && ov="$_HEAVY_REG_VAL"
  case $ov in ""|*[!0-9]*) ov="" ;; *) [ "$((10#$ov))" -gt 0 ] && ov="$((10#$ov))" || ov="" ;; esac
  if [ -n "$ov" ]; then printf '%s\n' "$ov"; return 0; fi
  case "$cls" in
    dotnet-build|dotnet-test) printf '2\n' ;;
    *) printf '4\n' ;;
  esac
}

# heavy_class_msbuild_m <class>: MSBuild -m:<N> cap for <class> (0 disables injection).
# Precedence: AW_HEAVY_MSBUILD_M env > registry msbuild_m > built-in default (2 for dotnet-build/dotnet-test, 0 otherwise).
heavy_class_msbuild_m() {
  local cls="${1:-default}" ov="${AW_HEAVY_MSBUILD_M:-}"
  case $ov in
    ""|*[!0-9]*) ov="" ;;
    *) printf '%s\n' "$((10#$ov))"; return 0 ;;
  esac
  _heavy_reg_field "$cls" 3 && ov="$_HEAVY_REG_VAL"
  case $ov in
    ""|*[!0-9]*) ov="" ;;
    *) printf '%s\n' "$((10#$ov))"; return 0 ;;
  esac
  case "$cls" in
    dotnet-build|dotnet-test) printf '2\n' ;;
    *) printf '0\n' ;;
  esac
}

# heavy_class_env <class>: KEY=VALUE lines for <class> (registry overrides built-in defaults).
heavy_class_env() {
  local cls="${1:-default}" kind c k v seen=" "
  _heavy_reg_ensure
  if [ "$_HEAVY_REG_VALID" = 1 ] && [ -n "$_HEAVY_REG_SNAP" ]; then
    while IFS=$'\t' read -r kind c k v; do
      [ "$kind" = E ] && [ "$c" = "$cls" ] && [ -n "$k" ] || continue
      seen="$seen$k "
      printf '%s=%s\n' "$k" "$v"
    done <<< "$_HEAVY_REG_SNAP"
  fi
  case "$cls" in
    dotnet-build|dotnet-test)
      case "$seen" in *" MSBUILDDISABLENODEREUSE "*) ;; *) printf 'MSBUILDDISABLENODEREUSE=1\n' ;; esac
      case "$seen" in *" DOTNET_CLI_USE_MSBUILD_SERVER "*) ;; *) printf 'DOTNET_CLI_USE_MSBUILD_SERVER=0\n' ;; esac ;;
  esac
}

# heavy_classify_cmd <argv...>: auto-classify a wrapped command into a job-type registry class (pure bash, zero forks).
# Order matters: test scripts and dotnet subcommands are matched before generic path substrings (Aw.Evidence, playwright, ios-sim)
# so `dotnet build src/Evidence/Aw.Evidence.Host/...` classifies as dotnet-build, not ui-evidence, and whole-solution / publish /
# pack / format / verify-changed stay on `default` (box-wide memory-guarded pool or session-only).
heavy_classify_cmd() {
  local cmd0="${1:-}" line
  cmd0="${cmd0##*/}"
  line=" $* "
  line="${line//\/dotnet / dotnet }"
  line="${line//\/xcodebuild / xcodebuild }"
  line="${line//\/vale / vale }"
  line="${line//\/eslint / eslint }"
  line="${line//\/shellcheck / shellcheck }"
  # 1. Bash test suites first (even when their path contains ui-evidence/ios-sim/playwright).
  case "$line" in
    *"bash-tests.sh"*|*.test.sh*) printf 'bash-test\n'; return 0 ;;
  esac
  # 2. Whole-solution builds/tests stay on `default` (box-wide memory-guarded pool).
  case "$line" in
    *".sln "*|*".slnx "*|*" --solution "*|*" --solution="*) printf 'default\n'; return 0 ;;
  esac
  # 3. Direct dotnet subcommands before path substrings (so Aw.Evidence builds/tests don't route to ui-evidence).
  # Bare `dotnet build` / `dotnet test` (no project target) implicitly build/test the solution -> `default` (heavy-job.lock).
  # `dotnet test --no-build` compiles nothing -> `default` (stays session-only light in heavy.sh).
  case "$line" in
    *" dotnet test "*)
      case "$line" in
        *" --no-build "*) printf 'default\n'; return 0 ;;
        *" --project "*|*" --project="*|*".csproj "*|*".fsproj "*|*".vbproj "*|*".proj "*|*" tests/"*)
          printf 'dotnet-test\n'; return 0 ;;
        *) printf 'default\n'; return 0 ;;
      esac ;;
    *" dotnet build "*|*" dotnet msbuild "*|*" dotnet restore "*)
      case "$line" in
        *".csproj "*|*".fsproj "*|*".vbproj "*|*".proj "*|*" --project "*|*" --project="*)
          printf 'dotnet-build\n'; return 0 ;;
        *) printf 'default\n'; return 0 ;;
      esac ;;
    *" dotnet publish "*|*" dotnet pack "*|*" dotnet format "*) printf 'default\n'; return 0 ;;
    *" dotnet run "*)
      case "$line" in
        *"Aw.Evidence"*|*"ui-evidence"*) printf 'ui-evidence\n'; return 0 ;;
        *) printf 'dotnet-build\n'; return 0 ;;
      esac ;;
  esac
  # 4. Xcode / iOS Simulator / Playwright / UI Evidence / Prose / Lint.
  if [ "$cmd0" = xcodebuild ]; then printf 'xcodebuild\n'; return 0; fi
  case "$line" in
    *" xcodebuild "*) printf 'xcodebuild\n'; return 0 ;;
    *"ios-sim"*|*"xcrun simctl"*|*" simctl "*) printf 'ios-sim\n'; return 0 ;;
    *"ui-evidence"*|*"Aw.Evidence"*) printf 'ui-evidence\n'; return 0 ;;
    *"playwright"*) printf 'playwright\n'; return 0 ;;
    *" vale "*|*"check-prose.sh"*) printf 'prose\n'; return 0 ;;
    *" eslint "*|*" shellcheck "*|*"check-deps.mjs"*|*"check-rules.mjs"*|*"check-env-example.sh"*|*"sync-rules.sh"*|*"check-skills-"*) printf 'lint\n'; return 0 ;;
  esac
  printf 'default\n'
}

# heavy_scan_msbuild_m <argv...>: shared MSBuild -m / -maxcpucount scanner used by heavy.sh and heavy-nudge.sh.
# Sets:
#   HEAVY_M_IS_MSBUILD  1 when argv invokes `dotnet build|msbuild|publish|pack|restore` directly, else ""
#   HEAVY_M_HAS         1 when an explicit -m / -maxcpucount / /m flag appears before `--`, else ""
#   HEAVY_M_SKIP        1 when a help/version flag appears before `--`, else ""
#   HEAVY_M_BARE        1 when a bare `-m` / `-maxcpucount` (unbounded cores) appears, else ""
#   HEAVY_M_ARG         the matched flag text (e.g. `-m:8`, `-m 8`, `--maxcpucount=16`, `-m`)
#   HEAVY_M_VAL         parsed integer value when present, else ""
heavy_scan_msbuild_m() {
  local cmd0="${1:-}" sub="${2:-}" a next v
  HEAVY_M_IS_MSBUILD=""; HEAVY_M_HAS=""; HEAVY_M_SKIP=""; HEAVY_M_BARE=""; HEAVY_M_ARG=""; HEAVY_M_VAL=""
  [ "${cmd0##*/}" = dotnet ] || return 0
  case "$sub" in
    build|msbuild|publish|pack|restore) HEAVY_M_IS_MSBUILD=1 ;;
    *) return 0 ;;
  esac
  shift 2
  while [ "$#" -gt 0 ]; do
    a="$1"; shift
    case "$a" in
      --) break ;;
      -h|--help|-\?|-version|--version|-ver) HEAVY_M_SKIP=1; break ;;
      -[mM]|/[mM]|-[mM][aA][xX][cC][pP][uU][cC][oO][uU][nN][tT]|--[mM][aA][xX][cC][pP][uU][cC][oO][uU][nN][tT]|/[mM][aA][xX][cC][pP][uU][cC][oO][uU][nN][tT])
        HEAVY_M_HAS=1
        next="${1:-}"
        case "$next" in
          [0-9]*)
            case "$next" in
              *[!0-9]*) HEAVY_M_BARE=1; HEAVY_M_ARG="$a"; HEAVY_M_VAL="" ;;
              *) HEAVY_M_BARE=""; HEAVY_M_ARG="$a $next"; HEAVY_M_VAL="$((10#$next))"; shift ;;
            esac ;;
          *) HEAVY_M_BARE=1; HEAVY_M_ARG="$a"; HEAVY_M_VAL="" ;;
        esac ;;
      -[mM]:*|/[mM]:*|-[mM]=*|-[mM][aA][xX][cC][pP][uU][cC][oO][uU][nN][tT]:*|--[mM][aA][xX][cC][pP][uU][cC][oO][uU][nN][tT]:*|/[mM][aA][xX][cC][pP][uU][cC][oO][uU][nN][tT]:*|-[mM][aA][xX][cC][pP][uU][cC][oO][uU][nN][tT]=*|--[mM][aA][xX][cC][pP][uU][cC][oO][uU][nN][tT]=*)
        HEAVY_M_HAS=1; HEAVY_M_ARG="$a"; HEAVY_M_BARE=""
        v="${a#*:}"; [ "$v" = "$a" ] && v="${a#*=}"
        case "$v" in
          ""|*[!0-9]*) HEAVY_M_VAL=""; HEAVY_M_BARE=1 ;;
          *) HEAVY_M_VAL="$((10#$v))" ;;
        esac ;;
    esac
  done
  return 0
}
