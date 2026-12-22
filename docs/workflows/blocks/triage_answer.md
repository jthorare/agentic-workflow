# `triage_answer`

Answers one low-risk question in the owner's NeedsYou list. It exists for the `inbox-triage` workflow only. A high-risk question is never answered: the step takes the `held` branch and the question stays for you.

| Config | Type | Meaning |
|---|---|---|
| `key` | text | The question key, such as `"{{trigger.payload.key}}"`. |
| `choice` | text | The choice to answer with. Optional. |
| `text` | text | The free text to answer with. Optional. |

| Output | Type | Meaning |
|---|---|---|
| `risk` | string | `low` or `high`, from the question text. |
| `answer` | string | What the step sent. Empty on the `held` branch. |

Branches: `answered` and `held`.

The step fails in these cases:

- `SND-AUTH-002`: the run is not a live run of the workflow slug `inbox-triage`, or you did not activate its active revision.
- `SND-TRIAGE-002`: the question is already settled.
- `SND-TRIAGE-004`: no triage row exists for `key`.

High risk means the asking node's `action` is not a known harmless verb, or the text names push, merge, deploy, delete, release, publish, force or extra usage. You can put a held low-risk question back with `sindri triage reopen <key>` (`SND-TRIAGE-003` when it is not held). A high-risk question is never reopened for triage: `SND-TRIAGE-001`. A question that the `inbox-triage` workflow asked itself is refused with `SND-AUTH-002`.

```json
{
  "version": 1, "name": "Answer a low-risk question",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "answer", "type": "triage_answer", "config": { "key": "{{trigger.payload.key}}", "choice": "yes" } },
    { "id": "tell", "type": "notify", "config": { "title": "Answered with {{answer.answer}}" } }
  ],
  "edges": [
    { "from": "start", "to": "answer" },
    { "from": "answer", "to": "tell", "output": "answered" }
  ]
}
```
