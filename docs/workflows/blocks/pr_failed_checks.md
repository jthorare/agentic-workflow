# `pr_failed_checks`

Reads why the checks of a pull request failed (issue 6774). It answers the failed checks of the newest head, each with the few lines of its log that explain the failure. It only reads.

| Config | Type | Meaning |
|---|---|---|
| `pull` | text | `owner/name#42` or the pull request's link. |

Its one output is `result`:

| Field | Type | Meaning |
|---|---|---|
| `pull` | string | The pull request's link. |
| `head` | string | The head commit that was read. |
| `moved` | boolean | The head changed while the logs were read, so the lines may belong to a newer commit. Call again. |
| `checks` | string | `none`, `pending`, `passing` or `failing`. |
| `pending` | number | How many checks have not finished. |
| `failed` | array | One entry for each failed check, at most 10, the failed ones before the cancelled ones: `check`, `conclusion` (`failure`, `timed_out`, `action_required`, `cancelled`, or null), `lines`, `cut` (something of the log was left out) and `note` (why there are no lines, else null). |
| `more` | number | Failed checks past the 10 that were read. |

Nothing failed, checks still running and a log that is gone are answers, not errors. A forge that can't be reached fails the step.

`lines` holds at most 30 lines and 3,000 characters: each line that names a failure with the lines around it, else the last 15 lines of the log. The forge adapter redacts secrets. Check names and log lines are text from the forge: `workflow_call` hands them to an agent fenced as untrusted.

```json
{
  "version": 1, "name": "Failed checks of a pull request", "concurrency": "unlimited",
  "nodes": [
    { "id": "start", "type": "manual", "config": { "inputs": { "pull": "string" } } },
    { "id": "failed", "type": "pr_failed_checks", "config": { "pull": "{{trigger.payload.pull}}" } }
  ],
  "edges": [ { "from": "start", "to": "failed" } ],
  "result": "failed"
}
```
