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
# (schemas/repo-config/commands.schema.json). Only an entry with "effects": "read-only" and "cwd": "repo" runs, with
# its argv as written; an entry with a {placeholder} in its argv is refused. It runs once in --repo, capped at 5 minutes
# where `timeout` exists.
# Trust boundary: the checker runs from the PR head's tree on the reviewer's box, so the PR must not change the code it
# runs. It is refused (error, checker-changed) when the diff from the merge base, or the uncommitted tree, touches the
# folder of any argv word that names a tracked file (that file alone when it sits at the root), or a root manifest an
# interpreter reads (package.json, .npmrc, pyproject.toml, setup.cfg, Gemfile, go.mod). The head's data, such as the
# dependency list and the source it checks, is what the checker reads; it never runs.
# Writes FILE in every case: {state, reason_code, reason, command, exit, output_tail}. "state" is one of:
#   pass    the checker exited 0
#   fail    the checker exited 1: the repository's rules found a problem (output_tail says which)
#   absent  the base declares no check-deps entry: nothing to run, and the review says so
#   error   the checker could not give an answer: refused entry, not runnable, another exit, timeout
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
printf '%s' "$entry" | jq -e 'any(.run.argv[]; test("\\{[a-z_]+\\}")) | not' >/dev/null ||
  answer error refused "check-deps needs arguments this script can't fill" "$argv" null ""

cmd=()
while IFS= read -r a; do cmd+=("$a"); done < <(printf '%s' "$argv" | jq -r '.[]')

# The guarded paths: each argv word that is a tracked file gives its folder (or itself at the root), plus the manifests.
guards="package.json
.npmrc
pyproject.toml
setup.cfg
Gemfile
go.mod
"
for a in "${cmd[@]}"; do
  case "$a" in -* | /* | *..*) continue ;; esac
  rel="${a#./}"
  git -C "$repo" ls-files --error-unmatch -- "$rel" >/dev/null 2>&1 || continue
  case "$rel" in */*) guards="$guards${rel%/*}/
" ;; *) guards="$guards$rel
" ;; esac
done
mb="$(git -C "$repo" merge-base "$base" HEAD 2>/dev/null)" ||
  answer error bad-ref "the head shares no merge base with $base" "$argv" null ""
changed="$( { git -C "$repo" diff --name-only "$mb" HEAD; git -C "$repo" diff --name-only HEAD; } 2>/dev/null | sort -u)"
hit=""
while IFS= read -r g; do
  [ -n "$g" ] && [ -z "$hit" ] || continue
  while IFS= read -r c; do
    [ -n "$c" ] || continue
    case "$g" in
      */) case "$c" in "$g"*) hit="$c"; break ;; esac ;;
      *) if [ "$c" = "$g" ]; then hit="$c"; break; fi ;;
    esac
  done <<< "$changed"
done <<< "$guards"
[ -z "$hit" ] || answer error checker-changed "the PR changes $hit, which the checker runs or loads" "$argv" null ""
command -v timeout >/dev/null 2>&1 && cmd=(timeout 300 "${cmd[@]}")
log="$(mktemp "${TMPDIR:-/tmp}/aw-deps-check.XXXXXX")"
trap 'rm -f -- "$log"' EXIT
rc=0
(cd "$repo" && "${cmd[@]}") > "$log" 2>&1 </dev/null || rc=$?
tail_text="$(tail -n 20 "$log")"

case "$rc" in
  0) answer pass "" "" "$argv" 0 "$tail_text" ;;
  1) answer fail rules-failed "the repository's dependency rules failed" "$argv" 1 "$tail_text" ;;
  124) answer error timeout "timed out after 300s" "$argv" 124 "$tail_text" ;;
  126 | 127) answer error not-runnable "the checker could not start (exit $rc)" "$argv" "$rc" "$tail_text" ;;
  *) answer error checker-exit "unexpected exit $rc" "$argv" "$rc" "$tail_text" ;;
esac
