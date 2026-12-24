# `pr_wait`

Waits for a pull request, then lets the run go on. It replaces a bash `sleep` loop: the block reads the pull request once, and while the answer is "not yet" the run sleeps on a Temporal timer and reads again. Nothing polls inside an activity, the run costs nothing while it sleeps, and cancelling the run ends the wait.

## Config

| Field | Type | Meaning |
|---|---|---|
| `pr` | text | The pull request: `owner/name#42` or its link. Takes `{{...}}` references. |
| `until` | text, optional | What to wait for (see below). Default `checks_done`. |
| `timeoutSeconds` | number, optional | When the run gives up, 1 to 43200. Default 3600. |
| `intervalSeconds` | number, optional | Seconds between two reads, 30 to 600. Default 60. A long timeout stretches it so the run makes about 150 reads at most. |

A failed read after the first (a forge hiccup) is retried on the next interval; five in a row fail the node. A repo with no checks never finishes `checks_done`: use `merged` or a timeout there.

`until` is one of:

- `checks_done`: the checks on the head commit finished, green or red.
- `checks_pass`: the checks on the head commit passed. If they finished red, the wait ends at once with `reason: checks_failed`, because red checks cannot turn green on that head. When no check failed and some were cancelled (no free runner, a superseded run), the reason is `checks_cancelled`. The wait re-runs nothing: the agent that reads it does.
- `merged`: the pull request merged.
- `closed`: the pull request closed or merged.
- `attention`: checks finished red, changes were requested, the pull request conflicts, or review threads are open. It reads the state as it stands, so a `CHANGES_REQUESTED` that is still there after your push ends the wait at once; act on it before you wait again.

A pull request that merged or closed ends every wait, because nothing more will happen on it; read `state` to see which. Checks count only when they ran on the head the pull request has now, so a push does not leave the old head's green standing.

## Outputs

| Field | Type | Meaning |
|---|---|---|
| `met` | boolean | True when the wait is over. False after a timeout. |
| `timedOut` | boolean | True when the run gave up first. The node still succeeds; branch on `met`. |
| `reason` | string | `checks_passed`, `checks_failed`, `checks_cancelled`, `merged`, `closed`, `changes_requested`, `conflict` or `open_threads`. Empty while not met. |
| `state` | string | `open`, `closed` or `merged`. |
| `checks` | string | `none`, `pending`, `passing` or `failing`, for the head commit. |
| `failing` | array | Names of the failing checks. Forge text: untrusted. |
| `reviewDecision` | string | `APPROVED`, `CHANGES_REQUESTED` or empty. |
| `unresolvedThreads` | number | How many review threads are open. |
| `headSha` | string | The head commit. |

A test run reads the pull request for real and does not wait.

## Example

```json
{ "version": 1, "name": "Tell me when CI ends",
  "nodes": [ { "id": "start", "type": "manual", "config": {} },
             { "id": "ci", "type": "pr_wait", "config": { "pr": "acme/app#42", "until": "checks_done", "timeoutSeconds": 3600 } },
             { "id": "tell", "type": "notify", "config": { "title": "acme/app#42: {{ci.reason}}" } } ],
  "edges": [ { "from": "start", "to": "ci" }, { "from": "ci", "to": "tell" } ] }
```

Agents in a session use the `pr_wait` MCP tool for the same wait. One call blocks at most 10 minutes and answers `timedOut: true` when it gave up; call it again.
