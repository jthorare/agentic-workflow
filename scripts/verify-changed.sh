#!/usr/bin/env bash
# scripts/verify-changed.sh — fast inner-loop shift-left verification gate.
#
# Usage: scripts/verify-changed.sh [--base REF] [--no-fetch] [--dry-run] [--json] [--root DIR]
#
# Fetches origin/main (unless --no-fetch, --dry-run, or a non-origin --base is given), inspects
# changed files since the merge-base with --base (default origin/main) including uncommitted and
# untracked working-tree files, and runs ONLY the affected deterministic checks:
#   1. dotnet-format : dotnet format --verify-no-changes on touched C# files (via format-touched.sh)
#   2. prose         : scripts/check-prose.sh --base <merge-base> on touched docs/skills Markdown
#   3. tool-examples : node scripts/check-tool-examples.mjs when skills/tool-examples/golden change
#   4. deps          : node scripts/check-deps.mjs when deps.yaml or *.csproj change
#   5. bash-tests    : affected scripts/tests/*.test.sh (each in an isolated temp sandbox)
#   6. dotnet-test   : targeted `dotnet build <proj> -m:2 -warnaserror` followed by
#                      `dotnet test --project <proj> --no-build --filter-not-trait Lane=heavy --ignore-exit-code 8`,
#                      both routed through scripts/heavy.sh --light (never passing -m:2 to MTP dotnet test)
#
# Exit codes:
#   0  all selected checks passed (or --dry-run succeeded, or no checks were affected)
#   1  one or more checks failed
#   2  usage error, invalid --base ref, unsafe changed path, or missing prerequisite
#
# Bash 3.2 compatible (macOS /bin/bash and Linux bash). Needs git and jq.
set -uo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"

usage() {
  awk 'NR < 3 { next } /^#/ { sub(/^# ?/, ""); print; next } { exit }' "${BASH_SOURCE[0]}" >&2
}

base="origin/main"
base_explicit=0
no_fetch=0
dry_run=0
json_out=0
root_arg=""

while [ $# -gt 0 ]; do
  case "$1" in
    --base)
      [ $# -ge 2 ] && [ -n "$2" ] || { echo "verify-changed: --base requires a ref" >&2; usage; exit 2; }
      base="$2"; base_explicit=1; shift 2 ;;
    --base=*)
      base="${1#--base=}"; base_explicit=1
      [ -n "$base" ] || { echo "verify-changed: --base requires a ref" >&2; usage; exit 2; }
      shift ;;
    --no-fetch) no_fetch=1; shift ;;
    --dry-run) dry_run=1; shift ;;
    --json) json_out=1; shift ;;
    --root)
      [ $# -ge 2 ] && [ -n "$2" ] || { echo "verify-changed: --root requires a directory" >&2; usage; exit 2; }
      root_arg="$2"; shift 2 ;;
    --root=*)
      root_arg="${1#--root=}"
      [ -n "$root_arg" ] || { echo "verify-changed: --root requires a directory" >&2; usage; exit 2; }
      shift ;;
    -h|--help) usage; exit 0 ;;
    *) echo "verify-changed: unknown option: $1" >&2; usage; exit 2 ;;
  esac
done

command -v git >/dev/null 2>&1 || { echo "verify-changed: git is missing" >&2; exit 2; }
command -v jq >/dev/null 2>&1 || { echo "verify-changed: jq is missing" >&2; exit 2; }

# Validate --base against option injection, whitespace, control characters, and diff-range syntax.
validate_ref() {
  local ref="$1"
  [ -n "$ref" ] || return 1
  case "$ref" in
    -*) return 1 ;;
    *".."*|*" "*|*$'\t'*|*$'\n'*|*$'\r'*) return 1 ;;
  esac
  return 0
}
validate_ref "$base" || { echo "verify-changed: unsafe or invalid --base ref: $base" >&2; exit 2; }

if [ -n "$root_arg" ]; then
  [ -d "$root_arg" ] || { echo "verify-changed: --root is not a directory: $root_arg" >&2; exit 2; }
  root="$(git -C "$root_arg" rev-parse --show-toplevel 2>/dev/null)" || {
    echo "verify-changed: --root is not inside a git repo: $root_arg" >&2; exit 2
  }
else
  root="$(git rev-parse --show-toplevel 2>/dev/null || true)"
  if [ -z "$root" ]; then
    root="$(cd "$script_dir/.." && pwd -P)"
    git -C "$root" rev-parse --show-toplevel >/dev/null 2>&1 || {
      echo "verify-changed: not inside a git repo" >&2; exit 2
    }
  fi
fi
root="$(cd "$root" && pwd -P)"

# Validate a repo-relative path against traversal, absolute paths, and control chars.
validate_repo_path() {
  local p="$1"
  [ -n "$p" ] || return 1
  case "$p" in
    /*) return 1 ;;
    ..|../*|*/..|*/../*) return 1 ;;
    *$'\n'*|*$'\r'*|*$'\t'*) return 1 ;;
  esac
  return 0
}

# Pure-bash portable path normalizer (replaces GNU `realpath -m`, works on macOS and Linux).
# Folds `.` and `x/..` segments and turns `\` into `/`. Returns 1 if path climbs above root.
norm_rel_path() {
  local raw="$1" seg n
  raw="${raw//\\//}"
  local segs=() out=()
  IFS=/ read -r -a segs <<< "$raw"
  for seg in "${segs[@]+"${segs[@]}"}"; do
    case "$seg" in
      ''|.) ;;
      ..)
        n=${#out[@]}
        if [ "$n" -eq 0 ]; then return 1; fi
        unset "out[$((n - 1))]"
        out=("${out[@]+"${out[@]}"}") ;;
      *) out+=("$seg") ;;
    esac
  done
  local joined=""
  for seg in "${out[@]+"${out[@]}"}"; do
    joined="${joined:+$joined/}$seg"
  done
  printf '%s' "$joined"
}

has_perl_hires=0
if command -v perl >/dev/null 2>&1 && perl -MTime::HiRes=time -e 'exit 0' 2>/dev/null; then
  has_perl_hires=1
fi
now_ms() {
  if [ "$has_perl_hires" -eq 1 ]; then
    perl -MTime::HiRes=time -e 'printf "%.0f\n", time() * 1000'
  else
    printf '%s000\n' "$(date +%s)"
  fi
}

tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/verify-changed.XXXXXX")" || {
  echo "verify-changed: cannot create temp directory" >&2; exit 2
}
cleanup() { rm -rf "$tmp_dir"; }
trap cleanup EXIT

run_start_ms="$(now_ms)"

# Step 1: Fetch origin/<branch> first when using origin/* (default origin/main), unless --no-fetch or --dry-run.
fetch_attempted=false
fetch_ok=true
fetch_skipped_reason=""
fetch_warning=""

if [ "$no_fetch" -eq 1 ]; then
  fetch_skipped_reason="no-fetch"
elif [ "$dry_run" -eq 1 ]; then
  fetch_skipped_reason="dry-run"
else
  case "$base" in
    origin/*)
      fetch_branch="${base#origin/}"
      if git -C "$root" remote get-url origin >/dev/null 2>&1; then
        fetch_attempted=true
        fetch_err_file="$tmp_dir/fetch.err"
        if ! git -C "$root" fetch --quiet --no-tags origin "$fetch_branch" >"$fetch_err_file" 2>&1; then
          fetch_ok=false
          fetch_warning="$(tr '\n' ' ' < "$fetch_err_file" | sed -E 's/[[:space:]]+/ /g; s/^ //; s/ $//')"
          [ -n "$fetch_warning" ] || fetch_warning="git fetch origin $fetch_branch failed"
        fi
      else
        fetch_skipped_reason="no-origin-remote"
      fi
      ;;
    *)
      if [ "$base_explicit" -eq 1 ]; then
        fetch_skipped_reason="non-origin-base"
      else
        fetch_skipped_reason="no-origin-remote"
      fi
      ;;
  esac
fi

if ! git -C "$root" rev-parse --verify --quiet "${base}^{commit}" >/dev/null 2>&1; then
  if [ "$fetch_attempted" = true ] && [ "$fetch_ok" = false ]; then
    echo "verify-changed: fetch failed ($fetch_warning) and base ref '$base' is not a local commit" >&2
  else
    echo "verify-changed: --base '$base' is not a commit" >&2
  fi
  exit 2
fi

merge_base="$(git -C "$root" merge-base "$base" HEAD 2>/dev/null || git -C "$root" rev-parse "${base}^{commit}")"

if [ "$json_out" -eq 0 ] && [ "$fetch_attempted" = true ] && [ "$fetch_ok" = false ]; then
  echo "verify-changed: warning: git fetch failed ($fetch_warning); using local $base" >&2
fi

# Step 2: Collect changed files since merge-base (committed + staged + unstaged + untracked).
# Always pass `--` before git pathspecs and read NUL-delimited output verbatim.
if ! git -C "$root" diff --no-renames --name-only -z "$merge_base" -- > "$tmp_dir/diff.nul"; then
  echo "verify-changed: git diff failed against $merge_base" >&2; exit 2
fi
if ! git -C "$root" ls-files --others --exclude-standard -z -- > "$tmp_dir/untracked.nul"; then
  echo "verify-changed: git ls-files failed" >&2; exit 2
fi

changed_files=()
raw_seen="$tmp_dir/seen.txt"
: > "$raw_seen"

read_nul_list() {
  local nul_file="$1" f
  while IFS= read -r -d '' f || [ -n "$f" ]; do
    [ -n "$f" ] || continue
    if ! validate_repo_path "$f"; then
      echo "verify-changed: refusing unsafe changed path: $f" >&2
      exit 2
    fi
    printf '%s\n' "$f" >> "$raw_seen"
  done < "$nul_file"
}
read_nul_list "$tmp_dir/diff.nul"
read_nul_list "$tmp_dir/untracked.nul"

LC_ALL=C sort -u "$raw_seen" > "$tmp_dir/changed.sorted"
while IFS= read -r f; do
  [ -n "$f" ] || continue
  changed_files+=("$f")
done < "$tmp_dir/changed.sorted"

# Resolve helper scripts: prefer the target repo's own scripts/, fall back to this script's directory.
resolve_script() {
  local name="$1"
  if [ -f "$root/scripts/$name" ]; then
    printf '%s' "$root/scripts/$name"
  elif [ -f "$script_dir/$name" ]; then
    printf '%s' "$script_dir/$name"
  else
    printf ''
  fi
}

# Resolve heavy wrapper: AW_HEAVY > repo scripts/heavy.sh > ~/.agentic-workflow/bin-r1b/heavy.
heavy_bin=""
if [ -n "${AW_HEAVY:-}" ]; then
  if [ -f "$AW_HEAVY" ]; then
    heavy_bin="$AW_HEAVY"
  else
    echo "verify-changed: AW_HEAVY does not exist: $AW_HEAVY" >&2
    exit 2
  fi
elif [ -f "$root/scripts/heavy.sh" ]; then
  heavy_bin="$root/scripts/heavy.sh"
elif [ -f "$script_dir/heavy.sh" ]; then
  heavy_bin="$script_dir/heavy.sh"
elif [ -f "${AW_STATE_DIR:-$HOME/.agentic-workflow}/bin-r1b/heavy" ]; then
  heavy_bin="${AW_STATE_DIR:-$HOME/.agentic-workflow}/bin-r1b/heavy"
fi

heavy_prefix=()
if [ -n "$heavy_bin" ]; then
  if [ -x "$heavy_bin" ]; then
    heavy_prefix=("$heavy_bin" --light)
  else
    heavy_prefix=(bash "$heavy_bin" --light)
  fi
fi

# Helper: find nearest ancestor directory containing exactly one *.csproj (repo-relative), or empty.
find_owning_csproj_dir() {
  local rel="$1" d cnt
  d="$(dirname "$rel")"
  while :; do
    cnt=0
    for p in "$root/$d"/*.csproj; do
      [ -f "$p" ] || continue
      cnt=$((cnt + 1))
    done
    if [ "$cnt" -eq 1 ]; then
      printf '%s' "$d"
      return 0
    fi
    if [ "$cnt" -gt 1 ]; then
      return 1
    fi
    [ "$d" = "." ] && break
    d="$(dirname "$d")"
  done
  return 1
}

# Helper: portable affected C# test project discovery (same graph semantics as scripts/ci/affected-tests.sh,
# without GNU realpath -m so it runs identically on macOS and Linux).
project_files_of() {
  local pdir="$1" proj imp norm_imp
  for proj in "$root/$pdir"/*.csproj; do
    [ -f "$proj" ] || continue
    printf '%s\n' "$proj"
    while IFS= read -r imp; do
      [ -n "$imp" ] || continue
      norm_imp="$(norm_rel_path "$pdir/$imp")" || continue
      [ -f "$root/$norm_imp" ] && printf '%s\n' "$root/$norm_imp"
    done <<EOF
$(sed -n 's/.*<Import Project="\([^"$]*\)".*/\1/p' "$proj")
EOF
  done
}

links_changed_for() {
  local pdir="$1" proj="$2" inc prefix norm_link cf
  while IFS= read -r inc; do
    [ -n "$inc" ] || continue
    prefix="${inc%%[*%]*}"
    norm_link="$(norm_rel_path "$pdir/$prefix")" || continue
    for cf in "${changed_files[@]+"${changed_files[@]}"}"; do
      case "$cf" in
        "$norm_link"|"$norm_link"/*) return 0 ;;
      esac
    done
  done <<EOF
$(grep -v '<ProjectReference' "$proj" | sed -n 's/.* Include="\(\.\.[^"]*\)".*/\1/p')
EOF
  return 1
}

reaches_changed_proj() {
  local start_dir="$1" changed_dirs_nl="$2"
  local queue=("$start_dir") seen=$'\n' d proj ref norm_ref ref_dir
  while [ "${#queue[@]}" -gt 0 ]; do
    d="${queue[0]}"
    if [ "${#queue[@]}" -gt 1 ]; then
      queue=("${queue[@]:1}")
    else
      queue=()
    fi
    case "$seen" in *$'\n'"$d"$'\n'*) continue ;; esac
    seen="${seen}${d}"$'\n'
    case "$changed_dirs_nl" in *$'\n'"$d"$'\n'*) return 0 ;; esac
    while IFS= read -r proj; do
      [ -n "$proj" ] || continue
      if links_changed_for "$d" "$proj"; then
        return 0
      fi
      while IFS= read -r ref; do
        [ -n "$ref" ] || continue
        norm_ref="$(norm_rel_path "$d/$ref")" || continue
        ref_dir="$(dirname "$norm_ref")"
        [ -n "$ref_dir" ] && [ "$ref_dir" != "." ] && queue+=("$ref_dir")
      done <<EOF
$(sed -n 's/.*<ProjectReference Include="\([^"]*\)".*/\1/p' "$proj" 2>/dev/null || true)
EOF
    done <<EOF
$(project_files_of "$d")
EOF
  done
  return 1
}

# Step 3: Classify changed files into the 6 check categories.
cs_files=()
prose_files=()
need_tool_examples=0
need_deps=0
bash_suites_file="$tmp_dir/bash_suites.txt"
: > "$bash_suites_file"

dotnet_all=0
dotnet_changed_dirs=$'\n'
dotnet_touched=0

add_bash_suite() {
  local s="$1"
  [ -f "$root/$s" ] && [ ! -L "$root/$s" ] || return 0
  printf '%s\n' "$s" >> "$bash_suites_file"
}

add_bash_stem() {
  local stem="$1" cand
  [ -n "$stem" ] || return 0
  add_bash_suite "scripts/tests/${stem}.test.sh"
  for cand in "$root/scripts/tests/${stem}"-*.test.sh; do
    [ -f "$cand" ] || continue
    add_bash_suite "${cand#"$root"/}"
  done
}

add_bash_grep_refs() {
  local needle="$1" hit
  [ -d "$root/scripts/tests" ] || return 0
  # One grep call across all *.test.sh instead of one fork per suite.
  while IFS= read -r hit; do
    [ -n "$hit" ] || continue
    add_bash_suite "${hit#"$root"/}"
  done <<EOF
$(grep -lF -- "$needle" "$root/scripts/tests"/*.test.sh 2>/dev/null || true)
EOF
}

for f in "${changed_files[@]+"${changed_files[@]}"}"; do
  # Skip throwaway spikes for C# checks.
  is_spike=0
  case "$f" in spikes/*) is_spike=1 ;; esac

  # 1. dotnet-format: touched existing .cs files under a single csproj (not spikes, fixtures, evals, obj/bin).
  if [ "$is_spike" -eq 0 ]; then
    case "$f" in
      *.cs)
        case "$f" in
          tests/fixtures/*|evals/*|*/obj/*|*/bin/*|obj/*|bin/*) ;;
          *)
            if [ -f "$root/$f" ] && [ ! -L "$root/$f" ]; then
              if find_owning_csproj_dir "$f" >/dev/null 2>&1; then
                cs_files+=("$f")
              fi
            fi
            ;;
        esac
        ;;
    esac
  fi

  # 2. prose: touched existing Markdown in check-prose.sh scope.
  case "$f" in
    docs/*.md|planning/*.md|skills/*.md|bootstrap/*.md|config/voice/*.md|AGENTS.md|README.md)
      if [ -f "$root/$f" ] && [ ! -L "$root/$f" ]; then
        prose_files+=("$f")
      fi
      ;;
  esac

  # 3. tool-examples: skills, bootstrap, config/tool-examples, MCP golden, or checker itself.
  case "$f" in
    skills/*|bootstrap/*|config/tool-examples/*|tests/Aw.Sindri.Tests/Golden/Mcp/tools-list/*|scripts/check-tool-examples.mjs)
      need_tool_examples=1
      ;;
  esac

  # 4. deps: deps.yaml, any *.csproj, deps schema, or check-deps scripts.
  if [ "$is_spike" -eq 0 ]; then
    case "$f" in
      deps.yaml|*.csproj|schemas/deps.schema.json|scripts/check-deps.mjs|scripts/deps/*)
        need_deps=1
        ;;
    esac
  fi

  # 5. affected scripts/tests/*.test.sh
  case "$f" in
    scripts/tests/*.test.sh)
      add_bash_suite "$f"
      ;;
    scripts/tests/*.unit.mjs)
      base_name="$(basename "$f" .unit.mjs)"
      add_bash_stem "$base_name"
      ;;
    scripts/tests/fixtures/*/*)
      fix_dir="${f#scripts/tests/fixtures/}"
      fix_dir="${fix_dir%%/*}"
      add_bash_stem "$fix_dir"
      ;;
    scripts/ci/*)
      ci_base="$(basename "$f")"
      ci_stem="${ci_base%.*}"
      add_bash_stem "ci-${ci_stem}"
      add_bash_stem "$ci_stem"
      add_bash_grep_refs "$f"
      ;;
    scripts/deps/*)
      add_bash_stem "check-deps"
      ;;
    scripts/scaffold/*)
      add_bash_stem "scaffold"
      ;;
    scripts/lib/*)
      lib_base="$(basename "$f")"
      lib_stem="${lib_base%.*}"
      add_bash_stem "$lib_stem"
      ;;
    scripts/*)
      # Direct top-level script under scripts/ (not nested directories handled above).
      case "$f" in
        scripts/*/*) ;;
        *)
          sc_base="$(basename "$f")"
          sc_stem="${sc_base%.*}"
          add_bash_stem "$sc_stem"
          case "$sc_stem" in
            check-*) add_bash_stem "${sc_stem#check-}" ;;
          esac
          add_bash_grep_refs "$f"
          ;;
      esac
      ;;
    config/lib/heavy-config.sh)
      add_bash_stem "heavy"
      ;;
  esac

  # 6. dotnet-test: track affected C# project dirs and repo-wide triggers.
  if [ "$is_spike" -eq 0 ]; then
    case "$f" in
      Directory.*|global.json|nuget.config|.editorconfig|BannedSymbols*|*.slnx|tests/fixtures/*|tests/*.props|src/*.props|src/Aw.Analyzers/*)
        dotnet_all=1
        dotnet_touched=1
        ;;
      src/*|tests/*)
        proj_dir="$(find_owning_csproj_dir "$f" 2>/dev/null || true)"
        if [ -n "$proj_dir" ]; then
          dotnet_changed_dirs="${dotnet_changed_dirs}${proj_dir}"$'\n'
          dotnet_touched=1
        else
          case "$f" in
            *.cs|*.csproj|*.props|*.targets)
              dotnet_all=1
              dotnet_touched=1
              ;;
          esac
        fi
        ;;
    esac
  fi
done

bash_suites=()
if [ -s "$bash_suites_file" ]; then
  LC_ALL=C sort -u "$bash_suites_file" > "$tmp_dir/bash_suites.sorted"
  while IFS= read -r s; do
    [ -n "$s" ] || continue
    bash_suites+=("$s")
  done < "$tmp_dir/bash_suites.sorted"
fi

dotnet_test_projects=()
if [ "$dotnet_touched" -eq 1 ] && [ -d "$root/tests" ]; then
  dotnet_projects_file="$tmp_dir/dotnet_projects.txt"
  : > "$dotnet_projects_file"
  for t in "$root/tests"/*.Tests; do
    [ -d "$t" ] || continue
    has_csproj=0
    for cp in "$t"/*.csproj; do
      [ -f "$cp" ] && { has_csproj=1; break; }
    done
    [ "$has_csproj" -eq 1 ] || continue
    t_rel="${t#"$root"/}"
    if [ "$dotnet_all" -eq 1 ] || reaches_changed_proj "$t_rel" "$dotnet_changed_dirs"; then
      printf '%s\n' "$t_rel" >> "$dotnet_projects_file"
    fi
  done
  if [ -s "$dotnet_projects_file" ]; then
    LC_ALL=C sort -u "$dotnet_projects_file" > "$tmp_dir/dotnet_projects.sorted"
    while IFS= read -r p; do
      [ -n "$p" ] || continue
      dotnet_test_projects+=("$p")
    done < "$tmp_dir/dotnet_projects.sorted"
  fi
fi

# Step 4: Execution helpers, JSON check recorder, and concise failure excerpts.
checks_jsonl="$tmp_dir/checks.jsonl"
: > "$checks_jsonl"
total_checks=0
passed_checks=0
failed_checks=0
planned_checks=0

# Build a concise, ANSI-stripped failure excerpt (capped at 25 lines / 2000 chars).
make_excerpt() {
  local log_file="$1" clean="$tmp_dir/excerpt.clean" picked="$tmp_dir/excerpt.picked" esc
  [ -s "$log_file" ] || { printf '(no output)'; return 0; }
  esc="$(printf '\033')"
  sed -E "s/${esc}\\[[0-9;]*[A-Za-z]//g" "$log_file" 2>/dev/null | tr -d '\r' > "$clean" || tr -d '\r' < "$log_file" > "$clean"
  local lines
  lines="$(wc -l < "$clean" | tr -d ' ')"
  if [ "$lines" -le 25 ]; then
    cat "$clean" > "$picked"
  else
    {
      grep -E 'error |ERROR|FAIL|FAILED|Exception|Assert\.|finding|not checked|refused|missing|exit [1-9]' "$clean" | head -n 10 || true
      echo "--- tail ---"
      tail -n 15 "$clean"
    } > "$picked"
  fi
  # Cap total bytes cleanly at 2000 chars.
  local out
  out="$(head -c 2000 "$picked")"
  if [ "$(wc -c < "$picked" | tr -d ' ')" -gt 2000 ]; then
    out="${out}
...(truncated)"
  fi
  printf '%s' "$out"
}

# Format an argv array into a readable shell command string.
join_cmd() {
  local out="" arg
  for arg in "$@"; do
    out="${out:+$out }$arg"
  done
  printf '%s' "$out"
}

# Encode an argv array as a JSON array string via jq.
argv_to_json() {
  if [ $# -eq 0 ]; then
    printf '[]'
  else
    jq -Rn '$ARGS.positional' --args -- "$@"
  fi
}

record_check() {
  local id="$1" kind="$2" target="$3" status="$4" exit_code="$5" duration_ms="$6" cmd_str="$7" cmds_json="$8" phase_failed="$9" excerpt="${10}"
  total_checks=$((total_checks + 1))
  case "$status" in
    passed) passed_checks=$((passed_checks + 1)) ;;
    failed) failed_checks=$((failed_checks + 1)) ;;
    planned) planned_checks=$((planned_checks + 1)) ;;
  esac

  local rc_json="null" phase_json="null" excerpt_json="null"
  [ -n "$exit_code" ] && rc_json="$exit_code"
  [ -n "$phase_failed" ] && phase_json="$(jq -Rn --arg v "$phase_failed" '$v')"
  [ -n "$excerpt" ] && excerpt_json="$(jq -Rn --arg v "$excerpt" '$v')"

  jq -nc \
    --arg id "$id" \
    --arg kind "$kind" \
    --arg target "$target" \
    --arg status "$status" \
    --argjson exitCode "$rc_json" \
    --argjson durationMs "$duration_ms" \
    --arg command "$cmd_str" \
    --argjson commands "$cmds_json" \
    --argjson phaseFailed "$phase_json" \
    --argjson excerpt "$excerpt_json" \
    '{id: $id, kind: $kind, target: $target, status: $status, exitCode: $exitCode, durationMs: $durationMs, command: $command, commands: $commands, phaseFailed: $phaseFailed, excerpt: $excerpt}' \
    >> "$checks_jsonl"

  if [ "$json_out" -eq 0 ]; then
    case "$status" in
      planned)
        printf 'PLAN  %-14s %s\n' "$kind" "$cmd_str"
        ;;
      passed)
        printf 'PASS  %-14s %s (%sms)\n' "$kind" "$target" "$duration_ms"
        ;;
      failed)
        local extra=""
        [ -n "$phase_failed" ] && extra=" [$phase_failed]"
        printf 'FAIL  %-14s %s (exit %s%s, %sms)\n' "$kind" "$target" "$exit_code" "$extra" "$duration_ms"
        printf '%s\n' "$excerpt" | sed 's/^/  | /'
        ;;
    esac
  fi
}

run_single_check() {
  local id="$1" kind="$2" target="$3"; shift 3
  local cmd_str cmds_json
  cmd_str="$(join_cmd "$@")"
  cmds_json="[$(argv_to_json "$@")]"

  if [ "$dry_run" -eq 1 ]; then
    record_check "$id" "$kind" "$target" "planned" "" 0 "$cmd_str" "$cmds_json" "" ""
    return 0
  fi

  local log_file="$tmp_dir/check_${total_checks}.log"
  local t0 t1 dur rc=0
  t0="$(now_ms)"
  (cd "$root" && "$@") >"$log_file" 2>&1 < /dev/null || rc=$?
  t1="$(now_ms)"
  dur=$((t1 - t0))
  [ "$dur" -ge 0 ] || dur=0

  if [ "$rc" -eq 0 ]; then
    record_check "$id" "$kind" "$target" "passed" 0 "$dur" "$cmd_str" "$cmds_json" "" ""
  else
    local excerpt
    excerpt="$(make_excerpt "$log_file")"
    record_check "$id" "$kind" "$target" "failed" "$rc" "$dur" "$cmd_str" "$cmds_json" "" "$excerpt"
  fi
}

# Run one bash test suite inside an isolated temp HOME/AW_STATE_DIR/TMPDIR sandbox (matching bash-tests.sh).
run_bash_suite_check() {
  local suite="$1"
  local id="bash-tests:$suite"
  local cmd=(bash -- "$suite")
  local cmd_str cmds_json
  cmd_str="$(join_cmd "${cmd[@]}")"
  cmds_json="[$(argv_to_json "${cmd[@]}")]"

  if [ "$dry_run" -eq 1 ]; then
    record_check "$id" "bash-tests" "$suite" "planned" "" 0 "$cmd_str" "$cmds_json" "" ""
    return 0
  fi

  local sandbox="$tmp_dir/sandbox_${total_checks}"
  mkdir -p "$sandbox/home" "$sandbox/state" "$sandbox/tmp"
  local log_file="$tmp_dir/check_${total_checks}.log"

  local unset_flags=() v
  for v in CLAUDE_SETTINGS_FILE CLAUDE_HOOKS_DIR CLAUDE_DIR CODEX_HOOKS_FILE CODEX_HOME CURSOR_HOOKS_FILE \
    AW_HOOKS_DIR AW_HOOK_ADAPTER_FLAGS AW_HOOK_CAPTURE_DIR AW_META_CONFIG AW_SINDRI_HOME CLAUDE_LOCAL_BIN \
    AW_SINDRI_APP_DIR AW_DESKTOP_APP_OS AW_CS_SKIP_DESKTOP_REGISTER XDG_DATA_HOME AW_META_TEAM AW_META_DIR \
    AW_META_LANE AW_META_LANE_PID AW_META_LANE_AGENT AW_META_LANE_PROC AW_SINDRI_CHILD AW_SINDRI_LAUNCH \
    AW_LAUNCHER_CONFIG TMUX TMUX_PANE AW_TMP_LEAK_SUITES; do
    unset_flags+=(-u "$v")
  done

  local env_pairs=("HOME=$sandbox/home" "AW_STATE_DIR=$sandbox/state" "TMPDIR=$sandbox/tmp")
  [ ! -f "$HOME/.gitconfig" ] || env_pairs+=("GIT_CONFIG_GLOBAL=${GIT_CONFIG_GLOBAL:-$HOME/.gitconfig}")
  [ ! -d "$HOME/.dotnet" ] || env_pairs+=("DOTNET_ROOT=${DOTNET_ROOT:-$HOME/.dotnet}")
  env_pairs+=("NUGET_PACKAGES=${NUGET_PACKAGES:-$HOME/.nuget/packages}")

  local t0 t1 dur rc=0
  t0="$(now_ms)"
  (cd "$root" && env "${unset_flags[@]}" "${env_pairs[@]}" bash -- "$suite") >"$log_file" 2>&1 < /dev/null || rc=$?
  t1="$(now_ms)"
  dur=$((t1 - t0))
  [ "$dur" -ge 0 ] || dur=0
  rm -rf "$sandbox"

  if [ "$rc" -eq 0 ]; then
    record_check "$id" "bash-tests" "$suite" "passed" 0 "$dur" "$cmd_str" "$cmds_json" "" ""
  else
    local excerpt
    excerpt="$(make_excerpt "$log_file")"
    record_check "$id" "bash-tests" "$suite" "failed" "$rc" "$dur" "$cmd_str" "$cmds_json" "" "$excerpt"
  fi
}

# Run targeted dotnet build -m:2 followed by dotnet test --no-build (R1-06: MTP rejects -m:2 on dotnet test).
run_dotnet_test_check() {
  local proj="$1"
  local id="dotnet-test:$proj"
  local build_cmd=("${heavy_prefix[@]+"${heavy_prefix[@]}"}" dotnet build "$proj" -m:2 -warnaserror)
  local test_cmd=("${heavy_prefix[@]+"${heavy_prefix[@]}"}" dotnet test --project "$proj" --no-build --filter-not-trait "Lane=heavy" --ignore-exit-code 8)
  local cmd_str cmds_json
  cmd_str="$(join_cmd "${build_cmd[@]}") && $(join_cmd "${test_cmd[@]}")"
  cmds_json="[$(argv_to_json "${build_cmd[@]}"),$(argv_to_json "${test_cmd[@]}")]"

  if [ "$dry_run" -eq 1 ]; then
    record_check "$id" "dotnet-test" "$proj" "planned" "" 0 "$cmd_str" "$cmds_json" "" ""
    return 0
  fi

  local build_log="$tmp_dir/check_${total_checks}_build.log"
  local test_log="$tmp_dir/check_${total_checks}_test.log"
  local t0 t1 dur rc=0
  t0="$(now_ms)"

  (cd "$root" && "${build_cmd[@]}") >"$build_log" 2>&1 < /dev/null || rc=$?
  if [ "$rc" -ne 0 ]; then
    t1="$(now_ms)"; dur=$((t1 - t0)); [ "$dur" -ge 0 ] || dur=0
    local excerpt
    excerpt="$(make_excerpt "$build_log")"
    record_check "$id" "dotnet-test" "$proj" "failed" "$rc" "$dur" "$cmd_str" "$cmds_json" "build" "$excerpt"
    return 0
  fi

  rc=0
  (cd "$root" && "${test_cmd[@]}") >"$test_log" 2>&1 < /dev/null || rc=$?
  t1="$(now_ms)"; dur=$((t1 - t0)); [ "$dur" -ge 0 ] || dur=0

  if [ "$rc" -eq 0 ]; then
    record_check "$id" "dotnet-test" "$proj" "passed" 0 "$dur" "$cmd_str" "$cmds_json" "" ""
  else
    local excerpt
    excerpt="$(make_excerpt "$test_log")"
    record_check "$id" "dotnet-test" "$proj" "failed" "$rc" "$dur" "$cmd_str" "$cmds_json" "test" "$excerpt"
  fi
}

# Step 5: Execute (or plan under --dry-run) each affected check.
if [ "$json_out" -eq 0 ]; then
  short_mb="$(git -C "$root" rev-parse --short "$merge_base" 2>/dev/null || printf '%s' "$merge_base")"
  mode_tag=""
  [ "$dry_run" -eq 1 ] && mode_tag=" [dry-run]"
  echo "verify-changed${mode_tag}: base=${base} (${short_mb}), ${#changed_files[@]} changed file(s)"
fi

# 1. dotnet-format
if [ "${#cs_files[@]}" -gt 0 ]; then
  fmt_script="$(resolve_script format-touched.sh)"
  safe_cs_files=()
  for f in "${cs_files[@]}"; do
    case "$f" in
      -*) safe_cs_files+=("./$f") ;;
      *) safe_cs_files+=("$f") ;;
    esac
  done
  if [ -n "$fmt_script" ]; then
    fmt_cmd=(bash "$fmt_script" "${safe_cs_files[@]}")
    if [ -n "$heavy_bin" ]; then
      fmt_cmd=(env "AW_HEAVY=$heavy_bin" "${fmt_cmd[@]}")
    fi
    run_single_check "dotnet-format" "dotnet-format" "${#cs_files[@]} file(s)" "${fmt_cmd[@]}"
  else
    run_single_check "dotnet-format" "dotnet-format" "${#cs_files[@]} file(s)" \
      "${heavy_prefix[@]+"${heavy_prefix[@]}"}" dotnet format --verify-no-changes --include "${safe_cs_files[@]}"
  fi
fi

# 2. prose
if [ "${#prose_files[@]}" -gt 0 ]; then
  prose_script="$(resolve_script check-prose.sh)"
  if [ -n "$prose_script" ]; then
    run_single_check "prose" "prose" "${#prose_files[@]} file(s)" \
      bash "$prose_script" --base "$merge_base" -- "${prose_files[@]}"
  else
    record_check "prose" "prose" "${#prose_files[@]} file(s)" "failed" 2 0 \
      "scripts/check-prose.sh --base $merge_base" "[]" "" "scripts/check-prose.sh not found"
  fi
fi

# 3. tool-examples
if [ "$need_tool_examples" -eq 1 ]; then
  te_script="$(resolve_script check-tool-examples.mjs)"
  if [ -n "$te_script" ]; then
    run_single_check "tool-examples" "tool-examples" "skills/tool-examples" \
      node "$te_script" --root "$root"
  else
    record_check "tool-examples" "tool-examples" "skills/tool-examples" "failed" 2 0 \
      "node scripts/check-tool-examples.mjs --root $root" "[]" "" "scripts/check-tool-examples.mjs not found"
  fi
fi

# 4. deps
if [ "$need_deps" -eq 1 ]; then
  deps_script="$(resolve_script check-deps.mjs)"
  if [ -n "$deps_script" ]; then
    run_single_check "deps" "deps" "deps.yaml" \
      node "$deps_script" --root "$root"
  else
    record_check "deps" "deps" "deps.yaml" "failed" 2 0 \
      "node scripts/check-deps.mjs --root $root" "[]" "" "scripts/check-deps.mjs not found"
  fi
fi

# 5. affected scripts/tests/*.test.sh
for suite in "${bash_suites[@]+"${bash_suites[@]}"}"; do
  run_bash_suite_check "$suite"
done

# 6. targeted dotnet-test
for proj in "${dotnet_test_projects[@]+"${dotnet_test_projects[@]}"}"; do
  run_dotnet_test_check "$proj"
done

run_end_ms="$(now_ms)"
total_dur_ms=$((run_end_ms - run_start_ms))
[ "$total_dur_ms" -ge 0 ] || total_dur_ms=0

overall_ok=true
[ "$failed_checks" -eq 0 ] || overall_ok=false

# Step 6: Emit final report.
if [ "$json_out" -eq 1 ]; then
  changed_json="$(jq -R . < "$tmp_dir/changed.sorted" | jq -s .)"
  checks_json="$(jq -s . < "$checks_jsonl")"
  skipped_json="null"
  [ -n "$fetch_skipped_reason" ] && skipped_json="$(jq -Rn --arg v "$fetch_skipped_reason" '$v')"
  warning_json="null"
  [ -n "$fetch_warning" ] && warning_json="$(jq -Rn --arg v "$fetch_warning" '$v')"

  jq -n \
    --argjson ok "$overall_ok" \
    --argjson dryRun "$([ "$dry_run" -eq 1 ] && echo true || echo false)" \
    --arg base "$base" \
    --arg mergeBase "$merge_base" \
    --argjson fetchAttempted "$fetch_attempted" \
    --argjson fetchOk "$fetch_ok" \
    --argjson fetchSkipped "$skipped_json" \
    --argjson fetchWarning "$warning_json" \
    --argjson changedFiles "$changed_json" \
    --argjson total "$total_checks" \
    --argjson passed "$passed_checks" \
    --argjson failed "$failed_checks" \
    --argjson planned "$planned_checks" \
    --argjson durationMs "$total_dur_ms" \
    --argjson checks "$checks_json" \
    '{
      ok: $ok,
      dryRun: $dryRun,
      base: $base,
      mergeBase: $mergeBase,
      fetch: {
        attempted: $fetchAttempted,
        ok: $fetchOk,
        skippedReason: $fetchSkipped,
        warning: $fetchWarning
      },
      changedFiles: $changedFiles,
      summary: {
        total: $total,
        passed: $passed,
        failed: $failed,
        planned: $planned,
        durationMs: $durationMs
      },
      checks: $checks
    }'
else
  if [ "$total_checks" -eq 0 ]; then
    echo "verify-changed: no affected checks"
  elif [ "$dry_run" -eq 1 ]; then
    echo "verify-changed: ${planned_checks} check(s) planned"
  else
    echo "verify-changed: ${passed_checks}/${total_checks} passed, ${failed_checks} failed (${total_dur_ms}ms)"
  fi
fi

[ "$failed_checks" -eq 0 ] && exit 0
exit 1
