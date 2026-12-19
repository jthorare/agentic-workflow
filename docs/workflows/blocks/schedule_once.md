# `schedule_once`

Parks the run on one durable timer, then lets it go on. It is `wait` with one timer that is named, labelled and must lie in the future. The run costs nothing while it sleeps, a restart does not lose the timer, and cancelling the run ends the sleep.

## Config

| Field | Type | Meaning |
|---|---|---|
| `delay` | text | A length from now: `+10m`, `+3h`, `90s`, `1d`, or a run of them such as `1h30m`. |
| `at` | text | One UTC time with its zone: `2026-12-20T09:00:00Z` (an offset such as `+02:00` also works). |
| `label` | text, optional | What the timer is for. It comes back as an output. |

Write exactly one of `delay` and `at`. Both take `{{...}}` references.

A `delay` of zero or less, an `at` that has passed, or an `at` with no zone fails the node with `SND-GRAPH-102`, so a mistake does not fire at once and look like it worked.

## Outputs

| Field | Type | Meaning |
|---|---|---|
| `timerId` | string | `tmr_` and 20 hex characters from the run, the node and the loop item. A replay gets the same id. |
| `fireAt` | string | When the timer fires, ISO 8601. |
| `waitedSeconds` | number | How long the node sleeps, in seconds. |
| `label` | string | The label, or empty. |

## Example

Check a deploy ten minutes after it went out:

```json
{
  "version": 1, "name": "Post-deploy soak",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "soak", "type": "schedule_once", "config": { "delay": "+10m", "label": "post-deploy check" } },
    { "id": "tell", "type": "notify", "config": { "title": "Time to check: {{soak.label}} (fired {{soak.fireAt}})" } }
  ],
  "edges": [ { "from": "start", "to": "soak" }, { "from": "soak", "to": "tell" } ]
}
```

A test run (`sindri wf test`) does not sleep: the step records `would wait until <time>`.
