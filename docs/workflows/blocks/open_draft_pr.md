# `open_draft_pr`

Pushes the branch of an agent step and opens a draft pull request for a board card. The step does it the same way each time, and the run then knows the pull request: `{{publish.link}}`.

| Config | Type | Meaning |
|---|---|---|
| `from` | text | The `run_agent` or `run_skill` step of this workflow whose branch goes out. Write its name. A reference is refused. |
| `card` | text | The card id (`crd_...`), or a reference to one. |
| `title` | text | The pull request's title. Sindri redacts it, makes one line of it, and then cuts it to 200 characters. |
| `body` | text, optional | The pull request's body. |

| Output | Type | Meaning |
|---|---|---|
| `link` | string | The pull request's link. |
| `number` | number | Its number. |
| `branch` | string | The remote branch: `sindri/<card id>`. |
| `sha` | string | The commit that the branch holds. |
| `outcome` | string | `opened`, `updated` or `unchanged`. |

The node has no field for a repository, a branch, a base or a commit. Sindri finds them:

- The local branch is the one Sindri made for the `from` step. Sindri reads its commit from the repo's checkout in the profile. It never reads the agent's own report of a branch or a commit.
- After "Run again" from a later step, the `from` step did not run in the new run. Sindri then takes the branch of the run that ran the step. A continued step keeps the branch of its first run, and Sindri takes that one.
- Inside a `for_each`, a `from` step of the same loop has a branch per item, and Sindri takes the branch of the same item.
- The remote branch is `sindri/<card id>`. Sindri makes the name, so no workflow can name `main` or a protected branch.
- The base is the repository's default branch.
- The repository is the `origin` of that checkout, on a host of `workflow.forge.hosts`.

The pull request is always a draft. The step can't mark it ready and can't merge it.

## The card

After the pull request is open, Sindri shows it on the card:

- The pull request is the card's main link.
- With Auto-move on, a card that is left of `Drafts` moves to `Drafts`.
- With Auto-move off, the card stays. It says that its draft pull request is open.
- A run that a column's binding started only links. The binding decides where the card goes.

A pull request that the card's agent opened by hand also shows on the card. The `board-pr-sweep` service looks every 5 minutes. It asks the forge once for each repo for its open pull requests. Then it looks for the card's branch in that list.

The sweep knows these branches: the ones that the card links, the worktree of each agent that the card links, and `sindri/<card id>` of this step. It asks only in the board's repo, so it does not find a pull request in another repo.

A draft goes to `Drafts`, any other pull request to `In Review`. A card in `Drafts` moves to `In Review` when its draft is marked ready, also after 24 hours. A card that somebody moved by hand stays. The card moves only for a pull request from the last 24 hours. For an older one the card links it, stays and says why.

The sweep never takes a fork's pull request, nor one from the default branch, `main`, `master` or `develop`. A card keeps a pull request that somebody closed without a merge, so the sweep does not link the next one.

A card that refuses the write (hands-off, removed, or the pull request belongs to other work) does not fail the step. The pull request stays open.

## What the step needs

- The profile allows the push: `sandbox.repos.<repo>.allowPush: true`. Without it the step fails and names the key.
- A person or an agent session starts the run. A service of Sindri can't start a workflow that has this step.
- Sindri has a forge credential (`sindri doctor` shows it). The step uses that one. It reads no token from a file or from the run.

## What validation checks

`sindri wf validate` and activation refuse a `from` that could only fail in a run:

- The step does not exist, or it is not a `run_agent` or `run_skill` step.
- The step is not upstream of this node, or a path to this node skips it. Its branch could go out before the step has finished.
- The step is inside a `for_each` and this node is outside that loop. The step then has a branch per item.

## What it checks before the push

The step scans every commit that `origin` does not have yet for secrets. It is the scan of `sindri scrub --pushed`. It reads the lines that each commit adds, and each commit's message. A finding fails the step, and so does a scan that can't run. Nothing is pushed then.

The scan has limits:

- It knows `origin` as the checkout last fetched it. A commit that only another remote has is scanned. A commit that `origin` already has is not scanned again.
- It reads added lines and commit messages. It does not read author names, tag messages or the content of a file that git stores outside the repository.
- It finds the secrets that Sindri's patterns know. It is not a review of what the agent wrote.
- The step sends the commit that its branch points at. The agent of the step can point that branch at any commit of the checkout. Allow the push only for a repo whose local commits may all be published.

The step also refuses a `from` step that made no commit, before anything is pushed. Sindri compares with the default branch as the checkout last fetched it.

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
- The `from` step made no commit.

A test run records "would have: open a draft pull request" and pushes nothing.

## Example

The step links the pull request to the card itself, so the workflow needs no link node.

```json
{
  "version": 1, "name": "Card to draft pull request",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "build", "type": "run_agent", "config": { "repo": "web", "prompt": "Build the card {{trigger.payload.cardId}}. Commit on your branch. Do not push.", "outputs": { "summary": "string" } } },
    { "id": "publish", "type": "open_draft_pr", "config": { "from": "build", "card": "{{trigger.payload.cardId}}", "title": "{{trigger.payload.title}}", "body": "{{build.summary}}" } }
  ],
  "edges": [
    { "from": "start", "to": "build" },
    { "from": "build", "to": "publish" }
  ]
}
```
