# `open_draft_pr`

Pushes the branch of an agent step and opens a draft pull request for a board card. The step does it the same way each time, and the run then knows the pull request: `{{publish.link}}`.

| Config | Type | Meaning |
|---|---|---|
| `from` | text | The `run_agent` step of this workflow whose branch goes out. Write its name. A reference is refused. |
| `card` | text | The card id (`crd_...`), or a reference to one. |
| `title` | text | The pull request's title. The step makes one line of it and, after the redaction, cuts it to 200 characters. |
| `body` | text, optional | The pull request's body. |

| Output | Type | Meaning |
|---|---|---|
| `link` | string | The pull request's link. |
| `number` | number | Its number. |
| `branch` | string | The remote branch: `sindri/<card id>`. |
| `sha` | string | The commit that the branch holds. |
| `outcome` | string | `opened`, `updated` or `unchanged`. |

The node has no field for a repository, a branch, a base or a commit. Sindri finds them:

- The local branch is the one Sindri made for the `from` step in this run. Sindri reads its commit from the repo's checkout in the profile. It never reads the agent's own report of a branch or a commit.
- The remote branch is `sindri/<card id>`. Sindri makes the name, so no workflow can name `main` or a protected branch.
- The base is the repository's default branch.
- The repository is the `origin` of that checkout, on a host of `workflow.forge.hosts`.

The pull request is always a draft. The step can't mark it ready and can't merge it.

## What the step needs

- The profile allows the push: `sandbox.repos.<repo>.allowPush: true`. Without it the step fails and names the key.
- A person or an agent session starts the run. A service of Sindri can't start a workflow that has this step.
- Sindri has a forge credential (`sindri doctor` shows it). The step uses that one. It reads no token from a file or from the run.

## What it checks before the push

The step scans every commit that the push would send for secrets. It is the scan of `sindri scrub --pushed`. A finding fails the step, and so does a scan that can't run. Nothing is pushed then.

**The repo's own `pre-push` hook file does not run.** Sindri's push switches git hooks off on purpose. A hook file can come from the branch itself, and it would run outside the sandbox with code that an agent wrote. Don't rely on a repo hook to check what this step sends. Put such a check in a step before it.

The title and the body are data. A model or a stranger's issue can write them, so Sindri redacts secrets in both, and sends them only inside the forge request. They never become an argument of a command.

## A second run, and a retry

The step looks first. It finds the card's pull request by the branch `sindri/<card id>` and a hidden marker in the body.

| What the step finds | What it does | `outcome` |
|---|---|---|
| No branch and no pull request | Pushes, then opens the draft. | `opened` |
| The branch at this commit, and no pull request | Opens the draft. This is the case after a cut between the push and the open. | `opened` |
| An open pull request at this commit | Nothing. | `unchanged` |
| An open pull request at an older commit that this commit contains | Pushes with a lease on the older commit. | `updated` |

So a retry after a crash opens no second pull request.

## When it fails

- The pull request's branch holds a commit that the step's branch does not contain. Sindri never forces a push.
- The remote branch holds another commit, and no open pull request of the card uses it.
- No repo of the profile holds the step's branch: `from` names no agent step of this run, or that step has not run.
- The forge refuses the push or the pull request.
- The step runs again by `sindri wf rerun --from <this step>`. That is a new run, and the `from` step did not run in it, so no branch is there. Run again from the agent step instead.

A test run records "would have: open a draft pull request" and pushes nothing.

## Example

Link the pull request to the card with [`board_card_link`](board_card_link.md), so the card moves by itself.

```json
{
  "version": 1, "name": "Card to draft pull request",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "build", "type": "run_agent", "config": { "repo": "web", "prompt": "Build the card {{trigger.payload.cardId}}. Commit on your branch. Do not push.", "outputs": { "summary": "string" } } },
    { "id": "publish", "type": "open_draft_pr", "config": { "from": "build", "card": "{{trigger.payload.cardId}}", "title": "{{trigger.payload.title}}", "body": "{{build.summary}}" } },
    { "id": "link", "type": "board_card_link", "config": { "cardId": "{{trigger.payload.cardId}}", "kind": "pr", "reference": "{{publish.link}}", "primary": true } }
  ],
  "edges": [
    { "from": "start", "to": "build" },
    { "from": "build", "to": "publish" },
    { "from": "publish", "to": "link" }
  ]
}
```
