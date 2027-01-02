# `ask_owner`

Asks a question and waits for the answer. The question is a row on the Needs-you page (kind `question`); the run waits on it as a Temporal wait, so nothing polls. The node leaves by `answered` when someone answers and by `timeout` when its `timeout` passes first.

## Config

| Field | Type | Meaning |
|---|---|---|
| `question` | text | The question. |
| `choices` | list of text, optional | The answers to pick from. With choices, an answer must be one of them, unless `freeText` is on. |
| `freeText` | true or false, optional | With choices, also take a typed answer. The card and the run page show the buttons and a text box. Off by default. |
| `humanOnly` | true or false, optional | Only you may answer, at this computer: an agent session, the home Mate, a service and a paired phone are refused with `SND-AUTH-002`, and the question stays open. The inbox triage is not asked about it. Write `true` or `false` out; a reference is refused. Off by default. |
| `timeout` | text, optional | How long to wait: `90s`, `15m`, `2h`, `1d`, `1h30m`. Without it the node waits until someone answers or the run is cancelled. |
| `default` | text, optional | What `answer` holds when the node times out (empty text when missing). With choices it must be one of them. |
| `observed` | text, optional | What was seen and led to the question. |
| `recommended` | text, optional | The answer you recommend. With choices it must be one of them. It is shown, never picked for the owner. |
| `tradeoff` | text, optional | What the recommended answer costs. |
| `action` | text, optional | The verb the node takes once answered, such as `comment` or `push`. The inbox triage answers only harmless verbs (`comment`, `label`, `note`, `record`, `report`, `read`, `review`, `answer`, `triage`, `retry`, `rerun`, `continue`, `skip`) and holds every other one for you. |
| `proof` | list of text, optional | Links and references that back the question up. |
| `rerunOn` | text, optional | The answer after which Sindri re-runs the run. It must be one of the choices and not the `default`. Set it with `rerunFrom`. |
| `rerunFrom` | text, optional | The id of the step that re-run starts from. It must run before the question. Neither can be in a `for_each`. |

## Outputs

| Field | Type | Meaning |
|---|---|---|
| `answer` | string | The answer, or the `default` at a timeout. |
| `answeredBy` | string | `human:<client>` (a person, e.g. `human:cli`), `session:launch:<launch id>` (a session Sindri launched), `session:<client>` (any other session, e.g. `session:mcp`), or `timeout`. |
| `humanOnly` | boolean | `true` when only you could answer. Missing otherwise. |
| `note` | string | The note sent with the answer. Empty without one, and at a timeout. |

Branches: `answered` and `timeout`.

## Answering

Anyone may answer a question without `humanOnly`, and the answer is attributed to the one who gave it:

- `sindri answer <run>/<node> --text "ship it"` or `--choice yes`, with an optional `--note "after the freeze"` (`POST /sindri/workflow-runs/{run}/nodes/{node}/answer`); for a node in a `for_each` loop add `--item <n>` (the body's optional `item`; the note is the body's optional `note`);
- the MCP tool `workflow_answer` with `run`, `node`, one of `text` or `choice`, an optional `note`, and `item` for a node in a loop.

An agent session may answer the question of the run it was launched by; the timeline shows the answer as `session:launch:<launch id>`. The workflow takes an answer only while the node waits: an answer for a node that is not waiting is `SND-GRAPH-130`, one for a run that ended `SND-GRAPH-107`, and one that is not a choice (on a node without `freeText`), or has both a text and a choice, `SND-CLI-003`. The first answer wins. Sending the same answer again is safe: if the run already took it, it counts as done. Another answer is refused and names the one the run took. Until the app has an answer box, the CLI and the MCP tool are the way.

A note goes beside a text or a choice, and it is not an answer by itself. A blank note counts as none. A note over 16,000 characters is refused with `SND-CLI-003`, and the question stays open. A note that would push the node's stored output past 64 KB is refused the same way. Emoji and control characters take more bytes, so they reach that limit sooner. Later steps read the note as `{{<node>.note}}`, fenced as untrusted text in a prompt. The `workflow.answered` ledger row holds it, scrubbed like the answer.

Some routes keep no note. A question that an agent asked is typed into its terminal, so an answer with a note is refused (`SND-CLI-003`). The Home route and the resume route refuse a `note` field too.

The owner can also settle the question on its Home row (`POST /sindri/home/rows/{id}/act`, see `docs/csharp/sindri.md`). Home shows `observed`, `recommended`, `tradeoff` and `proof` with the question. The body of the answer route takes an optional `ask`, the version of the question you saw (`ask.expect.ask` of the Home row). With it, Sindri refuses an answer to a question that was answered (`SND-HOME-017`) or replaced (`SND-HOME-018`) since.

## Re-run on an answer

With `rerunOn` and `rerunFrom`, a person's answer alone starts the [re-run](../../csharp/sindri-graph.md): the owner's, or a paired phone's. Sindri starts it once the run has succeeded. A run that failed or was cancelled after the answer starts nothing. A timeout never starts one, and neither does a test run.

An answer from an agent session, the home Mate or a workflow is stored with its note, and starts nothing: one note on Needs you says how to start the run by hand.

The new run walks the same revision and keeps the same card. It runs as the person who answered. Its input is `{"plan": "<the question as shown>", "reason": "<the note>"}`, within 16,000 characters. A cut text says so.

Sindri starts nothing when the run already has a re-run from that step, by hand or not. A start that is refused leaves one note on Needs you, with the command to run by hand. Sindri does not try it again. While another run of the workflow holds its place, Sindri tries again each minute. It stops looking at a run seven days after its end.

## Example

```json
{ "version": 1, "name": "Ship gate",
  "nodes": [ { "id": "start", "type": "manual", "config": {} },
             { "id": "ask", "type": "ask_owner", "config": { "question": "Ship the release?", "choices": ["yes", "no"], "timeout": "2h", "default": "no" } },
             { "id": "go", "type": "notify", "config": { "title": "Shipping", "body": "{{ask.answeredBy}} said {{ask.answer}}" } },
             { "id": "stop", "type": "notify", "config": { "title": "Held back", "body": "Nobody answered in 2 hours" } } ],
  "edges": [ { "from": "start", "to": "ask" }, { "from": "ask", "output": "answered", "to": "go" }, { "from": "ask", "output": "timeout", "to": "stop" } ] }
```

Here `go` runs on any answer (add a `condition` on `ask.answer` to tell yes from no) and `stop` runs when nobody answers in 2 hours.

An `ask_owner` node inside a `for_each` loop asks once per item, one item at a time, and each question is its own Needs-you row that names its item. Answer it with `--item <n>` (items count from 1).
