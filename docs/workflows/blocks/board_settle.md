# `board_settle`

Settles a board card once its pull request merged. The step removes the card's worktrees, then moves the card to the last column of its board. A worktree that may still be needed stays, and the output names it.

| Config | Type | Meaning |
|---|---|---|
| `cardId` | text | The card's id, or a reference to one, such as `"{{trigger.payload.cardId}}"`. |

| Output | Type | Meaning |
|---|---|---|
| `cardId` | string | The card. |
| `column` | string | The column the card is in now. |
| `removedWorktrees` | array | The worktrees this step removed: the id of a tracked one, the folder of one a workflow run made. Empty when none was left. |
| `keptWorktrees` | array | The worktrees that stay, one text each with the folder and the reason. The card's history gets a link to each folder with the same reason. |
| `changed` | boolean | `true` when this step moved the card. `false` when the card was there already. |
| `note` | string | Why the card stayed, when it was not settled; empty otherwise. |

The step fails, and the card stays where it is, in these cases:

- `SND-AUTH-002`: the run may not settle this card. See the list below.
- `SND-BOARD-003`: the card is hands-off. The step removes nothing.
- `SND-CARD-404`: no card with `cardId` exists.
- `SND-GRAPH-102`: nothing says that the card's pull request merged. The step reads Sindri's stored GitHub record. That record learns of a merge at the next sync. So the `github.pr.merged` event that started the run also counts, unless the record says the pull request closed without a merge. A start by hand needs the record: run it again after the next GitHub sync.
- `SND-WT-009`: the worktree registry file is damaged or unreadable.

The step looks at two kinds of worktree:

- A tracked one whose record names the card, or names its pull request and no other card.
- One that a workflow run made in the `.claude/worktrees` folder of the checkout. The run must belong to the card, or an event of the card's pull request must have started it. The branch tells which run made the worktree.

The step never forces a removal. A worktree stays in these cases, and the card still moves:

- It has uncommitted or untracked files.
- It has commits that no remote or main branch holds. A clean worktree at the merged pull request's head commit is removed. A commit added after the merge keeps it.
- An agent or another process works in it, or the run that made it has not ended.
- Sindri has not looked for agents in the last minute.
- Somebody locked it with `git worktree lock`.
- A workflow run made it, and it is on a branch that run did not make. Somebody uses it for other work.
- A workflow run made it, and its folder name fits more than one run while its branch fits none.
- It holds a file that git ignores, such as a `.env` or an agent's report. Files in build folders (`bin`, `obj`, `artifacts`, `node_modules`, `dist`, `build`, `coverage` and a few more) don't count, and neither do links.

The step leaves out the worktrees of the run it belongs to. It does not follow a link in `.claude/worktrees` to a folder elsewhere.

A run may settle a card only when Sindri recorded all of this:

1. It is a live run. A test run records "would have: settle card" and changes nothing.
2. You activated the revision it runs, and that revision is still the active one.
3. The run belongs to this card. Either the `github.pr.merged` event of the card's own pull request started it, or you started it by hand with the card in `payload.cardId`. Your re-run of such a run counts too.

A run that an agent session, a schedule or another workflow started settles nothing.

A card of a board with Auto-move off stays when no person started the run; the step succeeds, answers an empty cardId and the note.

A second run of the step changes nothing. When a run stopped after the removal and before the move, re-run it: the step finds no worktree and moves the card. A step that fails after the removal still names the removed worktrees in its output.

```json
{
  "version": 1, "name": "Settle a merged card",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "settle", "type": "board_settle", "config": { "cardId": "{{trigger.payload.cardId}}" } },
    { "id": "tell", "type": "notify", "config": { "title": "Card {{settle.cardId}} is in {{settle.column}}" } }
  ],
  "edges": [
    { "from": "start", "to": "settle" },
    { "from": "settle", "to": "tell" }
  ]
}
```
