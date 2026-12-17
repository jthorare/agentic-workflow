#!/usr/bin/env bash
# The verification pack that goes with a PR (issue 5000). Read-only: both commands write nothing.
#
#   evidence-select.sh pick --root <dir> [--pr <number>] [--branch <head branch>] [--head <head sha>] [--cwd <dir>]
#                           [--record evidence.md]
#       Print the newest run folder under <dir> whose record belongs to this PR, or nothing. <dir> is
#       "$AW_DIR/verification" or "$AW_DIR/design/verify"; the record is the folder's pack.json, or its
#       comparison-report.json when it has no pack.json. A record belongs to the PR by three top-level fields, the
#       match rule /postReview used for evidence.md since issue 4990:
#         "pr": <number | "#number" | PR link>   decides alone when present (not null): it must name this PR
#         "branch": "<name>"                     equals --branch
#         "head": "<sha>"                        7 or more hex characters that start --head
#       A numeric "pr" counts as its integer: 12.0 is 12. A record with no "pr" (or a null one) whose "branch" is a
#       default branch matches by "head" only (issue 5025): a run on `main` with no PR would otherwise prove a fork PR
#       whose head branch is also `main`. Default branches are `main`, `master` and the branch origin/HEAD names in
#       --cwd (without --cwd: in the current folder).
#       When the record picked has a "head" and --head (given or filled by --cwd) is another commit, pick still prints
#       the folder and writes one line to stderr: "evidence-select: stale: <folder> was recorded at <head>, the caller
#       asks at <head>". A match by "pr" or "branch" does not look at "head", so the record can be older than the PR.
#       A record with none of these fields, one that is not a JSON object, and a folder with no record belong to no
#       PR. Give what you know of the PR: at least one of --pr, --branch, --head; an empty value counts as not known
#       and matches nothing. --cwd <dir> is for a caller that stands in the PR's checkout: it fills each of the three
#       that is not given with what `stamp` prints there, so the caller asks with the fields a run of that checkout
#       recorded. With --cwd and nothing known (no repository), pick prints nothing.
#       --record evidence.md is for "$AW_DIR/proof" (/postReview, issue 5001): the record is the folder's evidence.md,
#       its fields are the lines of its front matter (a first line "---" up to the next "---"), and the newest file
#       wins, not the newest folder. A field name matches in any case and may be indented; quotes and backticks
#       around a value are dropped; `head:` ends at the first space, comma, semicolon or "(". An empty `pr:` is null.
#       The first line of a repeated field wins. A file with no front matter, or front matter that never closes,
#       belongs to no PR.
#
#   evidence-select.sh check --dir <run dir> --head <head sha> [--base <base sha>] [--require-suite <name>]...
#                            [--require-kind <kind>]...
#       Say whether the pack.json in <run dir> (what pick printed) proves this exact head (issue 5222). pick matches by
#       PR or branch and only warns on another head; check holds. Prints key=value lines: state (ok | hold), reasons
#       (the codes below, sorted, comma-joined; empty when ok), dir. A pack holds on:
#         no-record          no pack.json, or one that is not a JSON object
#         no-head, short-head, stale-head   its "head" is missing, a prefix of --head, or another commit (full sha,
#                            any case)
#         no-base, stale-base               with --base: its "base" is missing or another commit
#         verdict-fail       "verdict" is FAIL
#         no-preconditions   no "preconditions" object. Inside it:
#         no-services, dead-service         "services" is empty, or one has a "status" other than "up"
#         unknown-role, wrong-role          "actor.role" is missing, or differs from "actor.expected_role"
#         unknown-seed       "actor.seed" is missing or empty
#         no-fixtures        "fixtures" is empty
#         fixture-unknown    a fixture has no "expected": ">0" or a whole number (0 is a deliberate empty state)
#         fixture-empty      "expected" is ">0" and "observed" is not above 0
#         fixture-mismatch   "expected" is a number and "observed" differs
#         inaccessible       "access.identity" is missing, or "access.status" is not "ok"
#         missing-attachment an "artifacts" entry is not a non-empty file inside <run dir>
#         suite-missing, suite-failed, suite-no-head, suite-stale   a --require-suite name has no "regression" row,
#                            a row whose "status" is not PASS, a row with no "head", or a row whose "head" is not --head
#         no-artifacts       no evidence file at all: "artifacts" and every cross_checks[].raw_output_file are empty
#         kind-missing-<k>, kind-failed-<k>, kind-stale-<k>, kind-helper-only-<k>   a --require-kind <k> has no
#                            "regression" row whose "kinds" holds it; only rows that didn't PASS, or any row at this head
#                            that didn't PASS; only rows from another head; or only rows whose "entry" isn't "route" (a
#                            test through a helper, not the shipped path)
#         query-count-grows  with --require-kind query-count: its row's "counts" at "1" and "100" aren't both numbers,
#                            or differ
#       The kinds are the application's regression tests (issue 5222, card 06): persisted-save (two clients, both save
#       orders, read back through the API), partial-write (the second of three writes fails), flag-off,
#       compat-new-client-old-server, compat-old-client-new-server, cancel (mid-flight), query-count (1 and 100 rows),
#       guard-removed (a mutation run removes the guard and the public-entry test fails).
#       Exit 0 ok, 1 hold (or jq is missing), 2 usage.
#
#   evidence-select.sh stamp [--cwd <dir>]
#       Print the fields for a record written from this checkout, one JSON object on one line:
#       {"pr":12,"branch":"feat/x","head":"<full sha>","base":"<full sha>"}. "base" is the merge base with the PR's
#       base branch (gh's baseRefName), the base /review checks a pack against; with no open PR, with origin/HEAD,
#       then main or master; null outside a repository. "pr" is the open PR of the current branch as `gh` reports it,
#       else null; "branch" is null on a detached HEAD; "head" is null outside a repository.
#
# Exit 0 ok (pick: also when nothing matched), 1 jq is missing (pick and check; stamp needs none) or check holds, 2 usage.
set -uo pipefail

usage() {
  echo "usage: evidence-select.sh pick --root <dir> [--pr <number>] [--branch <name>] [--head <sha>] [--cwd <dir>]" >&2
  echo "                                [--record evidence.md]" >&2
  echo "       evidence-select.sh check --dir <run dir> --head <sha> [--base <sha>] [--require-suite <name>]..." >&2
  echo "                                 [--require-kind <kind>]..." >&2
  echo "       evidence-select.sh stamp [--cwd <dir>]" >&2
  exit 2
}
need_jq() { command -v jq > /dev/null 2>&1 || { echo "evidence-select: jq not found" >&2; exit 1; }; }

# checkout DIR: set co_pr, co_branch and co_head for the checkout at DIR; each is empty when not known.
checkout() {
  co_pr=""
  co_head="$(git -C "$1" rev-parse --verify -q HEAD 2> /dev/null)" || co_head=""
  co_branch="$(git -C "$1" symbolic-ref -q --short HEAD 2> /dev/null)" || co_branch=""
  [ -n "$co_head" ] || co_branch=""
  if [ -n "$co_branch" ] && command -v gh > /dev/null 2>&1; then
    co_pr="$(cd "$1" && gh pr view --json number,state --jq 'select(.state == "OPEN") | .number' 2> /dev/null)" || co_pr=""
    case "$co_pr" in '' | *[!0-9]*) co_pr="" ;; esac
  fi
}

# front_matter FILE: print the pr, branch and head fields of FILE's front matter as one JSON object; fail when FILE has
# no front matter or it never closes. A field that is not there stays out of the object.
front_matter() {
  awk '
    function value(line) {
      sub(/^[ \t]*[A-Za-z]+:[ \t]*/, "", line); sub(/[ \t\r]+$/, "", line)
      gsub(/^["\047`]|["\047`]$/, "", line)
      return line
    }
    NR == 1 { if ($0 !~ /^---[ \t\r]*$/) exit; next }
    /^---[ \t\r]*$/ { closed = 1; exit }
    { key = tolower($0); sub(/^[ \t]+/, "", key) }
    key ~ /^pr:/ && !("pr" in f) { f["pr"] = value($0) }
    key ~ /^branch:/ && !("branch" in f) { f["branch"] = value($0) }
    key ~ /^head:/ && !("head" in f) { v = value($0); sub(/[ \t,;(].*$/, "", v); gsub(/["\047`]/, "", v); f["head"] = v }
    END {
      if (!closed) exit 1
      for (k in f) printf "%s\t%s\n", k, f[k]
    }' "$1" | jq -R -s '
      split("\n") | map(select(. != "") | capture("^(?<k>[^\t]*)\t(?<v>.*)$"))
      | map({(.k): (if .k == "pr" and .v == "" then null else .v end)}) | add // {}'
}

# default_branches DIR: print the names that count as a default branch, one a line: main, master and the branch
# origin/HEAD names in the repository at DIR, when it names one.
default_branches() {
  printf 'main\nmaster\n'
  git -C "$1" symbolic-ref -q --short refs/remotes/origin/HEAD 2> /dev/null | sed 's|^origin/||'
  return 0
}

# record_head: read one record on stdin; print its head in lower case when it is 7 or more hex characters.
record_head() {
  jq -r 'if type == "object" and (.head | type) == "string" then .head | gsub("^\\s+|\\s+$"; "") | ascii_downcase
         else "" end | select(test("^[0-9a-f]{7,}$"))' 2> /dev/null
}

# belongs PR BRANCH HEAD DEFAULTS: read one record (a JSON document) on stdin; succeed when it belongs to the PR.
# DEFAULTS is the output of default_branches.
belongs() {
  jq -e --arg num "$1" --arg branch "$2" --arg head "$3" --arg defaults "$4" '
    # jq 1.7 prints the number 12.0 as "12.0": drop a zero fraction, so it is PR 12.
    def text: if type == "string" then . elif type == "number" then tostring | sub("\\.0+$"; "") else "" end;
    def trimmed: text | gsub("^\\s+|\\s+$"; "");
    if type != "object" then false
    elif has("pr") and .pr != null then
      (.pr | trimmed | sub("/+$"; "")
        | if test("/pull/[0-9]+$") then sub("^.*/pull/"; "") else sub("^#"; "") end) as $n
      | $num != "" and $n == $num
    else
      (.branch | trimmed) as $b
      | (.head | trimmed | ascii_downcase) as $h
      | (($h | test("^[0-9a-f]{7,}$")) and ($head | ascii_downcase | startswith($h)))
        or ($branch != "" and $b == $branch and (($defaults | split("\n") | index($b)) == null))
    end' > /dev/null 2>&1
}

cmd="${1:-}"
[ $# -eq 0 ] || shift
case "$cmd" in
  pick)
    root="" pr="" branch="" head="" cwd="" record="" has_pr=0 has_branch=0 has_head=0
    while [ $# -gt 0 ]; do
      case "$1" in
        --root) root="${2:-}" ;;
        --pr) pr="${2:-}"; has_pr=1 ;;
        --branch) branch="${2:-}"; has_branch=1 ;;
        --head) head="${2:-}"; has_head=1 ;;
        --cwd) cwd="${2:-}"; [ -d "$cwd" ] || usage ;;
        --record) record="${2:-}"; [ "$record" = evidence.md ] || usage ;;
        *) usage ;;
      esac
      shift
      [ $# -eq 0 ] || shift
    done
    [ -n "$root" ] || usage
    pr="${pr#\#}"
    case "$pr" in *[!0-9]*) usage ;; esac
    if [ -n "$cwd" ]; then
      checkout "$cwd"
      [ "$has_pr" -eq 1 ] || pr="$co_pr"
      [ "$has_branch" -eq 1 ] || branch="$co_branch"
      [ "$has_head" -eq 1 ] || head="$co_head"
      [ -n "$pr$branch$head" ] || exit 0
    fi
    [ -n "$pr$branch$head" ] || usage
    need_jq
    [ -d "$root" ] || exit 0
    defaults="$(default_branches "${cwd:-.}")"
    # Newest first. `ls` fails when the root holds no folder: that is "nothing to attach".
    if [ -n "$record" ]; then
      found="$(ls -1t "$root"/*/"$record" 2> /dev/null || true)"
    else
      found="$(ls -1dt "$root"/*/ 2> /dev/null || true)"
    fi
    while IFS= read -r d; do
      [ -n "$d" ] || continue
      if [ -n "$record" ]; then
        [ -f "$d" ] || continue
        f="$d"; d="${d%/*}"
        # Read through a variable, so pick writes no file. A file with no front matter gives no fields, which belongs to no PR.
        rec="$(front_matter "$f")"
      else
        d="${d%/}"
        f="$d/pack.json"
        [ -f "$f" ] || f="$d/comparison-report.json"
        [ -f "$f" ] || continue
        rec="$(cat "$f")"
      fi
      belongs "$pr" "$branch" "$head" "$defaults" <<< "$rec" || continue
      rec_head="$(record_head <<< "$rec")"
      lc_head="$(printf '%s' "$head" | tr 'A-F' 'a-f')"
      # Stale only when neither head starts the other: a short sha of the same commit is not stale.
      if [ -n "$rec_head" ] && [ -n "$head" ] && [ "${lc_head#"$rec_head"}" = "$lc_head" ] && [ "${rec_head#"$lc_head"}" = "$rec_head" ]; then
        echo "evidence-select: stale: $d was recorded at $rec_head, the caller asks at $lc_head" >&2
      fi
      printf '%s\n' "$d"
      exit 0
    done <<< "$found"
    ;;

  check)
    dir="" head="" base="" suites="" kinds=""
    while [ $# -gt 0 ]; do
      case "$1" in
        --dir) dir="${2:-}" ;;
        --head) head="${2:-}" ;;
        --base) base="${2:-}" ;;
        --require-suite) [ -n "${2:-}" ] || usage; suites="$suites${2}
" ;;
        --require-kind) [ -n "${2:-}" ] || usage; kinds="$kinds${2}
" ;;
        *) usage ;;
      esac
      shift
      [ $# -eq 0 ] || shift
    done
    [ -n "$dir" ] && [ -d "$dir" ] && [ -n "$head" ] || usage
    need_jq
    dir="${dir%/}"
    # Each artifact is checked here, not in jq: jq can't see the disk. A name with a slash at the start or a ".." part
    # leaves the folder and counts as missing.
    rec="$(cat "$dir/pack.json" 2> /dev/null)" || rec=""
    present=""
    while IFS= read -r a; do
      [ -n "$a" ] || continue
      case "/$a/" in */../* | //*) continue ;; esac
      [ -f "$dir/$a" ] && [ -s "$dir/$a" ] && present="$present$a
"
    done < <(printf '%s' "$rec" | jq -r 'if type == "object" then ((.artifacts // [])[], (.cross_checks // [])[]?.raw_output_file?)
      | select(type == "string") else empty end' 2> /dev/null)
    reasons="$(printf '%s' "$rec" | jq -r --arg head "$head" --arg base "$base" --arg suites "$suites" --arg kinds "$kinds" --arg present "$present" '
      def lc: if type == "string" then ascii_downcase else "" end;
      def lines: split("\n") | map(select(. != ""));
      ($head | lc) as $h | ($base | lc) as $b
      | [ (.head | lc) as $rh
          | if $rh == "" then "no-head"
            elif $rh == $h then empty
            elif ($h | startswith($rh)) then "short-head"
            else "stale-head" end,
          (if $b == "" then empty
           else (.base | lc) as $rb | if $rb == "" then "no-base" elif $rb == $b then empty else "stale-base" end end),
          (if .verdict == "FAIL" then "verdict-fail" else empty end),
          (.preconditions as $p
           | if ($p | type) != "object" then "no-preconditions"
             else
               (($p.services // []) as $s
                | if ($s | length) == 0 then "no-services"
                  elif any($s[]; .status != "up") then "dead-service" else empty end),
               (($p.actor // {}) as $a
                | (if ($a.role // "") == "" then "unknown-role"
                   elif ($a.expected_role // "") != "" and $a.expected_role != $a.role then "wrong-role" else empty end),
                  (if ($a.seed // "") == "" then "unknown-seed" else empty end)),
               (($p.fixtures // []) as $f
                | if ($f | length) == 0 then "no-fixtures"
                  else $f[]
                    | if .expected == ">0" then (if ((.observed | type) == "number" and .observed > 0) then empty else "fixture-empty" end)
                      elif (.expected | type) == "number" and .expected >= 0 and .expected == (.expected | floor) then
                        (if .observed == .expected then empty else "fixture-mismatch" end)
                      else "fixture-unknown" end
                  end),
               (($p.access // {}) as $x
                | if ($x.identity // "") == "" or $x.status != "ok" then "inaccessible" else empty end)
             end),
          # why: one object of the present names, looked up per file; "$ok | index(.)" searched the list for itself
          (($present | lines | map({(.): true}) | add // {}) as $ok
           | [(.artifacts // [])[], ((.cross_checks // [])[]? | .raw_output_file? | select(. != null))] as $files
           | if ($files | length) == 0 then "no-artifacts"
             else $files[] | if type == "string" and $ok[.] == true then empty else "missing-attachment" end end),
          (($suites | lines)[] as $n
           | [(.regression // [])[] | select(type == "object" and .suite == $n)] as $rows
           | if ($rows | length) == 0 then "suite-missing"
             elif any($rows[]; .status != "PASS") then "suite-failed"
             elif any($rows[]; (.head | lc) == "") then "suite-no-head"
             elif any($rows[]; (.head | lc) != $h) then "suite-stale" else empty end),
          (($kinds | lines)[] as $k
           | [(.regression // [])[] | select(type == "object" and ((.kinds // []) | index($k)) != null)] as $rows
           | [$rows[] | select(.status == "PASS")] as $passed
           | [$rows[] | select((.head | lc) == $h)] as $at_head
           | [$at_head[] | select(.status == "PASS")] as $current
           | if ($rows | length) == 0 then "kind-missing-\($k)"
             elif ($passed | length) == 0 or any($at_head[]; .status != "PASS") then "kind-failed-\($k)"
             elif ($current | length) == 0 then "kind-stale-\($k)"
             elif ([$current[] | select(.entry == "route")] | length) == 0 then "kind-helper-only-\($k)"
             elif $k == "query-count"
               and ([$current[] | select(.entry == "route") | .counts? // {} | select((.["1"] | type) == "number" and (.["100"] | type) == "number" and .["1"] == .["100"])] | length) == 0
               then "query-count-grows"
             else empty end)
        ]
      | if type == "array" then unique | join(",") else "no-record" end' 2> /dev/null)" || reasons="no-record"
    # A record that is not a JSON object fails the filters above: it proves nothing.
    printf '%s' "$rec" | jq -e 'type == "object"' > /dev/null 2>&1 || reasons="no-record"
    if [ -z "$reasons" ]; then
      printf 'state=ok\nreasons=\ndir=%s\n' "$dir"
      exit 0
    fi
    printf 'state=hold\nreasons=%s\ndir=%s\n' "$reasons" "$dir"
    exit 1
    ;;

  stamp)
    dir="."
    while [ $# -gt 0 ]; do
      case "$1" in
        --cwd) dir="${2:-}" ;;
        *) usage ;;
      esac
      shift
      [ $# -eq 0 ] || shift
    done
    [ -n "$dir" ] && [ -d "$dir" ] || usage
    checkout "$dir"
    # The base: the merge base with the PR's own base branch, the one /review computes (prepare-diff.sh), so a pack made
    # on a branch stacked on another branch checks against the same commit. No open PR: origin/HEAD, then main, master.
    co_base="" base_name=""
    if [ -n "$co_head" ]; then
      if [ -n "$co_pr" ]; then
        base_name="$(cd "$dir" && gh pr view --json baseRefName --jq .baseRefName 2> /dev/null)" || base_name=""
      fi
      for r in ${base_name:+"origin/$base_name" "$base_name"} origin/HEAD main master; do
        git -C "$dir" rev-parse --verify -q "$r^{commit}" > /dev/null 2>&1 || continue
        co_base="$(git -C "$dir" merge-base "$r" HEAD 2> /dev/null)" || co_base=""
        break
      done
    fi
    # No jq here, so a producer needs none: a ref name can hold a double quote but no backslash or control character.
    q() { if [ -n "$1" ]; then printf '"%s"' "$(printf '%s' "$1" | sed 's/"/\\"/g')"; else printf 'null'; fi; }
    printf '{"pr":%s,"branch":%s,"head":%s,"base":%s}\n' "${co_pr:-null}" "$(q "$co_branch")" "$(q "$co_head")" "$(q "$co_base")"
    ;;

  *) usage ;;
esac
