#!/usr/bin/env bash
# Tests for rounds.sh (issue 4929) against throwaway plan folders and a temp AW_DIR.
set -u

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT

SCRIPT="$(cd "$(dirname "$0")" && pwd)/rounds.sh"
FAILURES=0
fail() { echo "FAIL: $1"; FAILURES=$((FAILURES + 1)); }

# diff_shim <dir> <awk rules>: writes <dir>/diff, the real diff with the rules run on the lines outside a hunk only. The @@ counts
# say when a hunk ends, so a changed line that looks like a file header (an added "++ x" prints as "+++ x") stays as it is. It
# prints nothing when the real diff prints nothing, and it exits with the real diff's status.
diff_shim() {
  local real; real="$(command -v diff)"
  cat >"$1/headers.awk" <<'AWK'
left > 0 || right > 0 {
  c = substr($0, 1, 1)
  if (c == " " || c == "") { left--; right-- } else if (c == "-") left--; else if (c == "+") right--
  print; next
}
/^@@ / {
  left = 1; right = 1
  if (match($0, / -[0-9]+(,[0-9]+)?/)) { t = substr($0, RSTART + 2, RLENGTH - 2); left = (index(t, ",") ? substr(t, index(t, ",") + 1) : 1) + 0 }
  if (match($0, / \+[0-9]+(,[0-9]+)?/)) { t = substr($0, RSTART + 2, RLENGTH - 2); right = (index(t, ",") ? substr(t, index(t, ",") + 1) : 1) + 0 }
  print; next
}
AWK
  printf '%s\n{ print }\n' "$2" >>"$1/headers.awk"
  printf '#!/bin/sh\nout="$(%s "$@")"; rc=$?\n[ -z "$out" ] || printf "%%s\\n" "$out" | awk -f "%s"\nexit $rc\n' "$real" "$1/headers.awk" >"$1/diff"
  chmod +x "$1/diff"
}

# AW_TEST_BUSYBOX_DIFF=1: put a diff first on PATH that prints the way busybox diff does: no "diff -ruN" header line (#5203),
# and "/dev/null" as the missing side of an added or deleted file, where GNU diff prints the path with an epoch timestamp (#5219).
if [ "${AW_TEST_BUSYBOX_DIFF:-}" = 1 ]; then
  __shim="$(mktemp -d)"
  diff_shim "$__shim" '/^diff -ruN / { next }
/^(---|\+\+\+) .*\t19[67][09]-/ { print substr($0, 1, 4) "/dev/null"; next }'
  export PATH="$__shim:$PATH"
fi

rounds() { AW_DIR="$AWD" bash "$SCRIPT" "$@"; }

# setup: a fresh AW_DIR and a plan folder named "feat" with plan.md, product.md, engineering.md, design-brief.md.
setup() {
  # macOS mktemp returns /var/folders/..., a symlink to /private/var/...; reach T through a symlink here too (#5193).
  T="$(mktemp -d)"; ln -s "$T" "$T.link"; printf '%s\n' "$T.link" >>"$__aw_tmp_reg"; T="$T.link"; AWD="$T/aw"; mkdir -p "$AWD"
  P="$T/feat"; mkdir -p "$P"
  printf '# Feat\n\nShip the thing.\n' >"$P/plan.md"
  printf '# Product\n\nOne persona: the packer.\n' >"$P/product.md"
  printf '# Engineering\n\nOne process writes notes.\n' >"$P/engineering.md"
  printf '# Design brief\n\nOne list view.\n' >"$P/design-brief.md"
  ROOT="$AWD/plans/feat"; R="$ROOT/rounds"
}

# lens <file> <lens> <verdict>: a lens review with its summary header and trailing verdict.
lens() {
  mkdir -p "$(dirname "$1")"
  printf -- '---\nlens: %s\nverdict: %s\nfindings: 0 (CRITICAL 0, HIGH 0, MEDIUM 0, LOW 0)\ntop: none\n---\n\n# Review\n\nverdict: %s\n' "$2" "$3" "$3" >"$1"
}

# lenses_for <round dir> <product> <arch> <design> <devex> <security>: a verdict per lens, "-" to leave it out.
lenses_for() {
  local d="$1"; shift
  [ "$1" = - ] || lens "$d/product-review.md" productReview "$1"
  [ "$2" = - ] || lens "$d/arch-review.md" archReview "$2"
  [ "$3" = - ] || lens "$d/design-review.md" planDesignReview "$3"
  [ "$4" = - ] || lens "$d/devex-review.md" planDevexReview "$4"
  [ "$5" = - ] || lens "$d/security-review.md" cso "$5"
}

# consolidated <file> <verdict> <findings rows> [ledger update rows]
consolidated() {
  {
    printf '# Consolidated Plan Review\n\n## Normalized findings\n\n'
    if [ -n "$3" ]; then printf '| id | severity | lens | location | finding | recommended fix |\n|---|---|---|---|---|---|\n%s\n' "$3"; else echo "None."; fi
    if [ -n "${4:-}" ]; then printf '\n## Ledger updates\n\n| id | status | note |\n|---|---|---|\n%s\n' "$4"; fi
    printf '\n## Overall verdict\n\nDriven by the rows above.\n\nverdict: %s\n' "$2"
  } >"$1"
}

round1() {
  rounds start "$P" >/dev/null || fail "round1: start failed"
  lenses_for "$R/r1" PASS NEEDS_WORK PASS PASS PASS
  consolidated "$R/r1/consolidated-review.md" NEEDS_WORK \
"| R1-01 | HIGH | arch | engineering.md | no lock on the note write | add a row lock |
| R1-02 | MEDIUM | design, devex | design-brief.md | no empty state | add one |"
  rounds finish "$P" 1 >/dev/null || fail "round1: finish failed"
}

test_paths_for_a_plan_folder_a_single_file_and_a_packet() {
  setup
  out="$(rounds paths "$P")"
  echo "$out" | grep -qx "root=$ROOT" || fail "paths: plan root, got: $out"
  echo "$out" | grep -qx "rounds_dir=$R" || fail "paths: plan rounds dir"
  echo "$out" | grep -qx "last_round=0" || fail "paths: last round 0"
  rounds paths "$P/plan.md" | grep -qx "root=$ROOT" || fail "paths: plan.md resolves to its folder"
  printf 'x\n' >"$T/spec-x.md"
  rounds paths "$T/spec-x.md" | grep -qx "root=$AWD/plans/spec-x" || fail "paths: a single file uses its own name"
  mkdir -p "$T/pkt"; echo '{}' >"$T/pkt/packet.json"
  out="$(AW_DIR='' bash "$SCRIPT" paths "$T/pkt")" || fail "paths: a packet needs no AW_DIR"
  # rounds.sh prints the physical path (pwd -P): on macOS /var/folders/... comes back as /private/var/folders/... (#5193).
  echo "$out" | grep -qx "rounds_dir=$(cd "$T/pkt" && pwd -P)/reviews" || fail "paths: packet rounds dir, got: $out"
  echo "$out" | grep -qx "source=$(cd "$T/pkt" && pwd -P)" || fail "paths: packet source, got: $out"
  echo "$out" | grep -qx "kind=packet" || fail "paths: packet kind"
}

test_round_one_runs_every_lens_and_writes_no_diff() {
  setup
  out="$(rounds start "$P")" || fail "start r1 failed"
  echo "$out" | grep -qx "round=1" || fail "r1: round number"
  [ -f "$R/r1/plan-snapshot/plan.md" ] && [ -f "$R/r1/plan-snapshot/design-brief.md" ] || fail "r1: snapshot missing files"
  [ -e "$R/r1/plan.diff" ] && fail "r1: no diff on the first round"
  [ "$(echo "$out" | grep -c '^lens .* run (first round)')" = 5 ] || fail "r1: all five lenses run, got: $out"
  echo "$out" | grep -qx "surfaces=product arch design devex security" || fail "r1: every surface counts"
}

test_check_accepts_a_good_lens_file_and_names_each_defect() {
  setup
  f="$T/a.md"; lens "$f" archReview NEEDS_WORK
  [ "$(rounds check "$f" --lens archReview)" = "verdict=NEEDS_WORK" ] || fail "check: good file"
  printf '\n\n' >>"$f"
  rounds check "$f" >/dev/null || fail "check: trailing blank lines are fine"
  lens "$f" archReview PASS; echo "trailing prose" >>"$f"
  rounds check "$f" 2>"$T/err" && fail "check: prose after the verdict must fail"
  grep -q "last line is not" "$T/err" || fail "check: names the missing trailing verdict"
  printf -- '---\nlens: archReview\nverdict: PASS\nfindings: 1\ntop: A-1\n---\n\nverdict: BLOCKED\n' >"$f"
  rounds check "$f" 2>"$T/err" && fail "check: header and trailing verdicts differ"
  grep -q "differs from the last line" "$T/err" || fail "check: names the verdict mismatch"
  printf -- '---\nlens: archReview\nverdict: PASS\nfindings: 1\n---\n\nverdict: PASS\n' >"$f"
  rounds check "$f" 2>"$T/err" && fail "check: a header without top must fail"
  grep -q "no 'top:'" "$T/err" || fail "check: names the missing header key"
  lens "$f" cso PASS
  rounds check "$f" --lens archReview 2>/dev/null && fail "check: wrong lens must fail"
  printf '# No header\n\nverdict: PASS\n' >"$f"
  rounds check "$f" 2>/dev/null && fail "check: a file without a header fails by default"
  [ "$(rounds check "$f" --no-header)" = "verdict=PASS" ] || fail "check: --no-header reads only the trailing line"
}

test_finish_writes_the_ledger_and_the_latest_review() {
  setup; round1
  [ -f "$ROOT/ledger.json" ] || fail "finish: no ledger"
  cmp -s "$R/r1/consolidated-review.md" "$ROOT/consolidated-review.md" || fail "finish: latest review not copied"
  [ "$(jq -r '.findings | length' "$ROOT/ledger.json")" = 2 ] || fail "finish: two findings"
  [ "$(jq -r '.findings[0] | "\(.id) \(.severity) \(.status) \(.opened)"' "$ROOT/ledger.json")" = "R1-01 HIGH open 1" ] || fail "finish: finding fields"
  [ "$(jq -r '.rounds[0].lenses.archReview' "$ROOT/ledger.json")" = NEEDS_WORK ] || fail "finish: lens verdict recorded"
  [ "$(jq -r '.rounds[0].verdict' "$ROOT/ledger.json")" = NEEDS_WORK ] || fail "finish: round verdict recorded"
  out="$(rounds finish "$P" 1)" || fail "finish: a second finish of the same round is idempotent"
  [ "$(jq -r '.rounds | length' "$ROOT/ledger.json")" = 1 ] || fail "finish: re-finish keeps one round entry"
  echo "$out" | grep -qx "open_high=1" || fail "finish: prints open counts"
}

test_finish_refuses_a_verdict_the_findings_do_not_give() {
  setup
  rounds start "$P" >/dev/null
  lenses_for "$R/r1" PASS NEEDS_WORK PASS PASS PASS
  consolidated "$R/r1/consolidated-review.md" PASS "| R1-01 | HIGH | arch | engineering.md | no lock | add one |"
  rounds finish "$P" 1 2>"$T/err" && fail "finish: PASS with an open HIGH must fail"
  grep -q "give NEEDS_WORK" "$T/err" || fail "finish: names the expected verdict"
  [ -e "$ROOT/ledger.json" ] && fail "finish: a refused finish writes no ledger"
  consolidated "$R/r1/consolidated-review.md" NEEDS_WORK "| R1-01 | CRITICAL | security | plan.md | token in a URL | move it |"
  rounds finish "$P" 1 2>/dev/null && fail "finish: NEEDS_WORK with an open CRITICAL must fail"
  printf '# Review\n\nverdict: PASS\nmore\n' >"$R/r1/consolidated-review.md"
  rounds finish "$P" 1 2>"$T/err" && fail "finish: a consolidated review without the trailing verdict must fail"
  grep -q "verdict check" "$T/err" || fail "finish: names the trailing verdict check"
}

test_a_missing_or_invalid_lens_caps_the_verdict() {
  setup
  rounds start "$P" >/dev/null
  lenses_for "$R/r1" PASS PASS PASS PASS -
  consolidated "$R/r1/consolidated-review.md" PASS ""
  rounds finish "$P" 1 2>/dev/null && fail "finish: a MISSING lens caps PASS at NEEDS_WORK"
  consolidated "$R/r1/consolidated-review.md" NEEDS_WORK ""
  out="$(rounds finish "$P" 1)" || fail "finish: NEEDS_WORK with a MISSING lens is right"
  echo "$out" | grep -qx "lens cso MISSING" || fail "finish: names the MISSING lens"
  printf '# no header\nverdict: PASS\n' >"$R/r1/security-review.md"
  out="$(rounds finish "$P" 1 2>/dev/null)" || fail "finish: INVALID lens with NEEDS_WORK"
  echo "$out" | grep -qx "lens cso INVALID" || fail "finish: a lens file failing its check is INVALID"
}

test_finish_refuses_bad_ids_statuses_and_closed_rows_still_listed() {
  setup; round1
  rounds start "$P" >/dev/null
  lenses_for "$R/r2" PASS NEEDS_WORK PASS PASS PASS
  consolidated "$R/r2/consolidated-review.md" NEEDS_WORK "| R1-07 | HIGH | arch | x | y | z |"
  rounds finish "$P" 2 2>"$T/err" && fail "finish: a new finding with an old round prefix"
  grep -q "R1-07: a new finding in round 2 needs the R2- prefix" "$T/err" || fail "finish: names the prefix rule"
  consolidated "$R/r2/consolidated-review.md" NEEDS_WORK "| A-1 | HIGH | arch | x | y | z |"
  rounds finish "$P" 2 2>"$T/err" && fail "finish: a lens-local id is refused"
  consolidated "$R/r2/consolidated-review.md" NEEDS_WORK "| R2-01 | HIGH | arch | x | y | z |" "| R9-01 | fixed | gone |"
  rounds finish "$P" 2 2>"$T/err" && fail "finish: an update for an unknown id"
  grep -q "R9-01: Ledger updates names an id" "$T/err" || fail "finish: names the unknown id"
  consolidated "$R/r2/consolidated-review.md" NEEDS_WORK "| R1-01 | HIGH | arch | x | y | z |" "| R1-01 | fixed | lock added |"
  rounds finish "$P" 2 2>"$T/err" && fail "finish: closed and still listed"
  consolidated "$R/r2/consolidated-review.md" NEEDS_WORK "| R2-01 | HIGH | arch | x | y | z |" "| R1-01 | done | lock added |"
  rounds finish "$P" 2 2>"$T/err" && fail "finish: a bad ledger status"
  grep -q 'ledger status "done"' "$T/err" || fail "finish: names the bad status"
}

test_round_two_carries_passing_lenses_on_untouched_surfaces() {
  setup; round1
  printf '\nThe note write takes a row lock on the column.\n' >>"$P/engineering.md"
  out="$(rounds start "$P")" || fail "start r2 failed"
  echo "$out" | grep -qx "round=2" || fail "r2: round number"
  [ -s "$R/r2/plan.diff" ] || fail "r2: plan.diff written"
  grep -q '^+The note write takes a row lock' "$R/r2/plan.diff" || fail "r2: diff holds the edit"
  echo "$out" | grep -q "^lens archReview run (r1 was NEEDS_WORK)" || fail "r2: arch reruns on its own NEEDS_WORK, got: $out"
  echo "$out" | grep -q "^lens productReview carry (CARRIED-PASS (unchanged surface))" || fail "r2: product carries"
  echo "$out" | grep -q "^lens cso carry" || fail "r2: security carries"
  echo "$out" | grep -q "^lens planDesignReview carry" || fail "r2: design carries"
  grep -q "R1-01" "$R/r2/prior-archReview.md" || fail "r2: arch gets its open finding"
  grep -q "R1-02" "$R/r2/prior-archReview.md" && fail "r2: arch does not get design's finding"
  [ -e "$R/r2/prior-productReview.md" ] && fail "r2: a carried lens gets no prior file"
  # finish r2: arch fixed R1-01, R1-02 stays open (MEDIUM); carried lenses are CARRIED-PASS.
  lens "$R/r2/arch-review.md" archReview PASS
  consolidated "$R/r2/consolidated-review.md" PASS "" "| R1-01 | fixed | row lock in engineering.md |"
  out="$(rounds finish "$P" 2)" || fail "finish r2 failed"
  echo "$out" | grep -qx "lens productReview CARRIED-PASS" || fail "r2: carried lens recorded"
  [ "$(jq -r '.findings[] | select(.id == "R1-01") | "\(.status) \(.updated) \(.note)"' "$ROOT/ledger.json")" = "fixed 2 row lock in engineering.md" ] || fail "r2: R1-01 fixed"
  [ "$(jq -r '.findings[] | select(.id == "R1-02") | .status' "$ROOT/ledger.json")" = open ] || fail "r2: R1-02 untouched stays open"
  # r3: a token edit touches security only; a CARRIED-PASS still carries elsewhere.
  printf '\nThe share link carries no token.\n' >>"$P/plan.md"
  out="$(rounds start "$P")"
  echo "$out" | grep -q "^lens cso run (diff touched security)" || fail "r3: security reruns on a token edit, got: $out"
  echo "$out" | grep -q "^lens productReview carry" || fail "r3: CARRIED-PASS carries again"
  echo "$out" | grep -q "^lens planDesignReview carry" || fail "r3: design carries"
}

test_a_touched_file_reruns_its_lens() {
  setup; round1
  printf '\nShow a hint when the list is blank.\n' >>"$P/design-brief.md"
  out="$(rounds start "$P")"
  echo "$out" | grep -q "^lens planDesignReview run (diff touched design)" || fail "a design-brief edit reruns design, got: $out"
  grep -qx design "$R/r2/surfaces.txt" || fail "surfaces.txt lists design"
}

test_fresh_reruns_everything_and_finished_rounds_are_refused() {
  setup; round1
  rounds start "$P" --round 1 2>"$T/err" && fail "start: a finished round is refused"
  grep -q "round 1 is finished" "$T/err" || fail "start: names the finished round"
  out="$(rounds start "$P" --fresh)"
  [ "$(echo "$out" | grep -c '^lens .* run (fresh)')" = 5 ] || fail "--fresh reruns all five"
  [ -e "$R/r2/plan.diff" ] && fail "--fresh writes no diff"
  echo "$out" | grep -qx "prev=0" || fail "--fresh has no previous round"
}

test_growth_over_the_limit_warns() {
  setup; round1
  for i in 1 2 3 4 5 6 7 8; do printf 'Appended paragraph number %s with more words.\n' "$i" >>"$P/plan.md"; done
  out="$(rounds start "$P")"
  echo "$out" | grep -q "^growth=" || fail "growth: printed"
  echo "$out" | grep -q "^warn: the plan grew" || fail "growth: warns past 20%, got: $out"
}

test_mark_sets_an_owner_answer() {
  setup; round1
  [ "$(rounds mark "$P" R1-01 owner-decision "keep the global lock")" = "R1-01 owner-decision" ] || fail "mark: output"
  [ "$(jq -r '.findings[] | select(.id == "R1-01") | "\(.status)|\(.note)"' "$ROOT/ledger.json")" = "owner-decision|keep the global lock" ] || fail "mark: stored"
  rounds mark "$P" R7-01 fixed 2>/dev/null; [ $? = 1 ] || fail "mark: an unknown id exits 1"
  rounds mark "$P" R1-01 'done' 2>/dev/null; [ $? = 2 ] || fail "mark: a bad status exits 2"
}

test_converge_stops_on_pass_or_the_cap() {
  setup; round1
  [ "$(rounds converge "$P" --start 1 | tail -1)" = continue ] || fail "converge: an open HIGH after 1 round continues"
  rounds converge "$P" --start 1 | grep -qx "open_blockers=1" || fail "converge: counts the blocker"
  [ "$(rounds converge "$P" --start 1 --cap 1 | tail -1)" = "stop cap" ] || fail "converge: the cap stops"
  for n in 2 3; do
    rounds start "$P" --fresh >/dev/null
    lenses_for "$R/r$n" PASS NEEDS_WORK PASS PASS PASS
    consolidated "$R/r$n/consolidated-review.md" NEEDS_WORK ""
    rounds finish "$P" "$n" >/dev/null || fail "converge: finish r$n"
  done
  [ "$(rounds converge "$P" --start 1 | tail -1)" = "stop cap" ] || fail "converge: 3 rounds with a blocker stops at the cap"
  [ "$(rounds converge "$P" --start 2 | tail -1)" = continue ] || fail "converge: the cap counts from --start"
  rounds mark "$P" R1-01 fixed >/dev/null
  [ "$(rounds converge "$P" --start 1 | tail -1)" = "stop pass" ] || fail "converge: no blockers stops as pass"
  rounds converge "$P" --start 9 2>/dev/null; [ $? = 1 ] || fail "converge: no round since --start exits 1"
}

test_a_packet_reviews_its_pages_and_cards() {
  setup
  K="$T/pkt"; mkdir -p "$K/prs"; echo '{}' >"$K/packet.json"
  printf 'doc\n' >"$K/doc.md"; printf '<p>tdd</p>\n' >"$K/tdd.html"; printf 'status\n' >"$K/status.md"
  printf '# PR 1\n\nAdds the notes page.\n' >"$K/prs/pr-01.md"
  out="$(AW_DIR='' bash "$SCRIPT" start "$K")" || fail "packet: start r1"
  [ -f "$K/reviews/r1/plan-snapshot/prs/pr-01.md" ] && [ -f "$K/reviews/r1/plan-snapshot/tdd.html" ] || fail "packet: snapshot holds cards and pages"
  [ -e "$K/reviews/r1/plan-snapshot/packet.json" ] && fail "packet: packet.json is not reviewed"
  lenses_for "$K/reviews/r1" PASS PASS PASS PASS PASS
  consolidated "$K/reviews/r1/consolidated-review.md" PASS ""
  AW_DIR='' bash "$SCRIPT" finish "$K" 1 >/dev/null || fail "packet: finish r1"
  [ -f "$K/reviews/ledger.json" ] && [ -f "$K/reviews/consolidated-review.md" ] || fail "packet: ledger and latest under reviews/"
  printf 'Splits the write in two.\n' >>"$K/prs/pr-01.md"
  out="$(AW_DIR='' bash "$SCRIPT" start "$K")"
  echo "$out" | grep -q "^lens archReview run (diff touched arch)" || fail "packet: a card edit reruns arch, got: $out"
  echo "$out" | grep -q "^lens productReview carry" || fail "packet: product carries"
}

# packet_surfaces <name> <expected "a b"> <before-fn> <after-fn>: a packet in $T/<name>, round 1 from before-fn, round 2 from
# after-fn; round 2's surfaces.txt must equal the expected list. The functions write files into $K.
packet_surfaces() {
  local name="$1" want="$2" got
  K="$T/$name"; mkdir -p "$K/prs"; echo '{}' >"$K/packet.json"
  "$3"
  AW_DIR='' bash "$SCRIPT" start "$K" >/dev/null || { fail "$name: start r1"; return; }
  "$4"
  AW_DIR='' bash "$SCRIPT" start "$K" >/dev/null || { fail "$name: start r2"; return; }
  got="$(tr '\n' ' ' <"$K/reviews/r2/surfaces.txt" | sed 's/ $//')"
  [ "$got" = "$want" ] || fail "$name: surfaces are \"$got\", want \"$want\""
}

# A changed binary file has no ---/+++ lines; GNU diff prints "Binary files X and Y differ" (#5208).
test_a_changed_binary_file_still_has_its_surface() {
  setup
  # Both sides binary: the first card is binary from round 1, the second round changes its bytes.
  __bin_before() { printf '# Doc\n\nOne page.\n' >"$K/doc.md"; printf 'card\0\1\n' >"$K/prs/pr-01.md"; }
  __bin_after() { printf '# Doc\n\nOne page.\nShow the button.\n' >"$K/doc.md"; printf 'card\0\1\2\n' >"$K/prs/pr-01.md"; }
  packet_surfaces binary "arch design" __bin_before __bin_after
}

# GNU diff 3.10 quotes a path with a space: +++ "r2/plan-snapshot/engineering.md"<TAB>... (#5208).
test_a_quoted_header_path_keeps_its_surface() {
  setup
  local shim="$T/qshim"; mkdir -p "$shim"
  # The shim quotes the path of every ---/+++ file header, the way GNU diff 3.10 does for a path with a space. A removed "-- x"
  # line (printed "--- x") is inside a hunk, so it stays as it is.
  diff_shim "$shim" '/^(---|\+\+\+) / { k = index($0, "\t"); p = (k > 0) ? substr($0, 5, k - 5) : substr($0, 5); print substr($0, 1, 4) "\"" p "\"" ((k > 0) ? substr($0, k) : ""); next }'
  [ "$("$shim/diff" -ruN "$P" "$P"; echo "rc=$?")" = "rc=0" ] || fail "quoted: the shim prints something for two equal folders"
  printf '# Engineering\n\n-- old note\nOne process.\n' >"$P/engineering.md"
  rounds start "$P" >/dev/null || fail "quoted: start r1"
  printf '# Engineering\n\nOne process.\nMore words here.\n' >"$P/engineering.md"
  PATH="$shim:$PATH" rounds start "$P" >/dev/null || fail "quoted: start r2"
  grep -q '^+++ "' "$R/r2/plan.diff" || fail "quoted: the shim quoted the header"
  grep -q '^--- old note$' "$R/r2/plan.diff" || fail "quoted: the shim left the removed \"-- old note\" line alone"
  [ "$(tr '\n' ' ' <"$R/r2/surfaces.txt")" = "arch " ] || fail "quoted: surfaces are \"$(tr '\n' ' ' <"$R/r2/surfaces.txt")\", want \"arch \""
}

# A deleted file has +++ /dev/null; its surface comes from the old name.
test_a_deleted_file_keeps_its_surface() {
  setup
  __del_before() { printf '<p>tdd</p>\n' >"$K/tdd.html"; printf 'one\n' >"$K/doc.md"; }
  __del_after() { rm -f "$K/tdd.html"; }
  packet_surfaces deleted arch __del_before __del_after
}

# "\ No newline at end of file" sits inside a hunk without counting as a line. The marker here is mid-hunk, after the removed
# line, so a count that takes it for a line ends the hunk before the added keyword line and loses "design".
test_no_newline_marker_is_not_a_hunk_line() {
  setup
  __nn_before() { printf '<p>a</p>' >"$K/tdd.html"; }
  __nn_after() { printf '<p>a</p>\n<p>the dialog</p>\n' >"$K/tdd.html"; }
  packet_surfaces nonewline "arch design" __nn_before __nn_after
  grep -q '^\\' "$K/reviews/r2/plan.diff" || fail "nonewline: the diff holds the marker"
}

# A removed content line "-- x" prints as "--- x" inside a hunk; it is a line, not a file header.
test_a_removed_line_starting_with_dashes_is_not_a_header() {
  setup
  __dash_before() { printf 'intro\n-- hit the dialog\nend\n' >"$K/doc.md"; }
  __dash_after() { printf 'intro\nend\n' >"$K/doc.md"; }
  packet_surfaces dashes design __dash_before __dash_after
}

# An added line "++ x<TAB>1970-01-01" prints as "+++ x<TAB>1970-01-01" inside a hunk, the shape of an added file's GNU header. The
# busybox-style diff must leave it alone and still turn the header of a really added file into /dev/null (#5284).
test_an_added_line_shaped_like_an_epoch_header_stays() {
  setup; round1
  printf '++ x\t1970-01-01\n' >>"$P/plan.md"
  printf 'one\n' >"$P/design.md"
  rounds start "$P" >/dev/null || fail "epoch line: start r2"
  grep -qx "$(printf '+++ x\t1970-01-01')" "$R/r2/plan.diff" || fail "epoch line: the added line changed, got: $(grep '^+++ ' "$R/r2/plan.diff")"
  [ "${AW_TEST_BUSYBOX_DIFF:-}" != 1 ] || grep -qx -- '--- /dev/null' "$R/r2/plan.diff" || fail "epoch line: the added file's old side is not /dev/null"
}

test_finish_works_when_tmpdir_is_unwritable() {
  setup
  rounds start "$P" >/dev/null || fail "unwritable tmpdir: start failed"
  lenses_for "$R/r1" PASS NEEDS_WORK PASS PASS PASS
  consolidated "$R/r1/consolidated-review.md" NEEDS_WORK "| R1-01 | HIGH | arch | engineering.md | no lock | add one |"
  out="$(TMPDIR="$T/no-such-tmpdir" rounds finish "$P" 1 2>&1)" || fail "unwritable tmpdir: finish failed: $out"
  [ -f "$ROOT/ledger.json" ] || fail "unwritable tmpdir: no ledger"
  [ -z "$(find "$R/r1" -maxdepth 1 -name '.finish.*' 2>/dev/null)" ] || fail "unwritable tmpdir: temp dir left behind"
}

test_check_and_finish_accept_short_surface_lens_names() {
  setup
  rounds start "$P" >/dev/null || fail "short lens: start failed"
  lens "$R/r1/product-review.md" product PASS
  lens "$R/r1/arch-review.md" Arch NEEDS_WORK
  lens "$R/r1/design-review.md" design PASS
  lens "$R/r1/devex-review.md" devex PASS
  lens "$R/r1/security-review.md" security PASS
  consolidated "$R/r1/consolidated-review.md" NEEDS_WORK "| R1-01 | HIGH | arch | engineering.md | no lock | add one |"
  out="$(rounds finish "$P" 1 2>&1)" || fail "short lens: finish failed: $out"
  echo "$out" | grep -qx "lens productReview PASS" || fail "short lens: productReview not PASS: $out"
  echo "$out" | grep -qx "lens archReview NEEDS_WORK" || fail "short lens: archReview not NEEDS_WORK: $out"
  echo "$out" | grep -qx "lens planDesignReview PASS" || fail "short lens: planDesignReview not PASS: $out"
  echo "$out" | grep -qx "lens planDevexReview PASS" || fail "short lens: planDevexReview not PASS: $out"
  echo "$out" | grep -qx "lens cso PASS" || fail "short lens: cso not PASS: $out"
  lens "$T/wrong.md" security PASS
  rounds check "$T/wrong.md" --lens archReview 2>/dev/null && fail "short lens: wrong alias must still fail"
}

test_usage_and_missing_inputs_exit_2() {
  setup
  bash "$SCRIPT" >/dev/null 2>&1; [ $? = 2 ] || fail "usage: no args exits 2"
  bash "$SCRIPT" nope >/dev/null 2>&1; [ $? = 2 ] || fail "usage: unknown command exits 2"
  AW_DIR='' bash "$SCRIPT" start "$P" >/dev/null 2>&1; [ $? = 2 ] || fail "usage: an empty AW_DIR exits 2"
  rounds start "$T/missing" >/dev/null 2>&1; [ $? = 2 ] || fail "usage: a missing plan exits 2"
  rounds finish "$P" 4 >/dev/null 2>&1; [ $? = 2 ] || fail "usage: finishing a round never started exits 2"
  rounds converge "$P" >/dev/null 2>&1; [ $? = 2 ] || fail "usage: converge without --start exits 2"
  mkdir -p "$T/empty"
  rounds start "$T/empty" >/dev/null 2>&1; [ $? = 2 ] || fail "usage: a folder without plan files exits 2"
}

test_mission_stage_plan_lint_and_surface_tracking() {
  setup
  local PKT="$T/mission-pkt"
  mkdir -p "$PKT/prs" "$PKT/plan"
  echo '{}' >"$PKT/packet.json"
  printf '# TDD\n' >"$PKT/doc.md"
  printf '<html><body><section id="roi"><h2>ROI</h2></section></body></html>\n' >"$PKT/tdd.html"
  printf '# PR 1\n' >"$PKT/prs/pr-01.md"
  printf '# PR 2\n' >"$PKT/prs/pr-02.md"
  cat >"$PKT/plan/mission.json" <<'JSON'
{"schemaVersion":1,"goal":"Ship stages","cards":{"S1":"prs/pr-01.md","S2":"prs/pr-02.md"},"mergeSuggest":{"S1":"me","S2":"me"},"proofCriteria":[{"metric":"tests","baseline":"not proven","target":"holds at HEAD","kind":"objective"},{"metric":"Live delivery","baseline":"a","target":"b","kind":"objective","audit":"liveDelivery"},{"metric":"Sprawl","baseline":"a","target":"b","kind":"objective","audit":"sprawl"},{"metric":"Perf","baseline":"a","target":"b","kind":"objective","audit":"performance"}]}
JSON
  cat >"$PKT/plan/decisions.json" <<'JSON'
{"schemaVersion":1,"decisions":[{"id":"D1","text":"Wait for CI"}]}
JSON

  # 1. Missing proofOfCompletion.objective is rejected by rounds.sh start and rounds.sh lint
  cat >"$PKT/plan/tasks.json" <<'JSON'
{"schemaVersion":1,"workstreams":[{"id":"W1","title":"Core"}],"tasks":[
  {"id":"S1","workstream":"W1","title":"One","deps":[],"size":"S","writeScope":["src/a.cs"],"readSeeds":[],"acceptance":[],"budget":{}},
  {"id":"S2","workstream":"W1","title":"Two","deps":["S1"],"size":"S","writeScope":["src/b.cs"],"readSeeds":[],"acceptance":[],"budget":{"tokens":1000},"proofOfCompletion":{"objective":["dotnet test"]}}
]}
JSON
  local out rc=0
  out="$(AW_DIR='' bash "$SCRIPT" start "$PKT" 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] || fail "mission lint: missing objective proof should exit 1, got $rc: $out"
  echo "$out" | grep -q 'MISSION-PROOF-001' || fail "mission lint: should cite MISSION-PROOF-001, got: $out"

  # 2. Cycle is rejected by rounds.sh start
  cat >"$PKT/plan/tasks.json" <<'JSON'
{"schemaVersion":1,"workstreams":[{"id":"W1","title":"Core"}],"tasks":[
  {"id":"S1","workstream":"W1","title":"One","deps":["S2"],"size":"S","writeScope":["src/a.cs"],"readSeeds":[],"acceptance":[],"budget":{},"proofOfCompletion":{"objective":["dotnet test"]}},
  {"id":"S2","workstream":"W1","title":"Two","deps":["S1"],"size":"S","writeScope":["src/b.cs"],"readSeeds":[],"acceptance":[],"budget":{},"proofOfCompletion":{"objective":["dotnet test"]}}
]}
JSON
  rc=0; out="$(AW_DIR='' bash "$SCRIPT" start "$PKT" 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] || fail "mission lint: cycle should exit 1, got $rc"
  echo "$out" | grep -q 'PKT-GRAPH-002' || fail "mission lint: cycle should cite PKT-GRAPH-002, got: $out"

  # 3. Valid stage plan starts round 1, snapshots plan/tasks.json, and editing plan/tasks.json triggers arch surface in r2
  cat >"$PKT/plan/tasks.json" <<'JSON'
{"schemaVersion":1,"workstreams":[{"id":"W1","title":"Core"}],"tasks":[
  {"id":"S1","workstream":"W1","title":"One","deps":[],"size":"S","writeScope":["src/a.cs"],"readSeeds":[],"acceptance":[],"budget":{},"proofOfCompletion":{"objective":["dotnet test"]}},
  {"id":"S2","workstream":"W1","title":"Two","deps":["S1"],"size":"S","writeScope":["src/b.cs"],"readSeeds":[],"acceptance":[],"budget":{},"proofOfCompletion":{"objective":["dotnet test"]}}
]}
JSON
  AW_DIR='' bash "$SCRIPT" lint "$PKT" >/dev/null || fail "mission lint: valid packet failed lint"
  AW_DIR='' bash "$SCRIPT" start "$PKT" >/dev/null || fail "mission lint: valid packet failed start r1"
  [ -f "$PKT/reviews/r1/plan-snapshot/plan/tasks.json" ] || fail "mission lint: plan/tasks.json not snapshotted"
  lenses_for "$PKT/reviews/r1" PASS PASS PASS PASS PASS
  consolidated "$PKT/reviews/r1/consolidated-review.md" PASS ""
  AW_DIR='' bash "$SCRIPT" finish "$PKT" 1 >/dev/null || fail "mission lint: finish r1 failed"

  cat >"$PKT/plan/tasks.json" <<'JSON'
{"schemaVersion":1,"workstreams":[{"id":"W1","title":"Core"}],"tasks":[
  {"id":"S1","workstream":"W1","title":"One","deps":[],"size":"M","writeScope":["src/a.cs"],"readSeeds":[],"acceptance":[],"budget":{},"proofOfCompletion":{"objective":["dotnet test"]}},
  {"id":"S2","workstream":"W1","title":"Two","deps":["S1"],"size":"S","writeScope":["src/b.cs"],"readSeeds":[],"acceptance":[],"budget":{},"proofOfCompletion":{"objective":["dotnet test"]}}
]}
JSON
  out="$(AW_DIR='' bash "$SCRIPT" start "$PKT")" || fail "mission lint: start r2 failed"
  echo "$out" | grep -q '^lens archReview run (diff touched arch)' || fail "mission lint: editing plan/tasks.json should trigger archReview, got: $out"
  echo "$out" | grep -q '^lens planDesignReview carry' || fail "mission lint: design lens should carry on plan/tasks.json edit, got: $out"

  # 4. --shared-file allows concurrent stages sharing a listed append-only file in both lint and start
  cat >"$PKT/plan/tasks.json" <<'JSON'
{"schemaVersion":1,"workstreams":[{"id":"W1","title":"Core"}],"tasks":[
  {"id":"S1","workstream":"W1","title":"One","deps":[],"size":"S","writeScope":["src/Usage.cs"],"readSeeds":[],"acceptance":[],"budget":{},"proofOfCompletion":{"objective":["dotnet test"]}},
  {"id":"S2","workstream":"W1","title":"Two","deps":[],"size":"S","writeScope":["src/Usage.cs"],"readSeeds":[],"acceptance":[],"budget":{},"proofOfCompletion":{"objective":["dotnet test"]}}
]}
JSON
  rc=0; AW_DIR='' bash "$SCRIPT" lint "$PKT" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 1 ] || fail "mission lint: unlisted shared overlap should fail"
  AW_DIR='' bash "$SCRIPT" lint "$PKT" --shared-file "src/Usage.cs" >/dev/null || fail "mission lint: --shared-file should pass"
  AW_DIR='' bash "$SCRIPT" start "$PKT" --fresh --round 3 --shared-file "src/Usage.cs" >/dev/null || fail "mission start: --shared-file should pass"
}

for t in $(declare -F | awk '{print $3}' | grep '^test_'); do
  "$t"
done

if [ "$FAILURES" -gt 0 ]; then
  echo "$FAILURES failure(s)"
  exit 1
fi
# The same rows again with a busybox-style diff (#5203); the inner run prints its own verdict.
if [ "${AW_TEST_BUSYBOX_DIFF:-}" != 1 ]; then
  inner="$(AW_TEST_BUSYBOX_DIFF=1 bash "$0" 2>&1)" || { printf '%s\n' "$inner" | grep '^FAIL' ; echo "FAIL: the suite fails with a busybox-style diff"; exit 1; }
fi
echo "rounds.test.sh: all passed"
