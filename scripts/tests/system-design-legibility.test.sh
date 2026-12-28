#!/usr/bin/env bash
# skills/system-design/scripts/verify_page.mjs --checks-only (legibility.mjs) on the fixture pages in
# tests/fixtures/system-design/legibility/: a good page passes with its dense spec inside a deep-ref and a PR dialog; a
# paragraph over 80 words, a code-heavy paragraph, a 7-column table and too few visuals each fail with their own line;
# --warn-only prints them and exits 0; a deck needs 1 slide with a visual per 4 slides, the shareable TDD 1 visual per 4
# sections; the page skeleton and the shipped example story's pages pass; bad arguments exit 2.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SD="$DIR/../../skills/system-design"
FX="$DIR/../../tests/fixtures/system-design/legibility"
TMP="$(mktemp -d)"
trap 'find "$TMP" -delete 2>/dev/null || true' EXIT
fail() { echo "FAIL: $1"; exit 1; }
command -v node >/dev/null || { echo "SUITE SKIPPED: node missing"; exit 0; }
check() { node "$SD/scripts/verify_page.mjs" "$@" --checks-only; }

expect_finding() {  # <fixture> <kind> <message substring>
  local rc=0 out
  out="$(check "$FX/$1" 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] || fail "$1: expected exit 1, got $rc: $out"
  printf '%s' "$out" | has -F -e "legibility $2: $3" || fail "$1: expected a '$2' finding naming '$3', got: $out"
  [ "$(printf '%s\n' "$out" | grep -c '^legibility [a-z]*:')" -eq 1 ] || fail "$1: expected exactly one finding, got: $out"
}

test_good_page_passes() {
  local out
  out="$(check "$FX/good.html")" || fail "good.html should pass: $out"
  printf '%s' "$out" | has -F -e 'legibility ok: 3 paragraphs, longest 80 words, 2 visuals for 4 sections' || fail "good.html summary: $out"
  echo "PASS: test_good_page_passes"
}

test_each_gate_fails_its_fixture() {
  expect_finding long-paragraph.html paragraph '81 words (cap 80)'
  expect_finding code-wall.html code '27% of 15 words in <code> (cap 25%)'
  expect_finding wide-table.html table 'a table with 7 columns (cap 6)'
  expect_finding few-visuals.html visuals '1 visuals for 4 sections; need 2'
  expect_finding deck-few-visuals.html visuals '1 of 9 slides hold a visual; need 3'
  echo "PASS: test_each_gate_fails_its_fixture"
}

test_warn_only_prints_and_passes() {
  local out
  out="$(check "$FX/long-paragraph.html" --warn-only)" || fail "--warn-only should exit 0"
  printf '%s' "$out" | has -F -e 'legibility paragraph: 81 words' || fail "--warn-only should still print the finding"
  printf '%s' "$out" | has -F -e '(warn-only)' || fail "the summary should say warn-only"
  echo "PASS: test_warn_only_prints_and_passes"
}

test_deck_and_share_ratios() {
  check "$FX/deck-good.html" | has -F -e '2/8 slides with a visual' || fail "deck-good: 2 of 8 slides should pass"
  check "$FX/share-good.html" | has -F -e '2 visuals for 8 sections' || fail "share-good: 1 visual per 4 sections should pass"
  echo "PASS: test_deck_and_share_ratios"
}

test_shipped_templates_pass() {
  check "$SD/templates/page-skeleton.html" >/dev/null || fail "the page skeleton should pass its own gates"
  local p="$TMP/example"; mkdir -p "$p/share" "$p/diagrams"
  cp "$SD/templates/share-story.example.json" "$p/share/story.json"
  echo '<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"/>' >"$p/diagrams/plan.svg"
  python3 -I -B "$SD/scripts/build_share.py" "$p" >/dev/null || fail "the example story should build"
  check "$p/tdd-share.html" >/dev/null || fail "the example's tdd-share.html should pass"
  check "$p/deck.html" >/dev/null || fail "the example's deck.html should pass"
  echo "PASS: test_shipped_templates_pass"
}

test_bad_arguments_exit_2() {
  local rc=0
  node "$SD/scripts/verify_page.mjs" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 2 ] || fail "no arguments should exit 2, got $rc"
  rc=0; check "$TMP/nope.html" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 2 ] || fail "a missing page should exit 2, got $rc"
  rc=0; node "$SD/scripts/verify_page.mjs" "$FX/good.html" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 2 ] || fail "no out-dir without --checks-only should exit 2, got $rc"
  echo "PASS: test_bad_arguments_exit_2"
}

test_good_page_passes
test_each_gate_fails_its_fixture
test_warn_only_prints_and_passes
test_deck_and_share_ratios
test_shipped_templates_pass
test_bad_arguments_exit_2
