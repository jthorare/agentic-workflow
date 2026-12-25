# `board_card`

Read a stored Sindri board card by its required text field `cardId`. A test run reads the same views. The step never writes to the board.

The step fails if the ID is invalid, the card or board is missing, the views are stalled, or a read fails. When the views are behind or rebuilding, the step waits for them (the `runs` page says how long). A PR that only appears on the open PR radar has no stored card.

| Output | Type | Meaning |
|---|---|---|
| `cardId` | string | Stored card ID |
| `boardId` | string | Board ID |
| `boardRepo` | string? | Board filter in owner/name form, null for all repos |
| `version` | number | Card version at read time |
| `handsOff` | boolean | True when the owner paused automation for this card |
| `issueKey` | string? | Linked issue key, or null |
| `primaryPr` | string? | Bound PR in owner/name#42 form, or null |
| `primaryPrState` | string? | `merged` or `closed` when a stored record says so, else null |
| `column` | string | Current column |
| `snapshot` | object | All the fields above, including null values |

Read the card again before acting. Stop if `handsOff` is true or the version changed. The board filter alone cannot identify a local checkout.

```json
{
  "version": 1, "name": "Read a board card",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "card", "type": "board_card", "config": { "cardId": "{{trigger.payload.cardId}}" } }
  ],
  "edges": [ { "from": "start", "to": "card" } ]
}
```
