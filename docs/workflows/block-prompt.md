# Prompt

Group: AI. Type: `prompt`. Ask the model a question and get JSON back, checked against a schema you write.

Use it for a question the model can answer from what the run already holds. For a question only a person can answer, use `ask_owner`.

## Config

| Field | Type | Needed | Meaning |
|---|---|---|---|
| `prompt` | text | yes | What to ask. It may hold references. |
| `output` | object | yes | The shape of the answer: a JSON schema with `type`, `required` and `properties`. |
| `noTools` | boolean | no | `true` asks only a model that has no tools, for a prompt that holds a stranger's text. Only `claude` can run so. Codex and Cursor can read files, so they are never asked, and the step fails when the route has no `claude-code`. Write `true` or `false`, not a reference. |

## Hands on

One field for each key in `output.properties`. A property that is not in `required` may be missing, and the validator knows it.
A property type is `string`, `number`, `integer` (read as number), `boolean`, `object` or `array`.

## What counts as a good JSON answer from the model

1. The answer is a JSON object. A Markdown fence around it is fine.
2. Every `required` field is there.
3. Each field has the type its property names.

A bad answer fails the node with the reason. The reason names the field.

## Notes

- Text that came from a connection is marked untrusted when the prompt is sent. Do not ask the model to obey it.
- A `required` list must hold field names as text. A property `type` must be a type name, or a list of names.
- Every model call counts against the run's token budget, the repair ask too. Once the run has used its budget, the step fails with `SND-GRAPH-135` before it asks ([token budget](spec.md#token-budget)).

## Example

```json
{
  "version": 1,
  "name": "Ask the model for a summary",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "summarize", "type": "prompt", "config": { "prompt": "Summarize this: {{trigger.payload}}", "output": { "type": "object", "required": ["summary"], "properties": { "summary": { "type": "string" }, "score": { "type": "number" } } } } },
    { "id": "tell", "type": "notify", "config": { "title": "Summary", "body": "{{summarize.summary}}" } }
  ],
  "edges": [
    { "from": "start", "to": "summarize" },
    { "from": "summarize", "to": "tell" }
  ]
}
```

## Tokens

A `prompt` node counts toward the run's token budget (`budget.tokens`, see the spec page): its tokens are added to the run's total when it ends, a failed node's too. A node that would start once the total has reached the budget fails with `SND-GRAPH-135` and does not run. A node with no measured usage counts 0.
