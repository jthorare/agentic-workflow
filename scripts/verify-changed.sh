#!/usr/bin/env bash
# scripts/verify-changed.sh — fast inner-loop shift-left verification gate.
#
# Usage: scripts/verify-changed.sh [--base REF] [--no-fetch] [--dry-run] [--json] [--root DIR]
#                                 [--report-only] [--roi-log PATH]
#   --report-only  Emit compact JSON for Sindri with the first failure and a private log of all failures.
#                  Check the selected checkout only. A dry run or failed fetch cannot certify it.
#                  Exit 0 for completed checks, including failures. Setup errors still exit 2.
#   --roi-log PATH Append one JSON line of counts and timing per run. Failure logs go beside it
#                  in report mode (otherwise in TMPDIR when no path is given).
#
# Fetches origin/main (unless --no-fetch, --dry-run, or a non-origin --base is given), inspects
# changed files since the merge-base with --base (default origin/main) including uncommitted and
# untracked working-tree files, and runs ONLY the affected deterministic checks:
#   1. dotnet-format : dotnet format --verify-no-changes on touched C# files (via format-touched.sh)
#   2. prose         : scripts/check-prose.sh --base <merge-base> on touched docs/skills Markdown
#   3. tool-examples : node scripts/check-tool-examples.mjs when skills/tool-examples/golden change
#   4. deps          : node scripts/check-deps.mjs when deps.yaml or *.csproj change
#   5. bash-tests    : affected scripts/tests/*.test.sh (via scripts/ci/bash-tests.sh --run-one)
#   6. dotnet-test   : targeted `dotnet build <proj> -m:2 -warnaserror` followed by
#                      `dotnet test --project <proj> --no-build --filter-not-trait Lane=heavy --ignore-exit-code 8`,
#                      both routed through heavy --light (never passing -m:2 to MTP dotnet test)
#
# Exit codes:
#   0   all selected checks passed (or --dry-run succeeded, or no checks were affected)
#   1   one or more checks failed
#   2   usage error, invalid --base ref, unsafe changed path, or missing prerequisite
#   130 interrupted by SIGINT
#   143 interrupted by SIGTERM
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
report_only=0
roi_log=""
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
    --report-only) report_only=1; json_out=1; shift ;;
    --roi-log)
      [ $# -ge 2 ] && [ -n "$2" ] || { echo "verify-changed: --roi-log requires a path" >&2; exit 2; }
      roi_log="$2"; shift 2 ;;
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

if [ "$report_only" -eq 1 ]; then
  [ "$dry_run" -eq 0 ] || { echo "verify-changed: --report-only cannot certify a --dry-run" >&2; exit 2; }
  # Never fall back to the toolkit when the workflow's pinned checkout is broken.
  root_arg="${root_arg:-.}"
fi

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

has_perl=0
has_perl_hires=0
if command -v perl >/dev/null 2>&1; then
  has_perl=1
  if perl -MTime::HiRes=time -e 'exit 0' 2>/dev/null; then
    has_perl_hires=1
  fi
fi
now_ms() {
  if [ "$has_perl_hires" -eq 1 ]; then
    perl -MTime::HiRes=time -e 'printf "%.0f\n", time() * 1000'
  else
    printf '%s000\n' "$(date +%s)"
  fi
}

# Exec "$@" in its own process group with SIGINT and SIGTERM reset to DEFAULT.
# Non-interactive bash sets SIGINT=SIG_IGN on backgrounded `&` jobs; perl resets both before exec.
exec_in_pgrp() {
  if [ "$has_perl" -eq 1 ]; then
    exec perl -e '$SIG{INT} = "DEFAULT"; $SIG{TERM} = "DEFAULT"; setpgrp(0, 0); exec @ARGV or exit 127' -- "$@"
  elif command -v setsid >/dev/null 2>&1; then
    exec setsid "$@"
  else
    exec "$@"
  fi
}

tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/verify-changed.XXXXXX")" || {
  echo "verify-changed: cannot create temp directory" >&2; exit 2
}
bash_run_out="$tmp_dir/bash_run"
active_pid=""
interrupted=""

pid_running() {
  local p="$1" st=""
  kill -0 "$p" 2>/dev/null || return 1
  if command -v ps >/dev/null 2>&1; then
    st="$(ps -o stat= -p "$p" 2>/dev/null | tr -d ' ' || true)"
    case "$st" in
      Z*) return 1 ;;
    esac
  fi
  return 0
}

pgrp_running() {
  local g="$1" ps_out="" alive=""
  kill -0 -- "-$g" 2>/dev/null || return 1
  if command -v ps >/dev/null 2>&1 && command -v awk >/dev/null 2>&1; then
    ps_out="$(ps -A -o pgid= -o stat= 2>/dev/null)" || return 0
    [ -n "$ps_out" ] || return 0
    alive="$(printf '%s\n' "$ps_out" | awk -v g="$g" '$1 == g && $2 !~ /^Z/ { print "1"; exit }' 2>/dev/null)" || return 0
    [ -n "$alive" ] && return 0 || return 1
  fi
  return 0
}

stop_active_pgrp() {
  local p="${active_pid:-}" deadline k=0
  [ -n "$p" ] || return 0
  # 20s wall-clock grace exceeds heavy.sh end_group() (50 TERM polls + 20 KILL polls, ~7s idle and ~12-15s under macOS ps load).
  deadline=$((SECONDS + 20))
  kill -TERM -- "-$p" 2>/dev/null || true
  kill -TERM "$p" 2>/dev/null || true
  while [ "$SECONDS" -lt "$deadline" ]; do
    if ! pgrp_running "$p" && ! pid_running "$p"; then
      break
    fi
    sleep 0.1
  done
  if pgrp_running "$p" || pid_running "$p"; then
    kill -KILL -- "-$p" 2>/dev/null || true
    kill -KILL "$p" 2>/dev/null || true
    while [ "$k" -lt 20 ]; do
      if ! pgrp_running "$p" && ! pid_running "$p"; then
        break
      fi
      sleep 0.05
      k=$((k + 1))
    done
  fi
  wait "$p" 2>/dev/null || true
  active_pid=""
}

cleanup_bash_sandboxes() {
  local sf sb
  [ -n "${bash_run_out:-}" ] && [ -d "$bash_run_out" ] || return 0
  for sf in "$bash_run_out"/*.sandbox; do
    [ -f "$sf" ] || continue
    sb="$(cat "$sf" 2>/dev/null || true)"
    if [ -n "$sb" ] && [ "$sb" != "/" ] && [ -d "$sb" ]; then
      chmod -R u+w "$sb" 2>/dev/null || true
      rm -rf "$sb" 2>/dev/null || true
    fi
  done
}

cleanup() {
  trap "" INT TERM
  stop_active_pgrp
  cleanup_bash_sandboxes
  if [ -n "${tmp_dir:-}" ] && [ -d "$tmp_dir" ]; then
    chmod -R u+w "$tmp_dir" 2>/dev/null || true
    rm -rf "$tmp_dir" 2>/dev/null || true
  fi
}
on_interrupt() {
  local sig_rc="$1"
  if [ -n "$interrupted" ]; then
    exit "$sig_rc"
  fi
  interrupted="$sig_rc"
  trap "" INT TERM
  stop_active_pgrp
  cleanup_bash_sandboxes
  echo "verify-changed: interrupted" >&2
  exit "$sig_rc"
}
trap cleanup EXIT
trap 'on_interrupt 130' INT
trap 'on_interrupt 143' TERM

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
          if [ "$report_only" -eq 1 ]; then
            echo "verify-changed: could not refresh $base" >&2
            exit 2
          fi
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

# Resolve heavy wrapper: AW_HEAVY > $AW_STATE_DIR/bin-r1b/heavy > repo scripts/heavy.sh > toolkit scripts/heavy.sh.
heavy_bin=""
installed_heavy="${AW_STATE_DIR:-$HOME/.agentic-workflow}/bin-r1b/heavy"
if [ -n "${AW_HEAVY:-}" ]; then
  if [ -f "$AW_HEAVY" ] && [ -x "$AW_HEAVY" ]; then
    heavy_bin="$AW_HEAVY"
  else
    echo "verify-changed: AW_HEAVY does not exist or is not executable: $AW_HEAVY" >&2
    exit 2
  fi
elif [ -f "$installed_heavy" ]; then
  heavy_bin="$installed_heavy"
elif [ -f "$root/scripts/heavy.sh" ]; then
  heavy_bin="$root/scripts/heavy.sh"
elif [ -f "$script_dir/heavy.sh" ]; then
  heavy_bin="$script_dir/heavy.sh"
fi

heavy_prefix=()
if [ -n "$heavy_bin" ]; then
  if [ -x "$heavy_bin" ]; then
    heavy_prefix=("$heavy_bin" --light)
  else
    heavy_prefix=(bash "$heavy_bin" --light)
  fi
fi

# Source the single owner for affected C# test project discovery.
affected_script="$(resolve_script ci/affected-tests.sh)"
if [ -z "$affected_script" ]; then
  echo "verify-changed: scripts/ci/affected-tests.sh not found" >&2
  exit 2
fi
# shellcheck source=ci/affected-tests.sh
. "$affected_script"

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

# Step 3: Classify changed files into the 6 check categories.
cs_files=()
prose_files=()
need_tool_examples=0
need_deps=0
bash_suites_file="$tmp_dir/bash_suites.txt"
: > "$bash_suites_file"
dotnet_changed_file="$tmp_dir/changed.for_dotnet"
: > "$dotnet_changed_file"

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

  # 6. dotnet-test: pass every non-spike changed file to affected-tests.sh so linked assets outside src/ and tests/ count.
  if [ "$is_spike" -eq 0 ]; then
    printf '%s\n' "$f" >> "$dotnet_changed_file"
  fi
done

bash_tests_script="$(resolve_script ci/bash-tests.sh)"
bash_suites=()
if [ -s "$bash_suites_file" ]; then
  excluded_file="$tmp_dir/bash_excluded.txt"
  : > "$excluded_file"
  if [ -n "$bash_tests_script" ]; then
    BASH_TESTS_ROOT="$root" bash "$bash_tests_script" --excluded 2>/dev/null | cut -f1 > "$excluded_file" || true
  fi
  LC_ALL=C sort -u "$bash_suites_file" > "$tmp_dir/bash_suites.sorted"
  while IFS= read -r s; do
    [ -n "$s" ] || continue
    if [ -s "$excluded_file" ] && grep -qxF -- "$s" "$excluded_file"; then
      continue
    fi
    bash_suites+=("$s")
  done < "$tmp_dir/bash_suites.sorted"
fi

dotnet_test_projects=()
if [ -s "$dotnet_changed_file" ] && [ -d "$root/tests" ]; then
  # shellcheck disable=SC2034  # affected-tests.sh reads TREE
  TREE="$root"
  affected_out="$tmp_dir/dotnet_projects.sorted"
  affected_from_files "$dotnet_changed_file" > "$affected_out" || {
    echo "verify-changed: affected-tests.sh failed" >&2
    exit 2
  }
  while IFS= read -r p; do
    [ -n "$p" ] || continue
    dotnet_test_projects+=("$p")
  done < "$affected_out"
fi

# Step 4: Execution helpers, check recorder (batched into one jq call at Step 6), and concise failure excerpts.
checks_rec="$tmp_dir/checks.rec"
cmd_rec_tmp="$tmp_dir/cmd.rec"
: > "$checks_rec"
total_checks=0
passed_checks=0
failed_checks=0
planned_checks=0
failure_log=""
first_failure=""
first_excerpt=""
log_dir="${TMPDIR:-/tmp}"
if [ -n "$roi_log" ]; then
  log_dir="$(dirname -- "$roi_log")"
  mkdir -p -- "$log_dir" || exit 2
fi

# Keep stdout below command_gate's 40,000-character limit even on a large diff.
save_failure() {
  local id="$1" excerpt="$2" log="$3"
  if [ -z "$failure_log" ]; then
    failure_log="$(mktemp "$log_dir/verify-changed.XXXXXX")" || exit 2
    first_failure="$id"
    first_excerpt="$excerpt"
  fi
  printf '\n--- %s ---\n' "$id" >> "$failure_log" || exit 2
  if [ -f "$log" ]; then
    cat "$log" >> "$failure_log" || exit 2
  else
    printf '%s\n' "$excerpt" >> "$failure_log" || exit 2
  fi
}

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

# Append one argv array to cmd_rec_tmp as NUL-delimited count + args.
append_cmd_rec() {
  printf '%s\0' "$#" >> "$cmd_rec_tmp"
  [ $# -eq 0 ] || printf '%s\0' "$@" >> "$cmd_rec_tmp"
}

record_check() {
  local id="$1" kind="$2" target="$3" status="$4" exit_code="$5" duration_ms="$6" cmd_str="$7" cmd_count="$8" phase_failed="$9" excerpt="${10}"
  total_checks=$((total_checks + 1))
  case "$status" in
    passed) passed_checks=$((passed_checks + 1)) ;;
    failed) failed_checks=$((failed_checks + 1)) ;;
    planned) planned_checks=$((planned_checks + 1)) ;;
  esac

  if [ "$report_only" -eq 1 ]; then
    if [ "$status" = failed ]; then
      # Exit 2 means setup failed for these checkers. Other tools use it for
      # real findings (for example, a failing dotnet test).
      case "$kind:$exit_code" in
        prose:2|tool-examples:2|deps:2|*:126|*:127|dotnet-test:75|dotnet-test:124|dotnet-format:75|dotnet-format:124|dotnet-format:2)
          printf 'verify-changed: %s could not run (exit %s): %s\n' "$id" "$exit_code" "$excerpt" >&2
          exit 2 ;;
      esac
      save_failure "$id" "$excerpt" "${11:-}"
    fi
  elif [ "$json_out" -eq 1 ]; then
    printf '%s\0%s\0%s\0%s\0%s\0%s\0%s\0%s\0%s\0%s\0' \
      "$id" "$kind" "$target" "$status" "$exit_code" "$duration_ms" "$cmd_str" "$phase_failed" "$excerpt" "$cmd_count" >> "$checks_rec"
    if [ "$cmd_count" -gt 0 ] && [ -s "$cmd_rec_tmp" ]; then
      cat "$cmd_rec_tmp" >> "$checks_rec"
    fi
  fi
  : > "$cmd_rec_tmp"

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

# Run a logged command in its own process group with AW_HEAVY_STATUS_FD=3 wired live to stderr
# (or into log_file under --json so timeout/watchdog diagnostics appear in excerpt while stderr stays empty),
# tracking active_pid so SIGINT/SIGTERM stops the whole group cleanly and propagating 130/143 immediately.
run_logged_cmd() {
  local log_file="$1"; shift
  local rc=0
  if [ "$json_out" -eq 0 ]; then
    (cd "$root" && export AW_HEAVY_STATUS_FD=3 && exec_in_pgrp "$@") 3>&2 >"$log_file" 2>&1 < /dev/null &
  else
    (cd "$root" && export AW_HEAVY_STATUS_FD=3 && exec_in_pgrp "$@") >"$log_file" 2>&1 3>&1 < /dev/null &
  fi
  active_pid=$!
  wait "$active_pid" || rc=$?
  active_pid=""
  if [ "$rc" -eq 130 ] || [ "$rc" -eq 143 ]; then
    on_interrupt "$rc"
  fi
  return "$rc"
}

run_single_check() {
  local id="$1" kind="$2" target="$3"; shift 3
  local cmd_str
  cmd_str="$(join_cmd "$@")"
  : > "$cmd_rec_tmp"
  [ "$json_out" -eq 1 ] && append_cmd_rec "$@"

  if [ "$dry_run" -eq 1 ]; then
    record_check "$id" "$kind" "$target" "planned" "" 0 "$cmd_str" 1 "" ""
    return 0
  fi

  local log_file="$tmp_dir/check_${total_checks}.log"
  local t0 t1 dur rc=0
  t0="$(now_ms)"
  run_logged_cmd "$log_file" "$@" || rc=$?
  t1="$(now_ms)"
  dur=$((t1 - t0))
  [ "$dur" -ge 0 ] || dur=0

  if [ "$rc" -eq 0 ]; then
    record_check "$id" "$kind" "$target" "passed" 0 "$dur" "$cmd_str" 1 "" ""
  else
    local excerpt
    excerpt="$(make_excerpt "$log_file")"
    record_check "$id" "$kind" "$target" "failed" "$rc" "$dur" "$cmd_str" 1 "" "$excerpt" "$log_file"
  fi
}

# Run one bash test suite via scripts/ci/bash-tests.sh --run-one so sandbox setup and leak checks have one owner.
run_bash_suite_check() {
  local suite="$1"
  local id="bash-tests:$suite"
  local cmd=(bash -- "$suite")
  local cmd_str
  cmd_str="$(join_cmd "${cmd[@]}")"
  : > "$cmd_rec_tmp"
  [ "$json_out" -eq 1 ] && append_cmd_rec "${cmd[@]}"

  if [ "$dry_run" -eq 1 ]; then
    record_check "$id" "bash-tests" "$suite" "planned" "" 0 "$cmd_str" 1 "" ""
    return 0
  fi

  if [ -z "$bash_tests_script" ]; then
    if [ "$report_only" -eq 1 ]; then
      echo "verify-changed: scripts/ci/bash-tests.sh not found" >&2
      exit 2
    fi
    record_check "$id" "bash-tests" "$suite" "failed" 2 0 "$cmd_str" 1 "" "scripts/ci/bash-tests.sh not found"
    return 0
  fi

  mkdir -p "$bash_run_out"
  local idx="$total_checks"
  local runner_log="$bash_run_out/$idx.runner.log"
  local log_file="$bash_run_out/$idx.log"
  local t0 t1 dur runner_rc=0 rc=""
  t0="$(now_ms)"
  (cd "$root" && exec_in_pgrp env -u AW_HEAVY_STATUS_FD bash "$bash_tests_script" --run-one ser "$suite" "$bash_run_out" "$idx") >"$runner_log" 2>&1 < /dev/null &
  active_pid=$!
  wait "$active_pid" || runner_rc=$?
  active_pid=""
  if [ "$runner_rc" -eq 130 ] || [ "$runner_rc" -eq 143 ]; then
    on_interrupt "$runner_rc"
  fi
  t1="$(now_ms)"
  dur=$((t1 - t0))
  [ "$dur" -ge 0 ] || dur=0

  rc="$(cat "$bash_run_out/$idx.rc" 2>/dev/null || echo missing)"
  if [ "$rc" = "130" ] || [ "$rc" = "143" ]; then
    on_interrupt "$rc"
  fi
  if [ ! -f "$log_file" ] && [ -s "$runner_log" ]; then
    cp "$runner_log" "$log_file"
  fi

  local sandbox inside
  sandbox="$(cat "$bash_run_out/$idx.sandbox" 2>/dev/null || true)"
  # The runner writes the sandbox path before starting the suite. It can
  # report status 2 without a sandbox if setup failed, or die without a result.
  if [ "$report_only" -eq 1 ]; then
    if [ "$runner_rc" != 0 ] || [ -z "$sandbox" ] || ! [[ "$rc" =~ ^[0-9]{1,3}$ ]] || [ "$rc" -gt 255 ]; then
      printf 'verify-changed: bash-tests runner failed for %s (exit %s): %s\n' \
        "$suite" "$runner_rc" "$(make_excerpt "$log_file")" >&2
      exit 2
    fi
  fi
  if [ -n "$sandbox" ] && [ -e "$sandbox" ]; then
    inside="$(cd "$sandbox" 2>/dev/null && find . -mindepth 1 2>/dev/null | LC_ALL=C sort | head -10 | sed 's|^\./||' | tr '\n' ' ')"
    if [ -s "$bash_run_out/$idx.delete" ]; then
      printf 'bash-tests: the sandbox of %s could not be deleted: %s (%s): %s\n' "$suite" "$sandbox" "${inside% }" "$(head -1 "$bash_run_out/$idx.delete")" >> "$log_file"
    else
      printf 'bash-tests: %s left a process that wrote to its sandbox after it ended: %s (%s)\n' "$suite" "$sandbox" "${inside% }" >> "$log_file"
    fi
    [ "$rc" = "0" ] && rc="1"
  fi

  if [ "$rc" = "0" ]; then
    record_check "$id" "bash-tests" "$suite" "passed" 0 "$dur" "$cmd_str" 1 "" ""
  else
    local excerpt rc_num="1"
    case "$rc" in
      ''|*[!0-9]*) rc_num="1" ;;
      *) rc_num="$rc" ;;
    esac
    excerpt="$(make_excerpt "$log_file")"
    record_check "$id" "bash-tests" "$suite" "failed" "$rc_num" "$dur" "$cmd_str" 1 "" "$excerpt" "$log_file"
  fi
}

# Run targeted dotnet build -m:2 followed by dotnet test --no-build (R1-06: MTP rejects -m:2 on dotnet test).
run_dotnet_test_check() {
  local proj="$1"
  local id="dotnet-test:$proj"
  local build_cmd=("${heavy_prefix[@]+"${heavy_prefix[@]}"}" dotnet build "$proj" -m:2 -warnaserror)
  local test_cmd=("${heavy_prefix[@]+"${heavy_prefix[@]}"}" dotnet test --project "$proj" --no-build --filter-not-trait "Lane=heavy" --ignore-exit-code 8)
  local cmd_str
  cmd_str="$(join_cmd "${build_cmd[@]}") && $(join_cmd "${test_cmd[@]}")"
  : > "$cmd_rec_tmp"
  if [ "$json_out" -eq 1 ]; then
    append_cmd_rec "${build_cmd[@]}"
    append_cmd_rec "${test_cmd[@]}"
  fi

  if [ "$dry_run" -eq 1 ]; then
    record_check "$id" "dotnet-test" "$proj" "planned" "" 0 "$cmd_str" 2 "" ""
    return 0
  fi

  local build_log="$tmp_dir/check_${total_checks}_build.log"
  local test_log="$tmp_dir/check_${total_checks}_test.log"
  local t0 t1 dur rc=0
  t0="$(now_ms)"

  run_logged_cmd "$build_log" "${build_cmd[@]}" || rc=$?
  if [ "$rc" -ne 0 ]; then
    t1="$(now_ms)"; dur=$((t1 - t0)); [ "$dur" -ge 0 ] || dur=0
    local excerpt
    excerpt="$(make_excerpt "$build_log")"
    record_check "$id" "dotnet-test" "$proj" "failed" "$rc" "$dur" "$cmd_str" 2 "build" "$excerpt" "$build_log"
    return 0
  fi

  rc=0
  run_logged_cmd "$test_log" "${test_cmd[@]}" || rc=$?
  t1="$(now_ms)"; dur=$((t1 - t0)); [ "$dur" -ge 0 ] || dur=0

  if [ "$rc" -eq 0 ]; then
    record_check "$id" "dotnet-test" "$proj" "passed" 0 "$dur" "$cmd_str" 2 "" ""
  else
    local excerpt
    excerpt="$(make_excerpt "$test_log")"
    record_check "$id" "dotnet-test" "$proj" "failed" "$rc" "$dur" "$cmd_str" 2 "test" "$excerpt" "$test_log"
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
  # Report mode needs the paired toolkit formatter, which passes through
  # lock and watchdog timeouts instead of reducing them to a finding.
  if [ "$report_only" -eq 1 ]; then
    fmt_script="$script_dir/format-touched.sh"
  fi
  if [ -n "$fmt_script" ]; then
    fmt_cmd=(bash "$fmt_script")
    if [ "$report_only" -eq 1 ]; then fmt_cmd+=(--preserve-tool-errors); fi
    fmt_cmd+=("${safe_cs_files[@]}")
    if [ -n "$heavy_bin" ]; then
      fmt_cmd=(env "AW_HEAVY=$heavy_bin" "${fmt_cmd[@]}")
    fi
    run_single_check "dotnet-format" "dotnet-format" "${#cs_files[@]} file(s)" "${fmt_cmd[@]}"
  else
    run_single_check "dotnet-format" "dotnet-format" "${#cs_files[@]} file(s)" \
      "${heavy_prefix[@]+"${heavy_prefix[@]}"}" dotnet format --verify-no-changes --include "${safe_cs_files[@]}"
  fi
fi

# 2. prose (must come from --root; never fall back to toolkit check-prose.sh which cds to its own checkout)
if [ "${#prose_files[@]}" -gt 0 ]; then
  prose_script=""
  [ -f "$root/scripts/check-prose.sh" ] && prose_script="$root/scripts/check-prose.sh"
  if [ -n "$prose_script" ]; then
    run_single_check "prose" "prose" "${#prose_files[@]} file(s)" \
      bash "$prose_script" --base "$merge_base" -- "${prose_files[@]}"
  else
    record_check "prose" "prose" "${#prose_files[@]} file(s)" "failed" 2 0 \
      "scripts/check-prose.sh --base $merge_base" 0 "" "scripts/check-prose.sh not found in $root"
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
      "node scripts/check-tool-examples.mjs --root $root" 0 "" "scripts/check-tool-examples.mjs not found"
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
      "node scripts/check-deps.mjs --root $root" 0 "" "scripts/check-deps.mjs not found"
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

if [ -n "$roi_log" ]; then
  jq -cn --argjson passed "$overall_ok" --argjson total "$total_checks" --argjson failed "$failed_checks" \
    --argjson durationMs "$total_dur_ms" --argjson planned "$planned_checks" \
    '{at: now | todate, tool: "verify-changed", $passed, $total, $failed, $planned, $durationMs}' >> "$roi_log" || exit 2
fi

if [ "$report_only" -eq 1 ]; then
  jq -cn --argjson passed "$overall_ok" --argjson failed "$failed_checks" \
    --arg id "$first_failure" --arg errorTail "$first_excerpt" --arg logPath "$failure_log" \
    '{$passed, $failed, checks: (if $passed then [] else [{$id, $errorTail, $logPath}] end)}' || exit 2
  exit 0
fi

# Step 6: Emit final report (one jq process for all checks and changedFiles).
if [ "$json_out" -eq 1 ]; then
  warning_json="$fetch_warning"

  jq -n \
    --rawfile changedRaw "$tmp_dir/changed.sorted" \
    --rawfile checksRaw "$checks_rec" \
    --argjson ok "$overall_ok" \
    --argjson dryRun "$([ "$dry_run" -eq 1 ] && echo true || echo false)" \
    --arg base "$base" \
    --arg mergeBase "$merge_base" \
    --argjson fetchAttempted "$fetch_attempted" \
    --argjson fetchOk "$fetch_ok" \
    --arg fetchSkipped "$fetch_skipped_reason" \
    --arg fetchWarning "$warning_json" \
    --argjson total "$total_checks" \
    --argjson passed "$passed_checks" \
    --argjson failed "$failed_checks" \
    --argjson planned "$planned_checks" \
    --argjson durationMs "$total_dur_ms" \
    '
    def decode_checks($f):
      if ($f | length) == 0 then []
      else
        ($f | split("\u0000")[:-1]) as $t
        | {i: 0, out: []}
        | until(.i >= ($t | length);
            . as $st
            | .i as $i
            | ($t[$i + 9] | tonumber) as $nc
            | ({j: ($i + 10), cmds: []}
              | until((.cmds | length) >= $nc;
                  .j as $j
                  | ($t[$j] | tonumber) as $na
                  | {j: ($j + 1 + $na), cmds: (.cmds + [$t[($j + 1):($j + 1 + $na)]])}
                )) as $c
            | {
                i: $c.j,
                out: ($st.out + [{
                  id: $t[$i],
                  kind: $t[$i + 1],
                  target: $t[$i + 2],
                  status: $t[$i + 3],
                  exitCode: (if $t[$i + 4] == "" then null else ($t[$i + 4] | tonumber) end),
                  durationMs: ($t[$i + 5] | tonumber),
                  command: $t[$i + 6],
                  commands: $c.cmds,
                  phaseFailed: (if $t[$i + 7] == "" then null else $t[$i + 7] end),
                  excerpt: (if $t[$i + 8] == "" then null else $t[$i + 8] end)
                }])
              }
          )
        | .out
      end;
    {
      ok: $ok,
      dryRun: $dryRun,
      base: $base,
      mergeBase: $mergeBase,
      fetch: {
        attempted: $fetchAttempted,
        ok: $fetchOk,
        skippedReason: (if $fetchSkipped == "" then null else $fetchSkipped end),
        warning: (if $fetchWarning == "" then null else $fetchWarning end)
      },
      changedFiles: ($changedRaw | split("\n") | map(select(length > 0))),
      summary: {
        total: $total,
        passed: $passed,
        failed: $failed,
        planned: $planned,
        durationMs: $durationMs
      },
      checks: decode_checks($checksRaw)
    }' || { echo "verify-changed: failed to emit JSON report" >&2; exit 2; }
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
