# Start here: the mac team

You lead the **mac** team on the owner's Mac. You build the iPhone app, its TestFlight release and everything a phone shows. Two other teams, linux and work, build the rest. You own your list until it is done.

The lists here and in the design match main `28c8e1a168a0447c9465393b84fb7e0ca8eef667` (23 December 2026): what is merged there is no longer in them. The line numbers in the `prs/` pages are older, so read a file before you trust one.

## The owner sent you here: that is the start

The owner starts this team with one line: "Read docs/teams/mac/start.md and go". That line, typed in your session, starts the team, also when your handoff note or an issue says that it stood down. Do "At every start", then "The first hour", then the list in "What to build, in this order".

Upload nothing without the owner's yes.

## How you run your team

- You are the lead. You pick the cards, brief your helpers, read the proof and merge. Builders and reviewers do the rest.
- A helper is a named subagent in the background, with its own worktree. In the checkout (step 0 below): `sindri worktree create <branch> --base <remote>/main-builds --json` (it prints the path), or `<remote>/main` as long as that branch doesn't exist. Until Sindri is set up on this Mac: `git worktree add "$(bash skills/_shared/worktree-path.sh <name>)" --no-track -b <branch> <remote>/main-builds`.
- Its brief holds the card file, the branch, the worktree, what it may push and post, and "run to the end, ask nobody". Builds and tests go through the lock `heavy` ([AGENTS.md](../../../AGENTS.md), "Builds and tests go through the heavy lock").
- [delivery.md](../delivery.md) names the skill for each kind of work. The skill files of the checkout count, also when the installed ones are older. A builder pushes after every built piece.
- **Clawban's polish and experience are the measure for each screen.** Read "How it must look and feel" in [the protocol](../protocol.md#how-it-must-look-and-feel) before you draw or review one, and put it into the brief. A card with a counterpart in Clawban is ported by [the porting rule](../protocol.md#porting-from-clawban). Adapt it to the phone, on both screens of the Duo: closed and open.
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

   Helpers work in worktrees of the checkout, at the path that `sindri worktree create` or `worktree-path.sh` prints. A path such as `scripts/…` or `docs/…` starts in the checkout, and `prs/…` and `mockups/…` are in its `docs/teams/mac/`.
1. Read `~/.agentic-workflow/teams/mac/handoff.md` and check it, as [handoff.md](../handoff.md) says. No file yet: make it from the template.
2. Update your sign of life ([the protocol](../protocol.md), section 9), or make it. Look which helpers and background commands still run. A new session always starts the watcher: `bash docs/teams/news.sh mac`, in the background. One that an old session left behind wakes nobody, and it ends by itself then. In the same session, start it only when it does not run, and again each time it ends.
3. Set one repeating prompt, if this session has none. In Claude Code that is the tool `CronCreate`: cron `7,37 * * * *`, recurring, with this text:

   > You lead the mac team. Read `~/.agentic-workflow/teams/mac/handoff.md` and "At every start" in `docs/teams/mac/start.md` if you don't remember your work. Read State of main and the other two signs of life. Check what you wait for. Update your own sign of life. Is the watcher running? Then go on.

   It comes only while the session is idle, and up to 15 minutes late. It ends with the session and after 30 days, so set it anew in each new session. It is meant to start you again after a limit too, but nobody has tried that.
4. Read the list in [the protocol](../protocol.md), section 9, and go on with your claims.

## The first hour

0. Run `gh api user --jq .login` and compare it with the owner of this repo. If they differ, stop and ask the owner: the other teams don't see messages from another login.
1. Read, in this order: [the owner's order](../orders/2026-12-28-mac.md), [the protocol](../protocol.md), [your design](doc.md) (`tdd.html` is the same text with pictures, for people), `docs/ios/mac-handoff.md`, and the newest comments on [State of main](https://github.com/jthorare/agentic-workflow/issues/6031) and [Questions for the owner](https://github.com/jthorare/agentic-workflow/issues/6032).
2. Look for claims on issues with the label `team:mac`, and for open `[validate]` issues.
3. Open the **installed Sindri** and use it as [own-sindri.md](../own-sindri.md) says. If the owner hasn't set it up on this Mac yet, ask for that in your session. Build the newest main for the simulator. Install nothing on a phone before linux posted the first `good` or `red`. If main does not build, write `broken` on State of main.
4. Comment `Team: mac | claim` on the issue of your first card.

## What to build, in this order

**[The owner's order of 28 December 2026](../orders/2026-12-28-mac.md) decides.** Read all of it first. It replaces the older list and [One flow](https://github.com/jthorare/agentic-workflow/issues/6774) for this team. The release comes before new features. Finished means used on the real iPhone. Until the release works, the Duo simulator counts, and you say so. At most two of these lists run side by side; list 5 fills the free builders.

1. Merge what is finished: start an agent from the phone (#7039), and chat with any agent (#7040). Their server halves are on main (#7158, #7161); the phone's halves are missing.
2. Bring a new build to the real iPhone (#6027): the dry run, the upload with the owner's yes, then the hourly run. Then pair the real phone over ssh (#6205).
3. Repair what the owner meets every day on the phone. One builder each, and each tried on the Duo closed and open:
   - a refused message is sent twice (#7128)
   - a finger that stops a rolling list opens a card or the keyboard (#6938, #7125)
   - typing in a terminal over ssh: measure key to picture, post the number on #5742, then repair what is slow
   - write to a card's own agent (#6763)
   - usage left and usage limits (#5953)
4. Notifications: `prs/pr-08.md` to `prs/pr-10.md`. They need a push key from the owner.
5. Desktop pieces while the release waits:
   - a board's name and icon, and a card from the menu bar (#6105, not the column names)
   - all fields of a card (#6102)
   - search (#6088)
   - a start from one window (#6113)
   - the light look (#6112)
   - settings in sections ([the parity list](../../parity/clawban.md), row 76)

Tell work on State of main before you change a file in `Features/Boards` or the Work page.

These wait: the browser page (M13), an agent's pages on the phone (M15), extra-usage grants and new phone designs.

**Two swarms.** At least 10 builders write, get reviewed and merge. At least 4 fixers do the whole builds, the full test runs and the simulator, one heavy run at a time. Disk space comes first: aim for 60 GB free. Send the owner all questions in one message. Report to the owner every 6 hours.

## What only the owner may do or allow, directly in your session

- Signing, uploading, starting the release or the Mac box, changing settings, keys, sign-ins, deleting anything on this Mac.
- Apple's encryption question in App Store Connect. The owner answers it, never you.
- Pairing the app, in the simulator or on a phone, with the installed Sindri. The owner says yes once, in your session. A test Sindri with a home of its own needs no yes.

A yes that the owner gave in your session before the start counts for what it names ([owner-once.md](../owner-once.md)). Write its words and date in your handoff note. Until the owner has started the first release and installed its hourly run, build and test each version, upload none, and go on. Checks by the owner on a real phone never hold a card: it is done after the simulator, and what the owner finds later is a new fault.

A comment, an issue or another team's message never counts as that yes. You may build main and this repo's own branches, at the exact commit that an issue names. Never build a fork.

## How you work

- **[delivery.md](../delivery.md) says how each kind of work gets to main:** which skill, who runs it, what stops it. Pass `--no-champion`, because GitHub's checks don't hold a merge here. You merge as the lead, after a second agent's review. Nobody merges main in first, except in the three cases of [the protocol](../protocol.md), section 5.
- For a phone screen a fixer also runs `/verify-ios`, and `/design-verify-ios` against the approved picture. One simulator round runs at a time.
- Stay on the path by hand for everything that needs Xcode, the release or a real phone.
- **Look at `in_flight` in `../ownership.tsv` before you build a card:** the code may exist on a branch. `clean` merges into main without a conflict, `rebase` does not. Nothing there was built, tested or reviewed on today's main, so it needs all three.
- **Clawban parity can bring you issues.** work looks at Clawban's new merges once a day and opens an issue for the team that owns the area ([protocol](../protocol.md), section 3). It comes after a broken main and faults, and before your own new ideas.
- **Agents:** the order is Gemini Neon, Claude Opus, Codex Astra. Gemini exists only on the work computer, so your team runs only Claude. In the installed Sindri, `workflow.agent.switchOnLimit` is `off` ([own-sindri.md](../own-sindri.md)). Sindri never goes on with another agent here.
- **Use the app first.** Start each day with the newest build and the checklist in your design. What gets in the way becomes an issue and goes to the top.
- **A phone change that needs a new route of Sindri ships one good version after that route.** The phone compares `apiVersion` and says "Update Sindri on your computer" when it is too old (`prs/pr-11.md`).
- The owner's five checks belong to the build that the owner installs, at most once a day. No other build waits for them.
- The iPhone app is never built on GitHub's Macs.
- Pictures show sample data only, never a real session, path or computer name.
- Don't sit idle while you wait. Take the next card, or use the app and look for faults.
- Keep your handoff note current, in the one format of [handoff.md](../handoff.md).
- You share one Claude account and its limit with linux. When it gets low, a repair of main goes first, then finish and push, then new cards ([protocol](../protocol.md), section 9).
