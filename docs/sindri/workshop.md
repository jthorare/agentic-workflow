# Workshop: how a repo's app starts

A repo says in `.agentic-workflow/workshop.json` how its app starts. Sindri shows the steps. A person approves them once.

This page covers the file and the approval. Starting and stopping the app comes in the next part of issue 7047.

## The file

```json
{
  "version": 1,
  "steps": [
    { "name": "install", "kind": "command", "run": ["npm", "ci"], "dir": "web" },
    { "name": "api", "kind": "server", "run": ["python3", "api.py", "{port}"], "ready": "/health", "settings": ".env" },
    { "name": "web", "kind": "server", "run": ["npm", "run", "dev", "--", "--port", "{port}"], "dir": "web", "ready": "/", "open": true }
  ]
}
```

The steps start in this order.

| Field | Meaning |
|---|---|
| `name` | 1 to 40 lower-case letters, digits and `-`. Each name is used once. |
| `kind` | `command` is done when it ends with 0. `server` stays up and is ready when its path answers. |
| `run` | The program and its arguments. No shell reads them. |
| `dir` | The folder the step runs in, relative to the worktree. |
| `ready` | The path of a server that answers when it is ready. A command has none. |
| `settings` | A file with settings, relative to the worktree. Sindri shows the name of the file and never its values. |
| `open` | The server whose page opens. A file with one server doesn't need it. |

`{port}` in `run` is the server's own port. `{port:api}` is the port of the earlier server `api`.

Sindri refuses a field it doesn't know and a character that a reader can't see. A path that leads out of the repo is refused. The file has at most 64 KB. The schema is `schemas/repo-config/workshop.schema.json`.

## The approval

1. Run `sindri workshop show` in the worktree. It prints the steps and their hash.
2. Read the steps.
3. Run `sindri workshop approve <hash>` in a terminal. You see the steps before you approve them.
4. Type `yes`.

- The hash covers every field of every step. A changed step needs a new approval. A change of the file's layout doesn't.
- An approval counts for one repo in one folder, in all its worktrees.
- When the file changed after `show`, `approve` is refused with `SND-WORKSHOP-003`.
- A person approves at the keyboard. An agent session can read the steps.
- The approval covers the steps, not the files they run. A script that a step names can change without a new approval.

Sindri keeps the approvals in `$AW_SINDRI_HOME/workshop/approvals.json`, readable by the owner alone. It never writes them into the repo.

## Commands and routes

| Command | Route |
|---|---|
| `sindri workshop show [--repo <r>] [--worktree <path>] [--json]` | `GET /sindri/workshop?repo=&worktree=` |
| `sindri workshop approve <hash> [--repo <r>] [--worktree <path>] [--json]` | `POST /sindri/workshop/approve` with `{hash, repo, worktree}` |

Without `--repo` and `--worktree` the command takes the checkout of the current folder. With only `--repo` it takes that repo's main checkout. The folder must be in a repo of the profile or in one of its worktrees.

## Let an agent write the file

Press `Try it` on a card whose repo has no workshop file. The page shows four steps.

1. Press `Set it up with an agent`. Sindri makes a setup card for the repo and starts its agent. The card's notes say what the agent is told. The repo needs a board.
2. The agent writes the file on the card's branch. It doesn't run the steps. Another card of the repo now says `An agent is setting this up`.
3. Open the setup card and press `Try it`. Read the steps and approve them.
4. Sindri starts the app. It is ready when the server's own process answers on its port.

Then merge the setup card's pull request. New cards of the repo have the file.

A setup card that is done or removed is not used again: the next press makes a new one.
