#!/usr/bin/env bash
# skills/autoplan/scripts/rounds.sh: the deterministic parts of /autoplan's review rounds (issue 4929).
# The skill text decides what to review; this script owns the files: the round folder, the plan snapshot and
# its diff, which lenses run or carry their pass, the finding ledger, the verdict checks and the round cap.
#
# Usage:
#   rounds.sh paths    <plan>                         where this plan's rounds and ledger live, and the last round
#   rounds.sh start    <plan> [--fresh] [--round N] [--committee|--no-committee] [--shared-file GLOB]...
#                                                     open round N: snapshot, plan.diff, touched surfaces, lens plan
#   rounds.sh lint     <plan> [--shared-file GLOB]... run mission stage-plan lint when plan/tasks.json exists
#   rounds.sh check    <review-file> [--lens NAME] [--no-header]
#                                                     a lens file's summary header and its trailing verdict line
#   rounds.sh finish   <plan> <N>                     check round N's consolidated review, update ledger.json, copy
#                                                     the review to the root as the latest one
#   rounds.sh mark     <plan> <id> <open|fixed|owner-decision|wontfix> [note]
#                                                     set one finding's status by hand (an owner answer)
#   rounds.sh converge <plan> --start N0 [--cap 3]    continue | committee | stop pass | stop cap | stop dropout, for --revise
#   rounds.sh committee run <plan> [--only claude|codex|agy]
#                                                     the 3 flagship reviews of a plan that passed, side by side
#   rounds.sh committee finish <plan>                 merge them into committee-review.md; fails closed on a missing one
#
# <plan> is a plan.md, a plan folder, another single plan file, or a /system-design packet folder (it holds packet.json).
#   plan folder or plan.md: root $AW_DIR/plans/<folder name>, rounds in <root>/rounds/r<N>/
#   other single file:      root $AW_DIR/plans/<file name without .md>, rounds in <root>/rounds/r<N>/
#   packet folder:          root <packet>/reviews, rounds in <packet>/reviews/r<N>/
# The committee (committee.sh) is on by default for a packet and off for the others; a later round keeps the last one's choice.
# ledger.json and the latest consolidated-review.md sit in the root. AW_DIR must be set for a plan (not for a packet).
#
# Exit: 0 ok, 1 a check failed (named on stderr as "rounds: ..."), 2 usage or a missing input.
# Needs bash 3.2+, jq, diff, awk.
set -uo pipefail

LENSES="productReview archReview planDesignReview planDevexReview cso"
PLAN_FILES="plan.md product.md engineering.md design-brief.md TASKS.md requirements.md design.md"
PACKET_FILES="doc.md tdd.html product-design.html status.md"
MISSION_PLAN_FILES="tasks.json mission.json decisions.json"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
MISSION_LINT="$SCRIPT_DIR/../../system-design/scripts/lint_mission.py"
GROWTH_WARN_PCT="${AUTOPLAN_GROWTH_WARN_PCT:-20}"

# shellcheck source=committee.sh
. "$SCRIPT_DIR/committee.sh" || exit 2

die() { echo "rounds: $*" >&2; exit 2; }
fail() { echo "rounds: $*" >&2; exit 1; }
usage() { sed -n '6,28p' "$0" | sed 's/^# \{0,1\}//' >&2; exit 2; }

lens_file() {
  case "$1" in
    productReview) echo product-review.md ;; archReview) echo arch-review.md ;;
    planDesignReview) echo design-review.md ;; planDevexReview) echo devex-review.md ;;
    cso) echo security-review.md ;; *) return 1 ;;
  esac
}
lens_surface() {
  case "$1" in
    productReview) echo product ;; archReview) echo arch ;; planDesignReview) echo design ;;
    planDevexReview) echo devex ;; cso) echo security ;; *) return 1 ;;
  esac
}

abspath() { (cd "$(dirname "$1")" 2>/dev/null && printf '%s/%s\n' "$(pwd -P)" "$(basename "$1")"); }

# resolve <plan>: sets KIND (plan|file|packet), SRC (absolute folder or file), ROOT, ROUNDS_DIR, LEDGER.
resolve() {
  local p="$1" d
  [ -e "$p" ] || die "no such plan: $p"
  if [ -d "$p" ]; then d="$(cd "$p" && pwd -P)"; else d="$(cd "$(dirname "$p")" && pwd -P)"; fi
  if [ -f "$d/packet.json" ]; then
    KIND=packet; SRC="$d"; ROOT="$d/reviews"; ROUNDS_DIR="$ROOT"
  else
    [ -n "${AW_DIR:-}" ] || die "AW_DIR is empty: source skills/_shared/repo-slug.sh first"
    if [ -d "$p" ] || [ "$(basename "$p")" = plan.md ]; then
      KIND=plan; SRC="$d"; ROOT="$AW_DIR/plans/$(basename "$d")"
    else
      KIND="file"; SRC="$(abspath "$p")"; ROOT="$AW_DIR/plans/$(basename "$p" .md)"
    fi
    ROUNDS_DIR="$ROOT/rounds"
  fi
  LEDGER="$ROOT/ledger.json"
}

last_round() {
  local n max=0 r
  for r in "$ROUNDS_DIR"/r[0-9]*; do
    [ -d "$r" ] || continue
    n="${r##*/r}"
    case "$n" in *[!0-9]*) continue ;; esac
    [ "$n" -gt "$max" ] && max="$n"
  done
  echo "$max"
}

# snapshot <dest>: copy the plan's text files into <dest>, keeping their relative paths.
snapshot() {
  local dest="$1" f
  rm -rf "$dest"; mkdir -p "$dest"
  case "$KIND" in
    file) cp "$SRC" "$dest/" ;;
    plan)
      for f in $PLAN_FILES; do [ -f "$SRC/$f" ] && cp "$SRC/$f" "$dest/"; done
      for f in $MISSION_PLAN_FILES; do [ -f "$SRC/plan/$f" ] && { mkdir -p "$dest/plan"; cp "$SRC/plan/$f" "$dest/plan/"; }; done ;;
    packet)
      for f in $PACKET_FILES; do [ -f "$SRC/$f" ] && cp "$SRC/$f" "$dest/"; done
      if [ -d "$SRC/prs" ]; then
        for f in "$SRC"/prs/pr-*.md; do [ -f "$f" ] || continue; mkdir -p "$dest/prs"; cp "$f" "$dest/prs/"; done
      fi
      for f in $MISSION_PLAN_FILES; do [ -f "$SRC/plan/$f" ] && { mkdir -p "$dest/plan"; cp "$SRC/plan/$f" "$dest/plan/"; }; done ;;
  esac
  [ -n "$(ls -A "$dest")" ] || die "no plan files found in $SRC"
}

lint_mission_if_present() {
  [ "$KIND" = file ] && return 0
  [ -f "$SRC/plan/tasks.json" ] || return 0
  [ -f "$MISSION_LINT" ] || die "mission lint script missing: $MISSION_LINT"
  command -v python3 >/dev/null 2>&1 || die "python3 is required to lint plan/tasks.json"
  local out
  if ! out="$(python3 -I "$MISSION_LINT" "$SRC" "$@" 2>&1)"; then
    printf '%s\n' "$out" >&2
    fail "mission stage plan failed lint ($SRC/plan/tasks.json); fix cycles, overlaps, or missing objective Proof of Completion criteria before starting the round"
  fi
}

bytes_of() { find "$1" -type f -exec cat {} + 2>/dev/null | wc -c | tr -d ' '; }

# surfaces <plan.diff>: one touched surface per line. A file's own kind counts, then keywords on every changed line.
# A false touch costs one extra lens run; a missed one skips a lens, so the lists lean wide.
surfaces_of() {
  awk '
    function add(s) { hit[s] = 1 }
    # The file name comes from the "+++ " line (a text diff prints it; busybox prints no "diff -ruN" line). A file
    # header is a "--- " line then a "+++ " line outside a hunk; the @@ counts say when a hunk ends. A changed
    # binary file has no such lines: GNU diff prints "Binary files X and Y differ", busybox "Files X and Y differ".
    # A "\ No newline at end of file" marker inside a hunk matches no case below: it is no line of either side.
    inhunk > 0 {
      c = substr($0, 1, 1)
      if (c == " " || c == "") { ol--; nl-- } else if (c == "-") ol--; else if (c == "+") nl--
      if (ol <= 0 && nl <= 0) inhunk = 0
      if (c == "+" || c == "-") kw(substr($0, 2))
      next
    }
    inhunk == 0 && /^(Binary files|Files) .* differ$/ {
      t = $0; sub(/^(Binary files|Files) /, "", t); sub(/ differ$/, "", t)
      k = index(t, " and ")
      if (k > 0) byfile(name(substr(t, k + 5)))
      next
    }
    inhunk == 0 && /^--- / { old = name(substr($0, 5)); next }
    inhunk == 0 && /^\+\+\+ / { nw = name(substr($0, 5)); file = (nw == "/dev/null") ? old : nw; byfile(file); next }
    inhunk == 0 && /^@@ / {
      ol = 1; nl = 1
      if (match($0, / -[0-9]+(,[0-9]+)?/)) { t = substr($0, RSTART + 2, RLENGTH - 2); ol = (index(t, ",") ? substr(t, index(t, ",") + 1) : 1) + 0 }
      if (match($0, / \+[0-9]+(,[0-9]+)?/)) { t = substr($0, RSTART + 2, RLENGTH - 2); nl = (index(t, ",") ? substr(t, index(t, ",") + 1) : 1) + 0 }
      inhunk = (ol > 0 || nl > 0) ? 1 : 0
      next
    }
    function kw(line) {
      l = tolower(line)
      if (l ~ /scope|persona|user story|mvp|goal|metric|requirement|non-goal|pricing|customer|audience|cut |out of scope/) add("product")
      if (l ~ /schema|table|column|migration|queue|lock|retry|index|service|database|cache|concurren|transaction|state machine|component|data flow|failover|timeout/) add("arch")
      if (l ~ /screen|page|ui |ux|button|empty state|loading|error state|copy|modal|layout|a11y|accessib|mockup|keyboard|focus|toast|dialog/) add("design")
      if (l ~ /cli|command|flag|--[a-z]|api|endpoint|sdk|config|setup|install|exit code|error message|docs|readme|onboard|migration guide/) add("devex")
      if (l ~ /auth|token|secret|permission|credential|encrypt|pii|injection|csrf|xss|session|role|tenant|sandbox|password|privacy|personal data|rate limit/) add("security")
    }
    # name: a header path with any tab-and-timestamp suffix, the quotes GNU diff puts around a path with a space, and
    # the snapshot folder prefix cut off.
    function name(p,   n, a) { sub(/\t.*$/, "", p); if (p ~ /^".*"$/) p = substr(p, 2, length(p) - 2); n = split(p, a, "/plan-snapshot/"); return (n > 1) ? a[n] : p }
    function byfile(f) {
      if (f ~ /^(product|requirements)\.md$/) add("product")
      else if (f ~ /^(engineering|design|TASKS)\.md$/ || f == "tdd.html" || f ~ /^prs\// || f ~ /^plan\//) add("arch")
      else if (f == "design-brief.md" || f == "product-design.html") add("design")
    }
    END { split("product arch design devex security", o, " "); for (i = 1; i <= 5; i++) if (o[i] in hit) print o[i] }
  ' "$1"
}

cmd_lint() {
  local plan=""
  local -a shared_args=()
  while [ $# -gt 0 ]; do
    case "$1" in
      --shared-file) [ $# -ge 2 ] || usage; shared_args+=(--shared-file "$2"); shift ;;
      -*) usage ;;
      *) [ -z "$plan" ] || usage; plan="$1" ;;
    esac
    shift
  done
  [ -n "$plan" ] || usage
  resolve "$plan"
  if [ "$KIND" = file ] || [ ! -f "$SRC/plan/tasks.json" ]; then
    echo "mission-lint: skipped (no plan/tasks.json)"
    return 0
  fi
  lint_mission_if_present ${shared_args[@]+"${shared_args[@]}"}
  echo "mission-lint: ok"
}

cmd_paths() {
  [ $# -eq 1 ] || usage
  resolve "$1"
  echo "kind=$KIND"; echo "source=$SRC"; echo "root=$ROOT"; echo "rounds_dir=$ROUNDS_DIR"; echo "ledger=$LEDGER"
  echo "last_round=$(last_round)"
}

cmd_start() {
  local plan="" fresh=0 want="" committee=""
  local -a shared_args=()
  while [ $# -gt 0 ]; do
    case "$1" in
      --fresh) fresh=1 ;;
      --committee) committee=on ;;
      --no-committee) committee=off ;;
      --round) [ $# -ge 2 ] || usage; want="$2"; shift ;;
      --shared-file) [ $# -ge 2 ] || usage; shared_args+=(--shared-file "$2"); shift ;;
      -*) usage ;;
      *) [ -z "$plan" ] || usage; plan="$1" ;;
    esac
    shift
  done
  [ -n "$plan" ] || usage
  case "$want" in ''|*[!0-9]*|0) [ -z "$want" ] || die "--round takes a number from 1" ;; esac
  resolve "$plan"
  lint_mission_if_present ${shared_args[@]+"${shared_args[@]}"}
  local last n prev rd
  last="$(last_round)"
  n="${want:-$((last + 1))}"
  rd="$ROUNDS_DIR/r$n"
  [ -f "$rd/consolidated-review.md" ] && fail "round $n is finished ($rd/consolidated-review.md); start round $((last + 1))"
  prev=$((n - 1))
  if [ "$fresh" = 1 ] || [ ! -d "$ROUNDS_DIR/r$prev/plan-snapshot" ]; then prev=0; fi
  mkdir -p "$rd" || die "cannot make $rd"
  snapshot "$rd/plan-snapshot"
  # why: a later round without the flag must not drop a committee an earlier one asked for
  [ -n "$committee" ] || committee="$(cat "$rd/source.txt" "$ROUNDS_DIR/r$((n - 1))/source.txt" 2>/dev/null | sed -n 's/^committee=//p' | head -1)"
  if [ -z "$committee" ]; then if [ "$KIND" = packet ]; then committee=on; else committee=off; fi; fi
  printf 'kind=%s\nsource=%s\ncommittee=%s\n' "$KIND" "$SRC" "$committee" >"$rd/source.txt"
  clear_committee

  local surfaces growth="" pb cb
  rm -f "$rd/plan.diff"
  if [ "$prev" -gt 0 ]; then
    (cd "$ROUNDS_DIR" && diff -ruN "r$prev/plan-snapshot" "r$n/plan-snapshot") >"$rd/plan.diff"
    [ $? -le 1 ] || die "diff failed between r$prev and r$n"
    surfaces="$(surfaces_of "$rd/plan.diff")"
    pb="$(bytes_of "$ROUNDS_DIR/r$prev/plan-snapshot")"; cb="$(bytes_of "$rd/plan-snapshot")"
    [ "$pb" -gt 0 ] && growth=$(( (cb - pb) * 100 / pb ))
  else
    surfaces="product
arch
design
devex
security"
  fi
  printf '%s\n' "$surfaces" | sed '/^$/d' >"$rd/surfaces.txt"

  # The lens plan: run or carry, with the reason. A lens carries its pass only when the last round passed it
  # (PASS or CARRIED-PASS in the ledger) and the diff touched none of its surface.
  local lens prevst action reason out prior surf
  : >"$rd/lenses.tsv"
  for lens in $LENSES; do
    out="$rd/$(lens_file "$lens")"; prior=""; surf="$(lens_surface "$lens")"
    prevst=""
    if [ "$prev" -gt 0 ] && [ -f "$LEDGER" ]; then
      prevst="$(jq -r --argjson r "$prev" --arg l "$lens" '(.rounds[] | select(.round == $r) | .lenses[$l]) // ""' "$LEDGER")"
    fi
    if [ "$fresh" = 1 ]; then action=run; reason="fresh"
    elif [ "$prev" -eq 0 ]; then action=run; reason="first round"
    elif [ -z "$prevst" ]; then action=run; reason="no ledger entry for r$prev"
    elif [ "$prevst" != PASS ] && [ "$prevst" != CARRIED-PASS ]; then action=run; reason="r$prev was $prevst"
    elif grep -qx "$surf" "$rd/surfaces.txt"; then action=run; reason="diff touched $surf"
    else action=carry; reason="CARRIED-PASS (unchanged surface)"
    fi
    if [ "$action" = run ] && [ "$prev" -gt 0 ] && [ -f "$LEDGER" ]; then
      prior="$rd/prior-$lens.md"
      jq -r --arg s "$surf" '
        [.findings[] | select(.status == "open") | select(.lens | ascii_downcase | test("(^|[^a-z])" + $s + "($|[^a-z])"))]
        | if length == 0 then "None."
          else (["| id | severity | location | finding |", "|---|---|---|---|"]
                + map("| \(.id) | \(.severity) | \(.location) | \(.finding) |")) | join("\n") end' "$LEDGER" >"$prior"
    fi
    printf '%s\t%s\t%s\t%s\t%s\n' "$lens" "$action" "$reason" "$out" "$prior" >>"$rd/lenses.tsv"
  done

  echo "round=$n"; echo "round_dir=$rd"; echo "root=$ROOT"; echo "kind=$KIND"; echo "source=$SRC"
  echo "prev=$prev"; echo "committee=$committee"
  [ "$prev" -gt 0 ] && echo "diff=$rd/plan.diff"
  echo "surfaces=$(tr '\n' ' ' <"$rd/surfaces.txt" | sed 's/ $//')"
  if [ -n "$growth" ]; then
    echo "growth=${growth}%"
    [ "$growth" -gt "$GROWTH_WARN_PCT" ] && echo "warn: the plan grew ${growth}% since r$prev; revisions rewrite in place, they don't append"
  fi
  while IFS="$(printf '\t')" read -r lens action reason out prior; do
    printf 'lens %s %s (%s) output=%s%s\n' "$lens" "$action" "$reason" "$out" "${prior:+ prior=$prior}"
  done <"$rd/lenses.tsv"
  return 0
}

# trailing_verdict <file>: the last non-blank line, which must be exactly "verdict: X".
trailing_verdict() {
  awk 'NF { last = $0 } END {
    sub(/\r$/, "", last); sub(/[ \t]+$/, "", last)
    if (last ~ /^verdict: (PASS|NEEDS_WORK|BLOCKED)$/) print substr(last, 10)
  }' "$1"
}

# header_value <file> <key>: a key of the summary header, the --- block that opens the file.
header_value() {
  awk -v k="$2" '
    NR == 1 { if ($0 !~ /^---[ \t\r]*$/) exit; next }
    /^---[ \t\r]*$/ { exit }
    NR > 20 { exit }
    { sub(/\r$/, ""); i = index($0, ":"); if (i && substr($0, 1, i - 1) == k) { v = substr($0, i + 1); sub(/^[ \t]+/, "", v); print v; exit } }
  ' "$1"
}

# canon_lens <name>: normalizes either the skill name (archReview, planDesignReview, planDevexReview, cso, productReview) or its short surface name (arch, design, devex, security, product).
canon_lens() {
  case "$(printf '%s' "$1" | tr '[:upper:]' '[:lower:]')" in
    product|productreview) printf 'productReview\n' ;;
    arch|archreview) printf 'archReview\n' ;;
    design|plandesignreview) printf 'planDesignReview\n' ;;
    devex|plandevexreview) printf 'planDevexReview\n' ;;
    security|cso) printf 'cso\n' ;;
    *) printf '%s\n' "$1" ;;
  esac
}

# check_review <file> <lens|""> <header 0|1>: prints the verdict, or the reasons on stderr and returns 1.
check_review() {
  local f="$1" lens="$2" header="$3" tv hv bad=0 k
  [ -s "$f" ] || { echo "rounds: $f: missing or empty" >&2; return 1; }
  tv="$(trailing_verdict "$f")"
  [ -n "$tv" ] || { echo "rounds: $f: the last line is not 'verdict: PASS|NEEDS_WORK|BLOCKED'" >&2; bad=1; }
  if [ "$header" = 1 ]; then
    for k in lens verdict findings top; do
      [ -n "$(header_value "$f" "$k")" ] || { echo "rounds: $f: the summary header has no '$k:'" >&2; bad=1; }
    done
    hv="$(header_value "$f" verdict)"
    case "$hv" in PASS|NEEDS_WORK|BLOCKED|'') ;; *) echo "rounds: $f: header verdict '$hv' is not PASS|NEEDS_WORK|BLOCKED" >&2; bad=1 ;; esac
    if [ -n "$hv" ] && [ -n "$tv" ] && [ "$hv" != "$tv" ]; then
      echo "rounds: $f: header verdict $hv differs from the last line's $tv" >&2; bad=1
    fi
    if [ -n "$lens" ] && [ "$(canon_lens "$(header_value "$f" lens)")" != "$(canon_lens "$lens")" ]; then
      echo "rounds: $f: header lens '$(header_value "$f" lens)' is not $lens" >&2; bad=1
    fi
  fi
  [ "$bad" = 0 ] || return 1
  echo "$tv"
}

cmd_check() {
  local f="" lens="" header=1
  while [ $# -gt 0 ]; do
    case "$1" in
      --lens) [ $# -ge 2 ] || usage; lens="$2"; shift ;;
      --no-header) header=0 ;;
      -*) usage ;;
      *) [ -z "$f" ] || usage; f="$1" ;;
    esac
    shift
  done
  [ -n "$f" ] || usage
  local v
  v="$(check_review "$f" "$lens" "$header")" || exit 1
  echo "verdict=$v"
}

# table_rows <file> <heading>: the rows of the first markdown table under "## <heading>", cells tab-separated.
table_rows() {
  awk -v h="## $2" '
    { sub(/\r$/, "") }
    index($0, h) == 1 { inside = 1; seen = 0; next }
    inside && /^## / { exit }
    inside && /^\|/ {
      seen++
      if (seen <= 2) next
      line = $0; sub(/^\|/, "", line); sub(/\|[ \t]*$/, "", line)
      n = split(line, c, "|"); out = ""
      for (i = 1; i <= n; i++) { gsub(/\t/, " ", c[i]); gsub(/^[ ]+|[ ]+$/, "", c[i]); out = out (i > 1 ? "\t" : "") c[i] }
      print out
    }
  ' "$1"
}

cmd_finish() {
  [ $# -eq 2 ] || usage
  resolve "$1"
  local n="$2" rd c tv
  case "$n" in ''|*[!0-9]*) die "round must be a number" ;; esac
  rd="$ROUNDS_DIR/r$n"; c="$rd/consolidated-review.md"
  [ -f "$rd/lenses.tsv" ] || die "round $n was never started (no $rd/lenses.tsv)"
  tv="$(check_review "$c" "" 0)" || fail "the consolidated review fails its verdict check; fix it, then run finish again"

  local tmp; tmp="$(mktemp -d "$rd/.finish.XXXXXX")" || die "mktemp failed"
  # shellcheck disable=SC2064
  trap "rm -rf '$tmp'" EXIT
  local lens action reason out prior st capped=0
  : >"$tmp/lenses.tsv"
  while IFS="$(printf '\t')" read -r lens action reason out prior; do
    if [ "$action" = carry ]; then st=CARRIED-PASS
    elif [ ! -s "$out" ]; then st=MISSING; capped=1
    elif st="$(check_review "$out" "$lens" 1 2>>"$tmp/lens-errors")"; then :
    else st=INVALID; capped=1
    fi
    printf '%s\t%s\n' "$lens" "$st" >>"$tmp/lenses.tsv"
  done <"$rd/lenses.tsv"
  [ -s "$tmp/lens-errors" ] && cat "$tmp/lens-errors" >&2

  table_rows "$c" "Normalized findings" | awk -F'\t' 'NF >= 5' >"$tmp/rows.tsv"
  table_rows "$c" "Ledger updates" | awk -F'\t' 'NF >= 2' >"$tmp/updates.tsv"

  local errs
  errs="$(awk -F'\t' -v n="$n" '
    $1 !~ /^R[0-9]+-[0-9]+$/ { print "finding id \"" $1 "\" is not R<round>-<nn>"; next }
    $2 !~ /^(CRITICAL|HIGH|MEDIUM|LOW)$/ { print $1 ": severity \"" $2 "\" is not CRITICAL|HIGH|MEDIUM|LOW" }
    { if (seen[$1]++) print $1 ": listed twice in Normalized findings" }
  ' "$tmp/rows.tsv"; awk -F'\t' '
    $2 !~ /^(open|fixed|owner-decision|wontfix)$/ { print $1 ": ledger status \"" $2 "\" is not open|fixed|owner-decision|wontfix" }
  ' "$tmp/updates.tsv")"
  [ -z "$errs" ] || { printf '%s\n' "$errs" | sed 's/^/rounds: /' >&2; exit 1; }

  local old='{"version":1,"rounds":[],"findings":[]}'
  [ -f "$LEDGER" ] && old="$(cat "$LEDGER")"
  local now; now="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  printf '%s' "$old" | jq --argjson n "$n" --arg kind "$KIND" --arg src "$SRC" --arg now "$now" --arg verdict "$tv" \
    --argjson capped "$capped" \
    --rawfile rows "$tmp/rows.tsv" --rawfile upd "$tmp/updates.tsv" --rawfile lens "$tmp/lenses.tsv" '
    def tsv: split("\n") | map(select(length > 0) | split("\t"));
    ($rows | tsv) as $rows | ($upd | tsv) as $upd | ($lens | tsv) as $lens
    | (.findings | map(.id)) as $known
    | ([$rows[] | select(.[0] as $id | ($known | index($id)) == null) | select(.[0] | startswith("R\($n)-") | not) | .[0]]) as $badnew
    | ([$upd[] | select(.[0] as $id | ($known | index($id)) == null) | .[0]]) as $unknown
    | ([$upd[] | select(.[1] != "open") | .[0]] as $closed | [$rows[] | .[0] | select(. as $id | $closed | index($id))]) as $both
    | if ($badnew + $unknown + $both | length) > 0 then
        {errors: ([$badnew[] | "\(.): a new finding in round \($n) needs the R\($n)- prefix (or it is an old id the ledger does not have)"]
                + [$unknown[] | "\(.): Ledger updates names an id the ledger does not have"]
                + [$both[] | "\(.): closed in Ledger updates but still listed in Normalized findings"])}
      else
        .kind = $kind | .source = $src
        | reduce $rows[] as $r (.;
            ([.findings[] | .id] | index($r[0])) as $i
            | {severity: $r[1], lens: $r[2], location: $r[3], finding: $r[4], status: "open", updated: $n} as $u
            | if $i == null then .findings += [$u + {id: $r[0], opened: $n, note: ""}]
              else .findings[$i] += $u end)
        | reduce $upd[] as $u (.;
            ([.findings[] | .id] | index($u[0])) as $i
            | .findings[$i] += {status: $u[1], updated: $n, note: ($u[2] // "")})
        | .rounds = ([.rounds[] | select(.round != $n)]
            + [{round: $n, verdict: $verdict, finished: $now,
                lenses: (reduce $lens[] as $l ({}; .[$l[0]] = $l[1]))}] | sort_by(.round))
        | ([.findings[] | select(.status == "open") | .severity]) as $open
        | .expected = (if ($open | index("CRITICAL")) then "BLOCKED"
                       elif ($open | index("HIGH")) or $capped == 1 then "NEEDS_WORK" else "PASS" end)
      end' >"$tmp/ledger.json" || die "jq failed on the ledger"

  if jq -e '.errors' "$tmp/ledger.json" >/dev/null; then
    jq -r '.errors[] | "rounds: " + .' "$tmp/ledger.json" >&2; exit 1
  fi
  local expected; expected="$(jq -r '.expected' "$tmp/ledger.json")"
  if [ "$expected" != "$tv" ]; then
    jq -r '.findings[] | select(.status == "open") | "rounds: open \(.severity) \(.id) (\(.lens))"' "$tmp/ledger.json" >&2
    fail "consolidated verdict is $tv but the open findings and lens statuses give $expected (any open CRITICAL: BLOCKED; any open HIGH or a MISSING/INVALID lens: NEEDS_WORK)"
  fi
  mkdir -p "$ROOT"
  jq 'del(.expected)' "$tmp/ledger.json" >"$tmp/ledger.out" && mv "$tmp/ledger.out" "$LEDGER" || die "cannot write $LEDGER"
  cp "$c" "$ROOT/consolidated-review.md" || die "cannot copy the latest review to $ROOT"
  echo "round=$n"; echo "verdict=$tv"; echo "ledger=$LEDGER"; echo "latest=$ROOT/consolidated-review.md"
  jq -r '[.findings[] | select(.status == "open") | .severity] as $o
    | "open_critical=\($o | map(select(. == "CRITICAL")) | length)",
      "open_high=\($o | map(select(. == "HIGH")) | length)",
      "open_medium=\($o | map(select(. == "MEDIUM")) | length)",
      "open_low=\($o | map(select(. == "LOW")) | length)"' "$LEDGER"
  while IFS="$(printf '\t')" read -r lens st; do echo "lens $lens $st"; done <"$tmp/lenses.tsv"
  # why: the plan is not through yet, so the output that says PASS also says what is left
  if [ "$tv" = PASS ] && [ "$(round_committee "$n")" = on ]; then echo "next=committee"; fi
}

cmd_mark() {
  [ $# -ge 3 ] && [ $# -le 4 ] || usage
  resolve "$1"
  local id="$2" st="$3" note="${4:-}"
  case "$st" in open|fixed|owner-decision|wontfix) ;; *) die "status must be open|fixed|owner-decision|wontfix" ;; esac
  [ -f "$LEDGER" ] || fail "no ledger at $LEDGER"
  jq -e --arg id "$id" 'any(.findings[]; .id == $id)' "$LEDGER" >/dev/null || fail "$id is not in $LEDGER"
  local tmp; tmp="$(mktemp "$LEDGER.XXXXXX")" || die "mktemp failed"
  jq --arg id "$id" --arg st "$st" --arg note "$note" '
    ([.rounds[].round] | max // 0) as $r
    | .findings |= map(if .id == $id then .status = $st | .updated = $r | (if $note != "" then .note = $note else . end) else . end)' \
    "$LEDGER" >"$tmp" && mv "$tmp" "$LEDGER" || { rm -f "$tmp"; die "cannot write $LEDGER"; }
  echo "$id $st"
}

cmd_converge() {
  local plan="" start="" cap=3
  while [ $# -gt 0 ]; do
    case "$1" in
      --start) [ $# -ge 2 ] || usage; start="$2"; shift ;;
      --cap) [ $# -ge 2 ] || usage; cap="$2"; shift ;;
      -*) usage ;;
      *) [ -z "$plan" ] || usage; plan="$1" ;;
    esac
    shift
  done
  [ -n "$plan" ] && [ -n "$start" ] || usage
  case "$start$cap" in *[!0-9]*) die "--start and --cap take numbers" ;; esac
  resolve "$plan"
  [ -f "$LEDGER" ] || fail "no ledger at $LEDGER; finish a round first"
  local n blockers
  n="$(finished_round)"
  [ "$n" -ge "$start" ] || fail "no finished round since r$start (last is r$n)"
  blockers="$(jq -r '[.findings[] | select(.status == "open" and (.severity == "CRITICAL" or .severity == "HIGH"))] | length' "$LEDGER")"
  echo "round=$n"; echo "rounds_run=$((n - start + 1))"; echo "open_blockers=$blockers"
  # with no open blocker left: the committee's verdict, 'unpassed' when the lenses gave no PASS yet (one is missing), or 'dropout' when a missing reviewer is all that stands in the way
  local cv=PASS
  if [ "$blockers" -eq 0 ] && [ "$(round_committee "$n")" = on ]; then
    cv="$(jq -r --argjson n "$n" '.rounds[] | select(.round == $n) | .verdict as $lenses | .committee
      | if $lenses != "PASS" then "unpassed" elif . == null then "none"
        elif .dropouts > 0 and .critical + .high == 0 and ([.reviewers[] | select(. == "NEEDS_WORK" or . == "BLOCKED")] | length) == 0 then "dropout"
        else .verdict end' "$LEDGER")"
    echo "committee=$cv"
  fi
  if [ "$cv" = none ]; then echo "committee"
  elif [ "$cv" = dropout ]; then echo "stop dropout"
  elif [ "$blockers" -eq 0 ] && [ "$cv" = PASS ]; then echo "stop pass"
  elif [ $((n - start + 1)) -ge "$cap" ]; then echo "stop cap"
  else echo "continue"
  fi
}

command -v jq >/dev/null 2>&1 || die "jq is required"
[ $# -ge 1 ] || usage
sub="$1"; shift
case "$sub" in
  paths) cmd_paths "$@" ;;
  start) cmd_start "$@" ;;
  lint) cmd_lint "$@" ;;
  check) cmd_check "$@" ;;
  finish) cmd_finish "$@" ;;
  mark) cmd_mark "$@" ;;
  converge) cmd_converge "$@" ;;
  committee) cmd_committee "$@" ;;
  -h|--help|help) usage ;;
  *) usage ;;
esac
