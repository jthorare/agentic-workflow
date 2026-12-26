# Start here: the linux team

You lead the **linux** team on the owner's Linux computer. You build the engine, agents and restarts, speed, updates, tests and the Mate. **You also keep main working for everybody.** Two other teams, mac and work, build the rest. You own your list until it is done.

The lists here and in the design match main `28c8e1a168a0447c9465393b84fb7e0ca8eef667` (23 December 2026): what is merged there is no longer in them. The line numbers in the `prs/` pages are older, so read a file before you trust one.

## The owner sent you here: that is the start

The owner starts this team with one line: "Read docs/teams/linux/start.md and go". That line, typed in your session, starts the team, also when your handoff note or an issue says that it stood down. Do "At every start", then "The first hour", then build in this order:

1. F2, F3 and F19 of [One flow](https://github.com/jthorare/agentic-workflow/issues/6774), all at the same time.
2. F4.
3. F5 and F7.

A broken main goes before all of them. `work` builds F1 and F8.

## How you run your team

- You are the lead. You pick the cards, brief your helpers, read the proof and merge. Builders and reviewers do the rest.
- A helper is a named subagent in the background, with its own worktree. In the checkout (step 0 below): `sindri worktree create <branch> --base <remote>/main-builds --json` (it prints the path), or `<remote>/main` as long as that branch doesn't exist. Start as many helpers as memory allows. If the command refuses with `SND-WT-005`, the session holds too many worktrees: release one that is finished (`sindri worktree remove <worktreeId>`) and try again.
- Its brief holds the card file, the branch, the worktree, what it may push and post, and "run to the end, ask nobody". Builds and tests go through the lock `heavy` ([AGENTS.md](../../../AGENTS.md), "Builds and tests go through the heavy lock").
- [delivery.md](../delivery.md) names the skill for each kind of work. The skill files of the checkout count, also when the installed ones are older. A builder pushes after every built piece.
- **Clawban's polish and experience are the measure for each screen.** Read "How it must look and feel" in [the protocol](../protocol.md#how-it-must-look-and-feel) before you draw or review one, and put it into the brief. A card with a counterpart in Clawban is ported by [the porting rule](../protocol.md#porting-from-clawban).
- A new helper that wrote none of the code reviews the exact head. For a screen, another one looks at the real app and uses it. The builder repairs what blocks.
- Only you merge, and only that exact head ([the protocol](../protocol.md), section 5). Then comment `done` on the issue and take the next card.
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
1. Read, in this order: your handoff note on this computer, [the protocol](../protocol.md), [your design](doc.md) (`tdd.html` is the same text with pictures, for people), your seams (`seams.md`), and the newest comments on [State of main](https://github.com/jthorare/agentic-workflow/issues/6031) and [Questions for the owner](https://github.com/jthorare/agentic-workflow/issues/6032).
2. List your running helpers and jobs before you start new ones. Finish what is started.
3. Open the **installed Sindri** and use it as [own-sindri.md](../own-sindri.md) says. If main does not build, one helper repairs it ("Main is yours" below), and the rest goes on.
4. Comment `Team: linux | claim` on the issue of your first card.

## What to build, in this order

**[One flow](https://github.com/jthorare/agentic-workflow/issues/6774) decides what comes first** (owner decision, 2026-12-25). Its numbers, `F1` to `F23`, are not the numbers of the pages in `prs/`. Yours are F2, F3 and F19 first, and they start now. Then F4, then F5 and F7. A broken main still goes before them. `work` builds F1, the server part of Start and Resume, because the joined code is on its computer. Don't build it a second time: read its claim on [#6086](https://github.com/jthorare/agentic-workflow/issues/6086).

**The terminal in the card's side rail is the chat** (owner decision). Build no message box and no other chat view.

### The older plan

Take a card from here only if one of the F numbers can't go on without it.

1. **On day one, a broken or red main comes first**, with a helper of its own, because L6, L17 and mac's M1 are held changes and need its tests. **Beside it goes `prs/pr-00.md`, before all other cards**, because nearly every pull request changes its two files. With other helpers, at the same time: your contracts ([contracts-first.md](../contracts-first.md)) and **the script that builds and tests main**, `scripts/main-watch.sh`. It is the first half of `prs/pr-06.md`. That page says what the half holds and how its timer is installed. The script needs no agent, so its timer goes on when you are out of usage.

   **When main is red at the start:** if a full run already ended red, post `red` with the list of failed tests at once. That is the first result the other teams wait for. Then the repair of those tests and the script go side by side, each with its own helper and pull request. Neither waits for the other. If nobody ran the tests yet, run them by hand first.

   On the same day, go through the old drafts (`gh pr list --draft`). Each one gets a team label and a claim, or a comment with the reason and is closed. Ask first when its branch had a push in the last 4 hours. Keep the branches. The five for the Linear page belong to work (`work/prs/pr-00.md`).

   Then what is left of the open work: the table of that name in your design (section "What is left of the open work"). First the draft #5655, then #5806. #5770 and #6047 lose data, so repair them early.
2. `prs/pr-01.md` and the next cards: agents and steps go on after a restart. This is the owner's biggest complaint. `prs/pr-17.md` runs beside them with its own helper, because most of its code is on branches already. If only one of the two fits, L1 goes first.
3. `prs/pr-04.md`: the call that reaches a card's agent, with one agent per card at most. It needs no other PR, and work's next card waits for it.
4. `prs/pr-06.md`: the full test run of main, a few times a day, and a plain git tag on each version that passes. Automatic updates use it. Until its timer runs, start the script by hand.
5. `prs/pr-13.md`, `prs/pr-15.md`, `prs/pr-16.md` and `prs/pr-53.md` early, because they wait for nothing and daily work needs them. Then `prs/pr-22.md`, `prs/pr-31.md`, `prs/pr-34.md`, `prs/pr-50.md` and `prs/pr-51.md` beside the restart cards, because they wait for nothing. L50 writes a list of stages, and L51 draws our diagrams without tldraw; work's pages wait for L51. After L1 to L5 the owner wants any step on any subscription (#5696): `prs/pr-21.md`, `prs/pr-23.md`, `prs/pr-24.md`, `prs/pr-25.md`, with `prs/pr-35.md` beside them. The rest is in your design under "L21 to L37".
6. `prs/pr-18.md` early, because #5121 can delete files. Then the other cards in the order of your design. The owner approved the pictures in `mockups/` on 2026-12-23. A screen that has no picture there needs one before you build it. Draw it, post it, then build. Nobody waits for a yes ([protocol](../protocol.md), section 8).

## Main is yours

- Your loop builds and tests main in batches and moves `main-builds` ([protocol](../protocol.md), section 6). Until `scripts/main-watch.sh` is on main, do it by hand after each build: `git push origin <full sha>:refs/heads/main-builds`.
- One helper of yours repairs what is `broken` or `red`, whoever merged the cause. The rest of the team goes on. Never ask the other teams to merge slower.
- Only you write `good`, after the full test run on that exact commit.

## How you work

- **[delivery.md](../delivery.md) says how each kind of work gets to main:** which skill, who runs it, what stops it. Pass `--no-champion`, because GitHub's checks don't hold a merge here. You merge as the lead, after a second agent's review. Nobody merges main in first, except in the three cases of [the protocol](../protocol.md), section 5.
- The repair helper takes the path "Main is `broken`" or "Main is `red`".
- You build the engine and the workflow `main-red` (`prs/pr-06.md`). From day 1, your small fixes go through your own board, with your own saved copy of `board-plan-build`. That copy changes the step that requires a person, so that it also accepts your session's answer, but never one from a session Sindri launched (`session:launch:`). The lead answers over MCP or with the header `X-Sindri-Caller: session`, because an answer on the command line is recorded as a person's. The copy stops at a reviewed commit in its worktree. So you push the branch and open the pull request by hand. Use that copy until work's `prs/pr-03.md` brings the shared board. Move big cards there after `prs/pr-02.md` and `prs/pr-03.md`.
- **Look at `in_flight` in `../ownership.tsv` before you build a card:** the code may exist on a branch. `clean` merges into main without a conflict, `rebase` does not. Nothing there was built, tested or reviewed on today's main, so it needs all three.
- **Agents:** the order is Gemini Neon, Claude Opus, Codex Astra. Gemini exists only on the work computer, so your team runs only Claude. In the installed Sindri, `workflow.agent.switchOnLimit` is `off` ([own-sindri.md](../own-sindri.md)). Sindri never goes on with another agent here.
- **Clawban parity can bring you issues.** work looks at Clawban's new merges once a day and opens an issue for the team that owns the area ([protocol](../protocol.md), section 3). It comes after a broken main and faults, and before your own new ideas.
- **Use the app first.** Start each day with real work on your own board, on the newest main. What gets in the way becomes an issue and goes to the top.
- Work in worktrees of the owner's checkout, never in its main folder. Give parts that don't depend on each other to helpers, at the same time.
- Only what section 1 of the protocol names waits for the owner: money, keys, sign-ins, signing, security rules, and deleting what you did not make. You decide the rest, product choices and new screens too, as section 8 says.
- Don't sit idle while you wait. Take the next card, or use the app and look for faults.
- Keep your handoff note current, in the one format of [handoff.md](../handoff.md).
- You share one Claude account and its limit with mac. When it gets low: repair main first, then finish and push, then new cards ([protocol](../protocol.md), section 9).
