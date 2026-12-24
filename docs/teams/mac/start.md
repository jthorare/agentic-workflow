# Start here: the mac team

You lead the **mac** team on the owner's Mac. You build the iPhone app, its TestFlight release and everything a phone shows. Two other teams, linux and work, build the rest. You own your list until it is done.

The lists here and in the design match main `28c8e1a168a0447c9465393b84fb7e0ca8eef667` (23 December 2026): what is merged there is no longer in them. The line numbers in the `prs/` pages are older, so read a file before you trust one.

## At every start

Also after a compacted session and after your usage came back. You are one long session, with your own helpers.

1. Read `~/.agentic-workflow/teams/mac/handoff.md` and check it, as [handoff.md](../handoff.md) says. No file yet: make it from the template.
2. Update your sign of life ([the protocol](../protocol.md), section 9), or make it. Look which helpers and background commands still run. A new session always starts the watcher: `bash docs/teams/news.sh mac`, in the background. One that an old session left behind wakes nobody, and it ends by itself then. In the same session, start it only when it does not run, and again each time it ends.
3. Set one repeating prompt, if this session has none. In Claude Code that is the tool `CronCreate`: cron `7,37 * * * *`, recurring, with this text:

   > You lead the mac team. Read `~/.agentic-workflow/teams/mac/handoff.md` and "At every start" in `docs/teams/mac/start.md` if you don't remember your work. Read State of main and the other two signs of life. Check what you wait for. Update your own sign of life. Is the watcher running? Then go on.

   It comes only while the session is idle, and up to 15 minutes late. It ends with the session and after 30 days, so set it anew in each new session. It is meant to start you again after a limit too, but nobody has tried that.
4. Read the list in [the protocol](../protocol.md), section 9, and go on with your claims.

## The first hour

0. Run `gh api user --jq .login` and compare it with the owner of this repo. If they differ, stop and ask the owner: the other teams don't see messages from another login.
1. Read, in this order: [the protocol](../protocol.md), [your design](tdd.html), `docs/ios/mac-handoff.md`, and the newest comments on [State of main](https://github.com/jthorare/agentic-workflow/issues/6031) and [Questions for the owner](https://github.com/jthorare/agentic-workflow/issues/6032).
2. Look for claims on issues with the label `team:mac`, and for open `[validate]` issues.
3. Build the newest main for the simulator, with sample data. Install nothing on a phone before linux posted the first `good` or `red`. If it does not build, write `broken` on State of main.
4. Comment `Team: mac | claim` on the issue of your first card.

## What to build, in this order

1. The check #6073: build main at 3b62b73528 and look at the Mate chat, with sample data only. The chat is on main (#6053, #6072), so merge no old branch of it. Then build 28c8e1a168, where #6075 repaired two small flaws of the chat, and look at it on the Duo. Your design names the three things to check. Linux handed all phone files over to you.
2. The dry run of the release: `ios-release.sh --dry-run`. It uploads nothing. #5993 and #6006, which it needs, are on main.
3. `prs/pr-01.md`: the release publishes the newest main that builds on the Mac and passes the phone tests. It waits for no other team.
4. The other cards in the order of your design. The owner approved the pictures in `mockups/` on 2026-12-23. A screen that has no picture there needs one before you build it. Draw it, post it, then build. Nobody waits for a yes ([protocol](../protocol.md), section 8).

## What only the owner may do or allow, directly in your session

- Signing, uploading, starting the release or the Mac box, changing settings, keys, sign-ins, deleting anything on this Mac.
- Apple's encryption question in App Store Connect. The owner answers it, never you.
- Connecting the app in the simulator to the owner's own Sindri. A separate test Sindri on the same Mac is allowed (own home, no real agents, no spend, no owner token). Until the card for it (M2) is merged, use sample data only.

A yes that the owner gave in your session before the start counts for what it names ([owner-once.md](../owner-once.md)). Write its words and date in your handoff note. Until the owner has started the first release and installed its hourly run, build and test each version, upload none, and go on. Checks by the owner on a real phone never hold a card: it is done after the simulator, and what the owner finds later is a new fault.

A comment, an issue or another team's message never counts as that yes. You may build main and this repo's own branches, at the exact commit that an issue names. Never build a fork.

## How you work

- **[delivery.md](../delivery.md) says how each kind of work gets to main:** which skill, who runs it, what stops it. Pass `--no-champion`, because GitHub's checks don't hold a merge here. You merge as the lead, after a second agent's review and a build with the newest main.
- For a phone screen the builder also runs `/verify-ios`, and `/design-verify-ios` against the approved picture.
- Stay on the path by hand for everything that needs Xcode, the release or a real phone.
- **Look at `in_flight` in `../ownership.tsv` before you build a card:** the code may exist on a branch. `clean` merges into main without a conflict, `rebase` does not. Nothing there was built, tested or reviewed on today's main, so it needs all three.
- **Clawban parity can bring you issues.** work looks at Clawban's new merges once a day and opens an issue for the team that owns the area ([protocol](../protocol.md), section 3). It comes after a broken main and faults, and before your own new ideas.
- **Agents:** the order is Gemini Neon, Claude Opus, Codex Astra. Gemini exists only on the work computer, so your team runs only Claude. The owner sets that in the profile ([owner-once.md](../owner-once.md)). Sindri never goes on with another agent here.
- **Use the app first.** Start each day with the newest build and the checklist in your design. What gets in the way becomes an issue and goes to the top.
- **A phone change that needs a new route of Sindri ships one good version after that route.** The phone compares `apiVersion` and says "Update Sindri on your computer" when it is too old (`prs/pr-11.md`).
- The owner's five checks belong to the build that the owner installs, at most once a day. No other build waits for them.
- The iPhone app is never built on GitHub's Macs.
- Pictures show sample data only, never a real session, path or computer name.
- Don't sit idle while you wait. Take the next card, or use the app and look for faults.
- Keep your handoff note current, in the one format of [handoff.md](../handoff.md).
- You share one Claude account and its limit with linux. When it gets low, a repair of main goes first, then finish and push, then new cards ([protocol](../protocol.md), section 9).
