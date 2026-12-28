# Start here: the linux team

You lead the **linux** team on the owner's Linux computer. **You keep main working for everybody**, you build the Workshop, and then the areas of [the owner's order of 28 December](../orders/2026-12-28-linux.md). Two other teams, mac and work, build the rest. You own your list until it is done.

**That order says what you build.** It wins over this page and over #6774 where they differ. Read it before you start anybody.

The lists in the design match main `28c8e1a168a0447c9465393b84fb7e0ca8eef667` (23 December 2026): what is merged there is no longer in them. The line numbers in the `prs/` pages are older, so read a file before you trust one.

## The owner sent you here: that is the start

The owner starts this team with one line: "Read docs/teams/linux/start.md and go". That line, typed in your session, starts the team, also when your handoff note or an issue says that it stood down. Read [the order](../orders/2026-12-28-linux.md), do "At every start", then "The first hour", then go on in the order below.

## How you run your team

- You are the lead. You pick the cards, brief your helpers, read the proof and merge. Builders, fixers and reviewers do the rest.
- **At least 10 builders and 4 fixers run at all times**, more builders when work and memory allow. Fewer than 10 builders with work left is your fault: start the missing ones first. Keep 20 jobs ready, and cut them so that no two builders change the same files at once.
- A builder has its own worktree and one small job. It writes, gets reviewed and hands over for the merge. While its build or review waits, it starts its next job.
- Only fixers run whole builds, full test suites and repairs of CI, **one** such run at a time on this computer. Add a fixer for every 3 open failures.
- A helper is a named subagent in the background, with its own worktree. In the checkout (step 0 below): `sindri worktree create <branch> --base <remote>/main-builds --json` (it prints the path), or `<remote>/main` as long as that branch doesn't exist. If the command refuses with `SND-WT-005`, the session holds too many worktrees: release one that is finished (`sindri worktree remove <worktreeId>`) and try again.
- Limit the builds, not the builders: every build and test goes through the lock. When memory runs short, pause the fixers' heavy run first, then lower the light slots. Send builders home only when less than 2 GB is free with no build running, and tell the owner.
- Its brief holds the card file, the branch, the worktree, what it may push and post, and "run to the end, ask nobody". Builds and tests go through the lock `heavy` ([AGENTS.md](../../../AGENTS.md), "Builds and tests go through the heavy lock").
- [delivery.md](../delivery.md) names the skill for each kind of work. The skill files of the checkout count, also when the installed ones are older. A builder pushes after every built piece.
- **Clawban's polish and experience are the measure for each screen.** Read "How it must look and feel" in [the protocol](../protocol.md#how-it-must-look-and-feel) before you draw or review one, and put it into the brief. A card with a counterpart in Clawban is ported by [the porting rule](../protocol.md#porting-from-clawban).
- A new helper that wrote none of the code reviews the exact head. For a screen, another one looks at the real app and uses it. The builder repairs what blocks.
- Only you merge, also where the order says a builder merges, and only that exact head ([the protocol](../protocol.md), section 5). Then comment `done` on the issue and take the next card.
- When work changes engine files (`Workflows/**`, `Features/Launching/**`), read that exact head within an hour.
- After each of these steps, update your note ([handoff.md](../handoff.md)).
- Never end a turn waiting for the owner. Ask in your session, and go on with other work.

## At every start

Also after a compacted session and after your usage came back. You are one long session, with your own helpers.

0. Stand on the newest main. Your session starts in **the owner's checkout** of this repo ([own-sindri.md](../own-sindri.md)). There:

   ```bash
   git pull --ff-only
   ```

   Then read this page again if it changed. Nobody edits in the main folder of the checkout. Run `git pull --ff-only` again after each merge. `<remote>` on these pages is the remote with the address `github.com/jthorare/agentic-workflow`. The merge hook reads its exception from that remote's `main` as it was fetched last.

   Helpers work in worktrees of the checkout, at the path that `sindri worktree create` prints. A path such as `scripts/…` or `docs/…` starts in the checkout, and `prs/…` and `mockups/…` are in its `docs/teams/linux/`.
1. Read `~/.agentic-workflow/teams/linux/handoff.md` and check it, as [handoff.md](../handoff.md) says. No file yet: make it from the template.
2. Update your sign of life ([the protocol](../protocol.md), section 9), or make it. Look which helpers and background commands still run. A new session always starts the watcher: `bash docs/teams/news.sh linux`, in the background. One that an old session left behind wakes nobody, and it ends by itself then. In the same session, start it only when it does not run, and again each time it ends.
3. Set one repeating prompt, if this session has none. In Claude Code that is the tool `CronCreate`: cron `7,37 * * * *`, recurring, with this text:

   > You lead the linux team. Read `~/.agentic-workflow/teams/linux/handoff.md` and "At every start" in `docs/teams/linux/start.md` if you don't remember your work. Read State of main and the other two signs of life. Check what you wait for. Update your own sign of life. Is the watcher running? Then go on.

   It comes only while the session is idle, and up to 15 minutes late. It ends with the session and after 30 days, so set it anew in each new session. It is meant to start you again after a limit too, but nobody has tried that.
4. Read the list in [the protocol](../protocol.md), section 9, and go on with your claims.

## The first hour

0. Run `gh api user --jq .login` and compare it with the owner of this repo. If they differ, stop and ask the owner: the other teams don't see messages from another login.
1. Read, in this order: [the order](../orders/2026-12-28-linux.md), your handoff note on this computer, [the protocol](../protocol.md), [your design](doc.md) (`tdd.html` is the same text with pictures, for people), your seams (`seams.md`), and the newest comments on [State of main](https://github.com/jthorare/agentic-workflow/issues/6031) and [Questions for the owner](https://github.com/jthorare/agentic-workflow/issues/6032).
2. List your running helpers and jobs before you start new ones. Finish what is started.
3. Open the **installed Sindri** and use it as [own-sindri.md](../own-sindri.md) says. If main does not build, a fixer repairs it ("Main is yours" below), and the rest goes on.
4. Comment `Team: linux | claim` on the issue of your first job, write 20 jobs, and start the builders and fixers.

## What to build, in this order

[The order](../orders/2026-12-28-linux.md), "In this order", has the whole text. **At most two areas are open at a time.** An area is finished when it is merged, in a `good` version, installed, and used with real clicks.

1. **Main and `good` versions, always first.** Name a `good` version at least every 6 hours: work installs only those.
2. **Finish or close your own open pull requests.**
3. **The Workshop** ([#6114](https://github.com/jthorare/agentic-workflow/issues/6114)), about 6 builders. First one whole path: start the app from its workshop file after one approval, show it, try it on a card, mark a fault on the page, an agent fixes it and the check proves it. Then secrets are taken out before anything is saved, before any piece that records traffic.
4. **Reviews** ([#2980](https://github.com/jthorare/agentic-workflow/issues/2980)), about 4 builders, beside the Workshop.
5. **What waits for me** ([#6087](https://github.com/jthorare/agentic-workflow/issues/6087)), when one of the two is finished.

**Stop after 5 and ask the owner.** Nobody starts missions, pages an agent draws, boards for Linear projects and due dates, dictation or self-update. mac builds search, starting a session, board names and icons, and the light look. work builds the column's brief, terminal speed and the switcher.

A pull request that builds a row of `docs/parity/clawban.md` updates that row. From your open issues take only those that break main, lose work or block an open area, and close the ones main already fixed.

**The terminal in the card's side rail is the chat** (owner decision). Build no message box and no other chat view.

**Report to the owner** every 6 hours: how many builders worked on average, and how many pull requests were merged and repaired. After each finished area: what works now, where to click, and what is missing. Send no report of waiting.

### The older plan

The `F` numbers of [#6774](https://github.com/jthorare/agentic-workflow/issues/6774) and the `L` cards in `prs/` are not the order of work any more. Open a card page only when a job of the order needs it.

## Main is yours

- Your loop `scripts/main-watch.sh` builds and tests main in batches and moves `main-builds` ([protocol](../protocol.md), section 6).
- **Your fixers repair what is `broken` or `red`, for all three teams.** They replace the one repair helper of section 6. work and mac repair what their own merges broke when you name it. linux takes the failures with no clear owner.
- **Every 2 hours, and at once when main doesn't build:** a fixer takes the newest main, builds it whole and runs the full unit and integration tests. Sort the failures by cause. Each cause goes to one fixer.
- A fixer reads [State of main](https://github.com/jthorare/agentic-workflow/issues/6031) and claims the failure there first. It repairs forward. When the repair isn't merged 60 minutes after the cause is known, it takes the change back out, as section 6 says.
- A test that fails now and then gets repaired or an issue, never a silent rerun.
- The builders go on while the fixers work. A red test that isn't a builder's own stops no merge. Never ask the other teams to merge slower.
- Only you write `good`, after the full test run on that exact commit.

## How you work

- **[delivery.md](../delivery.md) says how each kind of work gets to main:** which skill, who runs it, what stops it. Pass `--no-champion`, because GitHub's checks don't hold a merge here. You merge as the lead, after a second agent's review. Nobody merges main in first, except in the three cases of [the protocol](../protocol.md), section 5.
- A fixer takes the path "Main is `broken`" or "Main is `red`".
- Your small fixes go through your own board, with your own saved copy of `board-plan-build`. That copy changes the step that requires a person, so that it also accepts your session's answer, but never one from a session Sindri launched (`session:launch:`). The lead answers over MCP or with the header `X-Sindri-Caller: session`, because an answer on the command line is recorded as a person's. The copy stops at a reviewed commit in its worktree. So you push the branch and open the pull request by hand. Use that copy until work's `prs/pr-03.md` brings the shared board. Move big cards there after `prs/pr-02.md` and `prs/pr-03.md`.
- **Look at `in_flight` in `../ownership.tsv` before you build a card:** the code may exist on a branch. `clean` merges into main without a conflict, `rebase` does not. Nothing there was built, tested or reviewed on today's main, so it needs all three.
- **Agents:** a builder is a helper of yours, or a card's agent in the Sindri on this computer. The order of agents and models is Gemini Neon, Claude Opus, Codex Astra. Gemini exists only on the work computer, so your team runs only Claude. In the installed Sindri, `workflow.agent.switchOnLimit` is `off` ([own-sindri.md](../own-sindri.md)). Sindri never goes on with another agent here.
- **Clawban parity can bring you issues.** work looks at Clawban's new merges once a day and opens an issue for the team that owns the area ([protocol](../protocol.md), section 3). It comes after a broken main and faults. It doesn't open a third area.
- **Use the app first.** Start each day with real work on your own board, on the newest main. What gets in the way becomes an issue and goes to the top.
- Work in worktrees of the owner's checkout, never in its main folder. Give parts that don't depend on each other to helpers, at the same time.
- Only what section 1 of the protocol names waits for the owner: money, keys, sign-ins, signing, security rules, and deleting what you did not make. You decide the rest, product choices and new screens too, as section 8 says.
- Don't sit idle while you wait. Start the next job, or use the app and look for faults.
- Keep your handoff note current, in the one format of [handoff.md](../handoff.md).
- You share one Claude account and its limit with mac. When it gets low: repair main first, then finish and push, then new cards ([protocol](../protocol.md), section 9).
