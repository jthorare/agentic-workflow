# `linear_move_state`

Moves the Linear issue of the run's board card to a named state, such as "In Review". The run is bound to the card its trigger names in `payload.cardId`. The step has no field for an issue: it can only move the issue of that card.

| Config | Type | Meaning |
|---|---|---|
| `state` | text | The name of a state of the issue's Linear team. An exact name wins; otherwise upper and lower case don't matter. |

| Output | Type | Meaning |
|---|---|---|
| `issueKey` | string | The issue's key, such as `ENG-12`. |
| `state` | string | The state's name as Linear spells it. |
| `moved` | boolean | False when the issue was already in the state: nothing was sent. |
| `seenStateId` | string | Linear's id of the state the step last saw. A re-run compares Linear with it. |

## When the step fails

Nothing is sent to Linear in any of these cases.

| Case | Code |
|---|---|
| The card is hands-off. | `SND-BOARD-003` |
| The run is bound to no card, or the card has no Linear issue. | `SND-GRAPH-102` |
| The team has no state with that name. The message lists the names it has. | `SND-GRAPH-102` |
| The issue's state changed in Linear since the step last saw it. The message names both states. | `SND-GRAPH-102` |
| Sindri has no Linear write key, or the team is not one you picked. | `SND-LINEAR-002`, `SND-LINEAR-003` |

`SND-LINEAR-011` is different: Linear gave no answer, so the move may have landed. Re-run the step. It sends nothing when the issue is already in the state.

## Re-runs

A step runs once per run. A re-run compares Linear with what the earlier attempt saw, not with Sindri's newer copy. So when you moved the issue yourself after the first attempt, the re-run fails and leaves your change. Re-run it once more to move the issue from the state the message named.

## Who can start it

An agent session can start a workflow with this step only on the active revision, which you activated. Only you can start a draft.

A test run (`sindri wf test`) reads no card and sends nothing. It records the move it would have made.

A merge event moves no issue when the card's board has Auto-move off and no person started the run.

```json
{
  "version": 1, "name": "Move the ticket to review",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "move", "type": "linear_move_state", "config": { "state": "In Review" } }
  ],
  "edges": [ { "from": "start", "to": "move" } ]
}
```
