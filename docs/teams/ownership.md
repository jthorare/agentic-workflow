# Who owns which issue

Every open issue has one row in `ownership.tsv`: 665 issues, read on 2026-12-23. `python3 -I check-ownership.py` compares it with the open issues on GitHub. A new issue needs a row, or the check fails.

## Counts

| Team | Wave 1, daily annoyances | Wave 2, updates and their base | Wave 3, roadmap | Wave 4, later | All |
|---|---|---|---|---|---|
| linux | 43 | 21 | 10 | 330 | 404 |
| mac | 11 | 1 | 0 | 4 | 16 |
| work | 34 | 6 | 7 | 161 | 208 |
| parked (Messages) | | | | 31 | 31 |
| close | 4 | 1 | | 1 | 6 |

**Balance:** linux has the most wave 1 work, 43 issues against 34 for work and 11 for mac. An open PR already covers 17 of linux's, 12 of work's and 3 of mac's. The gap is larger than the numbers say: linux has 25 issues of size M or L, work has 15, and most of wave 2 is linux's. The setup screens (#3019, #3049, #3050, #3054, #3115) are work's.

## What blocks daily use

The last column, `blocks_use`, is `yes` for 36 issues that stop or badly slow a team doing its real work in the app: 22 for linux, 2 for mac, 12 for work. They are all wave 1. It is my judgment from the issue text, not a measurement.

| Team | Issues | Without an open PR |
|---|---|---|
| linux | #6025 (steps end at a restart), #6030 (reach a card's agent); #5966, #5792, #5955, #5954, #5994 (Mate); #5977, #5975, #5978, #5960 (workflows and worktrees); #5852, #5680, #5896, #5981 (memory, install, index); #5742, #5769 (terminals); #5996, #5997, #6000, #6004, #6005 (slow pages) | #5742, #5852, #5978, #5981, #5994, #6004, #6005, #6025, #6030 |
| mac | #4921 (no TestFlight build yet), #5668 (no Mate on the phone) | none |
| work | #6029 (the card's Mate); #5956, #5741, #5976, #5942 (the card's agent); #5979, #6003, #5974, #5849, #5379 (board workflows); #5814 (Home); #5952 (add an issue) | #5379, #5741, #5942, #5974, #5979, #6003, #6029 |

#5742 has draft PR #5750, which holds only tests. #5981 has the branch `perf/5981-graph-scope`.
The biggest blocker is #6025: workflow steps don't continue by themselves after a restart.

## How to read the table

- `in_flight`: `#N` is an open PR. A bare name is a branch changed since 2026-12-16. `old:<branch>` is an older branch that isn't in main (109 rows). Look at it before you start, but don't count on it.
- Waves 1 to 3 and every `close` row were decided from the issue text. Most wave 4 rows were decided from the title and the area. Size `?` means nobody estimated it.
- A packet claims issues with a line that holds nothing else: `Owns: #123, #456`.

## The 15 hardest calls

1. **#5997, #6000 (slow boards) go to linux.** The plan gives linux performance everywhere. The fix changes board files, so work reviews these PRs, and the two teams agree on the order.
2. **#5979, #6003 (wake the card's own agent) go to work.** The change a user sees is in the board workflows. They can't start before linux's "wake the agent" contract.
3. **#5741 (workflow position and chat on the card) goes to work.** Its chat half is replaced by the settled design, see below.
4. **#5849 (cleanup after a merge) goes to work.** The fix is the board's settle step and its workflow definition, although step code is linux's area.
5. **#5960 (a working fix leaves no PR) goes to linux.** The fault shows on a card, but the fix is in the bug-fix tool.
6. **#5843, #3075 (workflow editor) go to linux.** The plan gives work the definitions, and the editor belongs to the engine. Work needs #5843 for its definitions.
7. **#5668, #4921 (Mate on the phone, phone epic) go to mac.** The phone ships what the user sees last. linux finishes team 5's open PRs behind them, as the plan says.
8. **#5601 (rows never count as seen on a phone) goes to mac.** The fix changes shared desktop views. PR #5870 has it, so it is finished as it is.
9. **#5769 (Open in Rex) goes to linux.** The code starts and finds sessions. The mac team checks it on a real Rex.
10. **#5814, #4019, #5453 (Home) go to work.** The plan names no owner for Home. I read "everyday use" as Home, Agents, Worktrees and Notes.
11. **Setup screens go to work, the rest of that area to linux.** Work has #3019, #3049, #3050, #3054 and #3115, because a new Mac is where setup is tried for real. Linux has the System, Connections and Settings screens, the installer scripts, automatic updates, and #3051, #3183 and #5991.
12. **#5690 (replace Linear) goes to work.** Most of it is pages. The local copy of Linear's data is in linux's context code, so its speed part is "needs from linux".
13. **Roadmap #5261:** linux gets observability, verification, composition and knowledge (#5262, #5263, #5265, #5266), because the first PRs are engine or context code. Work gets coordination and production feedback (#5264, #5267).
14. **#5664, #4050 (files everybody touches) are wave 1 for linux.** Nobody sees them in the app, but each new route or public type of any team runs into them.
15. **Skills, hooks and the team tool go to linux (about 92 issues, wave 4).** The plan doesn't name them. Linux already owns test suites and repairs.

## Issues that contradict another issue, a decision or the code

| Issues | What clashes | What holds |
|---|---|---|
| #5741, #5956 | #5741 asks for an agent chat on the card. #5956 asks for the terminal only. | Settled by the owner: the step agent's terminal while it runs, else the same place goes to the card's own Mate. |
| #5942, #5956 | #5942 fixes the reply box. #5956 removes it while a terminal is live. | Decide #5942 after PR #5998: close it, or keep it for the card's Mate. |
| #5979, #6003 | #5979 covers red and conflicted PRs. #6003 says its fix covers the red ones only. | #5979 is red checks. #6003 is conflicts and comments. |
| #5593 | It says an agent step in a loop always fails. `docs/csharp/sindri-graph.md:32` calls that error retired, only for old runs. | Not clear. Run its example first. Its comment names two more gaps. |
| #3052 | It asks for a restart route that keeps runs. Its own comment says the first-run spec replaced that. | The spec, plus the new rule that agents outlive a restart. |
| #5046 | It says Hands-off has no route. Main has one (`BoardRows.cs:41`). | Only Start babysitter is left. |
| #4964 | It says no skill step can ever push. Main has an approval per repo (`SkillNodeLaunching.cs:154`). | Compare with main before anyone merges draft PR #5260. |
| #5974 | The definition filters on `failure`. The event says `red`, as `pr-babysitter-checks.yaml` expects. | `red`. |

## Close: checked on main

I read the code at main 20236ffc30 on 2026-12-23. I built and ran nothing, and closed nothing. The PR that fixed each issue is merged.

| Issue | Fixed by | What main shows |
|---|---|---|
| #3092 | PR #5532 | `src/Sindri/Aw.Sindri.Ui/ViewModels/Shell/ShellViewModel.Reviews.cs:24`: the review page shows only while Reviews is open. `ShellViewModel.cs` now announces it on every page change, which was the fault. `tests/Aw.Sindri.Ui.Tests/Reviews/ShellReviewsTests.cs:127` leaves Reviews and checks that the page hides. |
| #2954 | PR #4004 | `src/Sindri/Aw.Sindri.Infrastructure/Views/SqliteDoctorStores.cs`, `Guard`: a failed database read becomes a row. `Features/RunDoctor/LedgerFacts.cs:18-26` sends the doctor's schema, lease, view and head reads through it. |
| #5622 | PR #5638 | `skills/attach-diagram-to-pr/SKILL.md:43` names `skills/_shared/diagram-formats.md`, the link the check asks for. |
| #5634 | PR #5643 | Commit 0fcc7f060e took `Ports` out of `Planning/StructureStamp.cs`. In `src/CodeIndex/Aw.CodeIndex.Core`, `Planning` now uses only `Model`, and `Model` only `Values`, so the reported circle is open. |
| #5387 | PR #5539 | `src/Sindri/Aw.Sindri.Core/Sandbox/Plan/PlanPolicy.cs:31` leaves out the `git push` and `gh` refusals once the push is approved. `Core/Graph/Blocks/RunAgentLaunches.cs:14` and `:67` allow `git push`, `gh pr` and `gh issue`. |
| #4984 | outside PR | The outside pull request it asks to help with was merged on 2026-12-16. |

- **#5634:** I first named PR #5728. That was wrong, it is #5643. Only the test itself proves that no other circle exists: linux's first full run shows it.
- **#5387:** its issue also asks for one real push by an approved step on Claude Code. Nobody recorded one. Close it on the code, or let linux do that push first.

Fixed in code but still open, because a check is missing: #4363 (open the big map on the work computer), #5342 (mac's: run the review script suite once), #4730 (work's: try the Rex layout on the work Mac), #2841 (measure the test times again).

## New issues from the plan

| Issue | Team | Needs |
|---|---|---|
| #6025: a workflow step continues by itself after a restart | linux | nothing |
| #6026: all tests on main a few times a day, passing versions marked | linux | PR #5569, a signing key from the owner |
| #6027: TestFlight takes the newest marked version | mac | #6026 |
| #6028: the real board in this repo, settings per repo | work | nothing |
| #6029: the card's own Mate, and the setting that lets it merge | work | #6030 |
| #6030: one call that reaches the agent of a card; #5979 and #6003 wait for it | linux | #6025 for old conversations |

#6031 (State of main), #6032 (Questions for the owner) and #6033 (the main issue) stay open for good. They count under linux, wave 4.

## Open PRs without an issue of their own

| PRs | Finished by | Why |
|---|---|---|
| #5870, #5873, #5874, #5885, #5888, #5891, #5902, #5920, #5933, #5937, #5980 | linux | team 5's phone, remote and test PRs, named in the plan |
| #5993, #6006 | mac | release work on the Mac's own branches |
| #5310 | work | Projects rows, unbuilt draft |
| #5311, #5312 | linux | Workflows list and Context page, unbuilt drafts |

PRs that name an issue follow that issue's team, except that the author finishes what is already started.
