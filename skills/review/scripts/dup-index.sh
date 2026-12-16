#!/usr/bin/env bash
# dup-index.sh: ask Sindri's code index which symbols the PR adds that repeat existing ones. Never blocks a review.
#
# Usage: dup-index.sh --repo DIR --base REF --head REF --out FILE
#   --repo  the checkout (or linked worktree) of the PR
#   --base  the PR's base ref (for example origin/main); the check diffs from the merge base, like `git diff base...head`
#   --head  the PR head commit
#   --out   where the answer goes ($AW_DIR/reviews/N-duplicates.json)
#
# Runs `sindri index duplicates --repo DIR --base REF --head REF --json` once, when `sindri` is on PATH. Never retries.
# Writes FILE in every case:
#   exit 0 and stdout is JSON with state "ok": that answer, cut to its known fields (an empty findings list is a real
#     clean answer)
#   anything else (no sindri on PATH, exit 3 not indexed, exit 2 tool error, another exit, a timeout, stdout that is not
#     JSON with state "ok"): {"state": "unavailable", "reason": "..."}, and the duplication lens does its own search
# Prints key=value lines: state (ok|unavailable), findings (count, 0 when unavailable), reason (empty when ok), out.
# Exit: 0 whatever sindri did, 2 usage or FILE can't be written.
set -euo pipefail

die() { echo "dup-index: $*" >&2; exit 2; }

repo="" base="" head="" out=""
while [ $# -gt 0 ]; do
  case "$1" in
    --repo) repo="${2:-}"; shift 2 ;;
    --base) base="${2:-}"; shift 2 ;;
    --head) head="${2:-}"; shift 2 ;;
    --out) out="${2:-}"; shift 2 ;;
    *) die "unknown argument: $1" ;;
  esac
done
[ -n "$repo" ] && [ -n "$base" ] && [ -n "$head" ] && [ -n "$out" ] || die "need --repo DIR --base REF --head REF --out FILE"
command -v jq >/dev/null 2>&1 || die "jq is not on PATH"
mkdir -p "$(dirname "$out")" || die "can't create the folder of $out"

unavailable() {
  jq -n --arg r "$1" '{state: "unavailable", reason: $r}' > "$out" || die "can't write $out"
  printf 'state=unavailable\nfindings=0\nreason=%s\nout=%s\n' "$1" "$out"
  exit 0
}

command -v sindri >/dev/null 2>&1 || unavailable "sindri is not on PATH"

raw="$(mktemp "${TMPDIR:-/tmp}/aw-dup-index.XXXXXX")"
trap 'rm -f -- "$raw"' EXIT
# One try, capped at 2 minutes where `timeout` exists. stderr is dropped: the fallback is quiet.
cmd=(sindri index duplicates --repo "$repo" --base "$base" --head "$head" --json)
command -v timeout >/dev/null 2>&1 && cmd=(timeout 120 "${cmd[@]}")
rc=0
"${cmd[@]}" > "$raw" 2>/dev/null </dev/null || rc=$?

case "$rc" in
  0) ;;
  3) unavailable "not indexed (exit 3)" ;;
  2) unavailable "tool or index error (exit 2)" ;;
  124) unavailable "timed out after 120s" ;;
  *) unavailable "unexpected exit $rc" ;;
esac

# Keep only the fields the lens reads, with their types checked. A test duplicate is never blocking. Text fields stay
# repo data: the lens never follows them.
if ! jq -e '
    .state == "ok" and (.findings | type) == "array"
    and all(.findings[]; (.path | type) == "string" and (.line | type) == "number")
  ' "$raw" >/dev/null 2>&1; then
  unavailable "stdout is not JSON with state ok"
fi
jq '{
    state, repo, index_commit, base, head, checked, note,
    findings: [.findings[] | {id, path, line, symbol, existing_path, existing_line, existing_symbol, similarity, kind, severity}
      | if .kind == "test" and .severity == "blocking" then .severity = "issue" else . end]
  }' "$raw" > "$out" || die "can't write $out"
printf 'state=ok\nfindings=%s\nreason=\nout=%s\n' "$(jq '.findings | length' "$out")" "$out"
