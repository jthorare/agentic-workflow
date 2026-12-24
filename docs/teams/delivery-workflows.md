# The delivery path as Sindri workflows

[delivery.md](delivery.md) is the path by hand. This page says what Sindri can run of it today, what is missing, and which three workflows we build. Read against main `aaf11dccb1`. The drafts are in [workflows/](workflows/). They were checked with `sindri wf validate` only. `deliver-card` and `fix-bug` pass. Run the check in the root of a checkout of that main, or from any folder with `sindri wf validate <file> --skills <checkout of newest main>/skills`. Older skill files don't have the output `reason`, and `fix-bug` fails with them. `main-red` passes only on a computer that has its GitHub connection. **Nobody has created, activated or run one.**

## Each step, today

"Runs" means that the block and a shipped template exist on main. It does not mean that somebody watched it deliver a card of this repo.

| Step | On main | State |
|---|---|---|
| Interview, design, `/autoplan` | `run_skill` with `office-hours`, `with-interview`, `system-design`, `autoplan`; template `idea-to-pr` uses the first | Runs. No template joins all four |
| The owner's yes | `ask_owner` | Runs. It shows text and links, no picture |
| Build a planned card | `run_skill` with `spec-to-proven-pr`; template `idea-to-pr` | Runs. It does one stage and opens a draft. The step can't pass `--no-champion`, so it also makes one pass over GitHub's checks |
| Fix a bug | `run_skill` with `bug-fix-orchestrator`; template `bug-to-pr` | Runs. `bug-to-pr` also starts `root-cause` before it, so the cause is searched twice |
| Review and repair | `review`, `address-review`; three rounds in `bug-to-pr` | Runs. The review stays on the computer: no block posts it |
| Merge main in, build, push | none; a prompt in `run_agent` | **Missing.** We have to believe the agent's report. A second run can't push to the first run's branch, so it must be the same run |
| Merge | `command_gate` after a yes. Main takes the answer of an agent session too, and work W11 changes that for a merge; `meta_gate_run` for a repo with an aw-meta team | Half. It checks the head, but not the review, and not whether main moved |
| Merge alone where allowed | none | **Missing**: work W11, `card_merge` |
| After the merge | template `pr-auto-settle` with `board_settle` | Runs, for a card that holds the PR |
| Red checks, conflict, comment on a PR | `board_card_wake`; the files in `docs/sindri/workflows/pr-event-filters/` | Red checks: on main, not switched on. The other two start a new agent until linux L4 and work W8. Until W8 the conflict workflow stays paused |
| Notice a red main | none | **Missing**: linux L6 |
| Go on after a restart | - | **Missing**: a step whose agent was cut fails. linux L2 and L3 |

## The three workflows

| | `deliver-card` | `fix-bug` | `main-red` |
|---|---|---|---|
| Starts | the card enters In Progress, with `spec` | the card enters In Progress, with `bug` | linux's full run opens an issue with the label `main:red` |
| Steps | card free? · build and prove · put the PR on the card · review, three rounds · merge main in and build · read the head from GitHub · your yes · merge | the same, with the bug skill in place of the build | look at the newest main again · revert or repair · review, two rounds · merge main in and build · read the head from GitHub · a note to the lead |
| Agents on one card | 1 | 1 | no card: 1 for each issue |
| Cards side by side | no limit | no limit | no limit |
| Spend, for each run | 6 million tokens | 4 million | 4 million |
| Longest step | build 24 h | fix 8 h | repair 4 h |
| Asks the owner | before the merge. A note when it is stuck | the same, and a note when the fix is `partial` or not found | nothing. The lead merges the repair by hand |
| Never | starts on a hands-off card, or on one that has a PR | the same | deletes or loosens a test, or merges by itself |
| Built by | work, W2 | work, W2 | linux, L6; `work` reads the file |

**No limit on agents.** The owner decided that no computer gets a limit on how many agents or cards run side by side. So the drafts say `concurrency: unlimited`. The other two values are limits: `queue` runs one card and lets the rest wait, and without a value a second start is skipped. No draft sets `maxRuns`. The limits that stay are per run: tokens, time for a step, and rounds of review.

**One agent per card** is a rule about the same card, not about the computer. Linux L4 holds it with a database constraint. Until then, a second start of a card ends at once only when the card already has a pull request. So don't move a card out of In Progress and back while its agent works.

The spend is a suggestion and not a measurement. Correct it after the first ten runs. When it is used up, no new agent step starts and the run fails. A step that already runs may go over it.

**The board and these files.** The shared board has one workflow for each column. So W2 cuts `deliver-card` and `fix-bug` along the columns and keeps the steps: build, then review, then merge. It compares them with the owner's real board first. Where the real board does it better, the real board wins. No second set of workflows stays beside it.

**The look at a screen is not in the drafts yet.** `deliver-card` and `fix-bug` review the code only. For a card with a screen, the lead has step 2 of [delivery.md](delivery.md) done before anybody says yes to the merge. W2 adds the step.

**What the drafts leave out, on purpose.** A pull request stays a draft until your yes; the step `end_draft` ends that, right before the merge. They post no review, and they don't look again whether main moved while the question was open. W11 repairs the second one. Until then: answer `hold`, and run the step `prepare` again.

**Two steps after one yes.** `end_draft` and `merge` use the same answer. If the merge fails after `end_draft`, the pull request stays open and is no longer a draft. The note at the end says so. Main allows one answer for two steps today, but the page of `command_gate` announces that an answer will count only once. Then the merge would be refused. W11's one server step replaces both. Nobody has tried `gh pr ready` on a pull request that a person already took out of draft; the first real run has to show it.

## What a restart does

| Step that was cut | Today | After L2 and L3 |
|---|---|---|
| An agent works | the step fails; a person runs it again with `sindri wf rerun <run> --from <step>` | the agent goes on in the same folder with its old conversation |
| A question is open | it stays open | the same |
| The merge command | it is not repeated. Look at the PR first | Sindri looks whether the PR merged, then goes on or asks |

L1 alone is not enough here. It keeps agents without a sandbox, and the agent of a workflow step runs in one. L2 continues it, and L8 keeps it running.

## When a team moves over

| When | What moves | Ready when |
|---|---|---|
| Now | by hand, as in `delivery.md`. The work team's board already takes small fixes. Its steps build and commit, and the lead checks, pushes and posts | - |
| W2 is on main; for linux W3 too | `fix-bug` for small fixes and bugs. A cut run is started again by hand | ten real fixes, none of the last five rescued by hand |
| L6 is on main | `main-red` on the linux computer | it brings one repair of a real red main to the point where the lead merges it |
| L2 and L3 are on main, and the ten fixes are done | `deliver-card` for planned cards | ten real cards, none of the last five rescued by hand |
| W11 is on main | merging alone, on the three teams' own boards for this repo. Every other board keeps asking | the owner switched it on, once per computer |

**`deliver-card` and `fix-bug` are not switched on before the first part of work W11 is on main:** for their merge only the owner's own yes counts, in the app or on the paired phone. `main-red` merges nothing, so it waits only for L6.

**On the work computer, `deliver-card`, `fix-bug` and `clawban-watch` also wait for work W1.** Their steps push and post by themselves, and the check of the public text comes with W1. Before that, a board step there only builds and commits, and only the lead pushes and posts.

Before the first run on linux or mac, the team updates the toolkit folder of that computer to a main with #5992. Sindri reads the skills from there, and with older ones `fix-bug` does not validate. **On work nobody updates that folder**, because the owner's Sindri reads it too. There `AW_TOOLKIT` points the team's Sindri to the team's tree ([start page](work/start.md)). An agent of a step may still find its own skills through the owner's folder. Nobody has checked that, so look at it at the first run. Then the owner allows agents to push on that computer (`sandbox.repos.<repo>.allowPush` in the profile). The team activates the workflow itself after that, when the line above allows it. Until the owner did their part, the team goes on by hand. `mac` keeps the path by hand for what needs Xcode, the release or a real phone.
