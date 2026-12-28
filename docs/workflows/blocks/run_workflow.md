# `run_workflow`

Starts another workflow's active revision, with a payload. The callee must declare a [`workflow_call`](workflow_call.md) trigger.

| Config | Type | Meaning |
|---|---|---|
| `workflow` | text | The callee's slug. |
| `payload` | object, optional | What the callee's trigger hands on as `payload`. |
| `wait` | true or false, optional | `true` waits until the called run ends (polling, up to `waitSeconds`); the node fails when that run fails or is cancelled. Default: go on at once. A callee that was skipped (it runs one at a time and was busy) is not waited for. |
| `waitSeconds` | number, optional | The longest to wait, 1 to 43200 (12 hours); default 600. A wait over 600 goes on in passes of 10 minutes, so it is rounded up to the next 10 minutes. A computer that sleeps costs at most the pass it slept in, and the called run is read before the step gives up. When the passes run out the node fails and the called run keeps going. |

| Output | Type | Meaning |
|---|---|---|
| `runId` | string | The called run. |
| `status` | string | `started`, `queued` or `skipped`; with `wait`, `succeeded`. |
| `outputs` | any | With `wait`, the called run's result. An object keyed by node id. It holds the node the callee's top-level `result` names, or, with no `result`, every node no edge leaves that succeeded (`{{call.outputs.rank.findings}}`). A node that ran once gives its outputs object; a node that ran per item gives an array of them in item order. The result is kept up to 64 KB on its own, whatever the other node rows weigh. A result node whose output was cut, or a result over 64 KB, is stored as `{"truncated":true,"bytes":N}`, and the node fails with `SND-GRAPH-108` instead of reading it. A node that is not in the result, such as one an edge leaves when the workflow names no `result`, can't be read this way. `null` when no result node succeeded. |

**Guards.** A run is depth 0 and the run it calls is depth 1. `workflow.callDepth` (profile, default 3): depth 3 is allowed, a call that would be depth 4 is `SND-GRAPH-120`. A run can't start its own workflow, nor any workflow up its call chain (the callee's trigger carries them as `ancestors`, so A calling B calling C can't call A): `SND-GRAPH-121`. The callee's run id is made from the caller's run, node and item index, so a node that runs twice starts one callee run.

```json
{
  "version": 1, "name": "Nightly", "concurrency": "one-per-workflow",
  "nodes": [
    { "id": "daily", "type": "schedule", "config": { "cron": "0 2 * * *" } },
    { "id": "triage", "type": "run_workflow", "config": { "workflow": "triage", "payload": { "source": "nightly" }, "wait": true, "waitSeconds": 300 } },
    { "id": "tell", "type": "notify", "config": { "title": "Triage {{triage.status}}" } }
  ],
  "edges": [ { "from": "daily", "to": "triage" }, { "from": "triage", "to": "tell" } ]
}
```
