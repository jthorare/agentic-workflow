# Who owns which issue

Every open issue has one row in `ownership.tsv`: 398 issues, read on 2026-12-23 at main `fef41f835f`. `python3 -I check-ownership.py` compares it with the open issues on GitHub. Whoever opens an issue adds its row, or the check fails. `[validate]` issues need none.

## Counts

| Team | Wave 1, daily annoyances | Wave 2, updates and their base | Wave 3, projects and next repairs | Wave 4, later | All |
|---|---|---|---|---|---|
| linux | 23 | 30 | 17 | 168 | 238 |
| mac | 10 | 2 | 0 | 6 | 18 |
| work | 22 | 8 | 9 | 93 | 132 |
| parked | 0 | 0 | 0 | 10 | 10 |

**Balance:** linux has the most wave 1 work, 23 issues against 22 for work and 10 for mac. On 23 December every open issue was read against main, and 266 left the list: done, outdated, duplicates, or not worth building. Each has its reason in its last comment. The setup screens (#3019, #3049, #3050, #3054, #3115) are work's.

## What blocks daily use

The last column, `blocks_use`, is `yes` for 17 issues that stop or badly slow a team doing its real work in the app: 9 for linux, 2 for mac, 6 for work. They are all wave 1. It is my judgment from the issue text, not a measurement.

| Team | Issues |
|---|---|
| linux | #6025 (steps end at a restart), #6030 (reach a card's agent), #5994 (Rex Mate), #5960 (bug-fix tool), #5852, #5981 (memory, index), #5742 (typing), #6004, #6005 (slow pages) |
| mac | #4921 (no TestFlight build yet), #5668 (the Mate chat on the phone) |
| work | #6029 (the card's Mate), #5741, #5942 (the card's agent), #6003, #5974, #5849 (board workflows) |

The code for #5960 is on main. It stays open until somebody tried it. #5742 has draft PR #5750, which holds only tests. #5981 has the branch `perf/5981-graph-scope`.
The biggest blocker is #6025: workflow steps don't continue by themselves after a restart.

## How to read the table

- `in_flight`: `#N` is an open PR. A bare name is a branch changed since 2026-12-16. `old:<branch>` is an older branch that isn't in main (5 rows). Look at it before you start, but don't count on it.
- Every issue was read against main on 23 December. `clean` after a branch means that it merges into main without a conflict, `rebase` means that it does not. Nothing on a branch was built or tested on today's main. Size `?` means nobody estimated it.
- A packet claims issues with a line that holds nothing else: `Owns: #123, #456`.

## The 15 hardest calls

1. **Slow boards (#6004, #6005) go to linux.** The plan gives linux performance everywhere. The fix changes board files, so work reviews these PRs, and the two teams agree on the order.
2. **#6003 (wake the card's own agent) goes to work.** The change a user sees is in the board workflows. It can't start before linux's "wake the agent" contract.
3. **#5741 (workflow position and chat on the card) goes to work.** Its chat half is replaced by the settled design, see below.
4. **#5849 (cleanup after a merge) goes to work.** The fix is the board's settle step and its workflow definition, although step code is linux's area.
5. **#5960 (a working fix leaves no PR) goes to linux.** The fault shows on a card, but the fix is in the bug-fix tool.
6. **#5843, #3075 (workflow editor) go to linux.** The plan gives work the definitions, and the editor belongs to the engine. Work needs #5843 for its definitions.
7. **#5668, #4921 (Mate on the phone, phone epic) go to mac.** The phone ships what the user sees last. Only the phone's side of the Mate chat is still open, on the branch `team5/phone-mate-chat-next`. mac finishes it. The server's part is on main (#6053).
8. **#6050 (a burst of conflict agents) goes to work.** It is the board's conflict workflow. The limit is on main (#6052).
9. **#6047 (deleted ignored files) goes to linux.** The code sits beside work's #6021 and #6023, so work reads the PR.
10. **#4019, #5453 (Home) go to work.** The plan names no owner for Home. I read "everyday use" as Home, Agents, Worktrees and Notes.
11. **Setup screens go to work, the rest of that area to linux.** Work has #3019, #3049, #3050, #3054 and #3115, because a new Mac is where setup is tried for real. Linux has the System, Connections and Settings screens, the installer scripts, automatic updates, and #3051 and #5991.
12. **#5690 (replace Linear) goes to work.** Most of it is pages. The local copy of Linear's data is in linux's context code, so its speed part is "needs from linux".
13. **The roadmap (#5261 to #5267) is parked.** No team builds it until the owner says so.
14. **#5664, #4050 (files everybody touches) are wave 1 for linux.** Nobody sees them in the app, but each new route or public type of any team runs into them.
15. **Skills, hooks and the team tool go to linux (about 55 issues, nearly all wave 4).** The plan doesn't name them. Linux already owns test suites and repairs.

## Issues that contradict another issue, a decision or the code

| Issues | What clashes | What holds |
|---|---|---|
| #5741, #5956 | #5741 asks for an agent chat on the card. #5956, done now, asked for the terminal only. | Settled by the owner: the step agent's terminal while it runs, else the same place goes to the card's own Mate. |
| #5942, #5956 | #5942 fixes the reply box. #5956 removed it while a terminal is live. | Try #5942 on main: close it, or keep it for the card's Mate. |
| #5593 | It says an agent step in a loop always fails. `docs/csharp/sindri-graph.md:32` calls that error retired, only for old runs. | Not clear. Run its example first. Its comment names two more gaps. |
| #3052 | It asks for a restart route that keeps runs. Its own comment says the first-run spec replaced that. | The spec, plus the new rule that agents outlive a restart. |
| #5974 | The real board filters on `failure`. The event says `red`, and the file in the repo asks for that since #6037. | `red`. |

## Fixed in code, but a check is missing

#4363 (open the big map on the work computer) and #4730 (work's: try the Rex layout on the work Mac).

## New issues from the plan

| Issue | Team | Needs |
|---|---|---|
| #6025: a workflow step continues by itself after a restart | linux | nothing |
| #6026: all tests on main a few times a day, a git tag on versions that pass | linux | nothing |
| #6027: TestFlight publishes the newest main that builds on the Mac | mac | nothing |
| #6028: the real board in this repo, settings per repo | work | nothing |
| #6029: the card's own Mate, and the setting that lets it merge | work | #6030 |
| #6030: one call that reaches the agent of a card; #6003 waits for it | linux | #6025 for old conversations |

#6031 (State of main), #6032 (Questions for the owner) and #6033 (the main issue) stay open for good. They count under linux, wave 4.

## Open PRs without an issue of their own

| PRs | Finished by | Why |
|---|---|---|
| #5310 | work | its issue #5226 is closed: compare with main, then close it |
| #5311, #5312 | linux | their issues #5227 and #5229 are closed: compare with main, then close them |

PRs that name an issue follow that issue's team, except that the author finishes what is already started.
