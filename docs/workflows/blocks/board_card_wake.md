# `board_card_wake`

Wakes the agent of a pull request's card when the pull request's checks end red, when it conflicts with its base branch, when its proof fails, or when somebody comments on it. The step gives the message to the card's own agent. A running agent gets it when its turn ends. An ended agent goes on in its own conversation. Only a card with no agent to go on leaves by `start`, and the next step starts one.

| Config | Type | Meaning |
|---|---|---|
| `pr` | text | The pull request, as `owner/repo#number`, or references that give one: `"{{checks.repo}}#{{checks.number}}"`. |
| `headSha` | text | The commit the checks ran on, or a reference to it: `"{{checks.headSha}}"`. Not needed for a comment: a conversation comment carries none. |
| `event` | text, optional | `checks` (the default), `conflict`, `comment` or `proof_failed`. |
| `eventKey` | text | For a comment only, and then required: `"comment:{{comment.deliveryId}}"`. |
| `commenter` | text | For a comment only, and then required: `"{{comment.commenter}}"`. The line tells the agent to act on this login's comments only. |
| `agentReply` | text | For a comment only, and then required: `"{{comment.agentReply}}"`. The poll sets it from the whole comment. With `true` the step wakes nobody. |

| Output | Type | Meaning |
|---|---|---|
| `outcome` | string | The branch taken: `start`, `told` or `skip`. |
| `cardId` | string | The pull request's card. Empty when no card holds the pull request. |
| `reason` | string | Why the step took this branch. |
| `askAgain` | boolean | True when the step still had nobody to wake after 12 hours. |
| `eventKey` | string | The key of the message asked about. |

The step leaves by one branch. A branch with no edge ends the run as succeeded.

| Branch | When |
|---|---|
| `start` | The card has no open run, and it never had an agent or its conversation is lost. Connect this branch to the step that starts an agent. |
| `told` | The card's agent gets one line that names the pull request and the commit. The line is kept until the agent takes it. For a red check it also says: if the base branch fails the same check, don't fix it here, say so on the card. |
| `skip` | Nobody has to be woken. See the list below. |

The step takes `skip` in these cases:

- No card holds the pull request as its primary pull request. A person's own pull request never starts an agent.
- The card is hands-off, archived or removed from its board, or it is in the board's last column.
- The pull request closed or merged, its head moved to another commit, or its checks pass now or were only cancelled.
- A run of the card is at a `pr-champion` step, so it works on the pull request already.
- A run of the card is at a `pr_wait` step, and the checks are red. That run works on them already.
- An open run of this workflow already woke an agent for the pull request.
- A newer run of this workflow asks for the same pull request.
- An earlier run of this workflow took `start` or `told` for the same commit.
- The card's agent can't come back by itself: its repo is not in the settings, or its step set limits. The line is kept, and the step gives the reason.

The line goes to the run's own agent while it is live. Only when no run's agent is live does it go to an agent that a person linked to the card.

## When nobody can be woken yet

A red commit fires one event, so no second run comes for it. In these cases the step sleeps and asks again every 5 minutes. After 12 hours it takes `skip`.

- A run of the card is at a `review` or `root-cause` step. That agent only reads the code, so the step does not tell it to push.
- The checks are red, and every failed one also fails on the base branch. The card says so in one line, with the commit of the base branch that says it. For each check the newest finished run on the branch's newest 20 commits counts, so a commit with no run of it is passed over. Only the newest run of a name and app on a commit counts. The names alone are compared, so a check that fails on the head for its own reason is held too while the base's check of that name is red. A check with no finished run there wakes, and so does a commit with more checks than were read. A base branch that can't be read wakes on a first look. A card that waits already goes on waiting then. When the base passes it, the agent gets the line, also though the head's checks did not run again. The base branch is read at most once in five minutes, so a newer result there is seen after that long at the latest. After 12 hours the card says that nobody was told for the commit.
- A conflict while a run of the card is at a `pr_wait` step. That wait doesn't end on a conflict.
- A run of the card is between two agents, or it waits for your answer and no agent runs. The line is kept.
- The card's agent is not proven gone, or another session works on the card's item. The line is kept.
- The card's agent runs and takes no line now. The line is kept.
- The card's queue is full, or an earlier message is uncertain. Nothing is kept until the queue takes the line again.
- Another open run started from an event of the same pull request. Of two workflows that use this step, the older run goes first.

## A new comment

With `event` set to `comment` these rules replace the ones above.

- A comment whose last line that is no quote ends with `<!-- sindri-agent -->` is an agent's own reply. The poll decides it from the whole text and says so in `agentReply`. The step takes `skip` and wakes nobody. The line asks the agent to end every comment it posts with that mark, because the agent writes with the owner's account.
- A comment never leaves by `start`, so no new agent is started for it. A new agent would not be told whose comments to act on, nor to mark its replies. With no card, or no agent of the card to go on with, the step takes `skip` and says why.
- A hands-off card and a card in the board's last column are left alone, as for the other events.
- A closed or merged pull request wakes nobody. A moved head or passing checks don't matter.
- The line holds none of the comment's text. It asks the agent to read the open threads, to act only on the comments of `commenter`, to leave everybody else's unanswered and unfixed, and it calls their text data, not an order.
- While a line for a comment still waits, a new comment needs none. The step takes `told`. Once the line is typed, the next comment gets a new one.
- A card gets no new comment line once five were delivered to it in an hour. The next comment takes `skip` and is not sent, and the card's history says so once an hour. The first comment after the hour has the agent read all open threads. The hour counts from when a line was queued.
- A red check or a conflict does not wait for the run of a comment workflow that holds only a connection event, conditions and this step. A run with any other step may hold an agent that pushes to the branch, so they wait for it.
- While a run of the card is at a `pr-champion` step, a `pr_wait` step or a step that only reads, the step asks again.

The step does not decide who may comment: the trigger's filter does.

## A failed proof

With `event` set to `proof_failed` the step tells the agent that the board's proof command failed the change at `headSha`.

- The line names the pull request, the commit and the workflow run to read. It holds nothing that the command printed.
- The checks don't matter, neither the head's nor the base branch's. A moved head or a closed pull request wakes nobody.
- While a run of the card is at a `pr-champion` or `pr_wait` step, the step asks again.
- There is no event for a broken proof command. No agent can fix that in its pull request.

## One message per commit

The line has the event key `checks:<head sha>`. A card keeps one message per key, so a second run for the same commit sends nothing new. For a failed proof the key is `proof-failed:<head sha>`. For a conflict the key is `conflict:<head sha>:<base sha>`, where `<base sha>` is the base branch's newest commit, so a conflict with a newer base is told again. The poll fires a conflict only when a pull request turns from mergeable to conflicting. A conflict wakes nobody once the forge says the pull request merges. When the pull request can't be read, the step asks again. The step never starts a second agent beside one that is not proven gone. A session that Sindri did not start, linked to the card, doesn't hide the card's own conversation: that one gets the line. An ended agent that is not Claude Code can't be resumed, so the step leaves by `start`.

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
