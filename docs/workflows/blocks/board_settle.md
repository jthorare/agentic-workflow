# `board_settle`

Settles a board card once its pull request merged. The step removes the card's worktrees, then moves the card to the last column of its board.

| Config | Type | Meaning |
|---|---|---|
| `cardId` | text | The card's id, or a reference to one, such as `"{{trigger.payload.cardId}}"`. |

| Output | Type | Meaning |
|---|---|---|
| `cardId` | string | The card. |
| `column` | string | The column the card is in now. |
| `removedWorktrees` | array | The ids of the worktrees this step removed. Empty when none was left. |
| `changed` | boolean | `true` when this step moved the card. `false` when the card was there already. |

The step fails, and the card stays where it is, in these cases:

- `SND-AUTH-002`: the run may not settle this card. See the list below.
- `SND-BOARD-003`: the card is hands-off. The step removes nothing.
- `SND-CARD-404`: no card with `cardId` exists.
- `SND-GRAPH-102`: nothing says that the card's pull request merged. The step reads Sindri's stored GitHub record. That record learns of a merge at the next sync. So the `github.pr.merged` event that started the run also counts, unless the record says the pull request closed without a merge. A start by hand needs the record: run it again after the next GitHub sync.
- `SND-WT-004`: a worktree has uncommitted or untracked files, or commits that no remote or main branch holds and that are not at the merged pull request's head commit (a clean tree at a squash-merged pull request's head commit is removed; any commit added after the merge keeps it). The worktree stays on disk. The step never forces a removal.
- `SND-WT-007`: a process still works in a worktree.
- `SND-WT-009`: the worktree registry file is damaged or unreadable.

A run may settle a card only when Sindri recorded all of this:

1. It is a live run. A test run records "would have: settle card" and changes nothing.
2. You activated the revision it runs, and that revision is still the active one.
3. The run belongs to this card. Either the `github.pr.merged` event of the card's own pull request started it, or you started it by hand with the card in `payload.cardId`. Your re-run of such a run counts too.

A run that an agent session, a schedule or another workflow started settles nothing.

A second run of the step changes nothing. When a run stopped after the removal and before the move, re-run it: the step finds no worktree and moves the card.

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
