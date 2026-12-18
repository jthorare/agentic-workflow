# `board_create`

Creates a Sindri board with the default columns (`To Do`, `In Progress`, `Drafts`, `In Review`, `Done`) through the same handler as `sindri board create`, as `service:workflow`. During a test run (`sindri wf test`), the write is fenced and recorded as a "would have" row without touching the live boards.

| Config | Type | Meaning |
|---|---|---|
| `name` | text | 1 to 120 characters on one line. |
| `repo` | text, optional | A profile repo name or `owner/name` whose open PRs this board reads. Left out, the board reads every synced repo. |

| Output | Type | Meaning |
|---|---|---|
| `boardId` | string | The created board's id (`brd_...`). |
| `name` | string | The stored board name. |
| `repo` | string? | Resolved `owner/name` filter, or null. |

```json
{
  "version": 1, "name": "Create release board",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "make_board", "type": "board_create", "config": { "name": "Release {{trigger.payload.release}}", "repo": "web" } }
  ],
  "edges": [ { "from": "start", "to": "make_board" } ]
}
```
