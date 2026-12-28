# `command_gate`

Runs one command on this machine, with no shell and at most once. The run's activity gets a single attempt, so a worker crash never repeats a command that changes something. A risky command runs only after a person said yes.

## Config

| Field | Type | Meaning |
|---|---|---|
| `command` | list of text | The program and its arguments, such as `["terraform", "apply", "tfplan"]`. No shell reads them, so `{{...}}` text can't add a second command. |
| `cwd` | text | The folder the command runs in. It must exist. |
| `risk` | text | The literal word `low` or `high`. A reference is refused. Anything that is not `low` counts as `high`. |
| `approvalNode` | text | For `high`: the id of an upstream `ask_owner` step. Written out, not a reference. |
| `approveChoice` | text, optional | The answer that means yes. Default `approve`. |
| `timeout` | text, optional | Stop the command after this long (`90s`, `30m`). Default 30 minutes, at most 55. |

A `low` command runs at once. A `high` command runs only when the `ask_owner` step named by `approvalNode` was answered by a person (at the computer or on a paired phone) or an agent session with the `approveChoice`. An answer from a service, from a timeout, or with any other choice leaves the node by `refused`, and nothing runs. Give the `ask_owner` step `choices` that include `approve`.

## Outputs

| Field | Type | Meaning |
|---|---|---|
| `executed` | boolean | True when a process started. |
| `exitCode` | number | The exit code. `-1` when nothing ran or the timeout stopped it. |
| `stdout` | string | The last 40,000 characters of standard output. A cut one starts with `(cut) `. |
| `stderr` | string | The last 8,000 characters of standard error. A cut one starts with `(cut) `. |
| `reason` | string | Why it failed or was refused. Empty on success. |
| `interrupted` | boolean | True when the step was cut at its one-hour limit. |

Branches: `succeeded` (exit code 0), `failed` (any other end, a timeout or a cut step included) and `refused` (a high-risk command without a yes from a person or an agent session). A missing program or folder fails the node with the reason.

## A cut step

The step is cut one hour after it began, by the clock. A sleep of the computer counts, and so does a time in which Sindri was stopped. The step then leaves by `failed` with `interrupted` true and `executed` true. Without a `failed` edge, the step fails and so does the run. The command may not be over: it may still be running, so a graph that tries again checks that first. To try again, branch on `{{apply.interrupted}}` to a second `command_gate` step.

## Trust

- You, an agent session or the engine's own triggers may start a run of a workflow that has a `command_gate` step. A Sindri service may not.
- A test run (`sindri wf test`) starts no process. The step records `would have run: <command> in <cwd>` and takes `succeeded`. Its `ask_owner` answers as `test`, which counts as a yes only inside a test run.
- This step keeps no approval token yet. The yes is read from the `ask_owner` step's output in the same run, so it can't be reused by another run. A durable single-use token is tracked as a follow-up.

## Example

```json
{
  "version": 1, "name": "Apply a saved plan",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "approve", "type": "ask_owner", "config": { "question": "Apply tfplan?", "choices": ["approve", "reject"], "timeout": "1h", "default": "reject" } },
    { "id": "apply", "type": "command_gate", "config": { "command": ["terraform", "apply", "tfplan"], "cwd": "/work/infra", "risk": "high", "approvalNode": "approve" } },
    { "id": "done", "type": "notify", "config": { "title": "Applied" } },
    { "id": "held", "type": "notify", "config": { "title": "Not applied: {{apply.reason}}" } }
  ],
  "edges": [
    { "from": "start", "to": "approve" },
    { "from": "approve", "output": "answered", "to": "apply" },
    { "from": "apply", "output": "succeeded", "to": "done" },
    { "from": "apply", "output": "failed", "to": "held" },
    { "from": "apply", "output": "refused", "to": "held" }
  ]
}
```
