#!/usr/bin/env bash
# config/lib/heavy-config.sh — the one reader of the box's heavy-slot files and job-type parallelism registry (#2061, #7482),
# sourced by scripts/heavy.sh and config/lib/locks.sh. Wait loops read the files again on every pass, so a cap lowered,
# a reserve raised, or a registry edit made while a job waits applies to its next look. Sindri reads the cap/reserve files in HeavyCap.cs.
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
  case $cap in ""|*[!0-9]*|0) printf '%s\n' "$1" ;; *) printf '%s\n' "$cap" ;; esac
}

# heavy_light_cap <fallback>: the light cap file's number when it is a whole number of 1 or more, else <fallback>.
heavy_light_cap() {
  local cap
  cap="$(cat "${AW_STATE_DIR:-$HOME/.agentic-workflow}/heavy-light-cap" 2>/dev/null)"
  case $cap in ""|*[!0-9]*|0) printf '%s\n' "$1" ;; *) printf '%s\n' "$cap" ;; esac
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
  case $n in ""|*[!0-9]*|0) n="" ;; esac
  if [ -z "$n" ]; then
    n="$(nproc 2>/dev/null || sysctl -n hw.ncpu 2>/dev/null || getconf _NPROCESSORS_ONLN 2>/dev/null || echo 4)"
    case $n in ""|*[!0-9]*|0) n=4 ;; esac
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

# _heavy_registry_query <mode> [class] [field]: query the registry JSON file with jq (preferred) or python3.
# Accepts either {"classes": {"<class>": {...}}} or flat {"<class>": {...}}. Missing or malformed files yield empty output.
_heavy_registry_query() {
  local mode="$1" cls="${2:-}" fld="${3:-}" reg
  reg="$(heavy_registry_file)"
  [ -f "$reg" ] && [ -r "$reg" ] || return 1
  if command -v jq >/dev/null 2>&1; then
    case "$mode" in
      valid)
        jq -e 'type == "object"' "$reg" >/dev/null 2>&1
        return $? ;;
      field)
        jq -r --arg c "$cls" --arg f "$fld" '
          (if (.classes | type) == "object" then .classes[$c] else .[$c] end) as $e
          | if ($e | type) == "object" and ($e[$f] | type) != "null" and ($e[$f] | type) != "object" and ($e[$f] | type) != "array"
            then ($e[$f] | tostring) else empty end
        ' "$reg" 2>/dev/null
        return $? ;;
      env)
        jq -r --arg c "$cls" '
          (if (.classes | type) == "object" then .classes[$c] else .[$c] end) as $e
          | if ($e | type) == "object" and ($e.env | type) == "object"
            then ($e.env | to_entries[] | select(.key | test("^[A-Za-z_][A-Za-z0-9_]*$")) | select((.value | type) == "string" or (.value | type) == "number" or (.value | type) == "boolean") | "\(.key)=\(.value)")
            else empty end
        ' "$reg" 2>/dev/null
        return $? ;;
      classes)
        jq -r '
          if (.classes | type) == "object" then
            .classes | keys_unsorted[]
          elif type == "object" then
            to_entries[] | select((.value | type) == "object") | .key
          else empty end
        ' "$reg" 2>/dev/null
        return $? ;;
    esac
  elif command -v python3 >/dev/null 2>&1; then
    python3 -I - "$reg" "$mode" "$cls" "$fld" <<'PY' 2>/dev/null
import json, re, sys
path, mode, cls, fld = sys.argv[1:5]
try:
    with open(path, "r", encoding="utf-8") as fh:
        data = json.load(fh)
except Exception:
    sys.exit(1)
if not isinstance(data, dict):
    sys.exit(1)
if mode == "valid":
    sys.exit(0)
table = data.get("classes") if isinstance(data.get("classes"), dict) else data
if mode == "classes":
    for k, v in table.items():
        if isinstance(v, dict):
            print(k)
elif mode == "field":
    entry = table.get(cls)
    if isinstance(entry, dict) and fld in entry:
        val = entry[fld]
        if isinstance(val, bool):
            print("true" if val else "false")
        elif isinstance(val, (int, float, str)):
            print(val)
elif mode == "env":
    entry = table.get(cls)
    if isinstance(entry, dict) and isinstance(entry.get("env"), dict):
        for k, v in entry["env"].items():
            if re.match(r"^[A-Za-z_][A-Za-z0-9_]*$", str(k)) and isinstance(v, (str, int, float, bool)):
                s = ("true" if v else "false") if isinstance(v, bool) else str(v)
                print(f"{k}={s}")
PY
    return $?
  fi
  return 1
}

# heavy_registry_classes: all built-in classes plus any custom classes defined in the registry JSON (deduplicated, one per line).
heavy_registry_classes() {
  local seen=" " c extra
  for c in $(heavy_builtin_classes); do
    printf '%s\n' "$c"
    seen="$seen$c "
  done
  extra="$(_heavy_registry_query classes 2>/dev/null)" || true
  if [ -n "$extra" ]; then
    while IFS= read -r c; do
      [ -n "$c" ] || continue
      case "$c" in *[!A-Za-z0-9_.-]*) continue ;; esac
      case "$seen" in *" $c "*) continue ;; esac
      printf '%s\n' "$c"
      seen="$seen$c "
    done <<< "$extra"
  fi
}

# heavy_class_known <class>: exit 0 when <class> is a built-in class or defined in the registry JSON.
heavy_class_known() {
  local want="${1:-}" c
  [ -n "$want" ] || return 1
  while IFS= read -r c; do
    [ "$c" = "$want" ] && return 0
  done <<< "$(heavy_registry_classes)"
  return 1
}

# _heavy_dotnet_default_cap: default slot cap for dotnet-build / dotnet-test.
# Uses $AW_STATE_DIR/heavy-light-cap when set, else AW_HEAVY_LIGHT_SLOTS when set, else clamp(cores / 4, 2, 6).
_heavy_dotnet_default_cap() {
  local cap cores
  cap="$(cat "${AW_STATE_DIR:-$HOME/.agentic-workflow}/heavy-light-cap" 2>/dev/null)"
  case $cap in ""|*[!0-9]*|0) cap="" ;; esac
  if [ -n "$cap" ]; then printf '%s\n' "$cap"; return 0; fi
  cap="${AW_HEAVY_LIGHT_SLOTS:-}"
  case $cap in ""|*[!0-9]*|0) cap="" ;; esac
  if [ -n "$cap" ]; then printf '%s\n' "$cap"; return 0; fi
  cores="$(heavy_cpu_count)"
  cap=$((cores / 4))
  [ "$cap" -lt 2 ] && cap=2
  [ "$cap" -gt 6 ] && cap=6
  printf '%s\n' "$cap"
}

# heavy_class_cap <class> [fallback]: slot cap for <class> (registry override > built-in default > fallback).
heavy_class_cap() {
  local cls="${1:-default}" fb="${2:-}" ov
  ov="$(_heavy_registry_query field "$cls" slots 2>/dev/null)" || ov=""
  case $ov in ""|*[!0-9]*|0) ov="" ;; esac
  if [ -n "$ov" ]; then printf '%s\n' "$ov"; return 0; fi
  case "$cls" in
    dotnet-build|dotnet-test) _heavy_dotnet_default_cap ;;
    xcodebuild|ios-sim) printf '1\n' ;;
    playwright|ui-evidence) printf '2\n' ;;
    lint|bash-test) printf '6\n' ;;
    prose) printf '8\n' ;;
    default)
      case $fb in ""|*[!0-9]*|0) fb=1 ;; esac
      heavy_cap "$fb" ;;
    *)
      case $fb in ""|*[!0-9]*|0) fb=2 ;; esac
      printf '%s\n' "$fb" ;;
  esac
}

# heavy_class_cpus <class>: default DOTNET_PROCESSOR_COUNT for <class> (registry override > built-in default).
heavy_class_cpus() {
  local cls="${1:-default}" ov
  ov="$(_heavy_registry_query field "$cls" cpus 2>/dev/null)" || ov=""
  case $ov in ""|*[!0-9]*|0) ov="" ;; esac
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
  ov="$(_heavy_registry_query field "$cls" msbuild_m 2>/dev/null)" || ov=""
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
  local cls="${1:-default}" reg_env line k seen=" "
  reg_env="$(_heavy_registry_query env "$cls" 2>/dev/null)" || reg_env=""
  if [ -n "$reg_env" ]; then
    while IFS= read -r line; do
      [ -n "$line" ] || continue
      k="${line%%=*}"
      seen="$seen$k "
      printf '%s\n' "$line"
    done <<< "$reg_env"
  fi
  case "$cls" in
    dotnet-build|dotnet-test)
      case "$seen" in *" MSBUILDDISABLENODEREUSE "*) ;; *) printf 'MSBUILDDISABLENODEREUSE=1\n' ;; esac
      case "$seen" in *" DOTNET_CLI_USE_MSBUILD_SERVER "*) ;; *) printf 'DOTNET_CLI_USE_MSBUILD_SERVER=0\n' ;; esac ;;
  esac
}

# heavy_classify_cmd <argv...>: auto-classify a wrapped command into a job-type registry class (pure bash, no forks).
heavy_classify_cmd() {
  local cmd0="${1:-}" line
  cmd0="${cmd0##*/}"
  line=" $* "
  line="${line//\/dotnet / dotnet }"
  line="${line//\/xcodebuild / xcodebuild }"
  line="${line//\/vale / vale }"
  line="${line//\/eslint / eslint }"
  line="${line//\/shellcheck / shellcheck }"
  if [ "$cmd0" = xcodebuild ]; then printf 'xcodebuild\n'; return 0; fi
  case "$line" in
    *" xcodebuild "*) printf 'xcodebuild\n'; return 0 ;;
    *"ios-sim"*|*"xcrun simctl"*|*" simctl "*) printf 'ios-sim\n'; return 0 ;;
    *"ui-evidence"*|*"Aw.Evidence"*) printf 'ui-evidence\n'; return 0 ;;
    *"playwright"*) printf 'playwright\n'; return 0 ;;
    *" dotnet test "*) printf 'dotnet-test\n'; return 0 ;;
    *" dotnet build "*|*" dotnet msbuild "*|*" dotnet publish "*|*" dotnet pack "*|*" dotnet restore "*|*" dotnet run "*) printf 'dotnet-build\n'; return 0 ;;
    *" vale "*|*"check-prose.sh"*) printf 'prose\n'; return 0 ;;
    *"bash-tests.sh"*|*.test.sh*) printf 'bash-test\n'; return 0 ;;
    *" dotnet format "*|*" eslint "*|*" shellcheck "*|*"check-deps.mjs"*|*"check-rules.mjs"*|*"check-env-example.sh"*|*"sync-rules.sh"*|*"check-skills-"*|*"format-touched.sh"*|*"verify-changed.sh"*) printf 'lint\n'; return 0 ;;
  esac
  printf 'default\n'
}
