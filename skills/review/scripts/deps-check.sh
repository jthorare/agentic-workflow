#!/usr/bin/env bash
# deps-check.sh: run the repository's own dependency checker (import cycles, layer and package boundaries) on the PR
# head and record the answer for /review. The repository owns the rules; this script only finds and runs its checker.
#
# Usage: deps-check.sh --repo DIR --base REF --out FILE
#   --repo  the checkout of the PR, at its head
#   --base  the PR's base ref: the checker is the one the base declares, so a PR can't swap the command it is judged by
#   --out   where the answer goes ($AW_DIR/reviews/N-deps.json)
#
# The checker is the entry with id "check-deps" in the base's .agentic-workflow/commands.json
# (schemas/repo-config/commands.schema.json). Only an entry with "effects": "read-only" and "cwd": "repo" runs.
# Trust boundary: the PR must not change the code that runs on the reviewer's box. So the checker runs from an export of
# the base commit (`git archive`, into a temp folder removed afterwards): the base's scripts, the helpers they import,
# its Makefile and manifests, and none of the PR's tracked or untracked files. The PR's tree reaches it only as data,
# through the {head} placeholder: the argv names it where the checker takes the folder to check, for example
# ["node", "scripts/check-deps.mjs", "--root", "{head}"]. An argv with no {head}, or with any other placeholder, is
# refused: without {head} the checker would check the base, not the PR. It runs once, capped at 5 minutes where
# `timeout` exists.
# The base's entry keeps the rest of the trust line: the checker reads {head} as data only and never loads code, config
# or plugins from it. Not allowed: `make -C {head}`, `node --require={head}/...`, `PYTHONPATH={head}`,
# `--config {head}/...`, or a checker that picks up .eslintrc, conftest.py or pyproject plugins from the root it is given.
# A head with a tracked symlink whose real path leaves the tree or reaches into .git is refused (head-symlink): the
# checker could print a file from the reviewer's box into output_tail, which the review posts.
# Limits: the export has no ignored files (no node_modules), so a checker that needs them ends as error; files marked
# export-ignore in the base's .gitattributes are missing from the export too.
# Writes FILE in every case: {state, reason_code, reason, command, exit, output_tail}. "state" is one of:
#   pass    the checker exited 0
#   fail    the checker exited 1: the repository's rules found a problem (output_tail says which)
#   absent  the base declares no check-deps entry: nothing to run, and the review says so
#   error   the checker could not give an answer: refused entry (refused, no-head-root), not runnable, another exit,
#           timeout. A base with dependencies the export lacks (an ignored node_modules) ends here too, visibly
# Prints key=value lines: state, reason_code, reason, exit, out.
# Exit: 0 whatever the checker did, 2 usage or FILE can't be written.
set -euo pipefail

die() { echo "deps-check: $*" >&2; exit 2; }

repo="" base="" out=""
while [ $# -gt 0 ]; do
  case "$1" in
    --repo) repo="${2:-}"; shift 2 ;;
    --base) base="${2:-}"; shift 2 ;;
    --out) out="${2:-}"; shift 2 ;;
    *) die "unknown argument: $1" ;;
  esac
done
[ -n "$repo" ] && [ -n "$base" ] && [ -n "$out" ] || die "need --repo DIR --base REF --out FILE"
command -v jq >/dev/null 2>&1 || die "jq is not on PATH"
mkdir -p "$(dirname "$out")" || die "can't create the folder of $out"

answer() { # state, reason_code, reason, command (JSON), exit (JSON), tail
  jq -n --arg s "$1" --arg c "$2" --arg r "$3" --argjson cmd "$4" --argjson x "$5" --arg t "$6" \
    '{state: $s, reason_code: $c, reason: $r, command: $cmd, exit: $x, output_tail: $t}' > "$out" || die "can't write $out"
  printf 'state=%s\nreason_code=%s\nreason=%s\nexit=%s\nout=%s\n' "$1" "$2" "$3" "$5" "$out"
  exit 0
}

cfg="$(git -C "$repo" show "$base:.agentic-workflow/commands.json" 2>/dev/null)" ||
  answer absent no-commands-file "the base declares no .agentic-workflow/commands.json" null null ""
entry="$(printf '%s' "$cfg" | jq -c '[.entries[]? | select(.id == "check-deps")] | first // empty' 2>/dev/null)" ||
  answer error malformed-config "the base's commands.json is not JSON" null null ""
[ -n "$entry" ] || answer absent no-check-deps "the base's commands.json has no check-deps entry" null null ""

argv="$(printf '%s' "$entry" | jq -c '.run.argv // empty')"
printf '%s' "$entry" | jq -e '(.run.argv | type) == "array" and (.run.argv | length) > 0 and all(.run.argv[]; type == "string")' \
  >/dev/null 2>&1 || answer error malformed-config "check-deps has no argv list" null null ""
printf '%s' "$entry" | jq -e '.effects == "read-only"' >/dev/null ||
  answer error refused "check-deps is not declared read-only" "$argv" null ""
printf '%s' "$entry" | jq -e '(.run.cwd // "repo") == "repo"' >/dev/null ||
  answer error refused "check-deps does not run from the repo root" "$argv" null ""
printf '%s' "$entry" | jq -e '[.run.argv[] | scan("\\{[a-z_]+\\}")] | all(. == "{head}")' >/dev/null ||
  answer error refused "check-deps names a placeholder other than {head}" "$argv" null ""
printf '%s' "$entry" | jq -e 'any(.run.argv[]; contains("{head}"))' >/dev/null ||
  answer error no-head-root "check-deps doesn't take the PR's tree: its argv has no {head}" "$argv" null ""

# A head symlink whose real path leaves the tree, or reaches into .git, would hand the checker a file from this box
# (.git/config can hold a token). Each tracked link is followed to its real path: chains, links to folders and "..".
# `cd -P` resolves each folder link before the ".." after it, as the kernel does; a logical cd would drop "d1/.." as
# text and miss sub/d1 -> ../a with sub/x -> d1/../.. (the folder above the checkout).
# A function, not an inline loop: bash 3.2 can't parse a case pattern inside $( ).
real_root="$(cd "$repo" && pwd -P)"
resolves_inside() { # repo-relative link path -> 0 when its real path stays in the tree and outside .git
  local p="$real_root/$1" t d i=0 rel lower
  while [ -L "$p" ]; do
    i=$((i + 1)); [ "$i" -le 40 ] || return 1
    t="$(readlink "$p")" || return 1
    case "$t" in /*) p="$t" ;; *) p="$(dirname "$p")/$t" ;; esac
  done
  if [ -d "$p" ]; then
    p="$(cd -P "$p" 2>/dev/null && pwd -P)" || return 1
  else
    d="$(cd -P "$(dirname "$p")" 2>/dev/null && pwd -P)" || return 1
    p="$d/$(basename "$p")"
  fi
  case "$p" in "$real_root" | "$real_root"/*) ;; *) return 1 ;; esac
  rel="${p#"$real_root"}"
  lower="$(printf '%s' "$rel/" | tr '[:upper:]' '[:lower:]')"
  case "$lower" in */.git/*) return 1 ;; esac
  return 0
}
escaping_link() {
  local entry l
  while IFS= read -r -d '' entry; do
    case "$entry" in 120000\ *) ;; *) continue ;; esac
    l="${entry#*$'\t'}"
    resolves_inside "$l" || { printf '%s\n' "$l"; return 0; }
  done < <(git -C "$repo" ls-files -s -z 2>/dev/null)
  return 0
}
escape="$(escaping_link)"
[ -z "$escape" ] || answer error head-symlink "the PR's $escape is a symlink out of the tree" "$argv" null ""

head_root="$(cd "$repo" && pwd -P)"
cmd=()
while IFS= read -r a; do cmd+=("${a//\{head\}/$head_root}"); done < <(printf '%s' "$argv" | jq -r '.[]')

# The base's code, exported: nothing the PR adds or edits can run.
tree="$(mktemp -d "${TMPDIR:-/tmp}/aw-deps-base.XXXXXX")"
log="$(mktemp "${TMPDIR:-/tmp}/aw-deps-check.XXXXXX")"
trap 'rm -r -f -- "$tree"; rm -f -- "$log"' EXIT
git -C "$repo" archive --format=tar "$base" 2>/dev/null | tar -x -C "$tree" 2>/dev/null ||
  answer error bad-ref "can't export the base $base" "$argv" null ""
# A checker that is not there is not-runnable, whatever `timeout` does with it: a timeout shim on macOS answers 1 for a
# missing command, which would read as "the rules failed".
case "${cmd[0]}" in
  */*) [ -x "$tree/${cmd[0]}" ] || [ -x "${cmd[0]}" ] || answer error not-runnable "the checker could not start: ${cmd[0]} is not executable" "$argv" 127 "" ;;
  *) command -v "${cmd[0]}" >/dev/null 2>&1 || answer error not-runnable "the checker could not start: ${cmd[0]} is not on PATH" "$argv" 127 "" ;;
esac
command -v timeout >/dev/null 2>&1 && cmd=(timeout 300 "${cmd[@]}")
rc=0
(cd "$tree" && "${cmd[@]}") > "$log" 2>&1 </dev/null || rc=$?
tail_text="$(tail -n 20 "$log")"

case "$rc" in
  0) answer pass "" "" "$argv" 0 "$tail_text" ;;
  1) answer fail rules-failed "the repository's dependency rules failed" "$argv" 1 "$tail_text" ;;
  124) answer error timeout "timed out after 300s" "$argv" 124 "$tail_text" ;;
  126 | 127) answer error not-runnable "the checker could not start (exit $rc)" "$argv" "$rc" "$tail_text" ;;
  *) answer error checker-exit "unexpected exit $rc" "$argv" "$rc" "$tail_text" ;;
esac
