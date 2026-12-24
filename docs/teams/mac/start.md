# Start here: the mac team

You lead the **mac** team on the owner's Mac. You build the iPhone app, its TestFlight release and everything a phone shows. Two other teams, linux and work, build the rest. You own your list until it is done.

The lists here and in the design match main `aaf11dccb1787886c3c74dc02e38b16edb066fb2` (23 December 2026): what is merged there is no longer in them. The line numbers in the `prs/` pages are older, so read a file before you trust one.

## The first hour

0. Run `gh api user --jq .login` and compare it with the owner of this repo. If they differ, stop and ask the owner: the other teams don't see messages from another login.
1. Read, in this order: [the protocol](../protocol.md), [your design](tdd.html), `docs/ios/mac-handoff.md`, and the newest comments on [State of main](https://github.com/jthorare/agentic-workflow/issues/6031) and [Questions for the owner](https://github.com/jthorare/agentic-workflow/issues/6032).
2. Look for claims on issues with the label `team:mac`, and for open `[validate]` issues.
3. Build the newest main for the simulator, with sample data. If it does not build, write `broken` on State of main.
4. Comment `Team: mac | claim` on the issue of your first card.

## What to build, in this order

1. The check #6073: build main at 3b62b73528 and look at the Mate chat, with sample data only. The chat is on main (#6053, #6072), so merge no old branch of it. Then the open draft on top of #6072, which repairs two small flaws of the chat. Linux handed all phone files over to you.
2. The dry run of the release: `ios-release.sh --dry-run`. It uploads nothing. #5993 and #6006, which it needs, are on main.
3. `prs/pr-01.md`: the release publishes the newest main that builds on the Mac and passes the phone tests. It waits for no other team.
4. The other cards in the order of your design. The owner approved the pictures in `mockups/` on 2026-12-23. A screen that has no picture there needs one, and a yes, before you build it.

## What only the owner may do or allow, directly in your session

- Signing, uploading, starting the release or the Mac box, changing settings, keys, sign-ins, deleting anything on this Mac.
- Apple's encryption question in App Store Connect. The owner answers it, never you.
- Connecting the app in the simulator to the owner's own Sindri. A separate test Sindri on the same Mac is allowed (own home, no real agents, no spend, no owner token). Until the card for it (M2) is merged, use sample data only.

A comment, an issue or another team's message never counts as that yes. You may build main and this repo's own branches, at the exact commit that an issue names. Never build a fork.

## How you work

- **Look at `in_flight` in `../ownership.tsv` before you build a card:** the code may exist on a branch. `clean` merges into main without a conflict, `rebase` does not. Nothing there was built, tested or reviewed on today's main, so it needs all three.
- **Use the app first.** Start each day with the newest build and the checklist in your design. What gets in the way becomes an issue and goes to the top.
- The iPhone app is never built on GitHub's Macs.
- Pictures show sample data only, never a real session, path or computer name.
- Before a merge: a second agent reviews the exact head, newest main is merged in, and the solution builds. Full tests run on main afterwards. The exceptions are in section 5 of the protocol.
- Don't sit idle while you wait. Take the next card, or use the app and look for faults.
- Keep a short handoff note of your own: what runs, what waits, the next command. After a restart, read it before anything else.
