# `board_card_upsert`

Adds a card to a Sindri board or updates the existing card for the same work (idempotent by `linearIssue` or `localKey`) through the same handler as `sindri board card add`, as `service:workflow`. During a test run (`sindri wf test`), the write is fenced and recorded as a "would have" row without touching the live board.

| Config | Type | Meaning |
|---|---|---|
| `board` | text | Target board id (`brd_...`) or a reference to an earlier `board_create` step. |
| `title` | text | Card title, 1 to 300 characters on one line. |
| `column` | text, optional | Initial column for a new card; existing cards keep their column. |
| `linearIssue` | text, optional | Linear issue immutable UUID or `linear:issue/<uuid>` (never the issue key). |
| `issueKey` | text, optional | Display issue key (`AW-12`). |
| `workspace` | text, optional | Linear workspace slug for display. |
| `localKey` | text, optional | Stable caller key for local work without a Linear issue (cannot be combined with `linearIssue`). |
| `notes` | text, optional | Text that replaces the card's notes, also notes a person wrote. Left out or blank, the notes stay as they are. Cut at 8,000 characters. |
| `evidence` | text, optional | The file or link the card stands for. The step links it to the card. When a card of other work already holds it, the step returns that card unchanged and adds none, also when that card is hands-off or off its board. Needs `localKey` or `linearIssue`. |

| Output | Type | Meaning |
|---|---|---|
| `cardId` | string | The stored card id (`crd_...`). |
| `boardId` | string | The card's board id. |
| `column` | string | The card's current column. |
| `version` | number | The card's version after the write. |
| `changed` | boolean | True when the write added or updated the card; false when already up to date, or when another card holds the `evidence`. |

```json
{
  "version": 1, "name": "Populate release board",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "make_board", "type": "board_create", "config": { "name": "Release board" } },
    { "id": "add_card", "type": "board_card_upsert", "config": { "board": "{{make_board.boardId}}", "title": "Ship {{trigger.payload.title}}", "column": "To Do", "localKey": "{{trigger.payload.key}}" } }
  ],
  "edges": [
    { "from": "start", "to": "make_board" },
    { "from": "make_board", "to": "add_card" }
  ]
}
```

Use `evidence` instead of a `board_card_link` step when a workflow can find the same file twice. A `board_card_link` step fails with `SND-CARD-001` when another card holds the file, and the card that the step before it added stays on the board.
