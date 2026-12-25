# Sindri keeps working through every restart, and main always has a good version

Today each install ends every agent, and the owner continues the cards by hand. Main has no version anyone knows is good.

Agents outlive a restart, lost ones are continued, and nothing is done twice. The Linux box tests main and tags what passes. Then Sindri can update itself.

- **62** issues of waves 1 and 2 are ours
- **49** new PRs, after the open ones
- **6.9 GB** held by Sindri after some hours
- **0** cards red because of a restart

![An agent under its supervisor; after a restart Sindri goes on watching it or continues it](diagrams/overview.svg)

**Open decisions**

None. The owner answered everything on 23 December: see [the answers about L21 to L37](#questions-about-l21-to-l37-all-answered) and [D10 to D13](#decisions).

## We use Sindri every day, and that is the return

The bet: when a restart stops nothing, the linux team does its own work through Sindri, and rescues by hand go to zero. The first section is the daily use, because it decides the order of everything below. (owner decision, rule one)

| Our real work | Screen | From | What stops it today |
|---|---|---|---|
| Take the next issue, build it, open the PR | our live board for this repo, on the Linux box | day 1 for small fixes; all work after L2 | steps die at a restart (L1, L2) |
| Ask what waits, start work, answer agents | the Mate drawer | day 1 | typing lag [#5742](https://github.com/jthorare/agentic-workflow/issues/5742); a live Mate is still replaced at each start (L5) |
| Second review before a merge | Reviews | day 1 | a PR opens in up to 43 s [#6004](https://github.com/jthorare/agentic-workflow/issues/6004) |
| State of main, memory, last update | System, Health | after L6 | no version is tagged as good (L6) |
| Change our own workflow | the workflow editor | after L15 | named exits can't be connected [#5843](https://github.com/jthorare/agentic-workflow/issues/5843) |
| Remove finished trees | Worktrees | day 1 | the list takes 27 s [#6005](https://github.com/jthorare/agentic-workflow/issues/6005) |

The team drives the desktop app on a virtual screen on the Linux box, never on the owner's screen. For daily work it uses the installed Sindri (see `docs/teams/own-sindri.md`). It leaves the owner's agents alone. A test that stops Sindri or breaks data runs on a scratch home.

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

A red check, a comment, the phone and the card's panel all want the same: tell the agent of this card. Today a red PR starts a new agent beside the card's own, and two agents push to one branch ([#6003](https://github.com/jthorare/agentic-workflow/issues/6003), owned by work).

The exact contract is in [seams.md](seams.md): fields, answers and refusals with codes. One card has one seat, and the database refuses a second agent on it. The same request twice gives the same answer. The same event wakes once, also after a restart.

The tables for this exist since migration 0030 and are not wired in yet. L4 adds one column and two unique indexes, and no new table. The wake block `board_card_wake` is on main (#6037). L4 extends it.

## The Mate stays alive over a restart, and stays stopped when told

#6001 is on main. It brings the Mate back with its conversation, and it gives each Sindri home its own Mate. Nobody has used it over a real install yet, so that is the first thing to try.

One thing is left. That PR replaces a live Mate at each start, because its tool connection gets a new port and a new secret. L5 keeps both, so a live Mate goes on. It also adds Stop. A Mate the owner stopped is never started by Sindri. (owner decision 3)

![The Mate drawer after a restart and when stopped](mockups/mate.png)

*L5: both states of the drawer.*

## A version of main is good when the Linux box says so

![From a merge through the full run to a git tag, or to an issue and a repair](diagrams/good-version.svg)

A merge builds and tests what it touches, nothing more. The Linux box builds and tests main for all merges of that time together, and faults are repaired forward. (owner decision) Up to four times a day it also runs everything. A pass starts when main moved and the last one ended, so passes never pile up. (agent default)

| When | What runs | Who acts |
|---|---|---|
| before each merge | the build of the touched projects, their new and changed tests, a second reviewer | the author |
| each pass of the loop, when main moved | the whole build, then the tests of all projects changed since the last pass; `main-builds` moves to a commit that built | linux, by itself |
| up to 4 times a day | all C# lanes, all bash suites, the engine replay, the sandbox tests, UI checks (L14) | linux, by itself |
| something fails | split the batch in halves until one pull request is left | linux, by itself |
| the cause is known | repair within 60 minutes, else revert; at once when data gets lost (agent default) | one helper on linux; work when nobody claimed it: `broken` after 30 minutes, `red` after 1 hour |

A good version is a plain git tag on the commit. No GitHub check is asked. If a tagged version turns out bad, linux deletes the tag and writes it on State of main. The iPhone app does not wait for a tag: the Mac publishes the newest main that builds there and passes the phone tests. (owner decisions 5 and 10)

How long does a full run take? On GitHub the jobs add up to about 135 machine minutes, with 9 to 10 for the build and 41 to 51 for the .NET job. On the Linux box one run took about 65 minutes. L6 measures it again. The target is 60 minutes. (agent default)

How we cut it (L14): build once and share it with every suite; split the run into parts that go side by side as far as memory allows, the bash suites first, because they take 21 of the 65 minutes; give parts that need no Linux to work or mac when linux is busy. Skipping tests of untouched projects is for merges, never for a good version.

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

The setup screens are owned by work. We give them honest states: a first index build that a restart cut reads "going on", and a stop that somebody asked for no longer reads as a failed build (L11). The workflow editor is ours. A step's named exits can't be connected today, and work needs that for its board workflows, so L15 goes early.

![The workflow editor with named exits and a changeable start](mockups/editor.png)

*L15: the editor can say what the engine can do.*

## Performance: the numbers to reach

"Today" comes from the issue named in the row, measured on a live install, mostly under load. Those readings are older than the speed PRs that merged on 23 December (#6013, #6014, #6015, #6019, #5988). Measure the rows marked "measure again" first. Targets are agent defaults, except typing, which the issue sets.

| What | Today | Target | Where |
|---|---|---|---|
| A key shows on screen, 95 of 100 | [#5742](https://github.com/jthorare/agentic-workflow/issues/5742): feels unusable; not measured in the app | under 50 ms, none lost or swapped | L16 |
| Memory of serve after a day | [#5852](https://github.com/jthorare/agentic-workflow/issues/5852): 6.9 GB after some hours | under 1 GB and flat | L12 |
| Memory asked for by one view rebuild | [#5929](https://github.com/jthorare/agentic-workflow/issues/5929): 879 MB | under 100 MB | L12 |
| Open a board | [#6000](https://github.com/jthorare/agentic-workflow/issues/6000): 1,181 ms median; [#5997](https://github.com/jthorare/agentic-workflow/issues/5997): 95 of 100 within 5.9 s | under 100 ms on the server | on main (#6013, #6019): measure again, then L13 |
| Open Reviews | [#5996](https://github.com/jthorare/agentic-workflow/issues/5996): 5.3 s median, 95 of 100 within 19.4 s | under 200 ms | on main (#6015): measure again |
| Open one PR | [#6004](https://github.com/jthorare/agentic-workflow/issues/6004): 43 s | at once if seen before; 2 s if not | L13 |
| Worktrees list | [#6005](https://github.com/jthorare/agentic-workflow/issues/6005): 27 s median | under 200 ms, with its age | L13 |
| Index after a merge of 15 files | [#5981](https://github.com/jthorare/agentic-workflow/issues/5981): 7 min 53 s; [#5896](https://github.com/jthorare/agentic-workflow/issues/5896): up to 130 min | under 3 min; none when no code changed | on main (#5988): measure again, then a second look |
| Sindri back after a restart | measure first | under 10 s, agents at work | L1, L9 |

The typing lag has a likely cause. Keys already go to the terminal program over one open connection. Each picture of the screen still starts two programs, one for the size and one for the text. L16 reads both over the open connection. The draft #5750 cut six pictures to one, but its own trace shows the first echo getting slower (252 to 328 ms), so we take its tests and measure again.

The index is a special case. The owner decided that graphify, the tool that draws the code graph, keeps reading every file. **Do not merge the last two commits of `perf/5981-graph-scope`** (8092baa4be, d8134ed452): they do the opposite. The build must get faster in another way: a build that changes no code file skips it, and copying files out of git gets cheaper.

## Issues we own: 256

From the shared list, where each open issue has one team. Wave 1 is what annoys every day (23), wave 2 is updates, their base and safety (31), wave 3 the projects and the next repairs (21), wave 4 later (168).

9 of them stop or badly slow daily use, by the list's judgment. Those come first.

### Wave 1

| Issue | What | Stops daily use | Where it is done |
|---|---|---|---|
| [#6030](https://github.com/jthorare/agentic-workflow/issues/6030) | one call that reaches a card's agent; #6003 waits | yes | L4 |
| [#6025](https://github.com/jthorare/agentic-workflow/issues/6025) | steps continue by themselves after a restart | yes | L1 |
| [#6005](https://github.com/jthorare/agentic-workflow/issues/6005) | Worktrees list takes 27 s | yes | L13 |
| [#6004](https://github.com/jthorare/agentic-workflow/issues/6004) | opening a PR in Reviews takes up to 43 s | yes | L13 |
| [#5994](https://github.com/jthorare/agentic-workflow/issues/5994) | a Rex Mate reads running after its agent ended | yes | L5 |
| [#5981](https://github.com/jthorare/agentic-workflow/issues/5981) | graphify reads the whole repo each build | yes | #5988 is on main; then a second look |
| [#5960](https://github.com/jthorare/agentic-workflow/issues/5960) | bug-fix engine drops a working fix when judge says partial | yes | #5992 is on main: check one real case, then close |
| [#5852](https://github.com/jthorare/agentic-workflow/issues/5852) | serve grows to 6.9 GB; memory | yes | L12 |
| [#5742](https://github.com/jthorare/agentic-workflow/issues/5742) | typing lag in terminals (Wall, Mate) | yes | L16 |
| [#6026](https://github.com/jthorare/agentic-workflow/issues/6026) | all tests on main; versions that pass get a git tag |  | L6 |
| [#6009](https://github.com/jthorare/agentic-workflow/issues/6009) | plain rerun starts two agents; do it with "no step runs twice" |  | L3 |
| [#5929](https://github.com/jthorare/agentic-workflow/issues/5929) | 879 MB per view rebuild; part of #5852 |  | L12 |
| [#5843](https://github.com/jthorare/agentic-workflow/issues/5843) | editor can't connect named exits; work's board definitions need it |  | L15 |
| [#5770](https://github.com/jthorare/agentic-workflow/issues/5770) | cleanup deletes untracked files; data loss, small fix |  | first: small fix |
| [#5664](https://github.com/jthorare/agentic-workflow/issues/5664) | full JSON context file blocks every team's new route |  | L0 |
| [#5593](https://github.com/jthorare/agentic-workflow/issues/5593) | validate passes graphs that fail when run |  | L15 |
| [#5561](https://github.com/jthorare/agentic-workflow/issues/5561) | team 5 handoff; the Mate chat is on main |  | its PRs are on main; read what is left, then close |
| [#4363](https://github.com/jthorare/agentic-workflow/issues/4363) | fix merged (#4433); needs the big-map check on work's Mac |  | first: check only |
| [#4050](https://github.com/jthorare/agentic-workflow/issues/4050) | shared PublicAPI files make every team's PRs conflict |  | L0 |
| [#3802](https://github.com/jthorare/agentic-workflow/issues/3802) | Reviews page parses every patch on the UI thread |  | L13 |
| [#3080](https://github.com/jthorare/agentic-workflow/issues/3080) | ended run still shows Running |  | L15 |
| [#3075](https://github.com/jthorare/agentic-workflow/issues/3075) | editor can't change a trigger |  | L15 |
| [#2862](https://github.com/jthorare/agentic-workflow/issues/2862) | queue is downloaded whole at every refresh |  | L13 |

### Wave 2

| Issue | What | Stops daily use | Where it is done |
|---|---|---|---|
| [#5991](https://github.com/jthorare/agentic-workflow/issues/5991) | map step reads failed after a restart |  | L11 |
| [#2776](https://github.com/jthorare/agentic-workflow/issues/2776) | long lists build every row; partly done (#3929) |  | L13 |
| [#2775](https://github.com/jthorare/agentic-workflow/issues/2775) | each event re-reads about 10 views; parent of #5996 |  | L13 |
| [#6016](https://github.com/jthorare/agentic-workflow/issues/6016) | a stop kills git mid-create; a broken tree is handed out |  | L1 |
| [#6069](https://github.com/jthorare/agentic-workflow/issues/6069) | rare ways to lose work or money; docs; one test |  | first: small fixes |
| [#6047](https://github.com/jthorare/agentic-workflow/issues/6047) | a merged card's clean-up deletes ignored files in a tracked worktree |  | first: small fix |
| [#6012](https://github.com/jthorare/agentic-workflow/issues/6012) | three installs in one index build raise an alarm; follow-up to 5995 |  | L11 |
| [#5702](https://github.com/jthorare/agentic-workflow/issues/5702) | Linux parity tracker; install and smoke test first |  | L14 |
| [#5701](https://github.com/jthorare/agentic-workflow/issues/5701) | install and start test on Linux |  | L14 |
| [#5677](https://github.com/jthorare/agentic-workflow/issues/5677) | 31 of 58 UI checks red; needed for tagged versions |  | L14 |
| [#5669](https://github.com/jthorare/agentic-workflow/issues/5669) | UI checks can spend a paid Jev call |  | L14 |
| [#5662](https://github.com/jthorare/agentic-workflow/issues/5662) | stale UI check, part of #5677; test repair |  | L14 |
| [#5650](https://github.com/jthorare/agentic-workflow/issues/5650) | UI checks can spend real model calls |  | first: #5655 |
| [#5640](https://github.com/jthorare/agentic-workflow/issues/5640) | 18 sandbox tests never run in the full test run |  | L14 |
| [#5130](https://github.com/jthorare/agentic-workflow/issues/5130) | the automatic updates themselves; needs resume first |  | L10 |
| [#3703](https://github.com/jthorare/agentic-workflow/issues/3703) | System card says Not running while starting |  | L9 |
| [#3688](https://github.com/jthorare/agentic-workflow/issues/3688) | Home tab loses its selected look after an outage |  | L9 |
| [#3672](https://github.com/jthorare/agentic-workflow/issues/3672) | starting Sindri reads as Not running; seen at each update |  | L9 |
| [#3663](https://github.com/jthorare/agentic-workflow/issues/3663) | show the wait while Sindri starts; same card as #3672 |  | L9 |
| [#3645](https://github.com/jthorare/agentic-workflow/issues/3645) | no test runs the real process starter; with #3644 |  | L9 |
| [#3644](https://github.com/jthorare/agentic-workflow/issues/3644) | serve started by the app can die without perl |  | L9 |
| [#3055](https://github.com/jthorare/agentic-workflow/issues/3055) | Start button exists; Unreadable and Not responding still lack one |  | L9 |
| [#3052](https://github.com/jthorare/agentic-workflow/issues/3052) | running build older than installed: one-click restart |  | L9 |
| [#3051](https://github.com/jthorare/agentic-workflow/issues/3051) | first-run time measured; the record is left |  | L11 |
| [#5696](https://github.com/jthorare/agentic-workflow/issues/5696) | any step on any subscription (L21 to L26, L35) |  |  |
| [#4840](https://github.com/jthorare/agentic-workflow/issues/4840) | a map import can store a secret |  | L17 |
| [#4842](https://github.com/jthorare/agentic-workflow/issues/4842) | a map build can store a secret |  | L17 |
| [#5283](https://github.com/jthorare/agentic-workflow/issues/5283) | a normal private key passes the check before a commit |  | L17 |
| [#4219](https://github.com/jthorare/agentic-workflow/issues/4219) | text of a model reaches an agent unmarked |  | L17 |
| [#1099](https://github.com/jthorare/agentic-workflow/issues/1099) | the docs say that only the sandbox keeps the owner's token from a launched agent |  | L17 |
| [#5121](https://github.com/jthorare/agentic-workflow/issues/5121) | setup can delete files behind a linked folder |  | L18 |

### Wave 3, projects and next repairs

| Issue | What |
|---|---|
| [#6071](https://github.com/jthorare/agentic-workflow/issues/6071) | slow reads that #6000 left; measure first (L13) |
| [#5666](https://github.com/jthorare/agentic-workflow/issues/5666) | map build holds every file's text in memory (L12) |
| [#5511](https://github.com/jthorare/agentic-workflow/issues/5511) | control plane hardening: no limit on agents (L31, at once), pictures in questions (L32) |
| [#5510](https://github.com/jthorare/agentic-workflow/issues/5510) | one gateway for all agents, the product from executor.sh (L34 to L37, wave 2), and a shorter notes index (L33) |
| [#5266](https://github.com/jthorare/agentic-workflow/issues/5266) | instruction sources and retirement: context and memory |
| [#5265](https://github.com/jthorare/agentic-workflow/issues/5265) | plans to graphs and preview: engine; card view: needs work |
| [#5263](https://github.com/jthorare/agentic-workflow/issues/5263) | verification engine; turn 2 of the roadmap, after the counting contract of #5262 |
| [#5262](https://github.com/jthorare/agentic-workflow/issues/5262) | counting in the engine; card view: needs work |
| [#5261](https://github.com/jthorare/agentic-workflow/issues/5261) | roadmap umbrella; projects split between linux and work |
| [#5222](https://github.com/jthorare/agentic-workflow/issues/5222) | is a PR ready. A board that merges alone may end the draft itself (W11); other owner questions are open |
| [#4920](https://github.com/jthorare/agentic-workflow/issues/4920) | usage limits, extra usage, shared memory (L26 to L30) |
| [#5104](https://github.com/jthorare/agentic-workflow/issues/5104) | a review fix can commit a person's own edits (L18) |
| [#4895](https://github.com/jthorare/agentic-workflow/issues/4895) | the worktree clean-up fails on a Mac (L18) |
| [#5078](https://github.com/jthorare/agentic-workflow/issues/5078) | a withdrawn OK still lets a merge pass (L18) |
| [#5178](https://github.com/jthorare/agentic-workflow/issues/5178) | a step that died can wait up to 48 hours (L19) |
| [#4967](https://github.com/jthorare/agentic-workflow/issues/4967) | a skill can name any file as its result (L19) |
| [#4778](https://github.com/jthorare/agentic-workflow/issues/4778) | a re-run posts the same comment twice (L19) |
| [#4838](https://github.com/jthorare/agentic-workflow/issues/4838) | the switches of a test run do nothing (L19) |
| [#2945](https://github.com/jthorare/agentic-workflow/issues/2945) | status says healthy while the index is being built (L20) |
| [#2830](https://github.com/jthorare/agentic-workflow/issues/2830) | five calls of the app have no route (L20) |
| [#2375](https://github.com/jthorare/agentic-workflow/issues/2375) | a refreshed sign-in can be lost (L20) |

Wave 4: 168 issues with the label `team:linux` and no wave label. We take one only when it is hit in daily use, or when a PR touches its file anyway.

## What is left of the open work, then 47 new PRs

Read at main `fef41f835f`, 23 December, and brought up to `28c8e1a168`. Every other open PR of the first list is merged. These are left. They waited while main moved a lot, so compare each with main before you build it.

| Group | PRs and branches | Closes | Watch out |
|---|---|---|---|
| Open drafts | #5655, then #5806 | [#5650](https://github.com/jthorare/agentic-workflow/issues/5650), part of [#5677](https://github.com/jthorare/agentic-workflow/issues/5677) | #5806 waits for #5655. Do not merge #5888: the cause of the flaky test (#5660) is not proven. #5569 was compared with main: nothing of it is needed except one test, which is in [#6069](https://github.com/jthorare/agentic-workflow/issues/6069) |
| On main, not tried yet | #5992 | [#5960](https://github.com/jthorare/agentic-workflow/issues/5960) | Try it once in the app. Then close the issue, or write on it what is left. The speed of #6019 is measured in L13, and the speed of #5988 with [#5981](https://github.com/jthorare/agentic-workflow/issues/5981), see Speed. For [#5981](https://github.com/jthorare/agentic-workflow/issues/5981) see the warning under Speed |
| Small fixes without a card | [#5770](https://github.com/jthorare/agentic-workflow/issues/5770) (cleanup deletes untracked files), [#6069](https://github.com/jthorare/agentic-workflow/issues/6069) (rare ways to lose work or money) and [#6047](https://github.com/jthorare/agentic-workflow/issues/6047) (a merged card's clean-up deletes ignored files) | themselves | #5770 and #6047 lose data, so they go first. The check for ignored files that #6047 needs is on main (`IgnoredFiles.Worth`) |
| Leftovers of the merges, wave 4 | [#6057](https://github.com/jthorare/agentic-workflow/issues/6057) (a PR can stay red after a green rerun; three old texts), [#6058](https://github.com/jthorare/agentic-workflow/issues/6058) (three Mate texts), [#6062](https://github.com/jthorare/agentic-workflow/issues/6062) (no test calls the usage route), [#6056](https://github.com/jthorare/agentic-workflow/issues/6056) (how much Claude usage is left) | themselves | Take one when you touch its file. #6058 fits L5 |

### Order of the new ones

![Order of the pull requests from the open ones to automatic updates](diagrams/pr-dag.svg)

*L0, L5, L11, L12, L13, L15 and L16 wait for nothing on this picture. L15 and L16 go early, because daily work needs them. L4 waits for nothing either and goes before L6, because work's W8 needs it. Until L6 the full run works by hand. L17 to L37 came later and are not on it. L44 to L52 are in the second picture. L53 and L54 are in none.*

![Order of the later cards, L44 to L52](diagrams/pr-dag-later.svg)

### A · Use it daily

L0

- [L0 · Two files stop blocking every PR](prs/pr-00.md): Gives each team its own JSON context and its own public API file per area. Rollback: revert the commit; no data changes
- [L1 · Agents keep running when Sindri restarts](prs/pr-01.md): Stop, restart and install no longer end the agent sessions. Rollback: the profile key `launch.keepOnStop: false` brings today's stop back
- [L2 · A lost step continues by itself](prs/pr-02.md): When a step's session is gone, Sindri starts the agent again in the same folder and branch with its old conversation. Rollback: the patch marker keeps old runs on the old path; the profile key `workflows.resume: off` stops new recoveries
- [L3 · No step does its work twice](prs/pr-03.md): Each block says what happens when it runs twice (seam 5). Rollback: the patch marker; a block without the field asks the owner, the safe side
- [L4 · Wake the agent of a card](prs/pr-04.md): One call reaches the agent that belongs to a card: the live one, the one being continued, or the card's Mate. Rollback: the route is new; the block's old form stays
- [L5 · The Mate stays, and stays stopped when told](prs/pr-05.md): Main brings the Mate back with its conversation, but it replaces a live one at each start. Rollback: delete the saved port file; the Mate is replaced at start as before
- [L8 · A sandboxed agent keeps its network over a restart](prs/pr-08.md): A sandboxed session reaches the network through a proxy inside Sindri. Rollback: the key of L1, `launch.keepOnStop`, set to `unsandboxed`
- [L12 · Serve stays small](prs/pr-12.md): Finds what holds 6.9 GB and removes it. Rollback: three commits, one per cause
- [L13 · Pages answer from what Sindri already knows](prs/pr-13.md): No page waits for git, GitHub or a model. Rollback: one commit per page
- [L15 · The workflow editor can say what the engine can do](prs/pr-15.md): In the editor a step's named exits can be connected and a trigger can be changed. Rollback: one commit per issue
- [L16 · A key shows on screen at once](prs/pr-16.md): Typing in an embedded terminal feels like a real one: 95 of 100 keys show within 50 ms. Rollback: the old way stays as the fallback when the connection is lost
- [L44 · Three failed tries, then a person](prs/pr-44.md): After three different failed tries on one card, failed checks stop waking its agent and one question asks you. Rollback: revert the PR; each red commit wakes the agent again
- [L47 · The Mate hears events also when its watch stopped](prs/pr-47.md): Events reach the Mate even when it forgot to listen. Rollback: revert the PR; the Mate hears only what its own watch brings
- [L53 · A compacted team session finds its note](prs/pr-53.md): After a compaction or a new start, a team session is told where its handoff note is, before it does anything. Rollback: revert the PR; the line in the start page and the repeating prompt still point to the note
- [L54 · A team goes on after its usage limit](prs/pr-54.md): When the usage comes back, a team's session goes on without a person. Rollback: revert the PR; the owner types 'go on' after a reset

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

### D · Safe and honest

L17 beside L1; waves 2 and 3

- [L17 · Secrets stay inside](prs/pr-17.md): No secret gets into the context map, a commit or an answer to an agent. Rollback: one commit per issue
- [L18 · Our own tools leave a person's work alone](prs/pr-18.md): Setup, the review skills and the team tool never delete, commit or merge what they should not touch. Rollback: one commit per issue
- [L19 · A step doesn't hang, point anywhere or act twice](prs/pr-19.md): A step that died is noticed, its result files are its own, and a re-run doesn't post the same comment again. Rollback: one commit per issue
- [L20 · Status, settings and sign-ins tell the truth](prs/pr-20.md): A running index build shows as running, no setting leads to an error page, and a new sign-in is never lost. Rollback: one commit per issue

### E · Any turn on any subscription

#5696, wave 2, after the restart cards

- [L21 · The next agent: Gemini Neon, Claude Opus, Codex Astra](prs/pr-21.md): A new start and a switch at a limit take the first agent of one fixed order that has usage left. Rollback: revert the PR; a step continues once, on the fixed other agent, as today
- [L22 · One list of agents, models and what is left](prs/pr-22.md): One route says which agents and models are there, and how much usage each has left. Rollback: revert the PR; the usage page keeps its own route
- [L23 · The Mate goes on with another agent](prs/pr-23.md): When the Mate's agent is out of usage, the Mate goes on with another one and knows what you were doing. Rollback: revert the PR; the Mate stays on the agent of the profile
- [L24 · A card's chat goes on with another agent](prs/pr-24.md): The agent you talk to on a card can change, and the card, branch and worktree stay the same. Rollback: revert the PR; a card's agent stays the one it started with
- [L25 · One model picker, everywhere](prs/pr-25.md): One button shows the model that answers. Press it to pick another agent or model. Rollback: revert the PR; the routes and the command line stay
- [L45 · A fresh session before the context is full](prs/pr-45.md): A ring shows how full an agent is, and one press hands the work to a fresh session. Rollback: revert the PR; a full session goes on as today
- [L46 · Give an agent a file](prs/pr-46.md): Paste a picture or drop a file, and the agent can read it. Rollback: revert the PR; paste takes text only

### F · Usage, money and memory

#4920; L26 and L27 right after L25, the rest in wave 3

- [L26 · Out of usage is one question](prs/pr-26.md): When Sindri can't go on by itself, it asks once: wait for the reset, pause, or another agent if one has room. Rollback: revert the PR; a step at its limit ends with the reason, as today
- [L27 · Extra usage is a one-hour timer](prs/pr-27.md): A person at the computer says yes to work that costs extra. The yes holds one hour, then Sindri asks again. Rollback: revert the PR; Sindri starts no turn on extra usage
- [L28 · Say "stronger model" in the chat](prs/pr-28.md): Type `::up` in an agent's chat for a stronger model, or `::wrong` when it chose badly. Rollback: revert the PR; the words are plain text again
- [L29 · The same permissions in every agent](prs/pr-29.md): One command shows where the agents' permissions differ from Sindri's rules, and fixes them if you say so. Rollback: put back the backup the command made
- [L30 · What you told one agent, all of them know](prs/pr-30.md): Facts you wrote for Sindri reach Claude, Codex, Cursor and Antigravity. Rollback: run the sync with the block turned off; it removes only its own block

### G · Safe control

#5511; L31 at once, L32 in wave 3

- [L31 · No limit on how many agents run](prs/pr-31.md): Sindri starts as many agents as there is work for. Only low memory or a nearly full disk makes a new start wait. Rollback: revert the PR; three agents in the sandbox at a time, as today
- [L32 · See the picture before you decide](prs/pr-32.md): A question that comes with a picture or a plan shows it above the answers. Rollback: revert the PR; questions show text only, as today

### H · Tools for agents

#5510, wave 3

- [L33 · Agents start with less to read](prs/pr-33.md): The notes index an agent reads at every start shrinks to 2 KB, with nothing lost. Rollback: copy the backup back

### I · One gateway for all agents: executor

#5510, with #5696; L34 at once, L35 beside L21 to L25, then L36 and L37

- [L34 · Sindri installs executor and keeps it running](prs/pr-34.md): The product from executor.sh runs beside Sindri. You connect a service there once, and every agent can use it. Rollback: `./setup.sh --no-executor`; your sign-ins stay in executor's own folder
- [L35 · Every agent has the same tools](prs/pr-35.md): All four agents get executor, also those that Sindri starts. After a switch the new agent finds the same tools. Rollback: `./setup.sh --no-executor` for your own sessions; `harness.executor: off` in the profile for those that Sindri starts
- [L36 · The guards you have today still work](prs/pr-36.md): The hook against writing without you sees through executor, and a run started from outside can only read. Then executor is on for everybody. Rollback: revert the PR; that also turns the default off again
- [L37 · Move the servers your agents have now](prs/pr-37.md): One list shows the servers of all four agents. You add each to executor with one press or command, and the old entry goes when it works. Rollback: `sindri executor import --undo` puts the old entries back

### J · Missions

L50 at once, L48 in wave 3 after L1 to L4, L49 after work's W26

- [L48 · Sindri starts the stages of a mission, in waves](prs/pr-48.md): The scheduler starts each stage when what it builds on is merged. Rollback: revert the PR; a mission is stored and nothing starts
- [L49 · A mission's own agent, and who wrote what](prs/pr-49.md): Each mission has an agent to plan with, and each stage records who wrote it. Rollback: revert the PR; a mission runs without a chat
- [L50 · A design writes its list of stages](prs/pr-50.md): The system-design skill writes the stages, their order and their files. Rollback: revert the PR; designs have no stage list

### K · Pages and diagrams

L51 waits for nothing, L52 is last

- [L51 · Sindri draws our diagrams itself](prs/pr-51.md): One command turns our diagram files into pictures, with no other app open. Rollback: revert the PR; the scripts still draw with tldraw, because L52 comes later
- [L52 · Our skills draw with Sindri, and tldraw goes](prs/pr-52.md): No skill, script or text of ours needs tldraw any more. Rollback: revert the PR; setup installs tldraw again

### L21 to L37: subscriptions, usage and one gateway

These cards come from [#5696](https://github.com/jthorare/agentic-workflow/issues/5696), [#5510](https://github.com/jthorare/agentic-workflow/issues/5510), [#5511](https://github.com/jthorare/agentic-workflow/issues/5511) and [#4920](https://github.com/jthorare/agentic-workflow/issues/4920). They were read in the code of main `aaf11dccb1`. Nothing was built or run.

1. **At once, beside the restart cards:** L22, L31 and L34. They wait for nothing.
2. **Wave 2, after L1 to L5:** L21, L23, L24 and L25. L35 beside them, then L36, which turns the gateway on for everybody, and L37. A switched agent without its tools is half a switch.
3. **Right after L25:** L26 with L27. The phone's M14 waits for L26.
4. **Wave 3, whenever somebody is free:** L33, L32, L29. L30 after L33. L28 if it is still wanted.

### L44 to L52: ideas from Clawban

The design of each is in [clawban.md](../clawban.md), with the changes to L4, L5, L16 and L21 to L25.

1. L50 waits for nothing.
2. L4 with `when`, L5 and L22 with the effort come first, because they start first.
3. L44 comes right behind work's W8. L47 comes after L5.
4. L46 comes after L4. L45 comes after L23 and L24. [Its picture](mockups/context-ring.png) is approved.
5. L48 starts the missions after L1 to L4. Then work's W26, then L49.
6. L51 waits for nothing. work's W39 needs it. L52 is last: it takes tldraw away after L51 drew two real packets.
7. The keys L38 to L43 are not used. They belonged to gateway cards that the executor.sh product replaced.
8. L53 waits for nothing and goes in wave 1: a compacted session finds its handoff note by itself. L54 is built only when a real limit shows that a team doesn't go on by itself.

### One owner per piece

Several issues name the same piece. It is built once, in the card of this table.

| Piece | Named in | Built in |
|---|---|---|
| The order of the agents, and which one is next | #5696, #4920 | L21 |
| Models and usage in one route | #5696, #4920, #5953 | L22 |
| Don't throw away a warm cache | #5511, #5696 | L21 |
| Out of usage: wait, pause, or another agent | #5696, #4920, mac's M14 | L26 (linux asks, mac shows it on the phone) |
| Extra money | #5696, #4920 | L27 |
| How many agents run: no limit, only memory | #5511 | L31 |
| Short notes index | #4920, #5510 | L33 |
| The same facts in all agents | #4920 | L30 |
| Other servers for all agents | #4920 (boards PR 11), #5510 | the executor.sh product, installed by L34 |
| The same tools after a switch | #5696, #5510 | L35 |
| The same permissions | #4920 | L29. The tools of other servers are all allowed (L35), so L29 has nothing to do with them |

### Then the roadmap, one line per project

From [#5261](https://github.com/jthorare/agentic-workflow/issues/5261). The projects have no cards yet. The order, and what each needs from the one before, is in [ownership.md](../ownership.md#the-order-of-the-roadmap). The designs are not on main, so the links go to the commit that holds them. The first card of [#5262](https://github.com/jthorare/agentic-workflow/issues/5262) brings that folder onto main, after a new read against the code of that day. work owns [#5264](https://github.com/jthorare/agentic-workflow/issues/5264) and [#5267](https://github.com/jthorare/agentic-workflow/issues/5267).

| Project | State | What another team does |
|---|---|---|
| [#5262](https://github.com/jthorare/agentic-workflow/issues/5262) see what a workflow does | design exists ([`docs/sindri/outcomes` at 3f033099f8](https://github.com/jthorare/agentic-workflow/tree/3f033099f8c020c1810ba574e2ede8abfb86e18c/docs/sindri/outcomes)), linux splits it into PRs when its turn comes | the card view: work |
| [#5263](https://github.com/jthorare/agentic-workflow/issues/5263) prove that work is right | design exists ([`docs/sindri/outcomes` at 3f033099f8](https://github.com/jthorare/agentic-workflow/tree/3f033099f8c020c1810ba574e2ede8abfb86e18c/docs/sindri/outcomes)), linux splits it into PRs when its turn comes | the card view: work |
| [#5265](https://github.com/jthorare/agentic-workflow/issues/5265) build workflows from parts | design exists ([`docs/sindri/outcomes` at 3f033099f8](https://github.com/jthorare/agentic-workflow/tree/3f033099f8c020c1810ba574e2ede8abfb86e18c/docs/sindri/outcomes)), linux splits it into PRs when its turn comes | the preview's place on the board: work |
| [#5266](https://github.com/jthorare/agentic-workflow/issues/5266) keep knowledge fresh | design exists ([`docs/sindri/outcomes` at 3f033099f8](https://github.com/jthorare/agentic-workflow/tree/3f033099f8c020c1810ba574e2ede8abfb86e18c/docs/sindri/outcomes)), linux splits it into PRs when its turn comes | nothing |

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

## Questions about L21 to L37, all answered

The owner answered on 23 December. No card waits for a yes.

| Question | The answer | Card |
|---|---|---|
| What does "extra usage" mean, and how long does a yes last? | What the subscription itself charges past its limit. One hour, as a countdown. Then Sindri asks again. Only at the computer | L26, L27 |
| Does an agent switch by itself at a limit? | Yes, without asking, also the Mate and a card's agent. The setting that main has, `workflow.agent.switchOnLimit`, can turn it off | L21, L23, L24 |
| Which agent comes first? | Gemini Neon, then Claude Opus, then Codex Astra, for a new start and for a switch. Gemini exists only on the work computer; the Linux computer and the Mac use only Claude. A person sets that once per computer, with `workflow.agent.use` | L21 to L23 |
| Which gateway, and what may it do? | The product from executor.sh, reading and writing. On by default as soon as it is built and its faults are fixed | L34 to L37 |
| How many agents may run? | No limit, on either computer. Only low memory or a nearly full disk makes a new start by a workflow wait. The numbers are the lead's: under 2 GB of memory or 10 GB of disk, two settings, 0 turns each off | L31 |

Four pictures are approved: [the model picker](mockups/model-picker.png) (L25), [the hour of extra usage](mockups/extra-usage.png) (L27), [a question with its picture](mockups/question-preview.png) (L32) and [a step you run again](mockups/run-step-again.png) (L19). The one of extra usage was corrected the same day to match the automatic switch.

The team decides the small things itself: a step goes to each agent once, then it counts as out (L26). One account per provider: work has every supported provider, linux and mac have Claude only. The notes index of L33 is made by a command that shows the difference first. L28 waits until the picker was used for a week.

## Decisions

D1 Three teams by area. A fault in another area becomes an issue for that team.

D2 After a restart: reconnect to live agents, else continue on the saved branch with the old conversation. Red after two failed tries. Publish, merge and spend are never repeated unchecked.

D3 The Mate the same way. A Mate the owner stopped stays stopped.

D4 A card's place for typing goes to the step's agent, else to the card's own Mate.

D5 Merge fast, repair after. The linux team tests main, repairs it and tags good versions. Plan as if GitHub's checks don't exist.

D6 The board workflows come into this repo, cleaned. (work)

D7 Order: daily annoyances, automatic updates, roadmap.

D8 Linux and work each keep a live board for this repo.

D9 The owner is asked about money, keys, sign-ins, signing, deleting and security rules. A team decides product choices and screens itself and posts them, and the owner can object at any time (replaced on 2026-12-23).

D10 A good version is a plain git tag, with no signing key. The Mac publishes the iPhone app without waiting for it.

D11 Agents may work on for 30 minutes while Sindri is away.

D12 Automatic updates are on by default only after one quiet week on our own board.

D13 The seven pictures on the product page are approved. Four more were approved later that day: [the model picker](mockups/model-picker.png)  (L25), [the hour of extra usage](mockups/extra-usage.png)  (L27), [a question with its picture](mockups/question-preview.png)  (L32) and [a step you run again](mockups/run-step-again.png)  (L19). [The ring](mockups/context-ring.png) (L45) came in the evening.

All thirteen are the owner's, shortened. D1 to D9 come from the confirmed plan, D10 to D13 from the answers of 23 December. Everything else on this page is an agent default.

## How this packet grows

1. **A new issue** gets one team label. If it stops daily use it goes in wave 1 and to the top. Otherwise it waits in wave 4.
2. **A new PR** takes the next free key, L55 on. Add `prs/pr-NN.md` with the same rows as the others, then build the pages again.
3. **A seam** changes only in `seams.md`, in a PR that the teams named there have answered.
4. **A done card** keeps its file. The line "Used for real" gets a link to the comment that shows it.
5. **Each Monday** the team reads its five numbers and moves what hurts most to the top.

Shared files: one table for all three teams, in [seams.md](seams.md), section 8.
