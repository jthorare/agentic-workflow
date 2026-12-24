#!/usr/bin/env bash
# owner-checks.sh: the existing-owner checks of /review (issue 5222, plan position 05), as code rather than prose.
#
# owner-checks.sh run --repo DIR --base REF --head REF --gate FILE --dir DIR --number N
#   Before the lenses. FILE is size-gate.sh's key=value output. A diff with test_only=true or source_lines=0 runs
#   nothing (ran=no) and removes any answer an earlier run left. Any other diff, tiny ones included, runs dup-index.sh and deps-check.sh into
#   DIR/N-duplicates.json and DIR/N-deps.json. The dispositions dup-index.sh reads come from the review state file
#   DIR/N.json, the outcomes /addressReview recorded: a dup-* finding "rejected" with a rejected_reason is
#   "intentional" with that reason, a "fixed" one is "reuse". They are written to DIR/N-dispositions.json.
#   Prints ran, then dup-index.sh's lines prefixed dup_ and deps-check.sh's prefixed deps_.
#
# owner-checks.sh findings --dir DIR --number N
#   After the lenses, before Step 7 merges them. Writes DIR/N-lens-owner-checks.json in the lens format, so Step 7
#   merges its findings like any lens's:
#     duplicate-scan-<reason_code>  blocking  the duplicate scan is not "ok" and no lens file records a "search"
#     <the index finding's id>      blocking  each duplicate with "open": true (from_index, so Step 7 keeps its id)
#     deps-check-failed             blocking  deps-check.sh says "fail"; the body holds the checker's output tail
#     deps-check-<reason_code>      issue     deps-check.sh says "error": nobody ran the repository's rules
#   A lens records its search as a non-empty "search" field of its own N-lens-<lens>.json. With no N-duplicates.json
#   (a test-only diff) there are no duplicate findings. Prints findings=<count> and out=<file>.
#
# Exit 0, 2 usage or a file that can't be written.
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
die() { echo "owner-checks: $*" >&2; exit 2; }
command -v jq >/dev/null 2>&1 || die "jq is not on PATH"

cmd="${1:-}"
[ $# -eq 0 ] || shift
repo="" base="" head="" gate="" dir="" number=""
while [ $# -gt 0 ]; do
  case "$1" in
    --repo) repo="${2:-}"; shift 2 ;;
    --base) base="${2:-}"; shift 2 ;;
    --head) head="${2:-}"; shift 2 ;;
    --gate) gate="${2:-}"; shift 2 ;;
    --dir) dir="${2:-}"; shift 2 ;;
    --number) number="${2:-}"; shift 2 ;;
    *) die "unknown argument: $1" ;;
  esac
done
[ -n "$dir" ] && [ -n "$number" ] || die "need --dir DIR --number N"
case "$number" in *[!0-9]*) die "--number takes a PR number" ;; esac
mkdir -p "$dir" || die "can't create $dir"

case "$cmd" in
  run)
    [ -n "$repo" ] && [ -n "$base" ] && [ -n "$head" ] && [ -f "$gate" ] || die "run needs --repo --base --head --gate FILE"
    test_only="$(sed -n 's/^test_only=//p' "$gate" | head -n 1)"
    source_lines="$(sed -n 's/^source_lines=//p' "$gate" | head -n 1)"
    case "$source_lines" in '' | *[!0-9]*) die "$gate has no source_lines line (is it size-gate.sh's output?)" ;; esac
    # A rerun starts clean: an answer from an earlier head never stands in for this one.
    rm -f -- "$dir/$number-duplicates.json" "$dir/$number-deps.json" "$dir/$number-dispositions.json"
    if [ "$test_only" = true ] || [ "$source_lines" -eq 0 ]; then
      printf 'ran=no\nreason=no non-test source lines changed\n'
      exit 0
    fi
    disp="$dir/$number-dispositions.json"
    jq '[.reviewers[]?.issues[]? | select((.id // "") | startswith("dup-"))
          | if .outcome == "rejected" and ((.rejected_reason // "") | length) > 0
              then {key: .id, value: {disposition: "intentional", reason: .rejected_reason}}
            elif .outcome == "fixed" then {key: .id, value: {disposition: "reuse"}}
            else empty end] | from_entries' "$dir/$number.json" > "$disp" 2>/dev/null || echo '{}' > "$disp"
    echo "ran=yes"
    bash "$HERE/dup-index.sh" --repo "$repo" --base "$base" --head "$head" --source-lines "$source_lines" \
      --dispositions "$disp" --out "$dir/$number-duplicates.json" | sed 's/^/dup_/'
    bash "$HERE/deps-check.sh" --repo "$repo" --base "$base" --out "$dir/$number-deps.json" | sed 's/^/deps_/'
    ;;

  findings)
    out="$dir/$number-lens-owner-checks.json"
    dup="$dir/$number-duplicates.json" deps="$dir/$number-deps.json"
    searched=false
    for f in "$dir/$number"-lens-*.json; do
      [ -f "$f" ] && [ "$f" != "$out" ] || continue
      jq -e '(.search // "") | type == "string" and (gsub("^\\s+|\\s+$"; "") | length) > 0' "$f" >/dev/null 2>&1 && searched=true
    done
    d='{}' p='{}'
    [ -f "$dup" ] && d="$(jq -c . "$dup" 2>/dev/null || echo '{"state":"unavailable","reason_code":"malformed"}')"
    [ -f "$deps" ] && p="$(jq -c . "$deps" 2>/dev/null || echo '{"state":"error","reason_code":"malformed"}')"
    jq -n --argjson d "$d" --argjson p "$p" --argjson searched "$searched" '
      def finding(id; sev; summary; body): {id: id, severity: sev, path: null, line: null, summary: summary,
        body: "**[\(sev)] \(summary)**\n\n\(body)", type: "general"};
      {agent: "owner-checks", focus: "existing owner checks (dup-index.sh, deps-check.sh)",
       summary: "Duplicate scan: \($d.state // "not run"). Dependency check: \($p.state // "not run").",
       issues: [
         (if ($d | has("state")) and $d.state != "ok" and ($searched | not) then
            finding("duplicate-scan-\($d.reason_code)"; "blocking";
              "the duplicate scan is \($d.state) and no reviewer named a search of its own";
              "dup-index.sh: \($d.reason). Run the sibling search by hand and name it, or rebuild the index.")
          else empty end),
         ($d.findings // [] | .[] | select(.open == true)
            | {id, severity: "blocking", path, line, from_index: true,
               summary: "\(.symbol // .path) repeats \(.existing_symbol // .existing_path) with no disposition",
               body: "**[blocking] \(.symbol // .path) repeats \(.existing_symbol // .existing_path) at \(.existing_path):\(.existing_line)**\n\nCall the existing one, or keep the copy and reply with the reason (/addressReview records it as intentional).",
               type: "inline"}),
         (if $p.state == "fail" then
            finding("deps-check-failed"; "blocking"; "the repository dependency check fails at this head";
              "`\($p.command | join(" "))` exited 1:\n\n```\n\($p.output_tail)\n```")
          elif $p.state == "error" then
            finding("deps-check-\($p.reason_code)"; "issue"; "the repository dependency check did not run";
              "deps-check.sh: \($p.reason). The reviewer lists each changed import and its owner by hand.")
          else empty end)
       ]}' > "$out" || die "can't write $out"
    printf 'findings=%s\nout=%s\n' "$(jq '.issues | length' "$out")" "$out"
    ;;

  *) die "usage: owner-checks.sh run|findings ..." ;;
esac
