# Start here: the work team

You lead the **work** team on the owner's work computer. You build boards, cards, the card's Mate, setup screens, Home, Reviews and Linear. Two other teams, linux and mac, build the rest. You own your list until it is done.

The lists here and in the design match main `28c8e1a168a0447c9465393b84fb7e0ca8eef667` (23 December 2026): what is merged there is no longer in them. The line numbers in the `prs/` pages are older, so read a file before you trust one.

## The first hour

0. Run `gh api user --jq .login` and compare it with the owner of this repo. If they differ, stop and ask the owner: the other teams don't see messages from another login.
1. Read, in this order: [the protocol](../protocol.md), [your design](tdd.html), your seams (`seams.md`), and the newest comments on [State of main](https://github.com/jthorare/agentic-workflow/issues/6031) and [Questions for the owner](https://github.com/jthorare/agentic-workflow/issues/6032).
2. Look for claims on issues with the label `team:work`.
3. Build the newest main and open the app. If it does not build, write `broken` on State of main.
4. Comment `Team: work | claim` on [the shared board issue](https://github.com/jthorare/agentic-workflow/issues/6028).

## What to build, in this order

1. `prs/pr-01.md` and `prs/pr-02.md`: the real board comes into this repo, cleaned. **This is your first step.**
2. Install the newest main and try what merged on 23 December: add a card by link, answer in its terminal, Run again and Continue, a finished card. Then ask the owner about the changed workflows in `docs/sindri/workflows/pr-event-filters/`: red checks wake the card's agent, and a comment on a closed PR starts nothing. The owner switches them on. Don't offer `event-pr-conflict-limit.ops.json`: the owner wants no limit on how many agents run. Ask instead whether `event-pr-conflict` is paused on this computer, and keep it paused until `prs/pr-08.md` is on main (#6050).
3. `prs/pr-00.md`: five open drafts for the Linear page. Read the head on GitHub first: the owner's Sindri also pushes to them.
4. The other cards in the order of your design. `prs/pr-15.md` comes first, because it counts the first two weekly numbers. `prs/pr-21.md` and `prs/pr-30.md` wait for nothing. The first part of `prs/pr-11.md` waits for nothing either, and comes before you switch on a workflow that merges. The look of the app is approved too (#6076). The owner approved every picture in `mockups/` on 2026-12-23. Where two differ, the plain columns of 17 win. `prs/pr-28.md`, `prs/pr-36.md`, `prs/pr-39.md` and `prs/pr-40.md` still need a picture and a yes. The row of a waiting message in `prs/pr-10.md` does too. So does any other new screen without a picture there. Take `prs/pr-08.md` as soon as linux's `prs/pr-04.md` is on main, before any other new card: it switches the conflict workflow on again.

## What must never happen here

- **Nothing about the owner's work gets into this repo**, its issues or its pull requests: no name, link, ticket key, path, prompt text or picture. This repo is public, and a push can't be taken back.
- The first cleaned board is not pushed before the owner has read it, in your session.
- Until `sindri public check` exists (`prs/pr-01.md`), a second agent reads every commit, branch name, title and comment before it goes out.
- A fault you first see on a work repo is made to happen again with made-up data before it becomes an issue.
- Never copy code from the work repo. Never write about this repo in the work repo's issues.
- When you are not sure whether something is private, it is. Ask the owner in your session, not on GitHub.

## How you work

- **[delivery.md](../delivery.md) says how each kind of work gets to main:** which skill, who runs it, what stops it. Pass `--no-champion`, because GitHub's checks don't hold a merge here. You merge as the lead, after a second agent's review and a build with the newest main. The public check comes before each push and post.
- You own the boards' workflows. `prs/pr-02.md` brings in `deliver-card` and `fix-bug`, see [delivery-workflows.md](../delivery-workflows.md).
- Small fixes run through your board from day one. Big cards wait for linux's `prs/pr-02.md` and `prs/pr-03.md`.
- **Look at `in_flight` in `../ownership.tsv` before you build a card:** the code may exist on a branch. `clean` merges into main without a conflict, `rebase` does not. Nothing there was built, tested or reviewed on today's main, so it needs all three.
- **Agents:** the order is Gemini Neon, Claude Opus, Codex Astra. Gemini exists only on this computer, so only you can use all of them.
- **One check for linux (`linux/prs/pr-21.md`, "First check"):** how does Gemini say that it is out of usage? When its limit comes in your daily work, look at what the hook, the screen and the conversation file hold. Post only the shape of that sign on [#5696](https://github.com/jthorare/agentic-workflow/issues/5696): the names of the fields, which value means "out of usage", and whether a reset time is there. Use made-up values, and no account, project, path or text of a conversation. Keep the originals on this computer. The code of linux does not wait for it. After L21 is built, check that a step at Gemini's real limit goes on with Claude, and write yes or no on #5696.
- **Once a day, look at Clawban's new merges** (the parity rule in [the protocol](../protocol.md), section 3). Add a row for each new feature to `docs/parity/clawban.md`, and open an issue for the team that owns that area.
- **Use the app first.** Start each day with real work on your own board, on the newest main. What gets in the way becomes an issue and goes to the top. Small fixes run through the board from day one. Bigger work follows once cards survive a restart.
- Work in worktrees, never in the main checkout. Give parts that don't depend on each other to teammates.
- Don't sit idle while you wait. Take the next card, or use the app and look for faults.
- Keep a short handoff note of your own: what runs, what waits, the next command. After a restart, read it before anything else.
