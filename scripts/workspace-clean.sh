#!/usr/bin/env bash
# scripts/workspace-clean.sh — remove what old builds, test runs and merged branches leave in a checkout of this repo.
#
#   workspace-clean.sh [--dry-run | --apply] [--safe-only] [--json] [--root DIR]
#
#   --dry-run     the default: print what --apply would remove, and remove nothing
#   --apply       remove it
#   --safe-only   leave the residue folders alone: only .diag files and merged worktrees (the weekly job)
#   --json        one JSON document on stdout: {"mode": "dry-run|apply|safe-only", "removed": [path],
#                 "skipped": [{"path", "reason"}], "reclaimedBytes": n}. In dry-run, "removed" is what --apply would remove.
#   --root DIR    a checkout of the repo to clean (default: the one this script is in). A linked worktree stands for its
#                 main checkout, so a run from a worktree cleans the main checkout.
#
# What it may remove, and nothing else:
#   residue       judge/ scorer/ sindri/ (their TS build is gone), .playwright-mcp/, skills/*/{node_modules,dist,coverage}
#   .diag files   tests/*/TestResults/*.diag, not written in the last hour
#   worktrees     linked worktrees inside the main checkout, whose branch has a pull request that merged into the default
#                 branch with exactly the worktree's HEAD (a squash merge leaves no other proof). Their branches stay.
#
# A target is blocked, never forced, when its path goes through a symlink or out of the checkout, git tracks a file in it,
# it holds a file that git doesn't ignore, an ignored one that no build makes again (.env, a database) or a file marked
# assume-unchanged or skip-worktree, or, for a worktree, its branch has a stash. A worktree that is locked, in use by a
# process, detached, outside the checkout or not proven merged is no target: it is listed as skipped and is not a failure.
# "In use" is a process with its working directory in the folder or the folder in its arguments.
#
# Exit: 0 done, 1 a target was blocked or could not be removed, 2 usage, or git, gh, jq or the process list failed (nothing
# is removed then). Bash 3.2 safe. Needs git, jq, lsof where there is no /proc, and gh when a worktree has to be looked up.
set -uo pipefail

me=workspace-clean
usage="usage: workspace-clean.sh [--dry-run | --apply] [--safe-only] [--json] [--root DIR]"
die() { echo "$me: $1" >&2; exit 2; }

apply=0 dry=0 safe=0 json=0
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
helpers="$root/skills/_shared"
while [ $# -gt 0 ]; do
  case "$1" in
    --dry-run) dry=1 ;;
    --apply) apply=1 ;;
    --safe-only) safe=1 ;;
    --json) json=1 ;;
    --root) [ $# -ge 2 ] && [ -n "$2" ] || die "--root needs a directory ($usage)"; root="$2"; shift ;;
    -h|--help) echo "$usage"; exit 0 ;;
    *) die "unknown argument: $1 ($usage)" ;;
  esac
  shift
done
[ "$apply$dry" != 11 ] || die "--dry-run and --apply exclude each other ($usage)"
mode=dry-run
[ "$apply" = 0 ] || { mode=apply; [ "$safe" = 0 ] || mode=safe-only; }
command -v jq > /dev/null 2>&1 || die "jq is missing"

work="$(mktemp -d "${TMPDIR:-/tmp}/workspace-clean.XXXXXX")" || die "could not make a temp directory"
trap 'rm -rf -- "$work"' EXIT
trees="$work/trees" removed="$work/removed" skipped="$work/skipped"
: > "$removed"; : > "$skipped"

git -C "$root" worktree list --porcelain > "$trees" 2> "$work/err" || die "not a git checkout: $root ($(head -1 "$work/err"))"
root="$(sed -n '1s/^worktree //p' "$trees")"
root="$(cd "$root" 2> /dev/null && pwd -P)" || die "the main checkout is missing"
cd "$root" || die "cannot enter $root"
[ "$(git rev-parse --is-inside-work-tree 2> /dev/null)" = true ] || die "the main checkout is a bare repository: $root"

bytes=0 blocked=0
skip() { printf '%s\t%s\n' "$1" "$2" >> "$skipped"; }
block() { skip "$1" "$2"; blocked=1; }

# One line per process: its working directory, or its arguments.
processes() {
  local link dir
  if [ -d /proc/self ]; then
    for link in /proc/[0-9]*/cwd; do dir="$(readlink "$link" 2> /dev/null)" && printf '%s\n' "$dir"; done
  else
    lsof -w -d cwd -Fn 2> /dev/null | sed -n 's/^n//p'
  fi > "$work/cwds"
  # This script's own directory is always there, so without it the list can't be trusted.
  grep -qxF "$root" "$work/cwds" && ps -axww -o args= > "$work/args" 2> /dev/null
}

in_use() { # <path>
  awk -v p="$1" '$0 == p || index($0, p "/") == 1 { hit = 1; exit } END { exit !hit }' "$work/cwds" ||
    awk -v p="$1" 'index($0 " ", p "/") || index($0 " ", p " ") { hit = 1; exit } END { exit !hit }' "$work/args"
}

# True when the path is really there: inside the checkout, with no symlink at its end or on the way to it.
is_plain() { # <path>
  local parent
  [ ! -L "$1" ] && [ -e "$1" ] || return 1
  case "$1" in "$root"/?*) ;; *) return 1 ;; esac
  parent="$(cd "$(dirname "$1")" 2> /dev/null && pwd -P)" || return 1
  [ "$parent/$(basename "$1")" = "$1" ]
}

# Prints the first file that a removal would lose for good: changed, untracked, or ignored and not made by a build or a tool.
# The ignored files that may go are those of src/Sindri/Aw.Sindri.Core/Worktrees/IgnoredFiles.cs, which `sindri worktree sweep`
# asks (the suite checks that every entry there is here), plus two that git ignores here: the card file of a Sindri launch and
# the Playwright captures.
# Exits 1 when git fails, so an unreadable tree is not taken for an empty one.
precious() { # <git dir> [<pathspec> [<number of its scratch file>]]
  local line path n="${3:-0}"
  git -C "$1" --no-optional-locks status --porcelain --ignored=matching --untracked-files=all -- "${2:-.}" > "$work/status.$n" 2> /dev/null || return 1
  while IFS= read -r line; do
    path="${line#???}"
    if [ "${line%% *}" = '!!' ]; then
      case "/$path" in
        */bin/*|*/obj/*|*/artifacts/*|*/node_modules/*|*/dist/*|*/dev-dist/*|*/build/*|*/coverage/*|*/TestResults/*) continue ;;
        */.next/*|*/.turbo/*|*/.rollup.cache/*|*/__pycache__/*|*/.venv/*|*/.DS_Store|*.tsbuildinfo) continue ;;
        /.codex/hooks.json|/.cursor/cli.json|/.husky/_/*|/.serena/cache/*|/.serena/logs/*) continue ;;
        /.sindri-card.md|/.playwright-mcp/*) continue ;;
      esac
      # git lists an empty ignored folder too, and Serena makes some in every tree.
      [ ! -d "$1/$path" ] || [ -n "$(find "$1/$path" ! -type d 2>&1 | head -1)" ] || continue
    fi
    printf '%s\n' "$path"; return 0
  done < "$work/status.$n"
  # git status and git worktree remove say nothing about a change in a file marked assume-unchanged (a lower-case tag) or
  # skip-worktree (S). A sparse checkout marks the files it leaves out, so only a file on disk counts.
  git -C "$1" -c core.quotePath=false ls-files -v -- "${2:-.}" > "$work/marks.$n" 2> /dev/null || return 1
  while IFS= read -r line; do
    path="${line#??}"
    case "$path" in '"'*) ;; *) [ -e "$1/$path" ] || [ -L "$1/$path" ] || continue ;; esac
    printf '%s\n' "$path (marked assume-unchanged or skip-worktree)"; return 0
  done < <(LC_ALL=C grep '^[a-zS] ' "$work/marks.$n")
}

# The look-up, the survey and earlier removals take a while, so --apply reads the processes again right before each removal.
# Exits 0 when the path may go; otherwise it is on the skipped list.
still_free() { # <path>
  [ "$apply" = 0 ] || processes || { block "$1" "the process list could not be read"; return 1; }
  ! in_use "$1" || { skip "$1" "in use by a process"; return 1; }
}

size_of() { du -sk -- "$1" 2> /dev/null | awk '{ print $1 * 1024; exit }'; }

# Counts a removal; <command...> runs only under --apply.
remove() { # <path> <its bytes> <command...>
  local path="$1" size="$2"; shift 2
  if [ "$apply" = 1 ] && { ! "$@" > /dev/null 2> "$work/err" || [ -e "$path" ]; }; then
    block "$path" "could not be removed: $(head -1 "$work/err")"; return 1
  fi
  printf '%s\n' "$path" >> "$removed"
  bytes=$((bytes + ${size:-0}))
}

clean_residue() { # <path relative to the checkout>
  local path="$root/$1" found size
  [ -e "$path" ] || [ -L "$path" ] || return 0
  is_plain "$path" && [ -d "$path" ] || { block "$path" "a symlink, or not a folder of this checkout"; return; }
  found="$(git ls-files -- "$1" | head -1)" || { block "$path" "git ls-files failed"; return; }
  [ -z "$found" ] || { block "$path" "git tracks $found"; return; }
  size="$(size_of "$path")"
  still_free "$path" || return
  found="$(precious "$root" "$1")" || { block "$path" "git status failed"; return; }
  [ -z "$found" ] || { block "$path" "holds $found, which no build makes again"; return; }
  remove "$path" "$size" rm -rf -- "$path"
}

clean_diag() { # <path relative to the checkout>
  local path="$root/$1" found
  [ -e "$path" ] || [ -L "$path" ] || return 0
  is_plain "$path" && [ -f "$path" ] || { block "$path" "a symlink, or not a file of this checkout"; return; }
  found="$(git ls-files -- "$1")" || { block "$path" "git ls-files failed"; return; }
  [ -z "$found" ] || { block "$path" "git tracks it"; return; }
  [ -n "$(find "$path" -mmin +60 2> /dev/null)" ] || { skip "$path" "written in the last hour"; return; }
  remove "$path" "$(size_of "$path")" rm -f -- "$path"
}

# Reads `git worktree list --porcelain` and writes the worktrees whose merge has to be looked up: path, HEAD, branch.
candidates() {
  local path="" head="" branch="" locked=0 first=1 line
  while IFS= read -r line; do
    case "$line" in
      "worktree "*) path="${line#worktree }" head="" branch="" locked=0 ;;
      "HEAD "*) head="${line#HEAD }" ;;
      "branch refs/heads/"*) branch="${line#branch refs/heads/}" ;;
      locked*) locked=1 ;;
      "")
        if [ "$first" = 1 ]; then first=0; continue; fi
        case "$path" in "$root"/?*) ;; *) skip "$path" "outside the checkout"; continue ;; esac
        if [ "$locked" = 1 ]; then skip "$path" "locked"
        elif [ ! -e "$path" ] && [ ! -L "$path" ]; then skip "$path" "its folder is missing (git worktree prune clears the entry)"
        elif [ -z "$branch" ]; then skip "$path" "on no branch"
        elif in_use "$path"; then skip "$path" "in use by a process"
        else printf '%s\t%s\t%s\n' "$path" "$head" "$branch"
        fi ;;
    esac
  done < "$trees"
}

# Writes "<branch><TAB><head sha>" for each merged pull request of the candidates' branches, in one GitHub call per 50.
merged_heads() {
  local slug query
  slug="$(git remote get-url origin 2> /dev/null | sed -E 's#/$##; s#\.git$##; s#^.*[:/]([^/:]+/[^/]+)$#\1#')"
  case "$slug" in ?*/?*) ;; *) echo "origin is no GitHub repository" >&2; return 1 ;; esac
  jq -Rnr --arg owner "${slug%%/*}" --arg name "${slug#*/}" '
    [inputs | split("\t")[2]] | unique | . as $all | range(0; length; 50) as $at | $all[$at:$at + 50] | to_entries
    | "query{repository(owner:\($owner | tojson),name:\($name | tojson)){defaultBranchRef{name} "
      + (map("b\(.key):pullRequests(headRefName:\(.value | tojson),states:MERGED,first:10,orderBy:{field:UPDATED_AT,direction:DESC}){nodes{headRefName headRefOid baseRefName}}") | join(" "))
      + "}}"' "$work/candidates" > "$work/queries" || return 1
  while IFS= read -r query; do
    gh api graphql -f query="$query" < /dev/null > "$work/answer" || return 1
    jq -er '.data.repository | .defaultBranchRef.name as $base | if $base then . else error("no default branch") end
      | [.[] | .nodes? // empty | .[] | select(.baseRefName == $base) | "\(.headRefName)\t\(.headRefOid)"] | join("\n")' "$work/answer" || return 1
  done < "$work/queries"
}

remove_worktree() { # <path>
  git -c status.showUntrackedFiles=all worktree remove "$1" || return 1
  # In a repo with a Sindri profile, drop Sindri's record too. The folder is gone either way.
  bash "$helpers/sindri-worktree.sh" forget "$1" > /dev/null 2>&1 || true
}

# Reads the merged worktrees four at a time, since git status and du take seconds in a big one. For the worktree of line n of
# "candidates": size.n, and found.n with its first precious file. No found.n means that git status failed.
survey() {
  local path head branch n=0 running=0
  while IFS=$'\t' read -r path head branch; do
    n=$((n + 1))
    is_merged "$branch" "$head" && is_plain "$path" || continue
    { precious "$path" . "$n" > "$work/part.$n" && mv "$work/part.$n" "$work/found.$n"; size_of "$path" > "$work/size.$n"; } < /dev/null &
    running=$((running + 1))
    [ $((running % 4)) -ne 0 ] || wait
  done < "$work/candidates"
  wait
}

is_merged() { grep -qxF "$1	$2" "$work/merged"; } # <branch> <head>

clean_worktree() { # <path> <head> <branch> <line in "candidates">
  local path="$1" head="$2" branch="$3" n="$4" found
  is_merged "$branch" "$head" || { skip "$path" "no pull request of $branch merged at this HEAD"; return; }
  is_plain "$path" && [ -d "$path" ] || { block "$path" "a symlink, or not a folder of this checkout"; return; }
  [ "$(git -C "$path" rev-parse HEAD 2> /dev/null)" = "$head" ] || { skip "$path" "its HEAD moved during this run"; return; }
  [ -f "$work/found.$n" ] || { block "$path" "git status failed"; return; }
  found="$(cat "$work/found.$n")"
  [ -z "$found" ] || { block "$path" "merged, but holds $found"; return; }
  git stash list --format=%gs > "$work/stash" 2> /dev/null || { block "$path" "git stash list failed"; return; }
  if awk -v b="$branch" 'index($0, "On " b ":") == 1 || index($0, "WIP on " b ":") == 1 { hit = 1 } END { exit !hit }' "$work/stash"; then
    block "$path" "merged, but $branch has a stash"; return
  fi
  still_free "$path" || return
  # The survey can be minutes old, and git worktree remove deletes an ignored file written since without a word.
  if [ "$apply" = 1 ]; then
    found="$(precious "$path")" || { block "$path" "git status failed"; return; }
    [ -z "$found" ] || { block "$path" "merged, but holds $found"; return; }
  fi
  remove "$path" "$(cat "$work/size.$n")" remove_worktree "$path"
}

processes || die "the process list could not be read"
candidates > "$work/candidates"
: > "$work/merged"
if [ -s "$work/candidates" ]; then
  merged_heads > "$work/merged" 2> "$work/err" || die "could not read the merged pull requests, so nothing was removed: $(head -1 "$work/err")"
  survey
fi

shopt -s nullglob
if [ "$safe" = 0 ]; then
  for dir in judge scorer sindri .playwright-mcp skills/*/node_modules skills/*/dist skills/*/coverage; do clean_residue "$dir"; done
fi
for file in tests/*/TestResults/*.diag; do clean_diag "$file"; done
n=0
while IFS=$'\t' read -r path head branch; do n=$((n + 1)); clean_worktree "$path" "$head" "$branch" "$n" < /dev/null; done < "$work/candidates"

if [ "$json" = 1 ]; then
  jq -n --arg mode "$mode" --argjson bytes "$bytes" --rawfile removed "$removed" --rawfile skipped "$skipped" '
    def lines: split("\n") | map(select(length > 0));
    {mode: $mode, removed: ($removed | lines), skipped: ($skipped | lines | map(split("\t") | {path: .[0], reason: (.[1:] | join("\t"))})), reclaimedBytes: $bytes}' || exit 2
else
  verb="would remove"; [ "$apply" = 0 ] || verb=removed
  sed "s/^/$verb  /" "$removed"
  awk -F'\t' '{ print "skipped  " $1 ": " $2 }' "$skipped"
  echo "$verb $(grep -c '' < "$removed") path(s), $((bytes / 1048576)) MB; skipped $(grep -c '' < "$skipped")"
fi
exit "$blocked"
