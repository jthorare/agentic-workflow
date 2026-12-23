# `board_card_wake`

Wakes the agent of a pull request's card when the pull request's checks end red. The step sends the message itself when an agent of the card runs. When none runs, it leaves by `start`, and the next step starts one.

| Config | Type | Meaning |
|---|---|---|
| `pr` | text | The pull request, as `owner/repo#number`, or references that give one: `"{{checks.repo}}#{{checks.number}}"`. |
| `headSha` | text | The commit the checks ran on, or a reference to it: `"{{checks.headSha}}"`. |

| Output | Type | Meaning |
|---|---|---|
| `outcome` | string | The branch taken: `start`, `told` or `skip`. |
| `cardId` | string | The pull request's card. Empty when no card holds the pull request. |
| `reason` | string | Why the step took this branch. |

The step leaves by one branch. A branch with no edge ends the run as succeeded.

| Branch | When |
|---|---|
| `start` | The card has no open run and no running agent. Connect this branch to the step that starts an agent. |
| `told` | An agent of the card runs, and the step sent it one line that names the pull request and the commit. |
| `skip` | Nobody has to be woken. See the list below. |

The step takes `skip` in these cases:

- No card holds the pull request as its primary pull request. A person's own pull request never starts an agent.
- The card is hands-off, archived or removed from its board.
- A run of the card is at a `pr-champion` step or a `pr_wait` step, so it works on the checks already.
- A run of the card is between two agents, or it waits for your answer.
- Another open run started from an event of the same pull request.
- An earlier run of this workflow took `start` or `told` for the same commit.

The step fails when an agent of the card runs and its terminal takes no input. It does not start a second agent then. Re-run the workflow when the terminal is free.

A test run records "would have: wake the agent" and takes `skip`.

```json
{
  "version": 1, "name": "Red pull request", "concurrency": "unlimited",
  "nodes": [
    { "id": "checks", "type": "connection_event", "config": { "connection": "github:work", "event": "github.pr.checks", "filter": "trigger.conclusion == \"red\"" } },
    { "id": "wake", "type": "board_card_wake", "config": { "pr": "{{checks.repo}}#{{checks.number}}", "headSha": "{{checks.headSha}}" } },
    { "id": "tell", "type": "notify", "config": { "title": "Start an agent for {{checks.url}}", "body": "{{wake.reason}}" } }
  ],
  "edges": [
    { "from": "checks", "to": "wake" },
    { "from": "wake", "output": "start", "to": "tell" }
  ]
}
```
