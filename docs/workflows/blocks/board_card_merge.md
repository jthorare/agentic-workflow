# `board_card_merge`

Merges a card's pull request at the commit that was proven and reviewed.

## Config

| Field | Type | Meaning |
|---|---|---|
| `cardId` | text | The card's id, or a reference to one. |
| `head` | text | The whole commit hash that was proven. |
| `approvalNode` | text, optional | The id of the `ask_owner` step where you said yes, written out. Left out, the board's own permission decides. |
| `approveChoice` | text, optional | The answer that means yes. `merge` by default. |

## Outputs

| Field | Type | Meaning |
|---|---|---|
| `merged` | boolean | `true` when the commit is merged now. |
| `pull` | string | The pull request. Empty when it held. |
| `head` | string | The commit. |
| `by` | string | Who allowed it: you, or `service:workflow` for the board's permission. |
| `reason` | string | Why it held. Empty when it merged. |

Branches: `merged` and `held`. The step fails when Sindri could not look, or doesn't know whether GitHub merged (`SND-MERGE-006`).

## What a merge needs

Always:

1. The run is live, and **you** turned on the revision it runs. A workflow that an agent session or the home Mate turned on never merges. Sindri refuses them when they try to turn it on, and again when the step runs.
2. The newest proof on the card passed at `head`. It comes from the board's own proof command or from a pack that you vouched for. A check that an agent froze on the card doesn't count.
3. A finished review covers `head`: an approval on GitHub, a Sindri review, or a `reviewed-sha:<head>@…` evidence link that a workflow you turned on made.
4. `head` is the pull request's live head, and every rule of the Merge button holds: green checks, no open thread, no request for changes, no open question on the card.
5. The pull request goes into the repository's default branch. Press Merge in the app for any other base.

Then one of these two:

- **You said yes.** `approvalNode` names the question, and the ledger says that you answered it in this run. An answer of an agent session, the Mate or a paired phone doesn't count. This works on every board, also when the proof needs a look.
- **The board allows it.** You set `sindri board settings <board> --auto-merge-proven on`, a run of the board's own proof command made the proof, and nobody needs to look at the result. Any caller may start such a workflow; the checks above decide.

Pin the head before you ask, as below. The answer belongs to the question and the run, so a head that is read after the question is one you never saw. `approvalNode` must name an `ask_owner` step, not an agent.

A failed proof run doesn't replace an older proof of the same head, and neither does a new proof command. Run `proof_evaluate` with `run` in the same workflow before the merge.

A test run merges nothing. It records "would have: merge card …" and leaves by `merged`.

```json
{
  "version": 1, "name": "Merge a proven card",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "card", "type": "board_card", "config": { "cardId": "{{trigger.payload.cardId}}" } },
    { "id": "pin", "type": "pr_head", "config": { "pull": "{{card.primaryPr}}" } },
    { "id": "approve_merge", "type": "ask_owner", "config": { "question": "Merge {{card.primaryPr}} at {{pin.head}}?", "choices": ["merge", "hold"], "humanOnly": true } },
    { "id": "merge", "type": "board_card_merge", "config": { "cardId": "{{card.cardId}}", "head": "{{pin.head}}", "approvalNode": "approve_merge" } }
  ],
  "edges": [
    { "from": "start", "to": "card" },
    { "from": "card", "to": "pin" },
    { "from": "pin", "to": "approve_merge" },
    { "from": "approve_merge", "output": "answered", "to": "merge" }
  ]
}
```
