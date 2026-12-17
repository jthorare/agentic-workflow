#!/usr/bin/env bash
# dup-index.sh: ask Sindri's code index which symbols the PR adds that repeat existing ones. The script itself never
# blocks a review; its state and open_blocking count tell /review whether to hold (skills/review/SKILL.md, Step 5).
#
# Usage: dup-index.sh --repo DIR --base REF --head REF --out FILE [--source-lines N] [--dispositions FILE]
#   --repo          the checkout (or linked worktree) of the PR
#   --base          the PR's base ref (for example origin/main); the check diffs from the merge base, like `git diff base...head`
#   --head          the PR head commit
#   --out           where the answer goes ($AW_DIR/reviews/N-duplicates.json)
#   --source-lines  the non-test source lines the diff changes: size-gate.sh's source_lines (default 0). With N > 0,
#                   an answer that checked zero symbols is "uncovered", never a clean answer
#   --dispositions  JSON object {finding id: {"disposition": "reuse" | "intentional", "reason": "..."}}: what the
#                   author decided for a blocking duplicate. A blocking finding without one, or "intentional" without a
#                   reason, counts in open_blocking
#
# Runs `sindri index duplicates --repo DIR --base REF --head REF --json` once, when `sindri` is on PATH. Never retries.
# Writes FILE in every case. "state" is one of:
#   ok           the index answered for this exact merge base and head, at an index commit that holds the merge base;
#                an empty findings list is a real clean answer
#   stale        the answer is for this target, but the index commit is older than the merge base or unknown to the
#                checkout: findings are kept, a clean list proves nothing
#   uncovered    the answer is for this target, but it checked zero symbols while --source-lines says logic changed
#   unavailable  no answer for this target: {"state": "unavailable", "reason_code": ..., "reason": ...}
# reason_code names why the state isn't ok: no-sindri, bad-ref, not-indexed, tool-error, timeout, tool-exit,
# malformed, target-mismatch, stale-index, unknown-index-commit, no-symbols-covered, bad-dispositions. Empty when ok.
# Prints key=value lines: state, findings (count, 0 when unavailable), open_blocking, checked, index_commit,
# reason_code, reason (both empty when ok), out.
# Exit: 0 whatever sindri did, 2 usage or FILE can't be written.
set -euo pipefail

die() { echo "dup-index: $*" >&2; exit 2; }

repo="" base="" head="" out="" source_lines=0 dispositions=""
while [ $# -gt 0 ]; do
  case "$1" in
    --repo) repo="${2:-}"; shift 2 ;;
    --base) base="${2:-}"; shift 2 ;;
    --head) head="${2:-}"; shift 2 ;;
    --out) out="${2:-}"; shift 2 ;;
    --source-lines) source_lines="${2:-}"; shift 2 ;;
    --dispositions) dispositions="${2:-}"; shift 2 ;;
    *) die "unknown argument: $1" ;;
  esac
done
[ -n "$repo" ] && [ -n "$base" ] && [ -n "$head" ] && [ -n "$out" ] || die "need --repo DIR --base REF --head REF --out FILE"
case "$source_lines" in '' | *[!0-9]*) die "--source-lines takes a whole number" ;; esac
command -v jq >/dev/null 2>&1 || die "jq is not on PATH"
mkdir -p "$(dirname "$out")" || die "can't create the folder of $out"

unavailable() { # reason_code, reason
  jq -n --arg c "$1" --arg r "$2" '{state: "unavailable", reason_code: $c, reason: $r}' > "$out" || die "can't write $out"
  printf 'state=unavailable\nfindings=0\nopen_blocking=0\nchecked=0\nindex_commit=\nreason_code=%s\nreason=%s\nout=%s\n' \
    "$1" "$2" "$out"
  exit 0
}

# The target, pinned before the query: the answer must be for exactly this merge base and head.
head_sha="$(git -C "$repo" rev-parse --verify --quiet "$head^{commit}" 2>/dev/null)" || unavailable bad-ref "head $head is not a commit in $repo"
base_sha="$(git -C "$repo" rev-parse --verify --quiet "$base^{commit}" 2>/dev/null)" || unavailable bad-ref "base $base is not a commit in $repo"
merge_base="$(git -C "$repo" merge-base "$base_sha" "$head_sha" 2>/dev/null)" || unavailable bad-ref "$base and $head share no merge base"

disp='{}'
if [ -n "$dispositions" ]; then
  jq -e 'type == "object"' "$dispositions" >/dev/null 2>&1 || unavailable bad-dispositions "$dispositions is not a JSON object"
  disp="$(jq -c . "$dispositions")"
fi

command -v sindri >/dev/null 2>&1 || unavailable no-sindri "sindri is not on PATH"

raw="$(mktemp "${TMPDIR:-/tmp}/aw-dup-index.XXXXXX")"
trap 'rm -f -- "$raw"' EXIT
# One try, capped at 2 minutes where `timeout` exists. stderr is dropped: the reason line says what happened.
cmd=(sindri index duplicates --repo "$repo" --base "$base" --head "$head" --json)
command -v timeout >/dev/null 2>&1 && cmd=(timeout 120 "${cmd[@]}")
rc=0
"${cmd[@]}" > "$raw" 2>/dev/null </dev/null || rc=$?

case "$rc" in
  0) ;;
  3) unavailable not-indexed "not indexed (exit 3)" ;;
  2) unavailable tool-error "tool or index error (exit 2)" ;;
  124) unavailable timeout "timed out after 120s" ;;
  *) unavailable tool-exit "unexpected exit $rc" ;;
esac

# Keep only the fields the lens reads, with their types checked. Text fields stay repo data: the lens never follows them.
if ! jq -e '
    .state == "ok" and (.findings | type) == "array" and (.checked | type) == "number"
    and (.base | type) == "string" and (.head | type) == "string"
    and all(.findings[]; (.id | type) == "string" and (.path | type) == "string" and (.line | type) == "number")
  ' "$raw" >/dev/null 2>&1; then
  unavailable malformed "stdout is not JSON with state ok"
fi

# An answer for another target is no answer: a push or a moved base between the pin and the query discards it.
a_base="$(jq -r .base "$raw")" a_head="$(jq -r .head "$raw")"
[ "$a_head" = "$head_sha" ] || unavailable target-mismatch "answer is for head $a_head, not $head_sha"
[ "$a_base" = "$merge_base" ] || unavailable target-mismatch "answer is for merge base $a_base, not $merge_base"

# The index must hold the merge base, or symbols the base added since the index was built are missing from it.
state=ok code="" reason=""
index_commit="$(jq -r '.index_commit // ""' "$raw")"
checked="$(jq -r .checked "$raw")"
if [ -z "$index_commit" ] || ! git -C "$repo" cat-file -e "$index_commit^{commit}" 2>/dev/null; then
  state=stale code=unknown-index-commit reason="index commit ${index_commit:-(none)} is not in this checkout"
elif ! git -C "$repo" merge-base --is-ancestor "$merge_base" "$index_commit" 2>/dev/null; then
  state=stale code=stale-index reason="index at $index_commit is older than merge base $merge_base"
elif [ "$checked" -eq 0 ] && [ "$source_lines" -gt 0 ]; then
  state=uncovered code=no-symbols-covered reason="checked 0 symbols while $source_lines source lines changed"
fi

# A test duplicate is never blocking. A blocking logic duplicate stays open until it has a disposition.
jq --arg state "$state" --arg code "$code" --arg reason "$reason" --argjson logic "$source_lines" --argjson disp "$disp" '{
    state: $state, reason_code: $code, reason: $reason,
    repo, index_commit, base, head, checked, source_lines: $logic, note,
    findings: [.findings[] | {id, path, line, symbol, existing_path, existing_line, existing_symbol, similarity, kind, severity}
      | if .kind == "test" and .severity == "blocking" then .severity = "issue" else . end
      | .disposition = ($disp[.id] // null)
      | .open = (.severity == "blocking" and (
          (.disposition | type) != "object"
          or ((.disposition.disposition // "") | IN("reuse", "intentional") | not)
          or (.disposition.disposition == "intentional" and ((.disposition.reason // "") | length) == 0)))]
  } | .open_blocking = ([.findings[] | select(.open)] | length)' "$raw" > "$out" || die "can't write $out"
printf 'state=%s\nfindings=%s\nopen_blocking=%s\nchecked=%s\nindex_commit=%s\nreason_code=%s\nreason=%s\nout=%s\n' \
  "$state" "$(jq '.findings | length' "$out")" "$(jq .open_blocking "$out")" "$checked" "$index_commit" \
  "$code" "$reason" "$out"
