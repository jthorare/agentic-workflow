# Auto-fill a board

A scheduled starter template that keeps a Sindri board's working columns filled up to a target concurrency, with no model calls.

Template name: `board-auto-fill`.

## What it does

1. `tick` (`schedule`) runs every 5 minutes (`*/5 * * * *`) in the machine's local timezone. `concurrency` is `one-per-workflow` so two ticks never double-move a card.
2. `busy` (`board_list_cards`) counts cards in the configured busy columns (default `["In Progress"]`). Hands-off cards in those columns still count toward concurrency.
3. `backlog` (`board_list_cards`) reads the waiting queue column (default `"Backlog"`), ordered longest unchanged first. `firstCardId` automatically skips hands-off cards.
4. `room` (`condition`) checks `busy.count < 3 and exists(backlog.firstCardId)`.
5. `move` (`board_card_move`) moves `{{backlog.firstCardId}}` into the target column (default `"In Progress"`), which starts whatever skill or workflow that column runs.

## Configure and activate

Create a workflow from the starter, replace `REPLACE_BOARD_ID` with your board's ID (for example `brd_0000000000000001` or `repo:owner:name`), and tune the busy columns, target column and concurrency cap for your board's layout (such as `["In Progress"]`, `["Fix", "Build"]`, or `["Build", "Review"]`).

```bash
sindri wf create board-fill --template board-auto-fill
sindri wf edit board-fill --base 1 --ops '[
  {"op":"set_config","node":"busy","path":"board","value":"brd_0000000000000001"},
  {"op":"set_config","node":"busy","path":"columns","value":["Fix","Build"]},
  {"op":"set_config","node":"backlog","path":"board","value":"brd_0000000000000001"},
  {"op":"set_config","node":"room","path":"when","value":"busy.count < 5 and exists(backlog.firstCardId)"},
  {"op":"set_config","node":"move","path":"column","value":"Build"}
]'
sindri wf validate --slug board-fill --revision 2
sindri wf test board-fill --revision 2
sindri wf activate board-fill --revision 2
```

- `sindri wf test` reads the real board (`board_list_cards` is read-only) and records the move as a "would have" row without moving any card.
- Leaving `REPLACE_BOARD_ID` unedited fails with `SND-BOARD-404` instead of touching another board.
- Naming a column that does not exist on the board fails the step loudly instead of counting `0` on every tick.

## Guardrails

- **Hands-off cards**: `busy.count` includes hands-off cards so the workflow never exceeds concurrency; `backlog.firstCardId` skips hands-off cards so one at the front of `Backlog` never stalls the queue or fails `board_card_move` (`SND-BOARD-003`).
- **Loop prevention**: a card sent back to `Backlog` by a workflow moves forward again when picked, but a column it already entered starts nothing until a person moves it.
- **No silent overload**: a card stuck in a busy column (for example when its agent could not start) still counts as busy. Check the board if auto-fill stops pulling new cards.

## Recipe spec

```json
{
  "version": 1,
  "name": "Auto-fill a board",
  "concurrency": "one-per-workflow",
  "nodes": [
    { "id": "tick", "type": "schedule", "title": "Every 5 minutes", "config": { "cron": "*/5 * * * *", "timezone": "UTC" } },
    { "id": "busy", "type": "board_list_cards", "title": "Count busy cards", "config": { "board": "REPLACE_BOARD_ID", "columns": ["In Progress"] } },
    { "id": "backlog", "type": "board_list_cards", "title": "Find next Backlog card", "config": { "board": "REPLACE_BOARD_ID", "column": "Backlog" } },
    { "id": "room", "type": "condition", "title": "Room for another card?", "config": { "when": "busy.count < 3 and exists(backlog.firstCardId)" } },
    { "id": "move", "type": "board_card_move", "title": "Move next card forward", "config": { "cardId": "{{backlog.firstCardId}}", "column": "In Progress" } }
  ],
  "edges": [
    { "from": "tick", "to": "busy" },
    { "from": "busy", "to": "backlog" },
    { "from": "backlog", "to": "room" },
    { "from": "room", "output": "true", "to": "move" }
  ]
}
```
