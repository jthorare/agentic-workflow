---
name: clickable-prototype
description: "Use when a designer or PM wants to click through 2-3 options of a screen inside the real running app, built from its real components and seeded data, switchable from a small dev-only pill. Local only: the prototype branch is never pushed. Not for HTML drafts outside the app (design-mockup-web), proof that a real change works (verify-web, ui-evidence), or code that will merge."
argument-hint: "<feature-slug> [--route <path>]"
allowed-tools: Bash(git *), Bash(bash /*/prototypes/*/preflight.sh), Bash(bash /*/prototypes/*/teardown.sh *), Bash(node /*/prototypes/*/probe.mjs *), Bash(cd *), Bash(ls *), Bash(mkdir *), Bash(date *), Bash(echo *), Bash(printf *), Bash(chmod *), Bash(dirname *), Bash(basename *), Bash([ *), Bash(source *), Bash(SHARED_DIR=*), Bash(MAIN=*), Bash(SLUG=*), Bash(WT=*), Bash(BASE=*), Bash(HOOKS=*), Read, Write, Edit, Glob, Grep, AskUserQuestion
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

---

# Clickable Prototype: live design options in the real app

Build 2-3 options of one screen **inside the project's own app**, running on the user's machine with seeded data, and hand back a local URL, a login and how to flip between the options. The options are made from the app's real components and tokens, so what the user clicks is what the product would feel like.

Five phases, each ending at a gate. Do not start a phase before the previous gate passes. At each gate **Ask the user** (approve / change X / stop), unless they said to run autonomously.

What you hand back: a `localhost` URL, a login, a small floating switcher with every option reachable, and screenshots you opened and compared yourself. No published link, no PR preview, no screenshot-only click-through.

Output lives in `$AW_DIR/prototypes/<slug>/` (brief, probe, shots). Templates are in `references/`:

- `references/switcher-template.md`: the dev-only switcher and the mount pattern (React/TypeScript worked example, notes for other frameworks)
- `references/preflight-template.sh`: the Phase 2 preflight projects fill in
- `references/teardown-template.sh`: the one-command stop and discard
- `references/probe-template.md`: the Playwright probe that selects each option, screenshots it and counts page errors
- `references/gotchas.md`: what was found on earlier runs

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Hard rules

1. **Never push the prototype branch and never open a PR for it.** The branch is `local-prototype/<slug>`, local only, with no upstream. Phase 2 installs a worktree-scoped `pre-push` hook that always exits 1, so every `git push` from the prototype worktree fails, whatever the remote, URL or refspec. A deliberate bypass (`--no-verify`, another checkout, `gh pr create`) is still possible, so the rule is on you.
2. **Gate everything on the dev build.** The switcher, the option bodies and every mount edit must render exactly the real UI when the dev flag is off (`import.meta.env.DEV` in Vite, `process.env.NODE_ENV !== "production"` elsewhere).
3. **No data-path changes.** No edits to the API, shared packages, queries, schema or migrations, and no flags the server reads. Options are display only. Fake the data an option needs as constants inside the prototype file, never in the database or a request.
4. **One prototype file per feature plus minimal mount edits.** All option bodies live together in one `<Feature>Prototype` file next to the real screen. Edits to real files are a few lines: an import, a swap, one switcher mount. Every option, including the real screen as `current`, is reachable from the switcher.
5. **Build from the app's real components and tokens.** Use its component library, icon set and token classes or variables. No hand-picked hex, no new primitives, no look-alike markup.
6. **Never touch a shared or non-local database or service.** Run only the stack the project documents for local seeded use. Before any seed or start command, print the effective database host and API base URL (from the env files and config the command reads) and continue only when each is loopback (`localhost`, `127.0.0.1`, `::1`, a unix socket, or a container name on the local docker network); otherwise stop and **Ask the user**.
7. **Never edit files or switch branches in the user's main checkout.** All edits and runs happen in the prototype worktree. Git metadata commands against the main checkout (`fetch`, `worktree add` / `remove`, `branch -D`) are fine.

## Design rules

- **Match the real screen first.** Before drawing any option, screenshot the real screen and compare it with the prototype's `current` option. If they differ, the prototype is not built from the real thing yet.
- **Low on-screen noise.** Number chips and badges on every row get rejected. Prefer one clear affordance per idea, shown where the user already looks.
- **Motion over static badges for anything new.** A new or changed affordance announces itself with a short animation (shimmer, slide, settle), not a permanent badge.
- **No recovery UX for states the design makes impossible.** If an option's rules prevent a state, do not build an error or undo path for it.
- **Name options by what they do** ("Inline in the cell", "Side panel"). The switcher shows the letter and the name.
- **2-3 options.** More than 3 is a different exercise (`design-shotgun`, with mockups).

## Phase 1: Brief

Goal: write down what will be built so the user can correct it cheaply. Ask only for what you cannot read from the repo.

First resolve the output directory (shell state does not persist, so **echo the absolute path and reuse that literal path in every later shell call; the same goes for the main, worktree and slug values echoed in Phase 2**; subagents and fresh shells cannot resolve `$AW_DIR`):

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
mkdir -p "$AW_DIR/prototypes/<slug>/shots"
echo "proto-dir: $AW_DIR/prototypes/<slug>"
```

Write `$AW_DIR/prototypes/<slug>/brief.md`:

- **Slug**: kebab-case, e.g. `<feature>-header-actions`.
- **Screen and route**: the real route or page file and the URL shape (read the router, and the nearest `AGENTS.md` / `CONTEXT.md`). Which view or tab.
- **Persona and login**: which seeded account the screen needs.
- **The 2-3 options in words**: for each, what changes on screen, which real component is swapped or wrapped, and the one interaction to click through.
- **Seed needs**: what the project's seed provides, and anything an option needs that it lacks. Prefer constants inside the prototype over changing the seed when the data is only decoration.
- **Flags**: client-side flags the screen needs (set from the probe).

**Gate 1:** the user approves the brief.

## Phase 2: Stack

Find how this project runs locally with seeded data, in this order:

1. The project's own run/dev skill, if it has one (check the skill list, `.agents/skills/`, `.claude/skills/`).
2. `AGENTS.md`, `CLAUDE.md`, `README`, `package.json` scripts, `docs/` (the same places `verify-web` looks for the app URL and port).
3. If neither gives a local stack with seeded data and a login, **Ask the user** for: the start command, the seed command, the login, the route.

Record what you found in `brief.md` under **Stack**: start command, seed command, URL, login, where credentials live, the ports it binds, and what it needs installed or logged in. Never invent a login or a port.

**Reuse the project's stack and demo scripts as they are.** Do not edit or copy them for the prototype. If they do something a user should know about, say so in the hand-back and in `brief.md`: listening on all interfaces (reachable from the local network), public seed logins, or dropping and reseeding a shared database. If the stack would touch a database other people use, stop (hard rule 6).

**Preflight first.** Copy `references/preflight-template.sh` to `<proto-dir>/preflight.sh` and fill in only what this stack needs, from the run skill or docs: container runtime, package manager, secrets or login, free ports, free disk. Do not hardcode tools the project does not use. Run it as its own Bash call with the literal absolute path (`bash /abs/.../prototypes/<slug>/preflight.sh`, so the allowlist matches); it prints one plain-language fix per miss and exits 1 on any miss. Stop and relay the fixes until it passes.

Create the worktree and block pushes from it (see Git mode). Never edit repo-wide hooks or the main checkout's remote. Shared-config side effects, noted in `brief.md`: `extensions.worktreeConfig=true` is written into the shared `.git/config` (inert for other worktrees, it only makes git read a per-worktree `config.worktree` file; harmless on git 2.20 or newer; it stays after teardown), `git fetch origin` updates the remote-tracking refs (they stay), and git adds the worktree's metadata under `.git/worktrees/` (teardown removes it). The hook path goes in this worktree's `config.worktree`, so the main checkout still pushes normally. Each Bash call is a fresh shell, so every block sets its own variables.

Ask Sindri for the tree first, in a Bash call of its own:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
MAIN=$(git rev-parse --show-toplevel)           # the checkout you were started in; never edit it
BASE=$(git -C "$MAIN" symbolic-ref --short refs/remotes/origin/HEAD 2>/dev/null || echo origin/main)
git -C "$MAIN" fetch origin
cd "$MAIN" && "$SHARED_DIR/sindri-worktree.sh" create local-prototype/<slug> "$BASE"; echo "exit $?"
```

- `exit 0`: the printed path is the worktree. Skip the second block.
- `exit 3`: the repo is not Sindri-profiled and nothing was made. Run the second block.
- Any other exit: stop and show the message.

Only after `exit 3`, run the git fallback as a **separate** Bash call. In a profiled repo the worktree hook denies a call that holds a `git worktree add` anywhere, so never join the two blocks:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
MAIN=$(git rev-parse --show-toplevel)
SLUG=<slug>
WT="$(cd "$MAIN" && "$SHARED_DIR/worktree-path.sh" proto-$SLUG)" || exit 1   # one worktree root per repo (AW_WORKTREE_ROOT, .agentic-workflow/worktrees.json)
BASE=$(git -C "$MAIN" symbolic-ref --short refs/remotes/origin/HEAD 2>/dev/null || echo origin/main)
git -C "$MAIN" worktree add --no-track -b local-prototype/$SLUG "$WT" "$BASE" && echo "$WT"
```

Then block every push from the worktree: a pre-push hook that always fails, kept outside the tree.

```bash
MAIN=$(git rev-parse --show-toplevel)
SLUG=<slug>
WT=<the printed path>
HOOKS="<proto-dir>/hooks"                       # the absolute proto-dir echoed in Phase 1
mkdir -p "$HOOKS"
printf '#!/bin/sh\necho "prototype branches are never pushed" >&2\nexit 1\n' > "$HOOKS/pre-push"
chmod +x "$HOOKS/pre-push"
git -C "$MAIN" config extensions.worktreeConfig true    # shared config, needed before --worktree works
git -C "$WT" config --worktree core.hooksPath "$HOOKS"  # this worktree only
echo "main=$MAIN wt=$WT slug=$SLUG"
```

Shell state does not persist: from here on use the literal paths echoed above (`<main>`, `<wt>`, `<slug>`) and `<proto-dir>` from Phase 1 in every shell call, never `$MAIN`, `$WT` or `$SLUG`.

If `refs/remotes/origin/HEAD` is unset and `origin/main` does not exist, **Ask the user** for the base branch.

Before any seed or start command, apply hard rule 6: print the database host and API base URL and continue only on loopback.

Then, from the worktree, install dependencies only if the project needs them (its own install, never another checkout's `node_modules`), start the stack and seed it with the commands you recorded, one at a time.

Rules for this phase:

- Run installs, the stack and type-checks one at a time. Heavy jobs in parallel crash the machine.
- Run each install, seed and lint through `aw-run -- <command>` (`capabilities.md` "Run a command with long output"). The full log stays in the run folder; you read the summary. Read more with `aw-run show <run folder> --grep RE`. Never start the stack through `aw-run`. It waits for the command to end, then stops whatever the command left running, so a dev server dies with it. Start the stack as the project documents, with its output redirected to `<proto-dir>/stack.log`, and read that file's last 50 lines. `aw-run` is not pre-allowed, so each of these asks permission like any other command.
- If a port is already in use, a stack is already running (maybe another worktree's). Ask before stopping it.
- Re-seeding can change every id and URL. Re-run the probe after every seed.
- After the stack is up and again after the first page load, run `git -C <wt> status --short`. Dev servers sometimes rewrite a tracked generated file; `git checkout -- <file>` it before you diff.

Write the probe now, from `references/probe-template.md`: copy it to `<proto-dir>/probe.mjs` (the absolute path echoed in Phase 1) and set `CONFIG` (route, login, ready selector, switcher storage key) with `OPTIONS` holding `current` only. The output directory comes from `--out <dir>`; the probe exits with an error if it is missing.

**Gate 2:** run `cd <wt> && node <proto-dir>/probe.mjs --out <proto-dir> --baseline` (the switcher does not exist yet, so it screenshots the real screen as `current-baseline.png`) and confirm the real screen renders with data. Show the user the screenshot.

## Phase 3: Build

1. Copy the switcher from `references/switcher-template.md` into the prototype file's folder, set the storage key and the option list. It is a copy inside the worktree, never a component added to the app on the main branch.
2. Write the option bodies in one `<Feature>Prototype` file next to the screen. Read the real component you replace and reuse its markup and tokens. Fake data is a set of typed constants at the top of that file.
3. Mount with minimal edits: read the selected option at the mount point; when it is `current` or `null` (not a dev build) return the real element untouched. Mount the switcher once, at the screen root.
4. Make the options feel alive: the one interaction in the brief must work (open, expand, dismiss, accept), with a short animation where something appears.
5. Keep dev-only chrome out of the way: a small fixed pill at a corner, not over primary controls.
6. Check scope: `git -C <wt> add -N . && git -C <wt> diff HEAD --stat` lists only the prototype files and the mount edits (`-N` makes new files show up). Anything in the API, shared packages or schema breaks hard rule 3; revert it. Do not commit or push.
7. Lint and format only your changed files with the project's own tools, through `aw-run`. Do not run the whole-repo type-check: in a fresh worktree it is often unreliable (unbuilt project references) and heavy, and a prototype that is never merged does not need it. The dev server compiling plus the probe's zero page errors is the runtime check.
8. Check nothing is clipped: look at where your new element lands in the screenshot at the probe's viewport, not just that it exists.

**Gate 3:** tell the user which options exist and where they mount. Proceed to proof unless they want changes.

## Phase 4: Prove

Add each option's entry and click-through `steps` to `<proto-dir>/probe.mjs` (written before Gate 2), and run it with the worktree as the working directory, as `cd <wt> && node <proto-dir>/probe.mjs --out <proto-dir>` (literal absolute paths, no env prefix). Only `git`, the preflight, the teardown and the probe are pre-allowed with their exact shapes; the agent asks permission for anything else, including the stack's start, seed and stop commands, installs and any other runtime: expect a permission prompt for each and let the user approve them.

The probe, per option: select it through the switcher, run its click-through, assert the new thing is visible, wait for animations, screenshot, and record page errors. It screenshots `current` first as the baseline.

Done when:

- Every option in the brief appears in the switcher and the probe selected each one.
- 0 page errors across the whole run.
- **You opened every screenshot yourself**, compared the `current` shot with the real screen, and each option's shot with its description in the brief. Say what you saw, not that the probe passed. Reject stale, wrong-option or visibly broken shots and fix the cause.
- Text-absent assertions are never the only proof: assert the new thing is visible first (see `references/gotchas.md`).

If the probe cannot reach a state (a page that locks headless browsers, a server-set flag), say so in the hand-back and do not claim it.

**Gate 4:** the user approves the hand-back, or asks for changes (loop to Phase 3 and re-run the probe).

## Phase 5: Hand back

Give the user, in this order:

1. **URL**: the seeded route on the local app (`localhost` unless the project's CORS says otherwise).
2. **Login**: the email and the password **as text** (read them from the seed output yourself; never send the user to a file for them). Say it is a local-only account, and say if the seed logins are public.
3. **How to flip**: the switcher pill; name each option and the one thing to click in it. The choice is remembered in browser storage for that browser.
4. **Screenshots**: paths under `$AW_DIR/prototypes/<slug>/shots/` (a reference, not a deliverable).
5. **How to stop and discard**: one command. Copy `references/teardown-template.sh` to `<proto-dir>/teardown.sh`, set its `STOP_CMD` to the stack's stop command, then print the command with every path expanded to its literal absolute value (the user's shell has no `$AW_DIR`, `$MAIN` or `$WT`): `bash <proto-dir>/teardown.sh <slug> <main> <wt> <prototypes-root>`. It refuses unless the worktree is on `local-prototype/<slug>`, stops the stack, runs `git worktree remove`, deletes the branch with its config section, exits non-zero if the worktree or branch could not be removed, and deletes the prototype's scratch dir only when it resolves to a non-empty child of its root. Discarding throws the prototype away, so **Ask the user** before running it. Default: leave the worktree in place and print the command for them to run later.
6. State plainly: nothing was pushed, no PR exists, the prototype is local code.

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes.
- `readonly`: work in the current directory. Make no branch, worktree, commit, push, PR, PR comment or review, and change no remote ref. Do the file edits and local checks the skill describes (in the current checkout; this waives hard rule 7, so tell the user you are editing their checkout), and print each git or gh command you would have run under a `Would run:` heading.

## Related skills

- `design-mockup-web`: HTML drafts outside the app, approved and saved as baselines. Use it when the idea does not need the real app yet.
- `design-shotgun`: 4-6 look variants as mockups on one contact sheet.
- `verify-web`: prove a real change works in a live browser. Not for prototypes.
- `ui-evidence`: screenshots and checks for a PR. A prototype is never a PR.

## Rules

- Prototype code is never pushed, merged or opened as a PR.
- Never claim a state the probe did not reach.
- Open and compare every screenshot yourself before saying it passed; never ask the user to verify for you.
- Stop and ask when the project has no documented local seeded stack.

## Next steps

- `/design-mockup-web <screen>`: turn the picked option into an approved HTML mockup and baselines
- `/design-implement <screen>`: build the picked option as real code on a normal branch, after the user picks
- `/verify-web`: prove the real change once it exists

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/clickable-prototype-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

Keys: `skill` (`clickable-prototype`), `artifacts` (absolute paths: `$AW_DIR/prototypes/<slug>/brief.md`, `probe.mjs`, `probe-result.json` and the screenshots), `summary` (one line),
plus `slug`; `options` (option ids in the switcher); `url` (the local URL handed back); `page_errors` (count from the probe); `pushed` (always `false`).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
