#!/usr/bin/env bash
# tests/ui-checks/board-e2e.sh — the end-to-end regression check of the boards (issue 5561, Track B). It drives the REAL binaries: `sindri serve`
# with its Temporal dev server, `sindri-ui` with the UI driver on (docs/csharp/ui-driver.md) and `aw-ui-driver`, against a guarded fixture home
# (scripts/sindri-ui-fixture.sh through scripts/sindri-prove.sh). The forge is the file-backed fake and the agents are the fixture's session
# files: no GitHub, Linear or model call is made, and nothing is spent (e2e-lib.sh drops the
# caller's keys, points Jev at a dead loopback port and puts stubs of codex, cursor-agent, agy, claude and gh first on PATH).
#
# Checks (each has its own card, so one red check does not hide the next; every check reads the screen AND the API):
#   c1 columns      the board `sindri board create` makes shows its six columns in order: Backlog, To Do, In Progress, Drafts, In Review, Done
#   c2 quick-walk   a card's primary quick action, clicked five times, walks it through all six columns in order
#   c3 auto-move    with Auto-move on (the settings panel's switch) and two `enter` bindings, a card that enters To Do ends in Drafts: the first
#                   workflow's success moves it to In Progress, which starts the second, whose success moves it to Drafts
#   c4 hands-off    "Pause automation" in a card's menu sets Hands-off; the card then enters To Do and no workflow starts for it, while a second
#                   card that enters To Do after it does get its run; "Resume automation" takes Hands-off back
#   c5 settle       a `board_settle` run the owner starts for a card whose pull request merged moves it to Done, archives it, and the board no
#                   longer shows it
#   c6 live-wall    Work -> Wall shows the fixture's 8 panes; "Waiting only" leaves the 2 asking ones; the filter leaves the one it names
#   c7 reviews      Reviews lists the fixture's open pull requests; opening one shows its review page with the changed file
#
#   c8 no-real-cli  the stubs of the agent CLIs and gh got only serve's three model-list probes, so nothing else asked for a real one; context-map-refresh and context-concept-scan are paused
#
#   bash tests/ui-checks/board-e2e.sh     exit 0 every check passed; 1 a check failed (one FAIL line each); 2 the setup broke
# Run it guarded, never bare (it starts an Xvfb, serve and Temporal): tests/ui-checks/run-e2e.sh, which is
#   scripts/run-test-guard.sh --timeout 900 -- bash tests/ui-checks/board-e2e.sh    plus the list of the pids the run started
# Env (run-e2e.sh sets them from this checkout's debug builds): SINDRI (sindri), AW_SINDRI_UI (sindri-ui), AW_UI_DRIVER_BIN (aw-ui-driver),
# AW_FORGE_FAKE (aw-forge-fake). CTXUX_OUT (screenshots, logs, pids.txt, results.txt; default a new temp dir).
# BOARD_E2E_FAIL_AT=<check id> fails that check on purpose (the cleanup proof's failed run).
set -uo pipefail
# shellcheck source=e2e-lib.sh
source "$(dirname "${BASH_SOURCE[0]}")/e2e-lib.sh"
e2e_init board-e2e

COLUMNS_JSON='["Backlog","To Do","In Progress","Drafts","In Review","Done"]'
BOARD_NAME="E2E board"
MERGED_PR=4          # the fixture PR whose stored record `reviews merged` flips (acme/api#4)
BOARD=""

# --- reading the screen ---------------------------------------------------------------------------------------------------------------------
# Every visible node, as the driver lists them.
screen() { d search --limit 100000 2> /dev/null; }

# The column a card is drawn in: the column's Border ("<name>, N cards") holds the card's Border (its title, plus ", Hands-off" when it is).
ui_column_of() {
  screen | jq -r --arg t "$1" '
    [.matches[] | select(.visible)] as $all
    | [$all[] | select(.type == "Border" and ((.name // "") | test("^.+, [0-9]+ cards?$")))] as $cols
    | (first($all[] | select(.type == "Border" and (.name == $t or ((.name // "") | startswith($t + ", ")))) | .id) // "") as $card
    | if $card == "" then "" else (first($cols[] | select(.id as $c | $card | startswith($c + "/")) | .name | sub(", [0-9]+ cards?$"; "")) // "") end'
}
ui_card_in() { [ "$(ui_column_of "$1")" = "$2" ]; }
ui_marks_hands_off() { [ -n "$(screen | jq -r --arg n "$1, Hands-off" 'first(.matches[] | select(.visible and .type == "Border" and .name == $n) | .id) // ""')" ]; }
ui_card_absent() { [ -z "$(ui_column_of "$1")" ]; }

# One field of a control inside a card: $1 card title, $2 the control's type, $3 its name, $4 the field (id, enabled).
ui_card_control() {
  screen | jq -r --arg t "$1" --arg type "$2" --arg n "$3" --arg f "$4" '
    [.matches[] | select(.visible)] as $all
    | (first($all[] | select(.type == "Border" and (.name == $t or ((.name // "") | startswith($t + ", ")))) | .id) // "") as $card
    | if $card == "" then "" else (first($all[] | select(.type == $type and .name == $n and (.id | startswith($card + "/"))) | .[$f] | tostring) // "") end'
}
ui_card_has_button() { [ -n "$(ui_card_control "$1" Button "$2" id)" ]; }
click_card_button() { # $1 card title, $2 button name
  local id
  wait_until 20 ui_card_has_button "$1" "$2" || return 1
  id="$(ui_card_control "$1" Button "$2" id)"
  d click --node-id "$id" > /dev/null 2>&1
}
# The card's menu ("More quick actions"), then the item whose text starts with $2.
click_card_menu() {
  click_card_button "$1" "More quick actions" || return 1
  d wait-for --type MenuItem --contains "$2" --state visible --wait-ms 10000 > /dev/null 2>&1 || return 1
  d click --type MenuItem --contains "$2" > /dev/null 2>&1
}
# A navigation tab: its name is the page, or the page and a count ("Reviews, 3 waiting on you").
nav() {
  local id
  id="$(d search --type ListBoxItem --limit 100 2> /dev/null | jq -r --arg p "$1" 'first(.matches[] | select(.visible and (.name == $p or ((.name // "") | startswith($p + ",")))) | .id) // ""')"
  [ -n "$id" ] && d click --node-id "$id" > /dev/null 2>&1
}
ui_columns() { screen | jq -c '[.matches[] | select(.visible and .type == "Border" and ((.name // "") | test("^.+, [0-9]+ cards?$"))) | .name | sub(", [0-9]+ cards?$"; "")]'; }
ui_columns_are() { [ "$(ui_columns)" = "$1" ]; }
wall_titles() { d search --name PaneTitle --limit 200 2> /dev/null | jq -c '[.matches[] | select(.visible) | .text] | sort'; }
wall_titles_are() { [ "$(wall_titles)" = "$1" ]; }
wall_count_is() { [ "$(wall_titles | jq 'length')" = "$1" ]; }
review_row_id() { d search --type Button --limit 5000 2> /dev/null | jq -r --arg pr "$1" 'first(.matches[] | select(.visible and ((.name // "") | contains($pr + ","))) | .id) // ""'; }
# The review page's title: a visible TextBlock inside ReviewPageRoot (its automation name is the title itself, so it is found by its text).
review_page_titled() {
  [ -n "$(screen | jq -r --arg t "$1" '
    [.matches[] | select(.visible)] as $all
    | (first($all[] | select(.name == "ReviewPageRoot") | .id) // "") as $page
    | if $page == "" then "" else (first($all[] | select(.type == "TextBlock" and (.id | startswith($page + "/")) and ((.text // "") | contains($t))) | .id) // "") end')" ]
}
screen_text_with() { screen | jq -r --arg t "$1" 'first(.matches[] | select(.visible and ((.text // "") | contains($t))) | .text) // ""'; }
screen_has_text() { [ -n "$(screen_text_with "$1")" ]; }
has_review_row() { [ -n "$(review_row_id "$1")" ]; }

# --- reading and writing through the API --------------------------------------------------------------------------------------------------
card_field() { prove_get "/sindri/board-cards/$1" | jq -r "$2"; }
card_in() { [ "$(card_field "$1" .card.column)" = "$2" ]; }
card_hands_off_is() { [ "$(card_field "$1" .card.handsOff)" = "$2" ]; }
card_run_links() { card_field "$1" '[.links[] | select(.kind == "run")] | length'; }
card_has_run() { [ "$(card_run_links "$1")" -ge 1 ] 2> /dev/null; }
board_auto_move_is() { [ "$(prove_get "/sindri/boards/$BOARD" | jq -r .board.board.autoMove)" = "$1" ]; }
add_card() { # $1 title, $2 local key, $3 column
  prove_post /sindri/board-cards "$(jq -cn --arg b "$BOARD" --arg t "$1" --arg k "$2" --arg c "$3" '{board: $b, title: $t, localKey: $k, column: $c}')" | jq -r '.card.id // empty'
}
make_workflow() { # $1 slug, $2 the spec JSON
  printf '%s\n' "$2" > "$OUT/$1.json"
  human wf create "$1" --file "$OUT/$1.json" --json | jq -e '.slug' > /dev/null 2>&1 || setup_fail "wf create $1"
  human wf activate "$1" --json | jq -e '.slug' > /dev/null 2>&1 || setup_fail "wf activate $1"
}
stage_spec() { jq -cn --arg n "$1" '{version: 1, name: $n, nodes: [{id: "start", type: "manual", config: {}}, {id: "tell", type: "notify", config: {title: ($n + " ran for {{trigger.payload.cardId}}")}}], edges: [{from: "start", to: "tell"}]}'; }
bind() { # $1 column, $2 workflow, $3 outcome destination
  prove_post "/sindri/boards/$BOARD/bindings" "$(jq -cn --arg c "$1" --arg w "$2" --arg o "$3" '{column: $c, event: "enter", workflow: $w, outcomeDestination: $o}')" | jq -e '.binding.id' > /dev/null 2>&1 \
    || setup_fail "the binding $1 -> $2"
}
run_status() { human wf run-show "$1" --json | jq -r '.status // empty'; }
run_ended() { case "$(run_status "$1")" in "" | running | queued | started) return 1 ;; *) return 0 ;; esac; }
runs_of() { human wf runs "$1" --json | jq -c '[.runs[] | .status]'; }

# --- the checks -----------------------------------------------------------------------------------------------------------------------------
c1_columns() {
  local ui api
  api="$(prove_get "/sindri/boards/$BOARD" | jq -c .board.board.columns)"
  [ "$api" = "$COLUMNS_JSON" ] || { miss "the API says the board's columns are $api"; return 1; }
  wait_until 20 ui_columns_are "$COLUMNS_JSON" || { ui="$(ui_columns)"; miss "the board draws the columns $ui, not $COLUMNS_JSON"; return 1; }
}

c2_quick_walk() {
  local card="E2E walk card" id step label target moves
  id="$(add_card "$card" e2e-walk Backlog)"
  [ -n "$id" ] || { miss "could not add the card"; return 1; }
  wait_until 20 ui_card_in "$card" Backlog || { miss "the new card is not drawn in Backlog (it is in '$(ui_column_of "$card")')"; return 1; }
  for step in "Start Design →|To Do" "Start Build →|In Progress" "Move to Drafts →|Drafts" "Advance → In Review|In Review" "Advance → Done|Done"; do
    label="${step%%|*}"; target="${step##*|}"
    click_card_button "$card" "$label" || { miss "the card in '$(ui_column_of "$card")' has no quick action '$label'"; return 1; }
    wait_until 20 card_in "$id" "$target" || { miss "after '$label' the API has the card in '$(card_field "$id" .card.column)', not '$target'"; return 1; }
    wait_until 20 ui_card_in "$card" "$target" || { miss "after '$label' the board draws the card in '$(ui_column_of "$card")', not '$target'"; return 1; }
  done
  moves="$(card_field "$id" '[.history[] | select(.change == "moved" and .actor == "human:ui") | .column] | join(" > ")')"
  [ "$moves" = "To Do > In Progress > Drafts > In Review > Done" ] || { miss "the card's history has the moves '$moves'"; return 1; }
}

c3_auto_move() {
  local card="E2E chain card" id
  d click --type ToggleButton --name "Board workflows and settings" > /dev/null 2>&1 || { miss "no board settings button"; return 1; }
  d wait-for --type ToggleSwitch --name "Auto-move" --state visible --wait-ms 10000 > /dev/null 2>&1 || { miss "the settings panel has no Auto-move switch"; return 1; }
  d click --type ToggleSwitch --name "Auto-move" > /dev/null 2>&1 || { miss "could not turn Auto-move on"; return 1; }
  wait_until 20 board_auto_move_is true || { miss "the Auto-move switch did not turn the board's autoMove on"; return 1; }
  d click --type ToggleButton --name "Board workflows and settings" > /dev/null 2>&1 || true
  id="$(add_card "$card" e2e-chain Backlog)"
  [ -n "$id" ] || { miss "could not add the card"; return 1; }
  click_card_button "$card" "Start Design →" || { miss "the card has no 'Start Design →' quick action"; return 1; }
  wait_until 20 card_has_run "$id" || { miss "entering To Do started no workflow for the card (it is in '$(card_field "$id" .card.column)')"; return 1; }
  wait_until 60 card_in "$id" Drafts \
    || { miss "the card stopped in '$(card_field "$id" .card.column)' with $(card_run_links "$id") run(s); e2e-stage-a runs $(runs_of e2e-stage-a), e2e-stage-b runs $(runs_of e2e-stage-b): it never reached Drafts"; return 1; }
  [ "$(card_run_links "$id")" = 2 ] || { miss "the card reached Drafts with $(card_run_links "$id") run link(s), not 2"; return 1; }
  wait_until 20 ui_card_in "$card" Drafts || { miss "the board draws the card in '$(ui_column_of "$card")', not Drafts"; return 1; }
}

c4_hands_off() {
  local card="E2E hands card" other="E2E sentinel card" id other_id
  id="$(add_card "$card" e2e-hands Backlog)"
  other_id="$(add_card "$other" e2e-sentinel Backlog)"
  [ -n "$id" ] && [ -n "$other_id" ] || { miss "could not add the cards"; return 1; }
  click_card_menu "$card" "Pause automation" || { miss "the card's menu has no 'Pause automation'"; return 1; }
  wait_until 20 card_hands_off_is "$id" true || { miss "'Pause automation' did not set the card hands-off"; return 1; }
  wait_until 20 ui_marks_hands_off "$card" \
    || { miss "the board does not mark the card Hands-off"; return 1; }
  # The owner moves the hands-off card into the bound column: the move is the owner's and is allowed, the workflow is automation and is not.
  click_card_menu "$card" "Advance → To Do" || { miss "the hands-off card's menu has no 'Advance → To Do'"; return 1; }
  wait_until 20 card_in "$id" "To Do" || { miss "the owner's move of the hands-off card did not land (it is in '$(card_field "$id" .card.column)')"; return 1; }
  # A card moved in after it gets its run: by then the hands-off card's dispatch was decided, so "no run" is not just "not yet".
  click_card_button "$other" "Start Design →" || { miss "the second card has no 'Start Design →' quick action"; return 1; }
  wait_until 30 card_has_run "$other_id" || { miss "the second card got no workflow run, so the hands-off card's missing run proves nothing"; return 1; }
  [ "$(card_run_links "$id")" = 0 ] || { miss "a workflow started for the hands-off card ($(card_run_links "$id") run link(s))"; return 1; }
  card_in "$id" "To Do" || { miss "the hands-off card moved on to '$(card_field "$id" .card.column)'"; return 1; }
  [ "$(ui_card_control "$card" Button "Design" enabled)" = false ] || { miss "the hands-off card's primary quick action 'Design' is not disabled"; return 1; }
  click_card_menu "$card" "Resume automation" || { miss "the hands-off card's menu has no 'Resume automation'"; return 1; }
  wait_until 20 card_hands_off_is "$id" false || { miss "'Resume automation' did not clear hands-off"; return 1; }
}

c5_settle() {
  local card="E2E settle card" id run status
  id="$(add_card "$card" e2e-settle "In Review")"
  [ -n "$id" ] || { miss "could not add the card"; return 1; }
  human board card link "$id" --pr "acme/api#$MERGED_PR" --primary --json | jq -e '.card.primaryPr' > /dev/null 2>&1 || { miss "could not link acme/api#$MERGED_PR to the card"; return 1; }
  wait_until 20 ui_card_in "$card" "In Review" || { miss "the card is not drawn in In Review before the settle (it is in '$(ui_column_of "$card")')"; return 1; }
  run="$(human wf run e2e-settle --payload "$(jq -cn --arg c "$id" '{cardId: $c}')" --json | jq -r '.run // empty')"
  [ -n "$run" ] || { miss "wf run e2e-settle started no run"; return 1; }
  wait_until 60 run_ended "$run" || { miss "the settle run $run did not end in 60 s"; return 1; }
  status="$(run_status "$run")"
  [ "$status" = succeeded ] || { miss "the settle run ended $status: $(human wf run-show "$run" --json | jq -r '.error // empty')"; return 1; }
  [ "$(card_field "$id" .card.column)" = Done ] || { miss "after the settle the card is in '$(card_field "$id" .card.column)', not Done"; return 1; }
  [ "$(card_field "$id" .card.archived)" = true ] || { miss "after the settle the card is not archived (archived: $(card_field "$id" .card.archived))"; return 1; }
  wait_until 20 ui_card_absent "$card" || { miss "the board still draws the archived card, in '$(ui_column_of "$card")'"; return 1; }
}

c6_live_wall() {
  local waiting='["wall/api-retries","wall/ws-cap-guard"]'
  d click --type Button --name Wall > /dev/null 2>&1 || { miss "Work has no Wall button"; return 1; }
  d wait-for --name WallSummaryText --state textContains --expect-text "8 panes" --wait-ms 30000 > /dev/null 2>&1 \
    || { miss "the wall's summary never said 8 panes (it says '$(d search --name WallSummaryText 2> /dev/null | jq -r '.matches[0].text // empty')')"; return 1; }
  wait_until 20 wall_count_is 8 || { miss "the wall draws $(wall_titles | jq length) pane(s), not 8: $(wall_titles)"; return 1; }
  d click --type ToggleButton --name "Show waiting panes only" > /dev/null 2>&1 || { miss "no 'Waiting only' toggle"; return 1; }
  wait_until 20 wall_titles_are "$waiting" || { miss "'Waiting only' leaves $(wall_titles), not the two asking panes $waiting"; return 1; }
  d click --type ToggleButton --name "Show waiting panes only" > /dev/null 2>&1
  wait_until 20 wall_count_is 8 || { miss "turning 'Waiting only' off did not bring the 8 panes back: $(wall_titles)"; return 1; }
  d type --type TextBox --name "Filter live wall panes" --value "board-radar" --replace > /dev/null 2>&1 || { miss "no wall filter box"; return 1; }
  wait_until 20 wall_titles_are '["wall/board-radar"]' || { miss "the filter 'board-radar' leaves $(wall_titles)"; return 1; }
  d type --type TextBox --name "Filter live wall panes" --value "" --replace > /dev/null 2>&1
  wait_until 20 wall_count_is 8 || { miss "clearing the filter did not bring the 8 panes back: $(wall_titles)"; return 1; }
  d click --type Button --name Board > /dev/null 2>&1 || true
}

c7_reviews() {
  local pr id
  nav Reviews || { miss "no Reviews tab"; return 1; }
  d wait-for --name ReviewsSubLine --state textContains --expect-text "fx-viewer" --wait-ms 30000 > /dev/null 2>&1 || { miss "the Reviews page never said who it reads as"; return 1; }
  for pr in "acme/api#1" "acme/api#2" "acme/api#3"; do
    wait_until 30 has_review_row "$pr" || { miss "Reviews has no row for $pr"; return 1; }
  done
  ! has_review_row "acme/api#$MERGED_PR" || { miss "Reviews still lists the merged acme/api#$MERGED_PR as open"; return 1; }
  id="$(review_row_id "acme/api#1")"
  d click --node-id "$id" > /dev/null 2>&1 || { miss "could not open the row of acme/api#1"; return 1; }
  d wait-for --name ReviewDiffFile --state textEquals --expect-text "src/Sync.cs" --wait-ms 30000 > /dev/null 2>&1 || { miss "the review page of acme/api#1 does not show its changed file src/Sync.cs"; return 1; }
  # The guide's line names who triaged the files. With no model reachable it is the rules ("Heuristic triage"), never "Triaged by <model>".
  wait_until 30 screen_has_text "Heuristic triage" || { miss "the review guide does not say 'Heuristic triage': a model may have been asked ('$(screen_text_with "riag")')"; return 1; }
  wait_until 20 review_page_titled "Add a retry budget to sync" || { miss "the review page's title is not the pull request's 'Add a retry budget to sync'"; return 1; }
}

# The built-in services that ask an agent CLI and have no profile key to stop it: the map cleanup and the concept scan.
MODEL_SERVICES="context-map-refresh context-concept-scan"
service_paused() { prove_get /sindri/services | jq -e --arg n "$1" 'any(.. | objects; .name? == $n and .paused == true)' > /dev/null; }

no_job_running() { prove_get '/sindri/jobs?state=running' | jq -e '.jobs | length == 0' > /dev/null; }

c8_no_real_cli() {
  local odd name
  for name in $MODEL_SERVICES; do service_paused "$name" || { miss "the service $name is not paused: its next job asks an agent CLI"; return 1; }; done
  # A job that is still running can still ask an agent CLI, so the calls are read after the last one ended.
  wait_until 90 no_job_running || { miss "a job still runs after 90 s: $(prove_get '/sindri/jobs?state=running' | jq -r '[.jobs[].kind] | unique | join(", ")')"; return 1; }
  odd="$(e2e_cli_calls_ok)" || { miss "the stub CLIs got other calls than the three known probes: $(printf '%s' "$odd" | cut -c1-160 | tr '\n' ';')"; return 1; }
}

# --- setup ----------------------------------------------------------------------------------------------------------------------------------
[ -n "${SINDRI:-}" ] || setup_fail "SINDRI is not set (a built sindri; tests/ui-checks/run-e2e.sh sets it)"
[ -n "${AW_FORGE_FAKE:-}" ] || setup_fail "AW_FORGE_FAKE is not set (a built aw-forge-fake; tests/ui-checks/run-e2e.sh sets it)"
[ -n "${AW_UI_DRIVER_BIN:-}" ] || setup_fail "AW_UI_DRIVER_BIN is not set (a built aw-ui-driver; tests/ui-checks/run-e2e.sh sets it)"

fixture() { # $1 log name, then the fixture verb: every verb that starts or restarts serve is followed by a ledger entry for the new processes
  local log="$OUT/fixture-$1.log"
  shift
  bash "$FIXTURE" "$@" > "$log" 2>&1 || setup_fail "sindri-ui-fixture $* (see $log)"
  e2e_record_serve
}
fixture up up
# Three things ask the first agent CLI that answers, and c8 checks that none does:
#   - the cleanup of the map's proposals (CleanMapService). No profile key stops it, so the service that starts the builds every minute is paused. Only a
#     service that the profile names can be paused, and the pause is a ledger event, so it holds over every later restart. The suite imports its map.
#   - the concept scan of each new map version (ScanConceptsService). No profile key stops it either: paused the same way.
#   - labeling (context.labeling, on by default): off, should a build ever run. `reviews up` takes a context: block only with the fixture's own sources in
#     it (projects_profile), so they are written here too.
profile="$AW_SINDRI_HOME/profile/profile.yaml"
awk '{print} /^user:/ {print "context:\n  labeling: { enabled: false }\n  sources:\n    linear: { teams: [SPL] }\n    github: { repos: [acme/api, acme/web] }"}
  /^  heartbeat:/ {print "  context-map-refresh: { every: 24h }\n  context-concept-scan: { every: 24h }"}' "$profile" > "$OUT/profile.yaml" \
  && cp "$OUT/profile.yaml" "$profile" && bash "$PROVE" profile validate > "$OUT/profile-validate.log" 2>&1 || setup_fail "could not turn the map's model calls off in $profile"
pause_model_services() { # again until the saved profile is live
  local name
  for name in $MODEL_SERVICES; do human services pause "$name" >> "$OUT/pause-services.log"; service_paused "$name" || return 1; done
}
wait_until 30 pause_model_services || setup_fail "could not pause $MODEL_SERVICES (see $OUT/pause-services.log)"
fixture context context up
fixture reviews reviews up
fixture wall wall up
fixture merged reviews merged "$MERGED_PR"
e2e_snapshot

BOARD="$(human board create "$BOARD_NAME" --json | jq -r '.board.id // empty')"
[ -n "$BOARD" ] || setup_fail "board create gave no board id"

e2e_app_start 1680 1000
nav Work || setup_fail "no Work tab"
d click --type Button --name Board > /dev/null 2>&1 || setup_fail "Work has no Board button"
d wait-for --name BoardSidebarBoards --state visible --wait-ms 30000 > /dev/null 2>&1 || setup_fail "the board sidebar never showed"
side="$(d search --type Button --limit 5000 2> /dev/null | jq -r --arg n "$BOARD_NAME" 'first(.matches[] | select(.visible and (.name == $n or ((.name // "") | startswith($n + ",")))) | .id) // ""')"
[ -n "$side" ] || setup_fail "the sidebar does not list '$BOARD_NAME'"
d click --node-id "$side" > /dev/null 2>&1 || setup_fail "could not open '$BOARD_NAME'"
d wait-for --name BoardName --state textEquals --expect-text "$BOARD_NAME" --wait-ms 30000 > /dev/null 2>&1 || setup_fail "the board strip never showed '$BOARD_NAME'"

check c1 "the six columns" c1_columns
check c2 "quick actions walk a card through the six columns" c2_quick_walk

# The bindings come after c2: a bound column's primary quick action runs its workflow, and c2 is about the plain moves.
make_workflow e2e-stage-a "$(stage_spec "E2E stage A")"
make_workflow e2e-stage-b "$(stage_spec "E2E stage B")"
make_workflow e2e-settle '{"version":1,"name":"E2E settle","nodes":[{"id":"start","type":"manual","config":{}},{"id":"settle","type":"board_settle","config":{"cardId":"{{trigger.payload.cardId}}"}}],"edges":[{"from":"start","to":"settle"}]}'
bind "To Do" e2e-stage-a "In Progress"
bind "In Progress" e2e-stage-b "Drafts"

check c3 "auto-move chains two bound workflows" c3_auto_move
check c4 "hands-off stops automation for one card" c4_hands_off
check c5 "board_settle archives a merged card" c5_settle
check c6 "the Live Wall" c6_live_wall
check c7 "Reviews" c7_reviews
check c8 "no real agent CLI or gh is run" c8_no_real_cli
shot final
e2e_finish
