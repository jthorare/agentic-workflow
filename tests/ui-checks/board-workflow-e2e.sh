#!/usr/bin/env bash
# tests/ui-checks/board-workflow-e2e.sh — real end-to-end UI-driven regression test for the Sindri Board + Workflow loop:
#   1. Boots a real temp-home Sindri control plane (loopback HTTP + Temporal + real BoardBindingDispatcher + real GraphWorkflow / board_card).
#   2. Creates a 6-column board (Backlog, To Do, In Progress, Drafts, In Review, Done), creates and activates two real workflows
#      bound to "To Do" and "In Progress" whose board_card node reads card.title + trigger.payload.title + trigger.payload.issueKey,
#      and adds a card in Backlog.
#   3. Launches the REAL sindri-ui app with AW_UI_DRIVER=1 and drives it via aw-ui-driver:
#      - Clicks primary Quick Action in Backlog ("Start -> To Do") -> verifies card lands in "To Do" (pure ordinal, never skipping to In Progress).
#      - Verifies the bound workflow on "To Do" dispatches with title + issueKey + cardId, reads card.title via board_card (no SND-GRAPH-133),
#        and renders its live/recent run status chip visibly on the card in sindri-ui.
#      - Advances the card ordinally from "To Do" -> "In Progress" via the UI -> verifies the "In Progress" bound workflow dispatches,
#        reads card.title, and renders its run status chip on the card.
#      - Toggles Hands-off via the UI -> verifies automation pauses cleanly.
#   4. Always cleans up sindri-ui and the temp control plane in trap EXIT.
#
# Usage: bash tests/ui-checks/board-workflow-e2e.sh
# Env:   BOARD_E2E_OUT (screenshots/logs dir), SINDRI (built sindri binary), AW_SINDRI_UI (built sindri-ui binary), AW_UI_DRIVER_BIN (built aw-ui-driver binary).
# Exit:  0 pass; 1 FAIL; 2 setup broke.
set -uo pipefail
unset TMUX

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
FIXTURE="$ROOT/scripts/sindri-ui-fixture.sh"
PROVE="$ROOT/scripts/sindri-prove.sh"
DRIVER="$ROOT/scripts/aw-ui-driver.sh"
TMP_ROOT="${TMPDIR:-/tmp}"

export AW_SINDRI_HOME
AW_SINDRI_HOME="$(mktemp -d "$TMP_ROOT/board-workflow-e2e-home-XXXXXX")" || exit 2
touch "$AW_SINDRI_HOME/.prover-scratch"
export AW_UI_DRIVER=1
export AW_UI_DRIVER_DIR
AW_UI_DRIVER_DIR="$(mktemp -d "$TMP_ROOT/board-workflow-e2e-driver-XXXXXX")" || exit 2
OUT="${BOARD_E2E_OUT:-$(mktemp -d "$TMP_ROOT/board-workflow-e2e-out-XXXXXX")}"
mkdir -p "$OUT" || exit 2

APP_WRAPPER_PID=""
setup_fail() { echo "board-workflow-e2e: setup failed: $*" >&2; exit 2; }
fail() { echo "FAIL: $*" >&2; exit 1; }
trap 'exit 2' USR1
timed_out() { echo "board-workflow-e2e: setup failed: aw-ui-driver $1 timed out after 60 s" >&2; kill -USR1 $$; exit 2; }

cleanup() {
  local app_pid=""
  if [ -f "$AW_UI_DRIVER_DIR/driver.json" ]; then
    app_pid="$(sed -n 's/.*"pid":\([0-9][0-9]*\).*/\1/p' "$AW_UI_DRIVER_DIR/driver.json")"
  fi
  if [ -n "$app_pid" ]; then kill "$app_pid" 2>/dev/null || true; fi
  if [ -n "$APP_WRAPPER_PID" ]; then kill "$APP_WRAPPER_PID" 2>/dev/null || true; fi
  bash "$FIXTURE" down >/dev/null 2>&1 || true
  local calls
  calls="$(bash "$FIXTURE" agent-calls 2>/dev/null)" || [ -z "$calls" ] || { echo "FAIL: board-workflow-e2e: an agent CLI was called (#5650; a stub answered): $calls" >&2; exit 1; }
}
trap cleanup EXIT

command -v jq >/dev/null 2>&1 || setup_fail "jq is needed"
command -v curl >/dev/null 2>&1 || setup_fail "curl is needed"

if [ -z "${SINDRI:-}" ] && [ -x "$ROOT/artifacts/bin/Aw.Sindri.Host/debug/sindri" ]; then
  export SINDRI="$ROOT/artifacts/bin/Aw.Sindri.Host/debug/sindri"
fi
if [ -z "${AW_SINDRI_UI:-}" ] && [ -x "$ROOT/artifacts/bin/Aw.Sindri.Ui.Desktop/debug/sindri-ui" ]; then
  export AW_SINDRI_UI="$ROOT/artifacts/bin/Aw.Sindri.Ui.Desktop/debug/sindri-ui"
fi
[ -n "${SINDRI:-}" ] || setup_fail "build Aw.Sindri.Host or set SINDRI first"
[ -x "${AW_SINDRI_UI:-}" ] || setup_fail "build Aw.Sindri.Ui.Desktop or set AW_SINDRI_UI first"

# Helper: human API call via sindri-prove.sh curl
api() {
  local out
  out="$(bash "$PROVE" curl "$@" 2>"$OUT/curl-last.err")" || {
    cat "$OUT/curl-last.err" >&2
    return 1
  }
  printf '%s' "$out"
}

# 1. Start the real control plane (loopback HTTP + Temporal)
bash "$FIXTURE" up >"$OUT/fixture-up.log" 2>&1 || setup_fail "sindri-ui-fixture up failed (see $OUT/fixture-up.log)"

# 2. Create 6-column board (default columns: Backlog, To Do, In Progress, Drafts, In Review, Done)
board_resp="$(api POST /sindri/boards '{"name":"Dogfood Board"}')" \
  || setup_fail "POST /sindri/boards failed"
BOARD_ID="$(printf '%s' "$board_resp" | jq -r '.board.id // empty')"
[ -n "$BOARD_ID" ] || setup_fail "no board id returned: $board_resp"
cols_check="$(printf '%s' "$board_resp" | jq -c '.board.columns')"
[ "$cols_check" = '["Backlog","To Do","In Progress","Drafts","In Review","Done"]' ] \
  || setup_fail "expected 6 default columns, got: $cols_check"

# 3. Create and activate two real workflows using board_card (reading card.title + trigger.payload.title + issueKey)
wf_todo_body='{
  "slug": "e2e-todo-design",
  "spec": {
    "version": 1,
    "name": "E2E To Do Design",
    "nodes": [
      {"id": "start", "type": "manual", "config": {}},
      {"id": "card", "type": "board_card", "config": {"cardId": "{{trigger.payload.cardId}}"}},
      {"id": "done", "type": "notify", "config": {"title": "Design {{card.title}}", "body": "Payload={{trigger.payload.title}} Key={{trigger.payload.issueKey}} Col={{card.column}}"}}
    ],
    "edges": [
      {"from": "start", "to": "card"},
      {"from": "card", "to": "done"}
    ]
  }
}'
api POST /sindri/workflows "$wf_todo_body" >/dev/null || setup_fail "create e2e-todo-design failed"
api POST /sindri/workflows/e2e-todo-design/activate '{"revision":1,"untestedOk":true}' >/dev/null || setup_fail "activate e2e-todo-design failed"

wf_prog_body='{
  "slug": "e2e-in-progress-build",
  "spec": {
    "version": 1,
    "name": "E2E In Progress Build",
    "nodes": [
      {"id": "start", "type": "manual", "config": {}},
      {"id": "card", "type": "board_card", "config": {"cardId": "{{trigger.payload.cardId}}"}},
      {"id": "done", "type": "notify", "config": {"title": "Build {{card.title}}", "body": "Key={{trigger.payload.issueKey}} Col={{card.column}}"}}
    ],
    "edges": [
      {"from": "start", "to": "card"},
      {"from": "card", "to": "done"}
    ]
  }
}'
api POST /sindri/workflows "$wf_prog_body" >/dev/null || setup_fail "create e2e-in-progress-build failed"
api POST /sindri/workflows/e2e-in-progress-build/activate '{"revision":1,"untestedOk":true}' >/dev/null || setup_fail "activate e2e-in-progress-build failed"

# 4. Bind workflows to "To Do" and "In Progress" on enter
api POST "/sindri/boards/$BOARD_ID/bindings" '{"column":"To Do","event":"enter","workflow":"e2e-todo-design"}' >/dev/null \
  || setup_fail "bind e2e-todo-design to To Do failed"
api POST "/sindri/boards/$BOARD_ID/bindings" '{"column":"In Progress","event":"enter","workflow":"e2e-in-progress-build"}' >/dev/null \
  || setup_fail "bind e2e-in-progress-build to In Progress failed"

# 5. Add a card in Backlog
card_resp="$(api POST /sindri/board-cards "$(jq -nc --arg b "$BOARD_ID" '{board:$b,title:"Fix board workflow dogfood",issueKey:"SIN-555",column:"Backlog"}')")" \
  || setup_fail "add Backlog card failed"
CARD_ID="$(printf '%s' "$card_resp" | jq -r '.card.id // empty')"
[ -n "$CARD_ID" ] || setup_fail "no card id returned: $card_resp"

# 6. Pre-select Work -> Board layout in preferences so the app opens straight onto the Board view
mkdir -p "$AW_SINDRI_HOME/ui"
printf '{"workLayout":"board","boardHubEnabled":true}\n' > "$AW_SINDRI_HOME/ui/preferences.json"

# 7. Start the REAL sindri-ui app with AW_UI_DRIVER=1
if [ "$(uname -s)" = "Darwin" ] || [ -n "${DISPLAY:-}" ]; then
  bash "$ROOT/scripts/sindri-ui-app.sh" >"$OUT/app.log" 2>&1 &
else
  xvfb-run -a bash "$ROOT/scripts/sindri-ui-app.sh" >"$OUT/app.log" 2>&1 &
fi
APP_WRAPPER_PID=$!

# Bounded driver helper (macOS may not have GNU timeout, use perl alarm fallback)
run_bounded() {
  local secs="$1"; shift
  if command -v timeout >/dev/null 2>&1; then
    timeout "$secs" "$@"
  else
    perl -e 'alarm shift; exec @ARGV' "$secs" "$@"
  fi
}

drv() {
  local rc
  run_bounded 60 "$DRIVER" "$@"
  rc=$?
  [ "$rc" != 124 ] && [ "$rc" != 142 ] || timed_out "$1"
  return "$rc"
}
nodes() {
  local out rc
  out="$(run_bounded 60 "$DRIVER" search "$@" --limit 1000 2>/dev/null)"; rc=$?
  [ "$rc" != 124 ] && [ "$rc" != 142 ] || timed_out search
  [ -n "$out" ] || out='{"matches":[]}'
  printf '%s' "$out"
}

drv ready --wait-ms 45000 >/dev/null 2>&1 || setup_fail "sindri-ui driver never answered (see $OUT/app.log)"
drv window --width 1440 --height 900 >/dev/null 2>&1 || true

# Helper: find visible node id by type and substring of name or text (matches projects-page.sh pattern)
find_id() { # $1 type (empty for any), $2 jq filter on .
  local type_arg=()
  [ -n "$1" ] && type_arg=(--type "$1")
  nodes "${type_arg[@]}" | jq -r "[.matches[] | select(.visible and ($2))][0].id // empty"
}

# Navigate to Work page (ListBoxItem in TopBar: "Work" or "Work, N items", NOT "Workflows"), then switch to Board view
work_id=""
for _ in $(seq 1 20); do
  work_id="$(find_id ListBoxItem '((.name // "") == "Work" or ((.name // "") | startswith("Work,")) or ((.name // "") | startswith("Work ")))')"
  [ -n "$work_id" ] && break
  sleep 0.5
done
[ -n "$work_id" ] || { drv screenshot --out "$OUT/fail-no-work-nav.png" >/dev/null 2>&1 || true; setup_fail "Work nav tab never appeared in TopBar"; }
drv click --node-id "$work_id" >/dev/null 2>&1 || setup_fail "could not click Work nav tab ($work_id)"

board_tab_id=""
for _ in $(seq 1 20); do
  board_tab_id="$(find_id Button '((.name // "") == "Board")')"
  [ -n "$board_tab_id" ] && break
  sleep 0.5
done
[ -n "$board_tab_id" ] || { drv screenshot --out "$OUT/fail-no-board-tab.png" >/dev/null 2>&1 || true; setup_fail "Board layout tab never appeared on Work page"; }
drv click --node-id "$board_tab_id" >/dev/null 2>&1 || setup_fail "could not click Board tab ($board_tab_id)"

# Wait for the card's Backlog primary quick action ("Start -> To Do") to appear in the UI tree
start_id=""
start_name=""
for _ in $(seq 1 30); do
  start_json="$(nodes --type Button | jq -c '[.matches[] | select(.visible and ((.name // "") | (startswith("Start ") and endswith("To Do"))))][0] // empty')"
  if [ -n "$start_json" ]; then
    start_id="$(printf '%s' "$start_json" | jq -r '.id')"
    start_name="$(printf '%s' "$start_json" | jq -r '.name')"
    break
  fi
  sleep 1
done
[ -n "$start_id" ] || { drv screenshot --out "$OUT/fail-no-start-btn.png" >/dev/null 2>&1; fail "Backlog card never showed ordinal 'Start -> To Do' button (see $OUT/fail-no-start-btn.png and $OUT/app.log)"; }
drv screenshot --out "$OUT/01-backlog.png" >/dev/null 2>&1 || true

# 8. Click "Start -> To Do" in the real UI -> MUST land in "To Do" (ordinal index + 1), NEVER jump to "In Progress"
drv click --node-id "$start_id" >/dev/null 2>&1 || fail "click on '$start_name' ($start_id) failed"

col_after_backlog=""
run_todo_status=""
for _ in $(seq 1 40); do
  board_state="$(api GET "/sindri/boards/$BOARD_ID" 2>/dev/null || true)"
  col_after_backlog="$(printf '%s' "$board_state" | jq -r --arg c "$CARD_ID" '.board.cards[] | select(.card.id == $c) | .card.column // empty')"
  run_todo_wf="$(printf '%s' "$board_state" | jq -r --arg c "$CARD_ID" '.board.cards[] | select(.card.id == $c) | .latestRun.workflow // empty')"
  run_todo_status="$(printf '%s' "$board_state" | jq -r --arg c "$CARD_ID" '.board.cards[] | select(.card.id == $c) | .latestRun.status // empty')"
  run_todo_err="$(printf '%s' "$board_state" | jq -r --arg c "$CARD_ID" '.board.cards[] | select(.card.id == $c) | .latestRun.error // empty')"
  if [ "$col_after_backlog" = "To Do" ] && [ "$run_todo_wf" = "e2e-todo-design" ] && [ "$run_todo_status" = "succeeded" ]; then
    break
  fi
  if [ "$run_todo_status" = "failed" ]; then
    drv screenshot --out "$OUT/fail-todo-run.png" >/dev/null 2>&1 || true
    fail "e2e-todo-design failed: $run_todo_err"
  fi
  sleep 0.5
done

[ "$col_after_backlog" = "To Do" ] || fail "expected Backlog -> To Do (ordinal), got '$col_after_backlog'"
[ "$run_todo_wf" = "e2e-todo-design" ] || fail "expected e2e-todo-design run on card, got '$run_todo_wf'"
[ "$run_todo_status" = "succeeded" ] || fail "expected e2e-todo-design to succeed, got '$run_todo_status' ($run_todo_err)"

# Verify the trigger payload stamped title + issueKey + cardId AND board_card resolved card.title on the real run
run_todo_id="$(printf '%s' "$board_state" | jq -r --arg c "$CARD_ID" '.board.cards[] | select(.card.id == $c) | .latestRun.runId')"
run_todo_detail="$(api GET "/sindri/workflow-runs/$run_todo_id")" || fail "GET /sindri/workflow-runs/$run_todo_id failed"
printf '%s' "$run_todo_detail" | jq -e '
  .trigger.payload.title == "Fix board workflow dogfood"
  and .trigger.payload.issueKey == "SIN-555"
  and ([.nodes[] | select(.node == "card") | .output.title == "Fix board workflow dogfood"] | any)
  and ([.nodes[] | select(.node == "done") | .input.title == "Design Fix board workflow dogfood"] | any)
' >/dev/null || fail "trigger.payload or board_card.title assertion failed: $run_todo_detail"

# Verify the inline run status chip (NOT the column header badge) is visibly rendered on the card in real sindri-ui
chip_todo=""
for _ in $(seq 1 20); do
  chip_todo="$(nodes | jq -r '[.matches[] | select(.visible) | .name // .text // empty | select((startswith("✓ ") or startswith("⚡ Running ")) and contains("e2e-todo-design"))][0] // empty')"
  [ -n "$chip_todo" ] && break
  sleep 0.5
done
[ -n "$chip_todo" ] || { drv screenshot --out "$OUT/fail-no-todo-chip.png" >/dev/null 2>&1; fail "inline workflow run chip for e2e-todo-design never appeared in UI tree"; }
drv screenshot --out "$OUT/02-todo-run-chip.png" >/dev/null 2>&1 || true

# 9. Advance card ordinally from "To Do" -> "In Progress" via the real UI (Quick Action chevron menu -> "Advance -> In Progress")
menu_id="$(find_id Button '((.name // "") == "More quick actions")')"
[ -n "$menu_id" ] || { drv screenshot --out "$OUT/fail-no-menu-btn.png" >/dev/null 2>&1; fail "could not find card Quick Action menu button"; }
drv click --node-id "$menu_id" >/dev/null 2>&1 || fail "could not open card Quick Action menu"
sleep 0.5
adv_id=""
for _ in $(seq 1 10); do
  adv_id="$(find_id MenuItem '(((.name // "") + " " + (.text // "")) | contains("In Progress"))')"
  [ -n "$adv_id" ] && break
  sleep 0.3
done
[ -n "$adv_id" ] || { drv screenshot --out "$OUT/fail-no-advance-menu.png" >/dev/null 2>&1; fail "Quick Action menu missing 'Advance -> In Progress'"; }
drv click --node-id "$adv_id" >/dev/null 2>&1 || fail "clicking Advance -> In Progress ($adv_id) failed"

col_after_todo=""
run_prog_status=""
for _ in $(seq 1 40); do
  board_state="$(api GET "/sindri/boards/$BOARD_ID" 2>/dev/null || true)"
  col_after_todo="$(printf '%s' "$board_state" | jq -r --arg c "$CARD_ID" '.board.cards[] | select(.card.id == $c) | .card.column // empty')"
  run_prog_wf="$(printf '%s' "$board_state" | jq -r --arg c "$CARD_ID" '.board.cards[] | select(.card.id == $c) | .latestRun.workflow // empty')"
  run_prog_status="$(printf '%s' "$board_state" | jq -r --arg c "$CARD_ID" '.board.cards[] | select(.card.id == $c) | .latestRun.status // empty')"
  run_prog_err="$(printf '%s' "$board_state" | jq -r --arg c "$CARD_ID" '.board.cards[] | select(.card.id == $c) | .latestRun.error // empty')"
  if [ "$col_after_todo" = "In Progress" ] && [ "$run_prog_wf" = "e2e-in-progress-build" ] && [ "$run_prog_status" = "succeeded" ]; then
    break
  fi
  if [ "$run_prog_status" = "failed" ]; then
    drv screenshot --out "$OUT/fail-prog-run.png" >/dev/null 2>&1 || true
    fail "e2e-in-progress-build failed: $run_prog_err"
  fi
  sleep 0.5
done

[ "$col_after_todo" = "In Progress" ] || fail "expected To Do -> In Progress, got '$col_after_todo'"
[ "$run_prog_wf" = "e2e-in-progress-build" ] || fail "expected e2e-in-progress-build run on card, got '$run_prog_wf'"
[ "$run_prog_status" = "succeeded" ] || fail "expected e2e-in-progress-build to succeed, got '$run_prog_status' ($run_prog_err)"

chip_prog=""
for _ in $(seq 1 20); do
  chip_prog="$(nodes | jq -r '[.matches[] | select(.visible) | .name // .text // empty | select((startswith("✓ ") or startswith("⚡ Running ")) and contains("e2e-in-progress-build"))][0] // empty')"
  [ -n "$chip_prog" ] && break
  sleep 0.5
done
[ -n "$chip_prog" ] || { drv screenshot --out "$OUT/fail-no-prog-chip.png" >/dev/null 2>&1; fail "inline workflow run chip for e2e-in-progress-build never appeared in UI tree"; }
drv screenshot --out "$OUT/03-in-progress-run-chip.png" >/dev/null 2>&1 || true

# 10. Toggle Hands-off via the Quick Action menu -> verify automation pauses cleanly
menu_id="$(find_id Button '((.name // "") == "More quick actions")')"
[ -n "$menu_id" ] || fail "could not find Quick Action menu button for Hands-off"
drv click --node-id "$menu_id" >/dev/null 2>&1 || fail "could not reopen Quick Action menu for Hands-off"
sleep 0.5
pause_id=""
for _ in $(seq 1 10); do
  pause_id="$(find_id MenuItem '(((.name // "") + " " + (.text // "")) | contains("Pause automation"))')"
  [ -n "$pause_id" ] && break
  sleep 0.3
done
[ -n "$pause_id" ] || { drv screenshot --out "$OUT/fail-no-pause-menu.png" >/dev/null 2>&1; fail "Quick Action menu missing Pause automation"; }
drv click --node-id "$pause_id" >/dev/null 2>&1 || fail "could not click Pause automation"

hands_off="false"
for _ in $(seq 1 20); do
  board_state="$(api GET "/sindri/boards/$BOARD_ID" 2>/dev/null || true)"
  hands_off="$(printf '%s' "$board_state" | jq -r --arg c "$CARD_ID" '.board.cards[] | select(.card.id == $c) | .card.handsOff')"
  [ "$hands_off" = "true" ] && break
  sleep 0.3
done
[ "$hands_off" = "true" ] || fail "card Hands-off did not turn on after Pause automation"
sleep 0.5
drv screenshot --out "$OUT/04-hands-off.png" >/dev/null 2>&1 || true

echo "PASS: real sindri-ui + control plane E2E passed: Backlog->To Do ('$chip_todo'), To Do->In Progress ('$chip_prog'), trigger.payload.title+issueKey & board_card.title verified, Hands-off paused (screenshots in $OUT)"
