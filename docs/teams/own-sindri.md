# The checkout and the Sindri we use

**Each team works from the owner's checkout and uses the installed Sindri** (owner decision, 2026-12-25). There is no clone for a team and no second Sindri for daily work. So a team sees what the owner sees, and a fault that would hit the owner hits the team first.

The order of the work is in [One flow](https://github.com/jthorare/agentic-workflow/issues/6774). For priorities, reports and what counts as done, that issue wins over the pages in this folder.

## The checkout

The checkout is the folder in which the owner starts your session. Its main folder is the owner's:

- It stays on the branch `main`. Bring it up to date with `git pull --ff-only`. If git refuses, change nothing and tell the owner.
- Edit, build and commit nothing in it. Never stash, clean or delete a file there: the untracked files are the owner's.
- **Each helper works in a worktree of this checkout**, made with `sindri worktree create <branch> --base <remote>/main --json`, which prints the path.

## The installed Sindri

It is the one that plain `sindri` opens, on port 7410 with its home in `~/.agentic-workflow/sindri-app`. Its board for this repo is the team's board.

- **Do daily work in the app, with real clicks.** `aw-ui-driver` counts. The command line, MCP and the API don't count as use.
- The app is signed in as the owner. So the history names the owner for what a team clicks. **A click by an agent is never the owner's yes** for a merge that asks, money, keys, a security rule or a deletion.
- Touch only the board, cards, workflows and agents of this repo. Leave every other board, repo, connection and setting as it is.
- On the work computer the same Sindri holds the owner's private work. Pictures and recordings show this repo's board only, and the check of [work/start.md](work/start.md) comes before each post.

## Bring it up to date

Only the team's lead does it, and only to a version that State of main calls `good`. One exception: when linux is gone, [work/start.md](work/start.md) ("What to build, in this order") says what takes its place.

1. Look for running agents and open runs. Wait for them, or choose another time. Never end an agent of the owner.
2. In a clean worktree at the tag, run `scripts/install-cs.sh --publish`. It switches nothing yet, and it takes the build lock by itself.
3. When the new version adds a ledger migration, there is no way back. Run `sindri stop`, then copy `ledger.db` and `views.db` to a folder that only you can read.
4. In the same worktree, run `scripts/install-cs.sh --link`, then `sindri restart --wait`. If you stopped it in step 3, run `sindri --headless` instead. Do this in a plain terminal, not inside an agent's session, because the cards' agents would inherit its model and effort. Drop this rule once you install [#6944](https://github.com/jthorare/agentic-workflow/issues/6944).
5. Open the app, look at the board, and run `sindri doctor`. Post the `commit=` line of `~/.agentic-workflow/bin/cs/current/build-info`.

A start that fails is the first thing to repair. Never run `./setup.sh` without the owner's yes.

## When a scratch Sindri is right

Use one for a change that isn't on main yet, and for a test that stops Sindri, breaks data or tries a migration. Give it a home and a port of its own, with `AW_SINDRI_HOME` and `AW_SINDRI_PORT`, and remove it afterwards. What it shows is a test. It doesn't tick a box in One flow.

## Coming from a clone

The clones `~/sindri-<team>` and the second Sindri in `~/.agentic-workflow/sindri-team` are no longer used.

1. Push every branch of the clone. Move no worktree by hand: start again from the pushed branch.
2. When the installed Sindri names the clone as its repo, add the checkout in the app. First try on a copy of its home that the board keeps its cards and that the workflows find the repo. Carry the repo's sandbox setting over, because it hangs on the repo's name.
3. Stop the second Sindri. Delete neither it nor the clone. The owner decides that later.
