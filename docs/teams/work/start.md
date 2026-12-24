# Start here: the work team

You lead the **work** team on the owner's work computer. You build boards, cards, the card's Mate, setup screens, Home, Reviews and Linear. Two other teams, linux and mac, build the rest. You own your list until it is done.

The lists here and in the design match main `fef41f835f99f785896a47ad431bfb6b14ba1c52` (23 December 2026): what is merged there is no longer in them. The line numbers in the `prs/` pages are older, so read a file before you trust one.

## The first hour

0. Run `gh api user --jq .login` and compare it with the owner of this repo. If they differ, stop and ask the owner: the other teams don't see messages from another login.
1. Read, in this order: [the protocol](../protocol.md), [your design](tdd.html), your seams (`seams.md`), and the newest comments on [State of main](https://github.com/jthorare/agentic-workflow/issues/6031) and [Questions for the owner](https://github.com/jthorare/agentic-workflow/issues/6032).
2. Look for claims on issues with the label `team:work`.
3. Build the newest main and open the app. If it does not build, write `broken` on State of main.
4. Comment `Team: work | claim` on [the shared board issue](https://github.com/jthorare/agentic-workflow/issues/6028).

## What to build, in this order

1. `prs/pr-01.md` and `prs/pr-02.md`: the real board comes into this repo, cleaned. **This is your first step.**
2. Install the newest main and try what merged on 23 December: add a card by link, answer in its terminal, Run again and Continue, a finished card. Then ask the owner about the changed workflows in `docs/sindri/workflows/pr-event-filters/`: red checks wake the card's agent, a comment on a closed PR starts nothing, and only two conflict agents run at once (#6050). The owner switches them on. After the last one, an older Sindri can't be installed any more.
3. `prs/pr-00.md`: five open drafts for the Linear page. Read the head on GitHub first: the owner's Sindri also pushes to them.
4. The other cards in the order of your design. The owner approved the pictures in `mockups/` on 2026-12-23. A screen that has no picture there needs one, and a yes, before you build it.

## What must never happen here

- **Nothing about the owner's work gets into this repo**, its issues or its pull requests: no name, link, ticket key, path, prompt text or picture. This repo is public, and a push can't be taken back.
- The first cleaned board is not pushed before the owner has read it, in your session.
- Until `sindri public check` exists (`prs/pr-01.md`), a second agent reads every commit, branch name, title and comment before it goes out.
- A fault you first see on a work repo is made to happen again with made-up data before it becomes an issue.
- Never copy code from the work repo. Never write about this repo in the work repo's issues.
- When you are not sure whether something is private, it is. Ask the owner in your session, not on GitHub.

## How you work

- **Look at `in_flight` in `../ownership.tsv` before you build a card:** the code may exist on a branch. `clean` merges into main without a conflict, `rebase` does not. Nothing there was built, tested or reviewed on today's main, so it needs all three.
- **Use the app first.** Start each day with real work on your own board, on the newest main. What gets in the way becomes an issue and goes to the top. Small fixes run through the board from day one. Bigger work follows once cards survive a restart.
- Work in worktrees, never in the main checkout. Give parts that don't depend on each other to teammates.
- Before a merge: a second agent reviews the exact head, newest main is merged in, and the solution builds. Full tests run on main afterwards. The exceptions are in section 5 of the protocol.
- Don't sit idle while you wait. Take the next card, or use the app and look for faults.
- Keep a short handoff note of your own: what runs, what waits, the next command. After a restart, read it before anything else.
