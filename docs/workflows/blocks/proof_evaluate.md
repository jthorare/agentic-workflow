# `proof_evaluate`

Branches on whether a board card is proven at a commit. It calls no model. With `run` it first runs the proof command that you set on the board.

## Config

| Field | Type | Meaning |
|---|---|---|
| `cardId` | text | The card's id, or a reference to one. |
| `head` | text, optional | The whole commit hash to check, such as `"{{pin_head.head}}"`. Left out, it is the live head of the card's pull request. A `head` that resolves to nothing fails the step. |
| `run` | true or false, optional | Run the board's proof command first. Off by default: the step then only reads the newest proof on the card. |

## Outputs

| Field | Type | Meaning |
|---|---|---|
| `head` | string | The commit that was checked. |
| `proven` | boolean | `true` when a proof that Sindri vouches for passed at that commit. |
| `needsSubjective` | boolean | `true` when the proof passed and a person must still look at the result. |
| `reason` | string | Why, in one sentence. |
| `headline`, `before`, `after` | string | The proof's first comparison. Empty without a proof. |
| `provenance` | string | Who collected the proof: `sindri:run-…` (the board's command), `sindri:owner-…` (a pack you vouched for) or `sindri:fix-check` (a check that an agent froze on the card; it never counts as proven here). |

Branches: `proven`, `needs_subjective` and `unproven`. A proof command that fails leaves by `unproven` with the reason. The step fails only when Sindri could not look, for example when GitHub did not answer.

## The board's proof command

Only you can set it: `sindri board settings <board> --proof-runner-mode cli --proof-runner-cmd bash scripts/prove.sh`. Everything after `--proof-runner-cmd` belongs to the command.

Sindri runs it like this:

1. It checks that the commit is the live head of the card's open pull request, in the board's repository.
2. It checks that commit out in a folder of its own. The agents' worktrees are not used.
3. It starts the command there, without a shell. The command gets `PATH`, `HOME`, a few more basics, the names in `allowedEnvKeys`, and three values: `SINDRI_PROOF_CARD`, `SINDRI_PROOF_HEAD` and `SINDRI_PROOF_DIR`. No other variable of Sindri's reaches it.
4. It stops the command after its time limit (300 seconds, at most 900).
5. It reads the outcomes only when the command ended with 0.
6. It checks the pull request's head again, then records the proof.

The checkout holds the pull request's own files. So a script inside the repository is the version that the pull request brings. Keep the script outside the repository when the author of a change must not be able to change its own proof.

In mode `cli` the command prints one line for each outcome:

```text
SINDRI_PROOF_OUTCOME_JSON:{"headline":"Bundle is smaller","metric":"Bundle","before":"65.8","after":"9.4","delta":"-86%","unit":"KB"}
```

`kind` is `objective` (the default) or `subjective`. `shape` is `metricDelta` (the default) or `invariant`. `"improved":false` says that the value got worse, and an objective value that got worse proves nothing. Sindri reads at most 64 such lines from the last 64 Ki characters, and a proof holds at most 8 outcomes, one of them objective.

In the modes `ui-evidence` and `ui-driver` the command writes an [`evidence-pack/v1`](../../../skills/_shared/evidence-pack.md) file to `$SINDRI_PROOF_DIR/pack.json` instead. In every mode it may also write `before.png` and `after.png` there, up to 5 MB each.

A test run reads a proof as usual. With `run` it records "would have: run the board's proof command" and leaves by `proven`.

```json
{
  "version": 1, "name": "Prove a card",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "prove", "type": "proof_evaluate", "config": { "cardId": "{{trigger.payload.cardId}}", "run": true } },
    { "id": "tell", "type": "notify", "config": { "title": "Not proven", "body": "{{prove.reason}}" } }
  ],
  "edges": [
    { "from": "start", "to": "prove" },
    { "from": "prove", "output": "unproven", "to": "tell" }
  ]
}
```

The template `deterministic-proof-gate` is the whole column: `sindri wf create <slug> --template deterministic-proof-gate`.
