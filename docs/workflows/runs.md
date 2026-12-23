# Runs

A run is one walk through a workflow, started by its trigger or by hand. A run keeps the revision it started with. Saving a new revision never changes a run in flight.

## Run states

| State | Meaning |
|---|---|
| `queued` | Recorded, not started. A `queue` workflow waits for the run before it. |
| `running` | Walking its nodes. |
| `waiting` | Waiting on a person, a timer or an agent. |
| `succeeded` | Every node finished or was skipped. |
| `failed` | A node failed and its `onFailure` was `stop`. |
| `cancelled` | Someone cancelled it. |

## Node states

A node is `running`, `waiting`, `succeeded`, `failed`, `skipped` or `cancelled`.

- A node is `skipped` when it never ran: a branch was not taken, or a failure halted the walk.
- A node with `onFailure` set to `continue` fails without halting the run. Its own outputs are missing, so later nodes read nothing from it.
- A node inside a `for_each` loop with `onFailure` set to `skip-item` fails for one item without halting the run. The rest of that item's nodes are `skipped`, and the loop goes on with the next item.

## What a node run stores

Its input, its output and its error. Each of input and output is stored up to 64 KB, and the rest is cut. The row says it was truncated only when the output was cut. A later node can't read a cut output (`SND-GRAPH-108`). A cut input leaves the output readable. Free text is scrubbed of secrets before it is stored.

## How the walk goes

1. The trigger node runs and hands on its fields.
2. A node runs once every edge into it comes from a node that has run or been skipped.
3. A branching block says which outputs it took. Edges on other outputs lead to skipped nodes.
4. Cancelling a run marks the running node `cancelled` and the rest `skipped`.

## When the views are behind

Sindri records each change first and updates its views (boards, cards) a moment later. A step that needs the views can start before they have the last change.

- The step waits up to 2 seconds. If the views are still behind, rebuilding or briefly locked, Sindri waits and runs the step again, for up to 5 minutes in all.
- The second try repeats no write. Most steps are refused before they write. `board_settle` may have removed the card's worktrees already, so its second try finds none left and moves the card.
- If you cancel the run during the wait, the step does not run again.
- The step fails with `SND-VIEW-001` when the views stopped on an event, or did not catch up in 5 minutes. Run `sindri views rebuild`, then run the workflow again.
