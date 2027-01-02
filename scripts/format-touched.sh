#!/usr/bin/env bash
# scripts/format-touched.sh [--fix] [--together] <file.cs>...
#
# A real `dotnet format` check (or fix) of the named C# files, in any argument form: absolute, relative to the cwd, or
# relative to the repo root.
#
# Why (#3564, #2602, #2639): `dotnet format <csproj|dir> --verify-no-changes --include <path>` checks a file only when it
# runs from the repo root with a csproj argument and a repo-root-RELATIVE --include. An absolute include, a directory
# argument, or a project-relative include matches nothing: exit 0, "Formatted 0 of N files", 0 errors. "Formatted X of N"
# counts the project's files, so a clean file never shows up in the output, and a clean result can't prove the file was read.
# So this script builds the one form that works, and proves each file is in the run before it runs.
#
# What it does:
#   1. Turns every argument into a repo-root-relative path (the root is `git rev-parse --show-toplevel` of the file's dir).
#   2. Maps each file to the csproj in its nearest ancestor dir (exactly one *.csproj there).
#   3. Runs ONE `dotnet format <csproj> --verify-no-changes --include <files...>` per csproj, cwd = the repo root, through
#      `${AW_HEAVY:-$HOME/.agentic-workflow/bin-r1b/heavy} --light` when that file exists, plain `dotnet` otherwise.
#      `--fix` runs the same without --verify-no-changes.
#      `--together` makes that ONE run over a solution filter of those csprojs (scripts/ci/solution-filter.sh), without a restore.
#      CI uses it: each run loads and analyzes the projects below its own again, and seven projects took 13 min one by one.
#   4. Prints `format <csproj>: <n> files checked, <k> errors` per csproj. Any " error " line counts as a finding even
#      when dotnet exits 0 (#2298).
#
# "The file is in the run" is proved structurally, before the run, because the output can't show it: the file sits under
# the csproj's directory (SDK default globbing), is not under obj/ or bin/, and matches no `<Compile Remove="...">` in the
# csproj or in a Directory.Build.props / .targets above it; when EnableDefaultCompileItems ends up false (last setter wins:
# props files outermost first, the csproj, then .targets files), a
# `<Compile Include=>` must match it. What is read, and what is not:
#   - A pattern is relative to the dir of the file that holds it (a props file's own dir, not the project's), as in MSBuild.
#     `./` and `x/../` segments are folded; a pattern that climbs above the repo root matches nothing.
#   - Globs follow MSBuild: `**/` matches zero or more dirs, `**` anything, `*` and `?` stay inside one dir; `\` is `/`.
#   - `$(MSBuildProjectDirectory)` and `$(MSBuildThisFileDirectory)` at the start of a pattern are resolved. Any other `$(Var)`
#     can't be read: the file is reported "not checked" rather than guessed.
#   - A Compile item written over several lines is read. Single or double quotes both work.
#   - A file that its own project removes is checked in the first other project that links it with a literal
#     <Compile Include="..."> and doesn't name it in an `Exclude=` (the phone's sample screens, which only the tests compile).
#   - Not read: `Update=`, items from imports other than the Directory.Build.* files above,
#     conditions on items, and lists built from properties. Not read from MSBuild itself: `dotnet msbuild -getItem:Compile`
#     needs a restore.
#
# Exit: 0 every named file checked and clean; 1 a format finding, a failed dotnet run, or a file not checked
# ("not checked: <file> (<reason>)"); 2 usage (no files, a missing or non-.cs file, a file outside a git repo or outside
# every project, a dir with two csproj, files from two repos).
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
usage() { echo "usage: format-touched.sh [--fix] [--together] [--preserve-tool-errors] <file.cs>..." >&2; exit 2; }

fix=0
preserve_tool_errors=0
together=0
files=()
for a in "$@"; do
  case "$a" in
    --fix) fix=1 ;;
    --together) together=1 ;;
    --preserve-tool-errors) preserve_tool_errors=1 ;;
    -h|--help) usage ;;
    *) files+=("$a") ;;
  esac
done
[ "${#files[@]}" -gt 0 ] || usage

repo_root=""
rels=()
# Pass 1: normalize every argument to a repo-root-relative path.
for f in "${files[@]}"; do
  case "$f" in *.cs) ;; *) echo "format-touched: not a .cs file: $f" >&2; exit 2 ;; esac
  cand="$f"
  case "$f" in
    /*) ;;
    *)
      cand="$PWD/$f"
      if [ ! -f "$cand" ]; then
        top="$(git rev-parse --show-toplevel 2>/dev/null || true)"
        [ -n "$top" ] && [ -f "$top/$f" ] && cand="$top/$f"
      fi
      ;;
  esac
  [ -f "$cand" ] || { echo "format-touched: no such file: $f" >&2; exit 2; }
  dir="$(cd "$(dirname "$cand")" && pwd -P)"
  abs="$dir/$(basename "$cand")"
  root="$(git -C "$dir" rev-parse --show-toplevel 2>/dev/null)" || { echo "format-touched: not inside a git repo: $f" >&2; exit 2; }
  root="$(cd "$root" && pwd -P)"
  if [ -z "$repo_root" ]; then repo_root="$root"
  elif [ "$repo_root" != "$root" ]; then echo "format-touched: files from two repos: $f" >&2; exit 2; fi
  rels+=("${abs#"$root"/}")
done

# glob_to_re <msbuild glob>: an ERE without anchors. `**/` matches zero or more dirs, `**` anything, `*` and `?` stay inside one dir.
glob_to_re() {
  local g="$1" re="" i=0 n c
  n=${#g}
  while [ "$i" -lt "$n" ]; do
    c="${g:$i:1}"
    case "$c" in
      '*')
        if [ "${g:$i:3}" = '**/' ]; then re="$re(.*/)?"; i=$((i + 3)); continue
        elif [ "${g:$i:2}" = '**' ]; then re="$re.*"; i=$((i + 2)); continue
        else re="$re[^/]*"; fi ;;
      '?') re="$re[^/]" ;;
      '.'|'['|']'|'('|')'|'{'|'}'|'+'|'^'|'$'|'|'|'\') re="$re\\$c" ;;
      *) re="$re$c" ;;
    esac
    i=$((i + 1))
  done
  printf '%s' "$re"
}

# item_patterns <file> <Remove|Include>: the values of every <Compile Remove|Include="..."> in the file, one per line,
# `;` split, `\` turned into `/`. The file is flattened first, so an item written over several lines is read.
item_patterns() {
  tr '\n\r\t' '   ' < "$1" 2>/dev/null \
    | grep -oE "Compile[[:space:]]+$2[[:space:]]*=[[:space:]]*(\"[^\"]*\"|'[^']*')" \
    | sed -E -e "s/^Compile[[:space:]]+$2[[:space:]]*=[[:space:]]*//" -e "s/^[\"']//" -e "s/[\"']\$//" \
    | tr ';' '\n' | tr '\\' '/'
}

# excludes <file>: every value of an Exclude="..." in the file, one per line, as item_patterns gives them.
excludes() {
  tr '\n\r\t' '   ' < "$1" 2>/dev/null \
    | grep -oE "[[:space:]]Exclude[[:space:]]*=[[:space:]]*(\"[^\"]*\"|'[^']*')" \
    | sed -E -e "s/^[[:space:]]Exclude[[:space:]]*=[[:space:]]*//" -e "s/^[\"']//" -e "s/[\"']\$//" \
    | tr ';' '\n' | tr '\\' '/'
}

# any_matches <patterns> <project dir> <file>: one of the patterns, relative to the project, names the file.
any_matches() {
  local pat
  while IFS= read -r pat; do
    [ -n "$pat" ] && pattern_matches "$pat" "$2" "$2" "$3" && return 0
  done <<EOF
$1
EOF
  return 1
}

# linked_in <file> <its own csproj>: prints the first other csproj that compiles the file through a link; 1 when none does.
linked_in() {
  local other dir
  while IFS= read -r other; do
    [ -n "$other" ] && [ "$other" != "$2" ] && [ -f "$repo_root/$other" ] || continue
    dir="$(dirname "$other")"
    any_matches "$(item_patterns "$repo_root/$other" Include)" "$dir" "$1" || continue
    any_matches "$(excludes "$repo_root/$other")" "$dir" "$1" && continue
    printf '%s' "$other"
    return 0
  done <<EOF
$(git -C "$repo_root" -c core.quotePath=false ls-files -co --exclude-standard -- '*.csproj' | sort -u)
EOF
  return 1
}

# pattern_matches <pattern> <defining dir> <project dir> <file>: all repo-root-relative ("." is the root).
# 0 matches, 1 doesn't, 2 the pattern holds a $(Var) that isn't read. A pattern is relative to the dir of the file that holds
# it; $(MSBuildProjectDirectory)/ is the project dir and $(MSBuildThisFileDirectory) the defining dir.
pattern_matches() {
  local pat="$1" base="$2" pdir="$3" file="$4" re full
  case "$pat" in
    '$(MSBuildProjectDirectory)'*) base="$pdir"; pat="${pat#'$(MSBuildProjectDirectory)'}"; pat="${pat#/}" ;;
    '$(MSBuildThisFileDirectory)'*) pat="${pat#'$(MSBuildThisFileDirectory)'}"; pat="${pat#/}" ;;
  esac
  case "$pat" in *'$('*) return 2 ;; esac
  # Join base and pattern, then fold `./` and `x/..` segments so `../App/Gen/**` is read from the repo root. A pattern that
  # climbs above the repo root can't name a repo file: no match. The full repo-relative file path is matched, not a path
  # relative to base.
  if [ "$base" = "." ]; then full="$pat"; else full="$base/$pat"; fi
  local seg out=() n segs=()
  IFS=/ read -r -a segs <<< "$full"
  for seg in "${segs[@]}"; do
    case "$seg" in
      ''|.) ;;
      ..)
        n=${#out[@]}
        if [ "$n" = 0 ]; then return 1; fi
        unset "out[$((n - 1))]"
        out=("${out[@]+"${out[@]}"}") ;;
      *) out+=("$seg") ;;
    esac
  done
  full=""
  for seg in "${out[@]+"${out[@]}"}"; do full="${full:+$full/}$seg"; done
  re="$(glob_to_re "$full")"
  full="^${re}\$"
  [[ "$file" =~ $full ]]
}

# Pass 2: csproj per file, and the "is it in the run" proof.
not_checked=0
pairs=""
tab="$(printf '\t')"
for rel in "${rels[@]}"; do
  d="$(dirname "$rel")"
  csproj=""
  while :; do
    cnt=0; found=""
    for p in "$repo_root/$d"/*.csproj; do
      [ -e "$p" ] || continue
      cnt=$((cnt + 1)); found="$p"
    done
    if [ "$cnt" -gt 1 ]; then echo "format-touched: more than one csproj in $d for $rel" >&2; exit 2; fi
    if [ "$cnt" = 1 ]; then csproj="${found#"$repo_root"/}"; break; fi
    [ "$d" = "." ] && break
    d="$(dirname "$d")"
  done
  [ -n "$csproj" ] || { echo "format-touched: no csproj above $rel" >&2; exit 2; }

  pdir="$(dirname "$csproj")"
  if [ "$pdir" = "." ]; then inproj="$rel"; else inproj="${rel#"$pdir"/}"; fi
  reason=""
  case "$inproj" in obj/*|bin/*) reason="under obj/ or bin/, excluded from default compile items" ;; esac

  # The csproj plus every Directory.Build.props / .targets from its dir up to the root (repo-root-relative paths).
  defs=("$csproj")
  up="$pdir"
  while :; do
    for n in Directory.Build.props Directory.Build.targets; do
      if [ "$up" = "." ]; then cand="$n"; else cand="$up/$n"; fi
      [ -f "$repo_root/$cand" ] && defs+=("$cand")
    done
    [ "$up" = "." ] && break
    up="$(dirname "$up")"
  done
  if [ -z "$reason" ]; then
    for df in "${defs[@]}"; do
      ddir="$(dirname "$df")"
      pats="$(item_patterns "$repo_root/$df" Remove)"
      while IFS= read -r pat; do
        [ -n "$pat" ] || continue
        pattern_matches "$pat" "$ddir" "$pdir" "$rel"; m=$?
        if [ "$m" = 0 ]; then reason="matches <Compile Remove=\"$pat\"> in $df"; break 2; fi
        if [ "$m" = 2 ]; then reason="<Compile Remove=\"$pat\"> in $df holds a \$(Var) this script doesn't read"; break 2; fi
      done <<EOF
$pats
EOF
    done
  fi
  # EnableDefaultCompileItems: last setter wins, in MSBuild evaluation order: Directory.Build.props files (outermost first),
  # the csproj, then Directory.Build.targets files (outermost first; they are imported after the project body, and property
  # values are all settled before the default Compile glob is evaluated). So .targets are read too, after the csproj.
  # Conditions on the property are not read.
  edci=""
  ordered=()
  for ((i = ${#defs[@]} - 1; i >= 1; i--)); do case "${defs[$i]}" in *.props) ordered+=("${defs[$i]}") ;; esac; done
  ordered+=("$csproj")
  for ((i = ${#defs[@]} - 1; i >= 1; i--)); do case "${defs[$i]}" in *.targets) ordered+=("${defs[$i]}") ;; esac; done
  for df in "${ordered[@]}"; do
    v="$(tr '\n\r\t' '   ' < "$repo_root/$df" | grep -oE 'EnableDefaultCompileItems[^>]*>[[:space:]]*[A-Za-z]+' | tail -n 1 | sed -E 's/.*>[[:space:]]*//' | tr 'A-Z' 'a-z')"
    [ -n "$v" ] && edci="$v"
  done
  if [ -z "$reason" ] && [ "$edci" = false ]; then
    reason="EnableDefaultCompileItems is false and no <Compile Include> matches"
    incs="$(item_patterns "$repo_root/$csproj" Include)"
    while IFS= read -r pat; do
      [ -n "$pat" ] || continue
      pattern_matches "$pat" "$pdir" "$pdir" "$rel"; m=$?
      if [ "$m" = 0 ]; then reason=""; break; fi
      if [ "$m" = 2 ]; then reason="EnableDefaultCompileItems is false and <Compile Include=\"$pat\"> holds a \$(Var) this script doesn't read"; break; fi
    done <<EOF
$incs
EOF
  fi
  case "$reason" in
    "matches <Compile Remove="*) if link="$(linked_in "$rel" "$csproj")"; then csproj="$link"; reason=""; fi ;;
  esac
  if [ -n "$reason" ]; then
    echo "not checked: $rel ($reason)"
    not_checked=$((not_checked + 1))
    continue
  fi
  pairs="$pairs$csproj$tab$rel
"
done

# Pass 3: one dotnet call per csproj, from the repo root.
heavy="${AW_HEAVY:-$HOME/.agentic-workflow/bin-r1b/heavy}"
runner=(dotnet)
[ -f "$heavy" ] && runner=("$heavy" --light dotnet)

status=0
[ "$not_checked" -gt 0 ] && status=1
cd "$repo_root" || exit 2
out_file="$(mktemp)"
interrupted=""
on_interrupt() {
  [ -n "$interrupted" ] && exit "$1"
  interrupted="$1"
  echo "format-touched: interrupted" >&2
  exit "$1"
}
filter_dir=""
trap 'trap "" INT TERM; rm -f "$out_file"; [ -z "$filter_dir" ] || rm -rf "$filter_dir"' EXIT
trap 'on_interrupt 130' INT
trap 'on_interrupt 143' TERM
csprojs="$(printf '%s' "$pairs" | cut -f1 | sort -u)"
if [ "$together" = 1 ]; then
  filter_dir="$(mktemp -d)" || exit 1
  filter="$filter_dir/touched.slnf"
  # A csproj outside the solution (an AOT smoke, the iOS host) can't be in the filter and keeps a run of its own.
  dirs=() alone=""
  while IFS= read -r csproj; do
    [ -n "$csproj" ] || continue
    if grep -qF "Path=\"$csproj\"" AgenticWorkflow.slnx; then dirs+=("$(dirname "$csproj")"); else alone="$alone$csproj
"; fi
  done <<EOF
$csprojs
EOF
  if [ "${#dirs[@]}" -gt 0 ]; then
    bash "$here/ci/solution-filter.sh" "$filter" "${dirs[@]}" || exit 1
    # One target for every file of the solution, in place of one per csproj.
    pairs="$(while IFS="$tab" read -r c r; do
      [ -n "$c" ] || continue
      grep -qF "Path=\"$c\"" AgenticWorkflow.slnx && c="$filter"
      printf '%s\t%s\n' "$c" "$r"
    done <<EOF
$pairs
EOF
)"
    csprojs="$filter
$alone"
  fi
fi
while IFS= read -r csproj; do
  [ -n "$csproj" ] || continue
  inc=()
  while IFS="$tab" read -r c r; do
    [ "$c" = "$csproj" ] && inc+=("$r")
  done <<EOF
$pairs
EOF
  options=()
  [ "$csproj" != "${filter:-}" ] || options=(--no-restore)
  mode=(--verify-no-changes)
  [ "$fix" = 1 ] && mode=()
  # Preserve caller AW_HEAVY_STATUS_FD only when it is an integer > 2 and open for writing (matching heavy.sh).
  keep_status_fd=0
  case "${AW_HEAVY_STATUS_FD:-}" in
    ''|0*|*[!0-9]*|1|2) ;;
    *)
      if { : >&"$AW_HEAVY_STATUS_FD"; } 2>/dev/null; then
        if ! command -v perl >/dev/null 2>&1 || perl -MFcntl -e 'open my $fh, ">&=", $ARGV[0] or exit 1; my $fl = fcntl($fh, F_GETFL, 0); exit((defined($fl) && (($fl & O_ACCMODE) == O_WRONLY || ($fl & O_ACCMODE) == O_RDWR)) ? 0 : 1)' "$AW_HEAVY_STATUS_FD" 2>/dev/null; then
          keep_status_fd=1
        fi
      fi
      ;;
  esac
  if [ "$keep_status_fd" = 1 ]; then
    AW_HEAVY_STATUS_FD="$AW_HEAVY_STATUS_FD" "${runner[@]}" format "$csproj" ${options[@]+"${options[@]}"} ${mode[@]+"${mode[@]}"} --include "${inc[@]}" > "$out_file" 2>&1 < /dev/null
  else
    AW_HEAVY_STATUS_FD=3 "${runner[@]}" format "$csproj" ${options[@]+"${options[@]}"} ${mode[@]+"${mode[@]}"} --include "${inc[@]}" 3>&2 > "$out_file" 2>&1 < /dev/null
  fi
  rc=$?
  if [ "$rc" = 130 ] || [ "$rc" = 143 ]; then on_interrupt "$rc"; fi
  cat "$out_file"
  # The verifier distinguishes tool failures from normal dotnet format findings.
  if [ "$preserve_tool_errors" = 1 ]; then
    case "$rc" in 75|124|126|127) exit "$rc" ;; esac
  fi
  errs="$(grep -c ' error ' "$out_file" || true)"
  echo "format $csproj: ${#inc[@]} files checked, $errs errors"
  if [ "$rc" != 0 ] || [ "$errs" != 0 ]; then status=1; fi
done <<EOF
$csprojs
EOF
exit "$status"
