# Who owns which issue

Every open issue has one row in `ownership.tsv`: 454 issues, read on 2026-12-23 at main `fef41f835f` and brought up to `28c8e1a168`. `python3 -I check-ownership.py` compares it with the open issues on GitHub. Whoever opens an issue adds its row, or the check fails. `[validate]` issues need none.

## Counts

| Team | Wave 1, daily annoyances | Wave 2, updates and their base | Wave 3, projects and next repairs | Wave 4, later | All |
|---|---|---|---|---|---|
| linux | 37 | 34 | 24 | 170 | 265 |
| mac | 16 | 2 | 1 | 7 | 26 |
| work | 23 | 14 | 18 | 105 | 160 |
| parked | 0 | 0 | 0 | 3 | 3 |

**Balance:** linux has the most wave 1 work, 37 issues against 23 for work and 16 for mac. On 23 December every open issue was read against main, and 266 left the list: done, outdated, duplicates, or not worth building. Each has its reason in its last comment. The setup screens (#3019, #3049, #3050, #3054, #3115) are work's.

## What blocks daily use

The last column, `blocks_use`, is `yes` for 19 issues that stop or badly slow a team doing its real work in the app: 11 for linux, 2 for mac, 6 for work. They are all wave 1. It is my judgment from the issue text, not a measurement.

| Team | Issues |
|---|---|
| linux | #6025 (steps end at a restart), #6030 (reach a card's agent), #5994 (Rex Mate), #5960 (bug-fix tool), #5852, #5981 (memory, index), #5742 (typing), #6004, #6005 (slow pages), #6167 (Claude steps on a Mac), #6198 (a waiting step fails its run) |
| mac | #4921 (no TestFlight build yet), #6230 (no command runs in a Claude step on a Mac) |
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
7. **#5668, #4921 (Mate on the phone, phone epic) go to mac.** The phone ships what the user sees last. The Mate chat is on main (#6053, #6072). Of #5668 only the usage questions are left, in M14.
8. **#6050 (a burst of conflict agents) goes to work.** It is the board's conflict workflow. The limit of #6052 is on main and is not used: the owner wants no limit on agents. W8 ends the burst.
9. **#6047 (deleted ignored files) goes to linux.** The code sits beside work's #6021 and #6023, so work reads the PR.
10. **#4019, #5453 (Home) go to work.** The plan names no owner for Home. I read "everyday use" as Home, Agents, Worktrees and Notes.
11. **Setup screens go to work, the rest of that area to linux.** Work has #3019, #3049, #3050, #3054 and #3115, because a new Mac is where setup is tried for real. Linux has the System, Connections and Settings screens, the installer scripts, automatic updates, and #3051 and #5991.
12. **#5690 (replace Linear) goes to work.** Most of it is pages. The local copy of Linear's data is in linux's context code, so its speed part is "needs from linux".
13. **Roadmap #5261:** linux gets observability, verification, composition and knowledge (#5262, #5263, #5265, #5266), because the first PRs are engine or context code. Work gets coordination and production feedback (#5264, #5267). When each one starts is in "The order of the roadmap" below.
14. **#5664, #4050 (files everybody touches) are wave 1 for linux.** Nobody sees them in the app, but each new route or public type of any team runs into them.
15. **Skills, hooks and the team tool go to linux (about 55 issues, nearly all wave 4).** The plan doesn't name them. Linux already owns test suites and repairs.

## Later decisions of the owner, 23 December

- **No limit on agents.** In the owner's words: "do not provide agent limits for how many can be on either machine". Only low memory makes a new workflow start wait, under 2 GB available, or a nearly full disk, under 10 GB free (the disk was added by the lead). The number is the lead's, not the owner's; it is a setting, and 0 turns it off.
- **Parity with Clawban, at all times.** The rule is in [protocol.md](protocol.md), section 3. work looks once a day, and the team that owns the area builds what is missing.
- **Extra usage** is what the subscription itself charges past its limit. A yes lasts one hour, as a countdown (linux L27).
- **At a limit** the Mate and a card's agent go on with another subscription without asking (linux L23, L24). A question comes when every agent is out (linux L26). The setting `workflow.agent.switchOnLimit`, which main has already, can turn the switch off.
- **The order of agents** is always Gemini Neon, then Claude Opus, then Codex Astra (linux L21 to L23). Gemini exists only on the work computer. The Linux and the Mac team run only Claude. The key `workflow.agent.use` says it per computer.
- **The gateway** is the product from executor.sh, with full write access. It is on by default as soon as it is built and its faults are fixed (#5510, linux L34 to L37).
- **A board set to merge alone** may take its pull requests out of draft itself (#5222, work W11).
- **The three teams' own boards for this repo may merge alone.** The owner switches it on once per computer, when W11 is on main. From day one the lead merges the team's pull requests for this repo by hand, after a review by an agent that wrote none of the code. That covers cards on the team's own board and work outside a board. Every other board keeps asking.
- **Five pictures are approved:** the model picker, the hour of extra usage, a question with its picture, a review without GitHub, and a step you run again. The one of extra usage was corrected the same day to match the automatic switch.
- **All other pictures are approved** ("lgtm. yes for all."): the waiting list on the left of every page, search, the ring, standing instructions, a big card's parts, due today, and the look of the board. The tops of the columns are plain. That replaces the coloured tops in every picture approved earlier. Home opens as a list for everybody. For these the picture is posted first, then built, without waiting for a yes: work W28 (screens 8 and 9 of the missions spec), W36, W39 and W40, mac M15, the row of a waiting message in work W10, and the second picture of mac M14.
- **Where a board asks before a merge, only the owner's own yes counts**, in the app or on the paired phone. The answer of an agent session never counts (work W11).
- **A page that an agent draws is made of blocks only**: text, tables, checklists and diagrams. No HTML with scripts for now (work W39). The lead added three kinds of block: charts, a diagram with numbered steps, and a cleaned SVG.
- **Pages and diagrams are drawn in Sindri** and replace tldraw (linux L51 and L52, work W39 to W41). The files and formats of a packet stay.

## Folders with two builders

- `templates/workflows/`: work owns the board definitions. linux owns `stock/main-red.yaml`, and work reads it.
- `.github/`: linux. mac owns `ios-*.yml`. The label `main:red` exists.

## The order of the roadmap

The order is the one under "Delivery order" in #5261. It starts when the cards for #5696, #5510, #5511 and #4920 are on main. The team in the third column leads and splits the project into PRs when its turn comes. The last column says who builds which part. Both teams agree on one read route per project before either builds.

| Turn | What | Team | Needs from the ones before | Engine (linux) and screen (work) |
|---|---|---|---|---|
| 1 | #5262, first PR: the counting contract | linux | nothing | linux: all of it. It also starts to collect, because the numbers need four weeks. work: nothing |
| 2 | #5263: prove that work is right | linux | the counting contract | linux: the tie of a check to a requirement, the check, the trial. work: the list of requirements on the card |
| 3 | #5262, the rest: see what a workflow does | linux | from #5263: the shared event registration, the part that fills the card, and the questions | linux: the collecting and one read route. work: the numbers on the card and the board |
| 4 | #5264: work across projects | work | the same three parts of #5263, nothing from the rest of #5262. Before it may block anything: the evidence of #5263's second PR | linux: the comparison of two plans. work: the claim on the card, the warning, the choice who waits |
| 5 | #5265: build workflows from parts | linux | the same three parts, and #5264's change to `WorkflowsPage.axaml`, which goes first | linux: the plan and its check. work: the preview on the card and the yes |
| 6 | #5266: keep knowledge fresh | linux | the same three parts of #5263, nothing from #5265 | linux: all of it. work: nothing |
| 7 | #5267: learn from production | work | the same three parts of #5263, nothing from #5266 | linux: the counting block, if the ones we have can't do it. work: the workflow, the state after "Shipped", the question |

A project that needs nothing from the one just before it may start early: its team's own wave 3 is done, and what the last column names is on main. That holds for #5264, #5266 and #5267. Later projects change the same files as earlier ones, so the later one merges main first.

The designs are in [`docs/sindri/outcomes` at 3f033099f8](https://github.com/jthorare/agentic-workflow/tree/3f033099f8c020c1810ba574e2ede8abfb86e18c/docs/sindri/outcomes), which is not on main. The first card of #5262 brings that folder onto main, after a new read against the code of that day.

## Issues that contradict another issue, a decision or the code

| Issues | What clashes | What holds |
|---|---|---|
| #5741, #5956 | #5741 asks for an agent chat on the card. #5956, done now, asked for the terminal only. | Settled by the owner: the step agent's terminal while it runs, else the same place goes to the card's own Mate. |
| #5942, #5956 | #5942 fixes the reply box. #5956 removed it while a terminal is live. | Try #5942 on main: close it, or keep it for the card's Mate. |
| #5593 | It says an agent step in a loop always fails. `docs/csharp/sindri-graph.md:32` calls that error retired, only for old runs. | Not clear. Run its example first. Its comment names two more gaps. |
| #3052 | It asks for a restart route that keeps runs. Its own comment says the first-run spec replaced that. | The spec, plus the new rule that agents outlive a restart. |
| #5974 | The real board filters on `failure`. The event says `red`, and the file in the repo asks for that since #6037. | `red`. Left: apply the file to the live workflow. |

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
