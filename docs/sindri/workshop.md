# Workshop: how a repo's app starts

A repo says in `.agentic-workflow/workshop.json` how its app starts. Sindri shows the steps. A person approves them once.

This repo's Workshop file serves the course in `docs/sindri-course` with Python 3 on `127.0.0.1`.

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
| `settings` | A file with settings, relative to the worktree. Sindri shows the name of the file and the names it sets, never a value. It refuses names that belong to other programs, such as `PATH`, and says which one. |
| `open` | The server whose page opens. A file with one server doesn't need it. |

`{port}` in `run` is the server's own port. `{port:api}` is the port of the earlier server `api`.

A step that needs a variable with a port in it sets it in `run`: `["/usr/bin/env", "API_URL=http://127.0.0.1:{port:api}", "npm", "run", "dev"]`.

Sindri reads every settings file once, when the run starts. An earlier step can't create a settings file for a later one: that step fails, and the next start needs a new approval.

Sindri refuses a field it doesn't know and a character that a reader can't see. A path that leads out of the repo is refused. The file has at most 64 KB. The schema is `schemas/repo-config/workshop.schema.json`.

## While it runs

A server can listen through a child process. Sindri counts an answer only when it can trace the listener to the run. If a container proxy hides the owner, start the server directly on the host.

Once all steps are ready, Sindri checks the ports every 5 seconds. If an unrelated program takes a port or a server listens beyond loopback, Sindri checks again after 250 milliseconds. If the problem persists, Sindri ends the run, marks it `failed` and explains why. It leaves unrelated programs alone.

If a port closes or Sindri loses sight of its owner, the run continues without showing a URL. The URL returns when Sindri can verify the listeners again.

## The approval

1. Run `sindri workshop show` in the worktree. It prints the steps, what their settings files set, and one hash.
2. Read them.
3. Run `sindri workshop approve <hash>` in a terminal. You see the steps and the settings file before you approve them.
4. Type `yes`.

- The hash covers every field of every step and the settings files. A changed step or settings file needs a new approval, and so does a worktree whose settings file differs. A run uses the settings that were approved. A change of the file's layout doesn't.
- An approval counts for one repo in one folder, in all its worktrees.
- When the file changed after `show`, `approve` is refused with `SND-WORKSHOP-003`.
- A person approves at the keyboard. An agent session can read the steps.
- The approval covers the steps and settings files, not the files they run. A script that a step names can change without a new approval.

Sindri keeps the approvals in `$AW_SINDRI_HOME/workshop/approvals.json`, readable by the owner alone. It never writes them into the repo.

## Commands and routes

| Command | Route |
|---|---|
| `sindri workshop show [--repo <r>] [--worktree <path>] [--json]` | `GET /sindri/workshop?repo=&worktree=` |
| `sindri workshop approve <hash> [--repo <r>] [--worktree <path>] [--json]` | `POST /sindri/workshop/approve` with `{hash, repo, worktree}` |
| `sindri workshop draft [--repo <r>] [--worktree <path>] [--json]` | `GET /sindri/workshop/draft?repo=&worktree=` |
| `sindri workshop draft <hash> [--repo <r>] [--worktree <path>] [--json]` | `POST /sindri/workshop/draft/write` with `{hash, repo, worktree}` |

The last two draft the file from the repo's own files: [learn a repo](learn-a-repo.md).

Without `--repo` and `--worktree` the command takes the checkout of the current folder. With only `--repo` it takes that repo's main checkout. The folder must be in a repo of the profile or in one of its worktrees.
