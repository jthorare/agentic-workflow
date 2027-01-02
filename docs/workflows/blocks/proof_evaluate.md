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
3. It starts the command there, without a shell. The command gets `PATH`, `HOME`, a few more basics, the names in `allowedEnvKeys`, and the values of the table below. No other variable of Sindri's reaches it.
4. It stops the command after its time limit (300 seconds, at most 900).
5. It reads the exit code, then the outcomes. See the table below.
6. It checks the pull request's head again, then records the proof.

The checkouts of a run are in a folder of their own in the temporary folder, and go away with the run. The command gets these values:

| Variable | Value |
|---|---|
| `SINDRI_PROOF_CARD`, `SINDRI_PROOF_HEAD` | The card and the commit. |
| `SINDRI_PROOF_DIR` | Where the command writes its pack and pictures. |
| `SINDRI_PROOF_POLICY` | `metricDelta` or `invariantOnly`: what the card's proof has to show. |
| `SINDRI_PROOF_TARGET_DIR` | The checkout that is tested. |
| `SINDRI_PROOF_BASELINES_DIR` | The pictures a person accepted, one `<key>.png` for each screen. They can only be read. |

The checkout holds the pull request's own files. So a script inside the repository is the version that the pull request brings. Keep the script outside the repository when the author of a change must not be able to change its own proof.

The exit code says who has to act:

| The command ended with | Meaning | `failureKind` |
|---|---|---|
| 0, with outcomes that can be used | The change is proven. | `none` |
| 0, and an objective value got worse or the pack says `FAIL` | The change failed. | `assertion_failed` |
| 2 | The change failed. | `assertion_failed` |
| 0, and the card asks for a better value that the proof doesn't have | The change is not proven. | `assertion_failed` |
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

## What a card's proof has to show

| Policy | The proof needs |
|---|---|
| `metric-delta` | At least one measured value that got better. |
| `invariant-only` | One objective outcome of either shape. Use it for a cleanup. |
| `exempt` | Nothing. The owner named one commit and a reason. The step leaves by `needs_subjective`, and a merge still needs the owner's yes. After a push the exemption no longer counts. |

A benchmark board asks for `metric-delta`, every other board for `invariant-only`. Change the board with `sindri board settings <board> --proof-default-policy`. Change one card with `sindri board card proof-policy <card> --mode <policy>`. Only the owner can, at this computer.

## A benchmark on both sides

With `--proof-runner-mode paired-benchmark` Sindri runs the command on the commit the pull request started from and on its head, in turn.

1. It takes every file of the repository that the command names from the base. A pull request can't change how it is measured. When it changes such a file, a person has to look at the proof.
2. It runs the command once on each side with `SINDRI_PROOF_PHASE=setup`, so that it can build.
3. It keeps every other heavy job waiting, until the measured runs are done or 300 seconds passed. A merge gate goes first.
4. It runs 1 `warmup` and 5 `measure` runs of each side. The side that goes first changes each time.
5. It compares the medians. A change of up to 5% is noise. When one side's samples vary by more than 15%, the computer was too busy, and the result is `tool_error`.

Each `measure` run prints 1 to 8 values:

```text
SINDRI_PROOF_SAMPLE_JSON:{"metric":"checkout.p95","value":182.4,"direction":"lowerIsBetter","unit":"ms","headline":"Checkout p95"}
```

`metric`, `value` and `direction` (`lowerIsBetter` or `higherIsBetter`) are needed. Each run is started in the checkout it measures. `SINDRI_PROOF_BASE_DIR` and `SINDRI_PROOF_HEAD_DIR` name both.

```bash
sindri board settings <board> --proof-runner-mode paired-benchmark --benchmark-samples 7 --proof-runner-cmd bash scripts/bench.sh
```

A card set to `invariant-only` runs the same command once, on the head, and keeps nobody waiting. The command then prints outcomes and no samples.

## Screens and accepted pictures

A pack may list up to 8 screens:

```text
{"visuals":[{"baselineKey":"settings","diffScore":0.42,"pageLintCount":0,"judgeVerdict":"looks-right"}]}
```

`diffScore` is `null` for a screen without an accepted picture. A screen passes when it has no layout fault and is `unchanged` or `looks-right`, however much of it changed. `looks-off`, `sloppy` or a layout fault is the change's fault. `unchecked` is `tool_error`. A screen that changed or is new waits for a person, because only a program said that it looks right.

The command puts the pictures beside the pack as `visual-<key>-before.png` and `visual-<key>-after.png`. `ui-evidence` writes the pack and the pictures:

```bash
ui-evidence run settings.json "$SINDRI_PROOF_DIR/run" --baseline-if-exists "$SINDRI_PROOF_BASELINES_DIR/settings.png" \
  --sindri-pack "$SINDRI_PROOF_DIR" --baseline-key settings
```

To make a new picture the one to compare with, look at it and run `sindri board card proof-accept-baseline <card> --head <sha> --accept-all`. A person can do that here or on a paired phone. Accepted pictures are in `$AW_SINDRI_HOME/proofs/baselines/` on this computer.

The template `deterministic-proof-gate` is the whole column. It tells the card's agent once per commit when the change failed. When the command is broken it asks you, and the agent hears nothing: you can hold, retry, or open one fix card for the board. Make it with `sindri wf create <slug> --template deterministic-proof-gate`.
