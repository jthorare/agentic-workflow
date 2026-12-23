# Sindri keeps working through every restart, and main always has a good version

Today each install ends every agent, and the owner continues the cards by hand. Main has no version anyone knows is good: 33 of 43,270 tests fail behind a format error.

Agents outlive a restart, lost ones are continued, and nothing is done twice. The Linux box tests main and tags what passes. Then Sindri can update itself.

- **64** issues of waves 1 and 2 are ours
- **17** new PRs, after the open ones
- **6.9 GB** held by Sindri after some hours
- **0** cards red because of a restart

![An agent under its supervisor; after a restart Sindri goes on watching it or continues it](diagrams/overview.svg)

**Open decisions**

None. The owner answered all four on 23 December: see [D10 to D13](#decisions).

## We use Sindri every day, and that is the return

The bet: when a restart stops nothing, the linux team does its own work through Sindri, and rescues by hand go to zero. The first section is the daily use, because it decides the order of everything below. (owner decision, rule one)

| Our real work | Screen | From | What stops it today |
|---|---|---|---|
| Take the next issue, build it, open the PR | our live board for this repo, on the Linux box | day 1 for small fixes; all work after L2 | steps die at a restart (L1, L2); [#5975](https://github.com/jthorare/agentic-workflow/issues/5975), [#5977](https://github.com/jthorare/agentic-workflow/issues/5977), [#5403](https://github.com/jthorare/agentic-workflow/issues/5403) |
| Ask what waits, start work, answer agents | the Mate drawer | day 1, after #6001 | it forgets at each install [#5966](https://github.com/jthorare/agentic-workflow/issues/5966); typing lag [#5742](https://github.com/jthorare/agentic-workflow/issues/5742) |
| Second review before a merge | Reviews | day 1 | a PR opens in up to 43 s [#6004](https://github.com/jthorare/agentic-workflow/issues/6004) |
| State of main, memory, last update | System, Health | after L6 | no version is tagged as good (L6) |
| Change our own workflow | the workflow editor | after L15 | named exits can't be connected [#5843](https://github.com/jthorare/agentic-workflow/issues/5843) |
| Remove finished trees | Worktrees | day 1 | the list takes 27 s [#6005](https://github.com/jthorare/agentic-workflow/issues/6005) |

The team drives the desktop app on a virtual screen on the Linux box, never on the owner's screen. This Sindri has its own home, its own port and its own folder for terminal sockets (`AW_SINDRI_HOME`, `AW_SINDRI_PORT`, `TMUX_TMPDIR`). So it never touches the owner's agents, and no test touches it.

Until L6 it runs a build of the newest main made that morning. After L6 it runs the newest good version, and after L10 it updates itself. (agent default)

### The five numbers, each week

| Number | How it is counted | Today | Target (agent default) |
|---|---|---|---|
| Work items through Sindri, and outside | merged PRs of the team whose card has a workflow run, against those without; from the ledger and `gh pr list` | measure first | 80% through Sindri in week 3 |
| Rescues by hand | a run a person continued, a serve restarted by hand, a fix made outside; the first two are ledger events, the third is written on the issue | measure first | under 1 per 10 cards after L2 |
| Faults found by use | issues whose text starts with `[fault]` and the team's line | measure first | no target: more is better at first |
| How many of those are fixed | closed among them, 14 days later | measure first | 80% |
| Time from found to fixed | median of closed minus opened | measure first | 2 days for a daily annoyance |

Sources: the ledger of the linux board, and GitHub issues. Shape: one line per week and number, split by team, for the last eight weeks. The session that picks the team's next work writes the values each Monday in the `week` comment on the Main issue. From work's PR 15 on, `sindri board numbers` counts them. Raw readings stay on the box.

### Queries for later read-only, run by the team, not run yet

```text
sindri wf runs <slug> --since 7d --json
sindri ledger --type workflow.run.continued --json     # new event of L2
gh issue list --label team:linux --search "[fault] in:title created:>=<monday>" --json number,createdAt,closedAt
```

## Today a restart kills every agent; after this it kills none

Today `sindri stop` ends each agent session on purpose. The rule is one line in `ILaunchShutdown`: no session outlives the process that supervises it. A crash is kinder than a stop: the sessions stay, and the next start already adopts them. So the first PR mostly removes something.

Example. An agent writes code for 23 minutes, and an update installs at 14:02. The agent does not notice. Sindri is back after some seconds, finds the session and goes on watching. The card says "Reconnecting to the agent" for a moment. No try is used, and no code is written twice.

### Why the old rule existed, and how each reason is still met

The commit that added the rule (22 Oct) gives no reason beyond the fault it fixed: sessions left behind after a stop. The three reasons below are ours. They come from what the supervisor and the sandbox do in the code.

| Reason | What keeps it |
|---|---|
| No agent without supervision | Each session already has a small supervisor beside it. It gets a lease: 30 minutes without an answer from Sindri, and it ends the agent and writes down why. (agent default) |
| The sandbox stays closed | The time and memory limits are already enforced without Sindri. The network goes through Sindri, so it is shut while Sindri is away. L8 opens it again with the same rules. |
| The budget holds | Usage is read from the transcript when Sindri is back. The lease bounds what can be spent unseen to 30 minutes per agent. |
| Removing Sindri leaves nothing behind | `sindri stop --agents` and the uninstall still end every session. |

## A lost agent is continued twice before anything turns red

![States of a step: working, reconnecting, continuing, asking, done, failed](diagrams/step-resume.svg)

A **try** is one continuation that did not start, or that ended again without a result. (agent default) Red comes only after two failed tries. (owner decision 2) An end that Sindri caused itself is never a try. A step gets at most ten continuations in all, so a loop can't run for ever. (agent default)

| What was going on | What Sindri does | A try? | What the owner sees |
|---|---|---|---|
| The agent still runs | adopts it | no | "Reconnecting", then nothing |
| The agent is gone | same branch and folder, old conversation; else a new agent with a note | if it fails | "Continuing where it stopped" |
| The agent had asked a question | starts nothing until the answer; the answer opens the conversation again | no | the question, as before |
| The start was asked for but not done | checks that no session has this id, then starts with a new id | no | nothing |
| A job, such as an index build | jobs that are safe to repeat start again; the others get one button | no | "Going on after the restart" |
| A command or a merge step | looks first, or asks; see the next section | no | nothing, or one question |

The old folder is used only when no process works in it any more. Today's manual Continue already checks this, and the same guard is used here. A hands-off card is never continued.

### Which agent can open its old conversation

| Program | Command in the catalog | Where the id comes from | Open point |
|---|---|---|---|
| Claude Code | `claude --resume` | Sindri chooses it at the start | none known |
| Codex | `codex resume` | a hook, or the newest session file | order of the arguments |
| Cursor | `agent --resume=` | only a hook | no id if the hook never ran |
| Antigravity | `agy --conversation` | its lock file | order of the arguments |

All four commands exist in Sindri's catalog. None is proven on the real program without a person at the terminal. L2 proves each one once and writes the result in the table. A program that fails gets the new-agent path, and the screen says so.

### This is a race, so it gets a proof

The stop, the supervisor's lease, the watcher and the owner's answer can all act at the same moment. L2 and L4 need the repo's TLA+ check (skill `formal-verify`) before their review. TLA+ is a language to write down states, and its checker tries every order of events.

### States and invariants for the spec specs/tla/StepResume and specs/tla/CardSeat

```text
Variables
  step      in {requested, working, asking, reconnecting, continuing, needs_check, done, failed}
  session   in {none, starting, alive, dead}       (what tmux says)
  serve     in {up, down}      lease in 0..Max     tries in 0..2      generation in Nat
  effect    in {none, started, happened}            receipt in {none, started, done}
Actions
  Stop, Crash, Start, Adopt, LeaseEnds, AgentEnds, AgentAsks, Answer, Continue, ContinueFails, OwnerStops, Wake, Update
Invariants
  OneAgent        at most one session in {starting, alive} per step, and per card
  RedAfterTwo     step = failed  =>  tries = 2 or the cap was reached
  OwnStopIsFree   Stop, Crash and Update never raise tries
  NoSilentRepeat  effect = happened  =>  the effect starts again only after a look that said "no"
  QuestionKept    asked and not answered  =>  the question is open
  StoppedStays    OwnerStops  =>  no start without an act of the owner
  MessageOnce     each wake text is typed at most once; one of unknown fate is shown
Liveness (with Sindri up in the end)
  every cut step ends in working, asking, needs_check, done or failed
Gap configs: no guard on the folder; try counted on own stop; wake without the unique index; look skipped
```

![A run page with one line that continues, and its other four states](mockups/run.png)

*L2: the line of a step after a restart.*

## Publishing, merging and spending never happen twice blindly

![After a cut Sindri repeats a harmless step, looks first for a merge or push, or asks](diagrams/no-twice.svg)

Sindri already writes a receipt before and after a shell command. A cut command is therefore known and is not run again. L3 gives every other step the same, with one word per block: does nothing outside, safe with a key, can be looked up, or nobody can tell. A block without the word asks the owner. (agent default)

Example. A merge step is cut at 14:02. Sindri asks GitHub: the PR was merged at 14:01:58 with the expected commit. The step ends green. Nothing is merged twice, and nobody is asked.

Today a step that a crash cut may look alive for up to an hour, because it has no sign of life. That is read in `GraphActivityOptions`, not measured. L3 adds a sign of life each 20 seconds and a limit of 60. (agent default)

![Home asks whether a cut step happened](mockups/needs-check.png)

*L3: the one question that is left.*

## An update may change the engine while runs are open

Temporal is the engine that remembers each run. After a start it plays the old events through the new code, and the two must agree. Our code uses markers for that, but no test checks them.

L7 records real histories and plays them in a test. At a start it plays the open runs first. A run that does not agree is closed as "engine changed" and goes on as a new run from the same step. Steps before it are not repeated. A new Temporal version gets a copy of its database first, and two copies are kept. (agent default)

## One call reaches the agent of a card

![Text for a card goes to the live agent, waits for a continued one, or wakes the card's Mate](diagrams/wake.svg)

A red check, a comment, the phone and the card's panel all want the same: tell the agent of this card. Today a red PR starts a new agent beside the card's own, and two agents push to one branch ([#5979](https://github.com/jthorare/agentic-workflow/issues/5979), [#6003](https://github.com/jthorare/agentic-workflow/issues/6003), both owned by work).

The exact contract is in [seams.md](seams.md): fields, answers and refusals with codes. One card has one seat, and the database refuses a second agent on it. The same request twice gives the same answer. The same event wakes once, also after a restart.

The tables for this exist since migration 0030 and are not wired in yet. L4 adds one column and two unique indexes, and no new table. The wake block is already built on `fix/pr-ci-failed-filter`. The work team merges that branch first, and L4 extends the block.

## The Mate stays alive over a restart, and stays stopped when told

The PR #6001 is already there. It brings the Mate back with its conversation, and it gives each Sindri home its own Mate. We review, build and merge it; its author built and ran nothing.

One thing is left. That PR replaces a live Mate at each start, because its tool connection gets a new port and a new secret. L5 keeps both, so a live Mate goes on. It also adds Stop. A Mate the owner stopped is never started by Sindri. (owner decision 3)

![The Mate drawer after a restart and when stopped](mockups/mate.png)

*L5: both states of the drawer.*

## A version of main is good when the Linux box says so

![From a merge through the full run to a git tag, or to an issue and a repair](diagrams/good-version.svg)

A merge builds and runs the tests it touches, nothing more. (owner decision 5) The Linux box then runs everything on the newest main, up to four times a day. It starts a run when main moved and the last run ended, so runs never pile up. (agent default)

| When | What runs | Who acts |
|---|---|---|
| each merge | whole build, tests of touched projects, format of touched files, a second reviewer | the author |
| up to 4 times a day | all C# lanes, all bash suites, the engine replay, the sandbox tests, UI checks (L14) | linux, by itself |
| a run is red | find the first bad commit, three looks for eight commits | linux |
| the cause is known | repair within 60 minutes, else revert; at once when main does not build or loses data (agent default) | the team that merged it; linux if it is silent for 60 minutes |

A good version is a plain git tag on the commit. No GitHub check is asked. If a tagged version turns out bad, linux deletes the tag and writes it on State of main. The iPhone app does not wait for a tag: the Mac publishes the newest main that builds there and passes the phone tests. (owner decisions 5 and 10)

How long does a full run take? On GitHub the jobs add up to about 135 machine minutes, with 9 to 10 for the build and 41 to 51 for the .NET job. On the Linux box it is not measured. L6 measures it first. The target is 60 minutes. (agent default)

Three ways to cut it, in this order: build once and share it with every suite; run suites side by side as far as the box's build slots allow; look at the five slowest suites. Skipping tests of untouched projects is for merges, never for a good version.

![Health with the good version, main, memory, typing and restarts](mockups/health.png)

*L6 and L12: what we read each morning.*

## Updates come last, because each one is a restart

An update every few hours is only bearable when a restart stops nothing. So L10 waits for L1, L2, L3, L6, L7, L8 and L9. [#5130](https://github.com/jthorare/agentic-workflow/issues/5130) plans a GitHub release. We replace that part: each Sindri builds the tagged source on its own box. (agent default, from owner decision 5)

The steps: look for a newer tag, build beside the running version, wait for a moment without a merge or publish step, switch, look whether it answers. No answer in 60 seconds means back to the version before, and the bad one is skipped. (agent default) A build someone made by hand is never replaced.

![Settings with the Updates card, and a failed update](mockups/updates.png)

*L10: the switch, the history and the way back.*

![Three states: starting, not running, newer build installed](mockups/starting.png)

*L9: one button each, no command to copy.*

## The first start tells the truth, and the editor shows every exit

The setup screens are owned by work. We give them honest states: a first index build that a restart cut reads "going on", and normal first work shows no warning (L11). The workflow editor is ours. A step's named exits can't be connected today, and work needs that for its board workflows, so L15 goes early.

![The workflow editor with named exits and a changeable start](mockups/editor.png)

*L15: the editor can say what the engine can do.*

## Performance: the numbers to reach

"Today" comes from the issue named in the row, measured on a live install, mostly under load. Targets are agent defaults, except typing, which the issue sets.

| What | Today | Target | Where |
|---|---|---|---|
| A key shows on screen, 95 of 100 | [#5742](https://github.com/jthorare/agentic-workflow/issues/5742): feels unusable; not measured in the app | under 50 ms, none lost or swapped | L16 |
| Memory of serve after a day | [#5852](https://github.com/jthorare/agentic-workflow/issues/5852): 6.9 GB after some hours | under 1 GB and flat | L12 |
| Memory asked for by one view rebuild | [#5929](https://github.com/jthorare/agentic-workflow/issues/5929): 879 MB | under 100 MB | L12 |
| Open a board | [#6000](https://github.com/jthorare/agentic-workflow/issues/6000): 1,181 ms median; [#5997](https://github.com/jthorare/agentic-workflow/issues/5997): 95 of 100 within 5.9 s | under 100 ms on the server | L13, #6013 |
| Open Reviews | [#5996](https://github.com/jthorare/agentic-workflow/issues/5996): 5.3 s median, 95 of 100 within 19.4 s | under 200 ms | #6015 |
| Open one PR | [#6004](https://github.com/jthorare/agentic-workflow/issues/6004): 43 s | at once if seen before; 2 s if not | L13 |
| Worktrees list | [#6005](https://github.com/jthorare/agentic-workflow/issues/6005): 27 s median | under 200 ms, with its age | L13 |
| Index after a merge of 15 files | [#5981](https://github.com/jthorare/agentic-workflow/issues/5981): 7 min 53 s; [#5896](https://github.com/jthorare/agentic-workflow/issues/5896): up to 130 min | under 3 min; none when no code changed | #5988, then a second look |
| Sindri back after a restart | measure first | under 10 s, agents at work | L1, L9 |

The typing lag has a likely cause. Keys already go to the terminal program over one open connection. Each picture of the screen still starts two programs, one for the size and one for the text. L16 reads both over the open connection. The draft #5750 cut six pictures to one, but its own trace shows the first echo getting slower (252 to 328 ms), so we take its tests and measure again.

The index is a special case. The owner decided that graphify, the tool that draws the code graph, keeps reading every file. **Do not merge the last two commits of `perf/5981-graph-scope`** (8092baa4be, d8134ed452): they do the opposite. The build must get faster in another way: a build that changes no code file skips it, and copying files out of git gets cheaper.

## Issues we own: 404

From the shared list, where each open issue has one team. Wave 1 is what annoys every day (43), wave 2 is updates and their base (21), wave 3 the roadmap (10), wave 4 later (330).

22 of them stop or badly slow daily use, by the list's judgment. Those come first.

### Wave 1

| Issue | What | Stops daily use | Where it is done |
|---|---|---|---|
| [#6030](https://github.com/jthorare/agentic-workflow/issues/6030) | one call that reaches a card's agent; #5979, #6003 wait | yes | L4 |
| [#6025](https://github.com/jthorare/agentic-workflow/issues/6025) | steps continue by themselves after a restart | yes | L1 |
| [#6005](https://github.com/jthorare/agentic-workflow/issues/6005) | Worktrees list takes 27 s | yes | L13 |
| [#6004](https://github.com/jthorare/agentic-workflow/issues/6004) | opening a PR in Reviews takes up to 43 s | yes | L13 |
| [#6000](https://github.com/jthorare/agentic-workflow/issues/6000) | board read takes 1.2 s; work reviews (board files) | yes | first: #6019 |
| [#5997](https://github.com/jthorare/agentic-workflow/issues/5997) | slow board, card and terminal opening; work reviews (board files) | yes | first: #6013 |
| [#5996](https://github.com/jthorare/agentic-workflow/issues/5996) | three slow reads hold back every page | yes | first: #6015 |
| [#5994](https://github.com/jthorare/agentic-workflow/issues/5994) | as #5955 but for a Rex Mate; #6001 leaves it open | yes | L5 |
| [#5981](https://github.com/jthorare/agentic-workflow/issues/5981) | graphify reads the whole repo each build | yes | first: #5988, then a second look |
| [#5978](https://github.com/jthorare/agentic-workflow/issues/5978) | poller calls a passing PR red after a cancelled check | yes | first: work merges the branch (its PR 0) |
| [#5977](https://github.com/jthorare/agentic-workflow/issues/5977) | step fails when views lag one event | yes | first: #5987 |
| [#5975](https://github.com/jthorare/agentic-workflow/issues/5975) | worktree create blocks every command for over a minute | yes | first: #6002 |
| [#5966](https://github.com/jthorare/agentic-workflow/issues/5966) | Mate loses conversation and tools at every restart | yes | first: #6001, after #5874 |
| [#5960](https://github.com/jthorare/agentic-workflow/issues/5960) | bug-fix engine drops a working fix when judge says partial | yes | first: #5992 |
| [#5955](https://github.com/jthorare/agentic-workflow/issues/5955) | Mate reads running after its agent ended | yes | first: #6001 |
| [#5954](https://github.com/jthorare/agentic-workflow/issues/5954) | two Sindris take one Rex Mate | yes | first: #6001 |
| [#5896](https://github.com/jthorare/agentic-workflow/issues/5896) | index build runs 16 to 130 minutes per merge | yes | first: #5988 |
| [#5852](https://github.com/jthorare/agentic-workflow/issues/5852) | serve grows to 6.9 GB; memory | yes | L12 |
| [#5792](https://github.com/jthorare/agentic-workflow/issues/5792) | two Sindris share one tmux server; one stops the other's Mate | yes | first: #6001 |
| [#5769](https://github.com/jthorare/agentic-workflow/issues/5769) | Open in Rex must show the session; mac checks real Rex | yes | first: #5788 |
| [#5742](https://github.com/jthorare/agentic-workflow/issues/5742) | typing lag in terminals (Wall, Mate) | yes | L16 |
| [#5680](https://github.com/jthorare/agentic-workflow/issues/5680) | install stops a running index build | yes | first: #5995 |
| [#6026](https://github.com/jthorare/agentic-workflow/issues/6026) | all tests on main; versions that pass get a git tag |  | L6 |
| [#6009](https://github.com/jthorare/agentic-workflow/issues/6009) | plain rerun starts two agents; do it with "no step runs twice" |  | L3 |
| [#5991](https://github.com/jthorare/agentic-workflow/issues/5991) | map step reads failed after a restart; needs #5680 |  | L11 |
| [#5929](https://github.com/jthorare/agentic-workflow/issues/5929) | 879 MB per view rebuild; part of #5852 |  | L12 |
| [#5843](https://github.com/jthorare/agentic-workflow/issues/5843) | editor can't connect named exits; work's board definitions need it |  | L15 |
| [#5770](https://github.com/jthorare/agentic-workflow/issues/5770) | cleanup deletes untracked files; data loss, small fix |  | first: small fix |
| [#5666](https://github.com/jthorare/agentic-workflow/issues/5666) | map build holds every file's text in memory |  | L12 |
| [#5664](https://github.com/jthorare/agentic-workflow/issues/5664) | full JSON context file blocks every team's new route |  | L0 |
| [#5615](https://github.com/jthorare/agentic-workflow/issues/5615) | flaky board test, fixed in the same PR |  | first: #5569 |
| [#5593](https://github.com/jthorare/agentic-workflow/issues/5593) | validate passes graphs that fail when run |  | L15 |
| [#5576](https://github.com/jthorare/agentic-workflow/issues/5576) | 33 tests fail on main; needed for tagged versions |  | first: #5569 |
| [#5561](https://github.com/jthorare/agentic-workflow/issues/5561) | team 5 handoff; its open PRs pass to linux |  | first: all of team 5 |
| [#5403](https://github.com/jthorare/agentic-workflow/issues/5403) | skill step may be refused its own commands |  | first: small fix |
| [#4363](https://github.com/jthorare/agentic-workflow/issues/4363) | fix merged (#4433); needs the big-map check on work's Mac |  | first: check only |
| [#4050](https://github.com/jthorare/agentic-workflow/issues/4050) | shared PublicAPI files make every team's PRs conflict |  | L0 |
| [#3802](https://github.com/jthorare/agentic-workflow/issues/3802) | Reviews page parses every patch on the UI thread |  | L13 |
| [#3080](https://github.com/jthorare/agentic-workflow/issues/3080) | ended run still shows Running |  | L15 |
| [#3075](https://github.com/jthorare/agentic-workflow/issues/3075) | editor can't change a trigger |  | L15 |
| [#2862](https://github.com/jthorare/agentic-workflow/issues/2862) | queue is downloaded whole at every refresh |  | L13 |
| [#2776](https://github.com/jthorare/agentic-workflow/issues/2776) | long lists build every row; partly done (#3929) |  | L13 |
| [#2775](https://github.com/jthorare/agentic-workflow/issues/2775) | each event re-reads about 10 views; parent of #5996 |  | L13 |

### Wave 2

| Issue | What | Stops daily use | Where it is done |
|---|---|---|---|
| [#6016](https://github.com/jthorare/agentic-workflow/issues/6016) | a stop kills git mid-create; a broken tree is handed out |  | L1 |
| [#6012](https://github.com/jthorare/agentic-workflow/issues/6012) | three installs in one index build raise an alarm; follow-up to 5995 |  | L11 |
| [#5702](https://github.com/jthorare/agentic-workflow/issues/5702) | Linux parity tracker; install and smoke test first |  | L14 |
| [#5701](https://github.com/jthorare/agentic-workflow/issues/5701) | install and start test on Linux |  | L14 |
| [#5677](https://github.com/jthorare/agentic-workflow/issues/5677) | 31 of 58 UI checks red; needed for tagged versions |  | L14 |
| [#5669](https://github.com/jthorare/agentic-workflow/issues/5669) | UI checks can spend a paid Jev call |  | L14 |
| [#5662](https://github.com/jthorare/agentic-workflow/issues/5662) | stale UI check, part of #5677; test repair |  | L14 |
| [#5650](https://github.com/jthorare/agentic-workflow/issues/5650) | UI checks can spend real model calls |  | first: #5655 |
| [#5640](https://github.com/jthorare/agentic-workflow/issues/5640) | 18 sandbox tests never run in the full test run |  | L14 |
| [#5193](https://github.com/jthorare/agentic-workflow/issues/5193) | Mac bash suites red; mac runs the proof |  | L14 |
| [#5130](https://github.com/jthorare/agentic-workflow/issues/5130) | the automatic updates themselves; needs resume first |  | L10 |
| [#3703](https://github.com/jthorare/agentic-workflow/issues/3703) | System card says Not running while starting |  | L9 |
| [#3688](https://github.com/jthorare/agentic-workflow/issues/3688) | Home tab loses its selected look after an outage |  | L9 |
| [#3672](https://github.com/jthorare/agentic-workflow/issues/3672) | starting Sindri reads as Not running; seen at each update |  | L9 |
| [#3663](https://github.com/jthorare/agentic-workflow/issues/3663) | show the wait while Sindri starts; same card as #3672 |  | L9 |
| [#3645](https://github.com/jthorare/agentic-workflow/issues/3645) | no test runs the real process starter; with #3644 |  | L9 |
| [#3644](https://github.com/jthorare/agentic-workflow/issues/3644) | serve started by the app can die without perl |  | L9 |
| [#3183](https://github.com/jthorare/agentic-workflow/issues/3183) | fresh install shows a warning for normal first work |  | L11 |
| [#3055](https://github.com/jthorare/agentic-workflow/issues/3055) | Start button exists; Unreadable and Not responding still lack one |  | L9 |
| [#3052](https://github.com/jthorare/agentic-workflow/issues/3052) | running build older than installed: one-click restart |  | L9 |
| [#3051](https://github.com/jthorare/agentic-workflow/issues/3051) | first-run time measured; the record is left |  | L11 |

### Wave 3, by epic

| Epic | What |
|---|---|
| [#5696](https://github.com/jthorare/agentic-workflow/issues/5696) | any step on any subscription; phase 2 branch open |
| [#5511](https://github.com/jthorare/agentic-workflow/issues/5511) | control plane hardening; rest of the packet |
| [#5510](https://github.com/jthorare/agentic-workflow/issues/5510) | executor tool layer; merged but off by default |
| [#5266](https://github.com/jthorare/agentic-workflow/issues/5266) | instruction sources and retirement: context and memory |
| [#5265](https://github.com/jthorare/agentic-workflow/issues/5265) | plans to graphs and preview: engine; card view: needs work |
| [#5263](https://github.com/jthorare/agentic-workflow/issues/5263) | verification engine; can start, #5247 is closed |
| [#5262](https://github.com/jthorare/agentic-workflow/issues/5262) | counting in the engine; card view: needs work |
| [#5261](https://github.com/jthorare/agentic-workflow/issues/5261) | roadmap umbrella; projects split between linux and work |
| [#5222](https://github.com/jthorare/agentic-workflow/issues/5222) | PR readiness and self-evolution; owner questions open |
| [#4920](https://github.com/jthorare/agentic-workflow/issues/4920) | usage limits, proxy, shared memory; live wall |

Wave 4: 330 issues with the label `team:linux` and no wave label. We take one only when it is hit in daily use, or when a PR touches its file anyway.

## The open PRs first, then 17 new ones

"Review, build, merge" for work that exists. The list is of 23 December, 12:00; it changes by the hour, so look again before you start.

| Group | PRs and branches | Closes | Watch out |
|---|---|---|---|
| First, so that main can be green | #5569 (format and 33 tests), #5933, #5888, #5655, #5806 | [#5576](https://github.com/jthorare/agentic-workflow/issues/5576), [#5615](https://github.com/jthorare/agentic-workflow/issues/5615), [#5650](https://github.com/jthorare/agentic-workflow/issues/5650) | without #5569 no version can be tagged |
| Daily stops | #5874 then #6001; #5987, #6002, #5992, #5995, #5788 | see the table above | #6001 has its rework and a second reading at 4819d01a92, but was never built. [#5387](https://github.com/jthorare/agentic-workflow/issues/5387) is fixed on main already: close it, merge no branch |
| Speed | #5988, #6015, #6014; then #6019; then #6013 | [#5896](https://github.com/jthorare/agentic-workflow/issues/5896), [#6000](https://github.com/jthorare/agentic-workflow/issues/6000), [#5996](https://github.com/jthorare/agentic-workflow/issues/5996), [#2775](https://github.com/jthorare/agentic-workflow/issues/2775), [#5997](https://github.com/jthorare/agentic-workflow/issues/5997) | their commits say untested. Work has read #6019 and #6013. #6019 holds the commits of #5985, #5986, #5998 and `fix/pr-ci-failed-filter`: merge those four first, then #6019. #6013 comes after them and after #5989, and keeps `run.BeforeDone` in the signature. For [#5981](https://github.com/jthorare/agentic-workflow/issues/5981) see the warning under Speed |
| Phone and remote of team 5 | #5870, #5885, #5891, #5902, #5920; then the branches team5/phone-design-findings, team5/mate-chat-routes and team5/phone-mate-chat-next | linux finishes them, the files are mac's after that | #5937 and #5873 are on main, with #5980 inside #5937. mac checks on main, after the merge. The two chat branches come after #6001 |
| Two small fixes without a card | [#5770](https://github.com/jthorare/agentic-workflow/issues/5770) (cleanup deletes untracked files), [#5403](https://github.com/jthorare/agentic-workflow/issues/5403) (a skill step is refused its own commands) | themselves | #5770 loses data, so it is the first fix |

### Order of the new ones

![Order of the pull requests from the open ones to automatic updates](diagrams/pr-dag.svg)

*L0, L5, L11, L12, L13, L15 and L16 wait for nothing on this picture. L15 and L16 go early, because daily work needs them.*

### A · Use it daily

L0

- [L0 · Two files stop blocking every PR](prs/pr-00.md): Gives each team its own JSON context and its own public API file per area. Rollback: revert the commit; no data changes
- [L1 · Agents keep running when Sindri restarts](prs/pr-01.md): Stop, restart and install no longer end the agent sessions. Rollback: the profile key `launch.keepOnStop: false` brings today's stop back
- [L2 · A lost step continues by itself](prs/pr-02.md): When a step's session is gone, Sindri starts the agent again in the same folder and branch with its old conversation. Rollback: the patch marker keeps old runs on the old path; the profile key `workflows.resume: off` stops new recoveries
- [L3 · No step does its work twice](prs/pr-03.md): Each block says what happens when it runs twice (seam 5). Rollback: the patch marker; a block without the field asks the owner, the safe side
- [L4 · Wake the agent of a card](prs/pr-04.md): One call reaches the agent that belongs to a card: the live one, the one being continued, or the card's Mate. Rollback: the route is new; the block's old form stays
- [L5 · The Mate stays, and stays stopped when told](prs/pr-05.md): The open PR brings the Mate back with its conversation, but it replaces a live one at each start. Rollback: delete the saved port file; the Mate is replaced at start as before
- [L8 · A sandboxed agent keeps its network over a restart](prs/pr-08.md): A sandboxed session reaches the network through a proxy inside Sindri. Rollback: the key of L1, `launch.keepOnStop`, set to `unsandboxed`
- [L12 · Serve stays small](prs/pr-12.md): Finds what holds 6.9 GB and removes it. Rollback: three commits, one per cause
- [L13 · Pages answer from what Sindri already knows](prs/pr-13.md): No page waits for git, GitHub or a model. Rollback: one commit per page
- [L15 · The workflow editor can say what the engine can do](prs/pr-15.md): In the editor a step's named exits can be connected and a trigger can be changed. Rollback: one commit per issue
- [L16 · A key shows on screen at once](prs/pr-16.md): Typing in an embedded terminal feels like a real one: 95 of 100 keys show within 50 ms. Rollback: the old way stays as the fallback when the connection is lost

### B · Main stays good

L6

- [L6 · Main has a version we know is good](prs/pr-06.md): The Linux box runs all tests on the newest main up to four times a day and pushes a git tag on each commit that passes (seam 6). Rollback: stop the timer; the last tag stays
- [L7 · Old runs survive a new engine](prs/pr-07.md): A run that started on an old build goes on under the new one. Rollback: the build stays on the old engine: the check runs before the switch
- [L14 · The full run tests what we ship, in an hour](prs/pr-14.md): The full run covers the parts nobody runs today: the 58 UI checks, the 18 tests with a real sandbox, install and first start on Linux. Rollback: a suite can be marked 'reported, not counted' with an issue number and an end date

### C · Updates by themselves

L9

- [L9 · Sindri says it is starting, and has a button](prs/pr-09.md): While Sindri starts, the app says 'Starting' with the step, never 'Not running'. Rollback: each screen change is its own commit
- [L10 · Sindri updates itself](prs/pr-10.md): Each Sindri looks for a newer good version every 30 minutes, builds it in the background and switches when no step is in its last seconds. Rollback: the switch in Settings; the build before stays on disk
- [L11 · The first start tells the truth](prs/pr-11.md): A first index build that a restart cut reads as 'going on', not as 'failed'. Rollback: each issue is its own commit

### Then the roadmap, one line per PR

From [#5261](https://github.com/jthorare/agentic-workflow/issues/5261). The design of each is in `docs/sindri/outcomes`. #5264 and #5267 are owned by work.

| Epic | PRs in order | What another team does |
|---|---|---|
| [#5262](https://github.com/jthorare/agentic-workflow/issues/5262) Observability | count eligible outcomes (PR 2); trace decisions and retries to the first case (PR 3) | the card view: work |
| [#5263](https://github.com/jthorare/agentic-workflow/issues/5263) Verification | bind a result to one requirement; verify it against the tested change; show which input changed it | the card view: work |
| [#5265](https://github.com/jthorare/agentic-workflow/issues/5265) Composition | typed plans to graphs; check contracts between workflows; preview before activation | the preview's place on the board: work |
| [#5266](https://github.com/jthorare/agentic-workflow/issues/5266) Knowledge | track the source of guidance; when to retire it; review a deletion | nothing |

Several of these need 20 to 30 real cases before they count as done. Our own board gives them, so counting starts with the first card.

### Two sweeps close the work

After the last PR comes the performance sweep: every screen of this packet is measured in the real app against the table above. Then the bug sweep: every screen is walked with empty data, bad input, a slow network and a narrow window. The work is done when both checks pass.

## Tests and checks, with numbers

| Check | Number to reach | How |
|---|---|---|
| Survives a restart | 20 of 20 restarts with 5 agents at work, no card red | a script on the linux board, each night in the first two weeks |
| Survives a crash | 10 of 10 with the process killed | the same script |
| No double effect | 0 in 200 cuts at random moments | stub GitHub, the merge, push and PR steps |
| One agent per card | 0 doubles in 10,000 parallel wakes | real SQLite file, stub agent |
| Full run | 60 min, and 0 suites that nobody counts | L14 |
| Flaky tests | each has an issue; none is retried in silence | the full run lists a test that is red once and green once |
| Used for real | each card has its line, done before "done" | the row "Used for real" in every card |

Each number is an agent default.

## Accepted when

- When the owner installs a new build while agents work, Sindri shall go on watching every live agent without ending it.
- If an agent session is gone after a start, Sindri shall continue its step on the same branch, with the old conversation where the program can open it.
- If two continuations of a step failed, Sindri shall turn the step red and ask the owner.
- When a step was cut that merges, publishes or spends, Sindri shall look whether it happened before it repeats it.
- While a question waits, Sindri shall start no agent for that step.
- Where the owner stopped the Mate, Sindri shall leave it stopped after every start.
- When two callers wake one card at once, Sindri shall have at most one agent on that card.
- When a commit of main passes the full run, the Linux box shall push a good-version tag on it.
- When a new good version is tagged, Sindri shall install it by itself and return to the version before if it does not start.

## What can go wrong

| Risk | What we do |
|---|---|
| An agent program refuses to open an old conversation | a new agent with a note; shown on the card; the table above names the program |
| A big old change comes in with the open branches | they are merged one by one, each read by a second agent, none in a bundle |
| The Linux box is off | no new tag; the last one stays, and Health shows its age |
| The full run eats the box while agents build | it waits for a build slot like everything else, and it stops at 8 GB of free memory |
| Two teams change one file | the table in seams.md; the second to merge does the work |
| A schema change can't go back | an update keeps a copy of the ledger before a new migration; going back uses the copy only if nothing was written since |

## Decisions

D1 Three teams by area. A fault in another area becomes an issue for that team.

D2 After a restart: reconnect to live agents, else continue on the saved branch with the old conversation. Red after two failed tries. Publish, merge and spend are never repeated unchecked.

D3 The Mate the same way. A Mate the owner stopped stays stopped.

D4 A card's place for typing goes to the step's agent, else to the card's own Mate.

D5 Merge fast, repair after. The linux team tests main, repairs it and tags good versions. Plan as if GitHub's checks don't exist.

D6 The board workflows come into this repo, cleaned. (work)

D7 Order: daily annoyances, automatic updates, roadmap.

D8 Linux and work each keep a live board for this repo.

D9 The owner is asked about money, keys, sign-ins, deleting, security rules and product choices, and sees each screen before it is built.

D10 A good version is a plain git tag, with no signing key. The Mac publishes the iPhone app without waiting for it.

D11 Agents may work on for 30 minutes while Sindri is away.

D12 Automatic updates are on by default only after one quiet week on our own board.

D13 The seven pictures on the product page are approved.

All thirteen are the owner's, shortened. D1 to D9 come from the confirmed plan, D10 to D13 from the answers of 23 December. Everything else on this page is an agent default.

## How this packet grows

1. **A new issue** gets one team label. If it stops daily use it goes in wave 1 and to the top. Otherwise it waits in wave 4.
2. **A new PR** takes the next free key, L17 on. Add `prs/pr-NN.md` with the same rows as the others, then build the pages again.
3. **A seam** changes only in `seams.md`, in a PR that the teams named there have answered.
4. **A done card** keeps its file. The line "Used for real" gets a link to the comment that shows it.
5. **Each Monday** the team reads its five numbers and moves what hurts most to the top.

Shared files: one table for all three teams, in [seams.md](seams.md), section 8.
