#!/usr/bin/env bash
# tests/ui-checks/gh-1096-filter-zoom.sh — check for #1096 (half 1): searching the Context map for a term must show the matches.
# Expected: on the 612-node map, which opens on its area tiles, searching one feature ('Area 3', 1 of 12) shows the ranked list of
# matches (#3674 replaced the zoom-to-matches on maps above 60 nodes with that list).
# It imports the generated map (sindri-ui-fixture.sh context whole over: 12 features x 50 files): 'Area 3' is the label of exactly one
# node (feature:area3), while a file label such as 'File17.ts' is shared by all 12 features.
# It drives the REAL sindri-ui.
#   bash tests/ui-checks/gh-1096-filter-zoom.sh        exit 0 pass; 1 FAIL (one line on stderr); 2 the setup broke
# Env: CTXUX_OUT (screenshots; default a new temp dir), AW_SINDRI_UI (a built sindri-ui), SINDRI (a built sindri).
set -uo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/context-lib.sh"
ctx_init gh-1096-filter-zoom
ctx_start 1280 900

# The generated map as the next version; the page follows it (ux-c1-map-refresh.sh): wait for its size line to change.
before_size="$(ctx_text --type TextBlock --contains "links")"
[ -n "$before_size" ] || setup_fail "no size line before the import"
bash "$FIXTURE" context whole over >"$OUT/whole-over.log" 2>&1 || setup_fail "sindri-ui-fixture context whole over (see $OUT/whole-over.log)"
followed=0
for _ in $(seq 1 40); do
  size="$(ctx_text --type TextBlock --contains "links")"
  if [ -n "$size" ] && [ "$size" != "$before_size" ]; then followed=1; break; fi
  sleep 1
done
[ "$followed" = 1 ] || setup_fail "the page never followed the 612-node map (still '$before_size')"

shot before-filter

term="Area 3"
"$DRIVER" type --name "Ask a question" --value "$term" --replace >/dev/null 2>&1 || setup_fail "could not type into the search box"
"$DRIVER" key --chord Enter --name "Ask a question" >/dev/null 2>&1 || setup_fail "Enter in the search box was not accepted"
# A map this size opens on its area tiles, and a search there shows its matches as the ranked list (#3674), not as a zoomed canvas.
"$DRIVER" wait-for --type ListBox --name "Items of this feature, most linked first" --state visible --wait-ms 60000 >/dev/null 2>&1 \
  || fail "filtering to '$term' showed no list of matches"
"$DRIVER" wait-for --type TextBlock --contains "$term" --state visible --wait-ms 30000 >/dev/null 2>&1 || fail "the list of matches for '$term' does not name it"
shot after-filter
echo "PASS: filtering to '$term' listed the matches"
