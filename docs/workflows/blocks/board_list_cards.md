# `board_list_cards`

Counts and lists the cards on a Sindri board. A schedule reads it to see how many cards are busy and which card is next, with no model. The step reads the same cards as `board_card` and never writes, so a test run reads the real board.

| Config | Type | Meaning |
|---|---|---|
| `board` | text | Board id (`brd_...`) or a reference to one. |
| `column` | text, optional | Only the cards in this column. |
| `columns` | list of text, optional | Only the cards in these columns. Set `column` or `columns`, not both. |

Without `column` and `columns` the step reads every column. Upper and lower case don't matter. The step fails when the board has no column of that name, because a misspelt column would count 0 at every tick.

| Output | Type | Meaning |
|---|---|---|
| `count` | number | How many cards match, also when `cards` holds fewer. |
| `cards` | array | The cards as `{id, title, column, issueKey, primaryPr}`, the longest unchanged first. |
| `firstCardId` | string? | The first card that is not hands-off, or null when there is none. |

- A card's age counts from its last change: a move, a new title or a new pull request makes it the newest.
- `cards` stops at 48 KB, because a later step can't read an output that was cut at 64 KB.
- `count` includes hands-off cards. `firstCardId` skips them, because `board_card_move` refuses them.
- A card that a workflow sent back to `Backlog` can be `firstCardId`. `board_card_move` moves it, but a column it already entered starts nothing until a person moves the card.
- A card in a busy column counts as busy, also when its agent could not start. Look at the board when a schedule stops moving cards.
- Removed and archived cards are not listed.

This schedule keeps ten cards busy. Every five minutes it moves one card from `Backlog` to `Build` while fewer than ten are in `Build` or `Review`. Use the names of your board's columns. You can also start from the built-in `board-auto-fill` starter template (`sindri wf create <slug> --template board-auto-fill`; see [Auto-fill a board](../board-auto-fill.md)).

```json
{
  "version": 1, "name": "Keep ten builders busy", "concurrency": "one-per-workflow",
  "nodes": [
    { "id": "tick", "type": "schedule", "config": { "cron": "*/5 * * * *", "timezone": "UTC" } },
    { "id": "busy", "type": "board_list_cards", "config": { "board": "brd_0000000000000001", "columns": ["Build", "Review"] } },
    { "id": "backlog", "type": "board_list_cards", "config": { "board": "brd_0000000000000001", "column": "Backlog" } },
    { "id": "room", "type": "condition", "config": { "when": "busy.count < 10 and exists(backlog.firstCardId)" } },
    { "id": "start", "type": "board_card_move", "config": { "cardId": "{{backlog.firstCardId}}", "column": "Build" } }
  ],
  "edges": [
    { "from": "tick", "to": "busy" },
    { "from": "busy", "to": "backlog" },
    { "from": "backlog", "to": "room" },
    { "from": "room", "output": "true", "to": "start" }
  ]
}
```
