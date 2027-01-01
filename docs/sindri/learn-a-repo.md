# Learn a repo

Sindri drafts what it needs to run a repo's app, from files that the repo already holds. A person reads the draft before anything is written.

This is row 119 of the [parity list](../parity/clawban.md). Part of issue 6114.

## What is drafted

| Draft | State |
|---|---|
| The workshop file, `.agentic-workflow/workshop.json` ([how a repo's app starts](workshop.md)) | built |
| Pages whose paths come from file names | verified against the running app |
| A recipe for tests that sign in and click (row 120) | not built |

## From what

Static discovery reads files only. It starts no processes, sends no requests and asks no model.

| File | What it gives |
|---|---|
| `package.json`, also of each workspace (`workspaces`, `pnpm-workspace.yaml`) | one server for each package with a `dev` or `start` script, and the install step before them |
| `package-lock.json`, `pnpm-lock.yaml`, `yarn.lock`, `bun.lock` | the program: npm, pnpm, yarn or bun |
| `Properties/launchSettings.json` beside one project file | one server for each project whose profile serves a web address |
| `compose.yaml` or `docker-compose.yml` at the root | one command that starts the services that the repo doesn't build |
| `process-compose.yaml` or `process-compose.yml` at the root | a summary of process names. If no package or project supplies a server, the draft starts the group with [process-compose up](https://f1bonacc1.github.io/process-compose/cli/process-compose_up/) and disables its terminal UI, management server and automatic dotenv loading |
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

In the app, press `Try it` on a card whose repo has no workshop file, then `Draft it from the repo's files`. The page shows the steps, the files they come from and what to check. `Save the file` writes it into the card's worktree. Then the page asks for the approval. Nothing runs before that.

If the drafted steps change between reads, Sindri refuses the write. The draft hash covers the steps. A script body, a process command or a route observation can change without changing those steps.

## Which routes answered

When an approved run becomes ready, Sindri probes the server marked `open`. Only the numeric loopback address of that server can receive the requests. A local proxy can serve as that server. The probe follows no redirects and sends no cookies.

Sindri looks under `app`, `src/app`, `pages` and `src/pages` in the server's working directory. It recognizes JavaScript and TypeScript pages, including JSX and TSX. For example, `app/orders/page.tsx` and `pages/orders/index.tsx` both suggest `/orders`. It skips dynamic segments and `pages/api`. A pass visits up to 256 folders and checks up to 32 paths within ten seconds.

A 2xx GET response proves that the path answered. A fallback page can also answer 200. Sindri keeps no response body. It records the SHA-256 of the page and each applicable layout under `$AW_SINDRI_HOME/workshop/routes/`, in a separate file per checkout.

Run `sindri workshop draft --json` to see each path, its state and `sourceHashes`. Each read compares the saved hashes with the current files. A changed, missing or unreadable file makes the route stale. The next completed probe replaces the observations. Reading a draft never contacts the server.

## What goes stale, and when

| What | Stale when | Today |
|---|---|---|
| A route proof | a source hash no longer matches | the CLI shows `Stale` instead of `Proven` |
| A draft on the screen | its steps change | each read drafts again |
| A written workshop file | a script, a project or a service is added, renamed or removed | not noticed. The next start fails and says which step |
| An approval | a step in the file changes | the approval no longer counts |

A written workshop file keeps no source hashes. Route proofs stay separate from the steps and the approval.

## What the draft can't know

- Which path shows a page. Every server gets `ready: "/"`. An API often needs another path.
- Whether a program reads `PORT`. Sindri sets `PORT`, and passes `--port` to Vite and Next and `--urls` to .NET.
- Which of several servers is the app. A person sets `open` on the right one.

The draft says each of these as a line under the steps.

## Source

Ported from Clawban, blood/learn/discover.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
