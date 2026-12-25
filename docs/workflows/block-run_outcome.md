# Record how the run ended

Says how the run ended, beside its status. A run that stopped on purpose or had nothing to do still succeeds, and this block is how a reader tells it from a run that did the work.

## Config

| Field | Type | Meaning |
|---|---|---|
| `kind` | text | `done`, `stopped` or `nothing`. Another word is refused when the workflow is saved. |
| `text` | text | One sentence. It takes `{{...}}` references. |
| `by` | text, optional | Who decided: `person`, `session` or `workflow`. It also takes an actor such as `{{ask.answeredBy}}` and keeps only which of the three it is. |

## Outputs

| Field | Type | Meaning |
|---|---|---|
| `kind` | string | The kind you wrote. |
| `text` | string | The sentence, redacted. |
| `by` | string | `person`, `session` or `workflow`, never a name. `workflow` when `by` is missing. |

The run read and a card's latest run serve it as `outcome`: `{kind, text, by}`, or `null` without the block. They cut the text at 200 characters. An agent session gets the text fenced, because an agent may have written it.

When a run reaches two `run_outcome` steps, the last one that ran counts. The block changes no status: a failed run stays failed.

## Example

A release question whose "no" says so:

```json
{ "version": 1, "name": "Ship or stop",
  "nodes": [ { "id": "start", "type": "manual", "config": {} },
             { "id": "ask", "type": "ask_owner", "config": { "question": "Ship the release?", "choices": ["yes", "no"] } },
             { "id": "shipped", "type": "condition", "config": { "when": "ask.answer == \"no\"" } },
             { "id": "stopped", "type": "run_outcome", "config": { "kind": "stopped", "text": "The release was not shipped.", "by": "{{ask.answeredBy}}" } } ],
  "edges": [ { "from": "start", "to": "ask" }, { "from": "ask", "output": "answered", "to": "shipped" }, { "from": "shipped", "output": "true", "to": "stopped" } ] }
```
