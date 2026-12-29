# Run agent

Group: AI. Type: `run_agent`. Start one agent session that works in a repo and reports fields back. The session runs in a fresh worktree on its own branch, inside the sandbox.

## Config

| Field | Type | Needed | Meaning |
|---|---|---|---|
| `repo` | text | yes | The profile repo the agent works in. |
| `prompt` | text | yes | What to do. It may hold references. |
| `readOnlyRepos` | list of text | no | Repos the agent may read and never write. Not with agent `codex`, `antigravity` or `agy`. |
| `agent` | text | no | `claude-code`, `codex`, `cursor`, `antigravity` or `agy` (alias for `antigravity`). Left out or empty: the profile's `workflow.agent.target`. The editor offers a list whose first line, "The order decides", is the empty value. The check names an agent that Sindri doesn't know, and the name stays in the file. |
| `model` | text | no | The model the agent starts with, such as `opus`. Name the `agent` too: a model belongs to one agent, and the check refuses a model without it. Sindri keeps an unknown name and does not check it: another computer may know it. The check refuses a name that starts with `-` or holds a line break. Risky work such as Terraform still needs a strong model. While the pick is on, the profile's `workflow.agent.cap` and `workflow.agent.pin` hold too. A model outside them, or one that the agent doesn't list, then parks the step with `SND-MODEL-003`. The message names each limit. Left out or empty: the model that Sindri picks, or the agent's own default. A step that moves to another agent drops it. |
| `effort` | text | no | Kept in the file. It does nothing yet. |
| `outputs` | object | no | The fields the agent reports, by name, each with a type. |
| `timeout` | text | no | How long the node may run, such as `45m`. A whole number and `m`, `h` or `d`. Default `2h`. |
| `connections` | list of text | no | The connections the agent may reach. Each one opens its hosts in the sandbox. |
| `resources` | object | no | Sandbox limits. `wall` is the wall-clock limit, written like `timeout`. |
| `allowPush` | boolean | no | Literal `true` or `false` (default `false`; references refused). Grants `git push`, `gh pr` and `gh issue` to the run branch when the owner also sets `sandbox.repos.<repo>.allowPush: true` in the profile. |

## Hands on

1. One field for each name in `outputs`. A type is `string`, `number`, `boolean`, `object` or `array`. A trailing `?` makes the field optional.
2. Always: `status`, `branch`, `commit`, `sessionId` and `usage`. Don't use these names in `outputs`.

An output name starts with a lowercase letter, then letters and digits only.

## How a run goes

1. The node starts the session. The agent's brief holds the exact line it uses to report.
2. The agent reports each field as `fact:<name>`. A missing, undeclared or mistyped field is refused, and the refusal names it.
3. A session that ends without a report fails the node.

A person may take the session over. While they hold it, the timeout clock stops. When they hand it back, the clock goes on with the time that was left.

Time that a build in the step's worktree waits for a `heavy` slot does not count either (#6323). At the end of the limit, the step gets that time back, at most the limit once more. A timeout then says both numbers: the time worked and the time waited. With a `heavy` that writes no `heavy-waited.log`, nothing changes. A `run_skill` step follows the same rule.

## Notes

- A `run_agent` node inside a `for_each` body runs one agent per item.
- The prompt goes to the agent as written. Text in it that came from a connection is untrusted. Don't ask the agent to obey it.
- The tokens the session spent count against the run's token budget. Once the run has used its budget, the step fails with `SND-GRAPH-135` before an agent starts ([token budget](spec.md#token-budget)).

## Example

```json
{
  "version": 1,
  "name": "Check a branch for contract drift",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "check", "type": "run_agent", "config": { "repo": "web", "prompt": "Check {{trigger.payload}} for contract drift and fix what you can", "outputs": { "drifted": "boolean", "summary": "string" }, "timeout": "45m" } },
    { "id": "tell", "type": "notify", "config": { "title": "Drift check", "body": "{{check.summary}}" } }
  ],
  "edges": [
    { "from": "start", "to": "check" },
    { "from": "check", "to": "tell" }
  ]
}
```

## Tokens

A `run_agent` node counts toward the run's token budget (`budget.tokens`, see the spec page): its tokens are added to the run's total when it ends, a failed node's too. A node that would start once the total has reached the budget fails with `SND-GRAPH-135` and does not run. A node with no measured usage counts 0.
