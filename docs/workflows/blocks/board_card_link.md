# `board_card_link`

Links a PR, branch, or worktree to a Sindri board card through the same handler as `sindri board card link`, as `service:workflow`. During a test run (`sindri wf test`), the write is fenced and recorded as a "would have" row without touching the live board.

| Config | Type | Meaning |
|---|---|---|
| `cardId` | text | Target card id (`crd_...`) or a reference to an earlier `board_card_upsert` step. |
| `kind` | text | Link kind: `pr`, `evidence`, `run`, `session`, or `branch`. |
| `reference` | text | Non-empty link reference (e.g. PR URL or `<owner/name>#<number>`). |
| `primary` | boolean, optional | Whether this is the card's primary link. |

| Output | Type | Meaning |
|---|---|---|
| `cardId` | string | The stored card id (`crd_...`). |
| `version` | number | The card's version after the write. |
| `changed` | boolean | True when the link was added; false when already linked. |

```json
{
  "version": 1, "name": "Link PR to board card",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "link_pr", "type": "board_card_link", "config": { "cardId": "{{trigger.payload.cardId}}", "kind": "pr", "reference": "{{trigger.payload.pr}}", "primary": true } }
  ],
  "edges": [
    { "from": "start", "to": "link_pr" }
  ]
}
```

## Links that vouch for a commit

Other steps take an evidence link that starts with `proof-passed:` or `reviewed-sha:` as proof or as a review. The `evidence` of a `board_card_upsert` step counts as such a link. So such a link needs a live run of a workflow revision that you turned on yourself. The step checks the reference after its values are filled in, and refuses with `SND-AUTH-002`. Every other link works as before.
