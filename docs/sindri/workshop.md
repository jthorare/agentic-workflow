# Workshop: how a repo's app starts

A repo says in `.agentic-workflow/workshop.json` how its app starts. Sindri shows the steps. A person approves them once.

Then a person starts the app from any worktree of the repo, and stops it again. This repo's Workshop file serves the course in `docs/sindri-course` with Python 3 on `127.0.0.1`.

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
- An approval counts for one repo in one folder, in all its worktrees that hold the repo's own commits.
- Sindri asks again when the commits of a worktree may come from a fork. That yes counts for this worktree and its current commit only.
- A commit is the repo's own when a branch of the repo's own remote has it, or when it was made on this computer. The author's name counts for nothing. In doubt Sindri asks.
- The repo's own remote is the only one, or the one with the name `origin`.
- When the file changed after `show`, `approve` is refused with `SND-WORKSHOP-003`.
- A person approves at the keyboard. An agent session can read the steps.
- The approval covers the steps and settings files, not the files they run. A script that a step names can change without a new approval.

Sindri keeps the approvals in `$AW_SINDRI_HOME/workshop/approvals.json`, readable by the owner alone. It never writes them into the repo.

## The run

`sindri workshop start` starts the approved steps in order and prints the address of the page. Sindri refuses steps that no person approved with `SND-WORKSHOP-005`.

- A person starts and stops the app. An agent session can read the state.
- Each server gets a free port of its own. `PORT` holds it too. Two worktrees can run at the same time, and a worktree has one open run.
- A step starts with a clean environment. It gets `PATH`, `HOME`, the user, the shell, the language, the time zone, the values of its settings file and `HOST=127.0.0.1`. No sign-in, token or setting of Sindri reaches it.
- A settings file has a `NAME=value` on each line. It can't set `PATH` or a variable of the loader.
- A server must listen on this computer only. When its port is open to the network, Sindri ends the run.
- A server is ready when its own process answers on its port.
- A server that ends by itself ends the whole run: `stopped by a crash`. `sindri workshop status <run>` shows its last lines. Sindri takes the settings' values and known secrets out of the lines.

`sindri workshop stop <run>` ends each process that the run started, and its children. A process gets 5 seconds to end by itself. Sindri does the same when it stops. After a crash of Sindri, the next start ends what the open runs left.

These limits hold:

- A server that runs only in a container doesn't become ready. Its port belongs to another user's program, so Sindri can't tell that it is the step's own server. The failure says so.
- Sindri checks the port that it gave to a server. It doesn't look at other ports that the server opens.

## Commands and routes

| Command | Route |
|---|---|
| `sindri workshop show [--repo <r>] [--worktree <path>] [--json]` | `GET /sindri/workshop?repo=&worktree=` |
| `sindri workshop approve <hash> [--repo <r>] [--worktree <path>] [--json]` | `POST /sindri/workshop/approve` with `{hash, repo, worktree, commit}` |
| `sindri workshop draft [--repo <r>] [--worktree <path>] [--json]` | `GET /sindri/workshop/draft?repo=&worktree=` |
| `sindri workshop draft <hash> [--repo <r>] [--worktree <path>] [--json]` | `POST /sindri/workshop/draft/write` with `{hash, repo, worktree}` |
| `sindri workshop start [--repo <r>] [--worktree <path>] [--no-wait] [--json]` | `POST /sindri/workshop/start` with `{repo, worktree}` |
| `sindri workshop status [<run>] [--json]` | `GET /sindri/workshop/runs`, `GET /sindri/workshop/runs/{run}` |
| `sindri workshop stop <run> [--json]` | `POST /sindri/workshop/runs/{run}/stop` |

The `draft` commands draft the file from the repo's own files: [learn a repo](learn-a-repo.md).

Without `--repo` and `--worktree` the command takes the checkout of the current folder. With only `--repo` it takes that repo's main checkout. The folder must be in a repo of the profile or in one of its worktrees.

## Let an agent write the file

Press `Try it` on a card whose repo has no workshop file (`.agentic-workflow/workshop.json` or `process-compose.yaml`). The page shows four steps.

1. Press `Set it up with an agent`. Sindri makes a setup card for the repo and starts its agent. The card's notes hold the four-step guide (`Discover` via `sindri workshop draft`, `Draft`, `Verify` via `sindri workshop show`, and `Save`). The repo needs a board.
2. The agent writes the file on the card's branch. It doesn't run the steps or `sindri workshop approve`. Another card of the repo now says `An agent is setting this up`.
3. Open the setup card and press `Try it`. Read the steps and approve them.
4. Sindri starts the app. It is ready when the server's own process answers on its port.

Then merge the setup card's pull request. New cards of the repo have the file.

A setup card that is done or removed is not used again: the next press makes a new one.

Ported from Clawban, `blood/screens/work/trial.blood` and `blood/screens/workshop/setup.blood` at `5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0`. See `NOTICE.md`.

After a failed start, or for a file that isn't valid, `Ask the agent to fix it` shows the exact text for the card's agent: the reason and the last lines of the step, with secrets taken out. Nothing goes until you press `Send to the agent`. Steps that changed need a new approval.
