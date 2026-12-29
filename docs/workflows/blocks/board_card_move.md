# `board_card_move`

Moves a card to another column of its board, as `service:workflow`. The move starts what the column starts: its skill or its workflow, as when a person moves the card. A test run (`sindri wf test`) records the move as a "would have" row and moves nothing.

| Config | Type | Meaning |
|---|---|---|
| `cardId` | text | Card id (`crd_...`) or a reference, such as `{{backlog.firstCardId}}`. |
| `column` | text | The column to move the card to. Upper and lower case don't matter. |

| Output | Type | Meaning |
|---|---|---|
| `cardId` | string | The card's id. |
| `column` | string | The card's column after the move. |
| `version` | number | The card's version after the move. |
| `changed` | boolean | True when the card moved. False when it was already there; nothing starts then. |

- The step fails with `SND-BOARD-003` when the card is hands-off, removed or archived. It fails with `SND-CLI-003` when the board has no such column.
- A card that comes back to a column it already entered without a person's move starts nothing there. That stops two workflows from sending a card round for ever.
- The step can succeed with no agent started. When the column's skill can't start, for example because the agent is out of usage, the card shows why. A column whose workflow is busy can skip the card too.
- When Sindri can't read the board after the move, the step fails and the card stays in the new column. A second run of the step then starts nothing. Move the card out and back to start it.

See `board_list_cards` for a schedule that fills a column with this step.

```json
{
  "version": 1, "name": "Start a card",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "move", "type": "board_card_move", "config": { "cardId": "{{trigger.payload.cardId}}", "column": "In Progress" } }
  ],
  "edges": [ { "from": "start", "to": "move" } ]
}
```
