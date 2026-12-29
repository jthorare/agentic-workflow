# Learn a repo

Sindri drafts what it needs to run a repo's app, from files that the repo already holds. A person reads the draft before anything is written.

This is row 119 of the [parity list](../parity/clawban.md). Part of issue 6114.

## What is drafted

| Draft | State |
|---|---|
| The workshop file, `.agentic-workflow/workshop.json` ([how a repo's app starts](workshop.md)) | built |
| The routes of the app, and the pages a check can open | not built |
| A recipe for tests that sign in and click (row 120) | not built |

## From what

Sindri reads files only. It runs nothing and asks no model.

| File | What it gives |
|---|---|
| `package.json`, also of each workspace (`workspaces`, `pnpm-workspace.yaml`) | one server for each package with a `dev` or `start` script, and the install step before them |
| `package-lock.json`, `pnpm-lock.yaml`, `yarn.lock`, `bun.lock` | the program: npm, pnpm, yarn or bun |
| `Properties/launchSettings.json` beside one project file | one server for each project whose profile serves a web address |
| `compose.yaml` or `docker-compose.yml` at the root | one command that starts the services that the repo doesn't build |
| `.env` beside a package or a project | its name as `settings`. Sindri never opens it for a draft |

## What never goes into a draft

- A setting's value. Nothing is copied from `.env`, from the variables of a launch profile or from a compose file.
- The text of a script. The draft runs the script by its name.
- A file that leads out of the repo, or a file over 1 MB.

## Who writes it

1. `sindri workshop draft` shows the steps, the files they come from, what to check, and the draft's hash. An agent session may run it.
2. `sindri workshop draft <hash>` shows the steps again and asks. A person types `yes` at the keyboard.
3. Sindri writes the file. It never replaces a file that is there.
4. The written file is not approved. [`sindri workshop approve`](workshop.md#the-approval) still applies.

When the repo changed between step 1 and step 2, the hash no longer fits and nothing is written.

## What goes stale, and when

| What | Stale when | Today |
|---|---|---|
| A draft on the screen | a file it was read from changes | each read drafts again; nothing is kept |
| A written workshop file | a script, a project or a service is added, renamed or removed | not noticed. The next start fails and says which step |
| An approval | a step in the file changes | the approval no longer counts |

Not built: a written file keeps the hashes of the files it was drafted from, and Sindri marks the step whose file changed.

## What the draft can't know

- Which path shows a page. Every server gets `ready: "/"`. An API often needs another path.
- Whether a program reads `PORT`. Sindri sets `PORT`, and passes `--port` to Vite and Next and `--urls` to .NET.
- Which of several servers is the app. A person sets `open` on the right one.

The draft says each of these as a line under the steps.

## Source

The idea of reading a repo's files into boot steps is Clawban's (`blood/learn/discover.blood` and `packages.blood` at `f7bcc83b`). See `NOTICE.md`.
