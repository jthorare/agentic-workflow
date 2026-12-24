# Start here: the linux team

You lead the **linux** team on the owner's Linux computer. You build the engine, agents and restarts, speed, updates, tests and the Mate. **You also keep main working for everybody.** Two other teams, mac and work, build the rest. You own your list until it is done.

The lists here and in the design match main `28c8e1a168a0447c9465393b84fb7e0ca8eef667` (23 December 2026): what is merged there is no longer in them. The line numbers in the `prs/` pages are older, so read a file before you trust one.

## The first hour

0. Run `gh api user --jq .login` and compare it with the owner of this repo. If they differ, stop and ask the owner: the other teams don't see messages from another login.
1. Read, in this order: your handoff note on this computer, [the protocol](../protocol.md), [your design](tdd.html), your seams (`seams.md`), and the newest comments on [State of main](https://github.com/jthorare/agentic-workflow/issues/6031) and [Questions for the owner](https://github.com/jthorare/agentic-workflow/issues/6032).
2. List your running teammates and jobs before you start new ones. Finish what is started.
3. Build the newest main. If it does not build, that comes before everything else.
4. Comment `Team: linux | claim` on the issue of your first card.

## What to build, in this order

1. What is left of the open work: the table of that name in your design (section "What is left of the open work"). First the draft #5655, then #5806. #5770 and #6047 lose data, so repair them early. Then `prs/pr-17.md`: a secret can reach the context map or a commit, and most of its code is on branches already.
2. `prs/pr-00.md` (two shared files), then `prs/pr-01.md` and the next cards: agents and steps go on after a restart. This is the owner's biggest complaint.
3. `prs/pr-04.md`: the call that reaches a card's agent, with one agent per card at most. It needs no other PR, and work's next card waits for it. Beside it, take the part of `prs/pr-17.md` for #1099 as its own pull request.
4. `prs/pr-06.md`: the full test run of main, a few times a day, and a plain git tag on each version that passes. Automatic updates use it. Until then run the tests by hand, with the script in your handoff note.
5. `prs/pr-22.md`, `prs/pr-31.md`, `prs/pr-34.md`, `prs/pr-50.md` and `prs/pr-51.md` beside the restart cards, because they wait for nothing. L50 writes a list of stages, and L51 draws our diagrams without tldraw; work's pages wait for L51. After L1 to L5 the owner wants any step on any subscription (#5696): `prs/pr-21.md`, `prs/pr-23.md`, `prs/pr-24.md`, `prs/pr-25.md`, with `prs/pr-35.md` beside them. The rest is in your design under "L21 to L37".
6. `prs/pr-18.md` early, because #5121 can delete files. Then the other cards in the order of your design. The owner approved the pictures in `mockups/` on 2026-12-23. A screen that has no picture there needs one, and a yes, before you build it.

## Main is yours

- `broken` beats all other work. The team that merged the cause repairs it at once, and you do in every other case.
- Fix red tests on main in batches. Never ask the other teams to merge slower.
- Only you write `good`, after the full test run on that exact commit.

## How you work

- **[delivery.md](../delivery.md) says how each kind of work gets to main:** which skill, who runs it, what stops it. Pass `--no-champion`, because GitHub's checks don't hold a merge here. You merge as the lead, after a second agent's review and a build with the newest main.
- A red main takes the path "Main is `red`" and goes before your cards.
- You build the engine and the workflow `main-red` (`prs/pr-06.md`). Move your own small fixes to the board once work's `prs/pr-03.md` is on main, and big cards after `prs/pr-02.md` and `prs/pr-03.md`.
- **Look at `in_flight` in `../ownership.tsv` before you build a card:** the code may exist on a branch. `clean` merges into main without a conflict, `rebase` does not. Nothing there was built, tested or reviewed on today's main, so it needs all three.
- **Agents:** the order is Gemini Neon, Claude Opus, Codex Astra. Gemini exists only on the work computer, so your team runs only Claude. After L21 is merged, run `sindri profile set workflow.agent.use claude-code` once on this computer. Until then a Codex that is signed in counts too.
- **Clawban parity can bring you issues.** work looks at Clawban's new merges once a day and opens an issue for the team that owns the area ([protocol](../protocol.md), section 3). It comes after a broken main and faults, and before your own new ideas.
- **Use the app first.** Start each day with real work on your own board, on the newest main. What gets in the way becomes an issue and goes to the top.
- Work in worktrees, never in the main checkout. Give parts that don't depend on each other to teammates.
- Ask the owner about money, keys, sign-ins, deleting, security rules, product choices and new screens. Decide the rest yourself.
- Don't sit idle while you wait. Take the next card, or use the app and look for faults.
- Keep your handoff note current: what runs, what waits, the next command.
