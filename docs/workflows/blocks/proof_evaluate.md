# `proof_evaluate`

Branches on whether a board card is proven at a commit. It calls no model. With `run` it first runs the proof command that you set on the board.

## Config

| Field | Type | Meaning |
|---|---|---|
| `cardId` | text | The card's id, or a reference to one. |
| `head` | text, optional | The whole commit hash to check, such as `"{{pin_head.head}}"`. Left out, it is the live head of the card's pull request. A `head` that resolves to nothing fails the step. |
| `run` | true or false, optional | Run the board's proof command first. Off by default: the step then only reads the newest proof on the card. |
| `toolErrorBranch` | true or false, optional | Leave by `tool_error` when the proof command itself is broken. Off by default: that result then leaves by `unproven`, so a workflow with no edge for it never ends as if the card were proven. |

## Outputs

| Field | Type | Meaning |
|---|---|---|
| `head` | string | The commit that was checked. |
| `proven` | boolean | `true` when a proof that Sindri vouches for passed at that commit. |
| `needsSubjective` | boolean | `true` when the proof passed and a person must still look at the result. |
| `reason` | string | Why, in one sentence. |
| `headline`, `before`, `after` | string | The proof's first comparison. Empty without a proof. |
| `provenance` | string | Who collected the proof: `sindri:run-…` (the board's command), `sindri:owner-…` (a pack you vouched for) or `sindri:fix-check` (a check that an agent froze on the card; it never counts as proven here). |
| `failureKind` | string | `none`, `assertion_failed` (the change failed its proof), `tool_error` (the command is broken) or `missing_proof` (no proof of this commit, for example after a push). |
| `exitCode` | number | How the command ended. `-1` when this step ran none to its end. |
| `stderrTail` | string | The last 1024 characters the command wrote to standard error, without secrets. Empty when the card is proven. |

Branches: `proven`, `needs_subjective` and `unproven`, and `tool_error` when `toolErrorBranch` is on. A change that fails its proof leaves by `unproven` with the reason. The step fails only when Sindri could not look, for example when GitHub did not answer.

## The board's proof command

Only you can set it: `sindri board settings <board> --proof-runner-mode cli --proof-runner-cmd bash scripts/prove.sh`. Everything after `--proof-runner-cmd` belongs to the command.

Sindri runs it like this:

1. It checks that the commit is the live head of the card's open pull request, in the board's repository.
2. It checks that commit out in a folder of its own. The agents' worktrees are not used.
3. It starts the command there, without a shell. The command gets `PATH`, `HOME`, a few more basics, the names in `allowedEnvKeys`, and three values: `SINDRI_PROOF_CARD`, `SINDRI_PROOF_HEAD` and `SINDRI_PROOF_DIR`. No other variable of Sindri's reaches it.
4. It stops the command after its time limit (300 seconds, at most 900).
5. It reads the exit code, then the outcomes. See the table below.
6. It checks the pull request's head again, then records the proof.

The checkout holds the pull request's own files. So a script inside the repository is the version that the pull request brings. Keep the script outside the repository when the author of a change must not be able to change its own proof.

The exit code says who has to act:

| The command ended with | Meaning | `failureKind` |
|---|---|---|
| 0, with outcomes that can be used | The change is proven. | `none` |
| 0, and an objective value got worse or the pack says `FAIL` | The change failed. | `assertion_failed` |
| 2 | The change failed. | `assertion_failed` |
| 0, with no outcome that can be used | The command is broken. | `tool_error` |
| Any other code, a time-out, or a program that is not there | The command is broken. | `tool_error` |

Many programs use 2 for errors of their own: `make` ends with 2 when any step fails, and `bash` does for a syntax error. Put such a program in a script that ends with 2 only when the change failed.

A command that ends with 2 may print why, in up to 16 lines. Only `summary` is needed:

```text
SINDRI_PROOF_FAILURE_JSON:{"metric":"p95","expected":"< 200 ms","actual":"340 ms","summary":"Checkout got slower"}
```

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

The template `deterministic-proof-gate` is the whole column. It tells the card's agent once per commit when the change failed. When the command is broken it asks you, and the agent hears nothing: you can hold, retry, or open one fix card for the board. Make it with `sindri wf create <slug> --template deterministic-proof-gate`.
