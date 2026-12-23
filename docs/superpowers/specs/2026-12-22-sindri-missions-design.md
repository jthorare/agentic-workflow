---
aw-doc: 1
id: sindri-missions
kind: tdd
title: "Sindri Missions"
status: draft
repos: [jthorare/agentic-workflow]
---

# Sindri Missions

A mission is a goal, a frozen list of stages and one board card per stage. You approve the plan once. Sindri starts the stages wave by wave and merges only the cards you allow.

A rule, number or limit here is an agent default unless it names one of the owner decisions D1 to D8. The mockups and the TLA+ model are in `2026-12-22-sindri-missions/`.

## ROI and data-analysis plan

The bet: you release work by approving one plan, not by starting each PR by hand. The number is owner clicks per merged PR (target: under 1, agent default). Nothing below has been measured; PR 2 records the baselines from the 5561 PRs. Until PR 10 ships, the target is one merge click per PR.

| Metric | Why | Source | Baseline | Target |
|---|---|---|---|---|
| Owner actions per merged PR | the work a mission removes | ledger: `mission.*` and owner events | not measured | under 1 (agent default) |
| Hours from dependencies merged to stage start | the idle gap a scheduler closes | ledger event times | not measured | under 0.1 (agent default) |
| Sindri merges that turned main red | the risk of D1 | `mission.base.broke` events | 0, no auto merge today | 0 (agent default) |
| Stages with files outside their scope | whether planned scopes are usable | scope check rows | not measured | under 20% (agent default) |

Dashboard shape: four single numbers over 30 days, each with a target line. Values stay under `$AW_DIR/roi/sindri-missions/`.

## A mission is a plan you approve once

A mission is a goal, a frozen list of stages and one board card per stage. A stage is one PR. A wave is the stages whose dependencies are the same number of steps deep. Sindri computes it and never stores it.

![Chat or packet, plan check, approve, scheduler, stage run, merge, closing checks](2026-12-22-sindri-missions/overview.svg)

Issue 5561 as a mission has 8 stages. The format fix is wave 1. The server, shell, Mac box and worktree stages are wave 2. Phone, TestFlight and worktree list are wave 3. With 2 running at a time, wave 2 runs as 2 then 2. The edges are rebuilt from the real PR bases.

## One source for every stage field

The PR card front matter holds `deps`, `writes`, `size` and `merge_suggest`. `write_packet.py` generates `plan/tasks.json` from it, in the shape `aw-packets` already checks. A packet without the stage keys still builds; Sindri refuses to import it and names the keys.

| Skill | Change |
|---|---|
| system-design | cards carry the four keys; packet writes `tasks.json` |
| autoplan | lenses read the stage graph |
| specToProvenPR | unchanged; each run gets a one-phase plan made from its stage card |

Shared append-only files, such as `Usage.cs` and `PublicAPI.Unshipped.txt`, are listed per repo in the profile key `missions.sharedFiles` and left out of the overlap check (agent default, Question 3).

## Sindri starts stages; no agent decides the order

A pure function takes the plan, the card states and the cap. It returns the stages to start. A service calls it on each mission, card and PR event. Each start has the key mission, stage and attempt, so a restart starts nothing twice. At most 2 stages run at once on the box, across all missions. Sindri reads PRs and base checks every 60 s and holds merges when a read fails or is old.

![Stage states: waiting, running, pr open, proven, merged, plus held and failed](2026-12-22-sindri-missions/states.svg)

Why not one long workflow: its graph is fixed and has no loops (`GRAPH-CYCLE-001`), so a plan change needs a cancel and restart. A `pr_wait` node also stops at 12 hours, though a run as a whole can wait longer.

The page always says what comes next, for example "S6 starts when you merge S3". It also says what happens if you do nothing.

Pause stops new starts and new merges. A needs-me card stops only the cards that depend on it, so independent cards still start overnight. Pause is how you hold spending. There is no per-wave pause (agent default).

- When every dependency of a stage is merged and a slot is free, Sindri shall start the stage once.
- While a mission is paused or cancelled, Sindri shall start no stage and send no merge.
- When a new plan revision changes a running stage, Sindri shall hold that stage and keep merged stages unchanged.
- When the changed files of a stage fall inside another unmerged stage's scope, Sindri shall hold the stage.

## Who merges is set per card

Owner decision D1: each wave and card says who merges. Each card is either **needs me** or **on its own**. Everything below that is an agent default.

The card stores the value, because a plan change can move a card to another wave. Setting a wave writes all its cards. A card can then differ, and the wave says **mixed: 1 of 3 on its own**. Merged cards and finished waves are read-only text. The choice reads by check mark and words, not colour.

Every card starts as needs me. You or an agent session can change it, by screen, CLI or MCP tool. Sindri records who set it, and the card shows it. A packet can suggest a value, and the approve screen shows it as a suggestion. A card whose stage changes in a new revision goes back to needs me.

![Review page with verdicts, waves and a switch per card](2026-12-22-sindri-missions/mockups/2-review.png)

*The review page: verdicts, waves and who merges. Synthetic states.*

**An agent may not switch its own card** to on its own (D8). Sindri compares the caller with every session that worked on the card, and the sessions those started. Subagents share the parent's launch secret. A caller it cannot identify is refused. A wave switch that holds the caller's card changes nothing. Switching to needs me is always allowed.

| Refusal | When |
|---|---|
| `SND-MISSION-013` "Approving, resuming and cancelling are yours. Do it in the app." | any agent session, the Mate included, tries one |
| `SND-MISSION-010` "You worked on S3, so you can't set it to on its own. Ask the owner or another agent." | the caller worked on the card |
| `SND-MISSION-011` "Sindri can't tell which session is calling, so it won't set a card to on its own. Use the app, or a session Sindri launched." | no person, Mate or verified launch secret |
| `SND-MISSION-012` "Merging on its own is off: Sindri can't yet check the review, the proof and CI by itself." | until the 5222 author record exists |

These checks guard against honest mistakes. An unsandboxed agent on your account that goes and reads your token gets past them. Stage runs are always sandboxed. A commit from a session Sindri did not record holds the card. An agent can still merge with `gh` directly; this guards the switch, not GitHub.

**A Sindri merge needs all of these, read fresh:**

| Gate | Holds when | Read from |
|---|---|---|
| Switch | card is on its own; mission building; no red-main stop | ledger |
| CI ran and is green | at least one check ran on the head; all passed; required ones present | `review readiness` checks, plus the ran-at-all rule |
| Review clean | a receipt for this head, base and diff from a verified non-author; a stored review result with verdict PASS and no open CRITICAL or HIGH; no open thread | receipts (5222) and the review result (PR 9) |
| Proof | each acceptance item of the stage has evidence bound to this head; PR 10 registers the reader | stage evidence |
| Scope | no hold, no file outside the scope, and no change to CI, review policy, hooks or test settings | scope check |
| Base | up to date; the base branch has checks, all finished and green | forge read |

The scope gate is stricter than Question 4: with nobody reading the diff, any file outside the scope sends the card to you.

![Gates, then intent, then GitHub merge pinned to the head, then settle or stop](2026-12-22-sindri-missions/merge.svg)

**A missing gate is never a merge.** A failure that will not fix itself becomes a Needs You row with the reason. A check that is still running stays quiet, and becomes a row after 2 hours.

**Order of a merge.** Sindri writes an intent row only while the switch still says on its own. Then it calls GitHub with the expected head. A flip or a cancel before the intent stops the merge. After the intent it is too late, and the screen says so. After a crash, Sindri reads the PR before it does anything else.

**One merge at a time per repo.** Only the next card gets the base merged in. Four ready cards cost 3 extra CI runs and 3 re-reviews. Updating all four at once could cost 6.

**Main turns red after a Sindri merge.** Sindri stops starting and merging in that repo and tells you. Running agents keep going. Nothing is reverted. One fix stage that you approve may still start; its card needs you. Resume is refused while main is red. It unlocks when the base has checks and all are finished and green, and you press it.

![Mission board stopped because main is red](2026-12-22-sindri-missions/mockups/4-main-red.png)

*Synthetic states.*

**Permission.** Sindri's own forge credential does the merge and needs write on contents and pull requests. No agent gets it. Branch protection still applies; a refusal becomes a Needs You row. The method is `workflow.pr.mergeMethod`, default squash. After the merge `board_settle` removes worktrees and moves the card.

**This cannot work today.** Every review receipt is written with `authorsVerified: false`, so `review readiness` always holds with `REVIEW-AUTHORS-UNVERIFIED`. Issue 5222 owns receipts and authorship, and Missions builds neither. The 5222 rule applies: the reviewer session is not in the branch author record, and a missing record holds. PR 9 records the sessions Missions launches. PR 10 waits for 5222 Ph3, which builds that record.

- If the caller worked on a card or cannot be identified, then Sindri shall refuse to set that card to on its own.
- When a card is on its own and every gate holds at its head, Sindri shall merge it once, pinned to that head.
- If any gate is missing, then Sindri shall not merge the card and shall show the reason to the owner.
- When a person or an agent session changes who merges a card, Sindri shall record who set it and show it on the card.
- When the base branch fails a required check after a Sindri merge, Sindri shall stop merging in that repo and start nothing except one fix stage that you approved.

```text
src/Sindri/Aw.Sindri.Core/Forge/IPullRequests.cs:55   Merge(PullMerge(Link, Method, ExpectedHead))
src/Forge/Aw.Forge.Infrastructure/GitHub/GitHubForge.Write.cs:108   409 HeadMoved, 405/422 Blocked
src/Sindri/Aw.Sindri.Core/Reviews/Readiness/ReviewReadiness.Checks.cs   check, receipt, proof holds
src/Sindri/Aw.Sindri.Core/Reviews/Readiness/ReviewReceipts.cs:21   AuthorsVerified: false
src/Sindri/Aw.Sindri.Core/Graph/Blocks/PrWaitBlock.cs:33,95   MaxTimeoutSeconds = 43200
```

## One agent and one board per mission

Owner decisions D3 and D4 set this shape. Everything else here is an agent default.

A mission starts in its own chat, or from an imported packet. The chat is a real agent session in tmux, shown in our terminal pane. It plans with you first, one decision at a time. Sindri draws the question card under the terminal, because a tmux pane cannot draw buttons. Your decisions are D1, D2; the agent defaults are listed apart.

![Planning chat with a question card and the decision list](2026-12-22-sindri-missions/mockups/1-chat-plan.png)

*Planning. No cards exist yet. Synthetic states.*

| Tool the agent calls | What Sindri does |
|---|---|
| `mission_ask` | shows one question card; the answer is typed into the session |
| `mission_default` | stores an agent default; only the question card or your own call stores your decision |
| `mission_propose_plan` | checks the stage list, stores a revision |
| `mission_post_review` | stores one lens verdict and the review file for that revision |

The agent is an ordinary sandboxed launch with its own secret, never the Mate. Only the question card or your own call records your decision; what the agent writes is its default. Approval creates the board. While building, the chat sits beside it with quiet update rows. A question names the card it blocks; only that card waits.

![The mission board with the chat beside it](2026-12-22-sindri-missions/mockups/3-board.png)

*Building. Empty columns collapse.*

- When the owner approves a plan, Sindri shall create one board for the mission with one card per stage.
- If an agent session approves a plan, resumes or cancels a mission, then Sindri shall refuse it.
- While a question is open, Sindri shall show it with the card it blocks until it is answered once.
- When a mission ends, Sindri shall archive its board and delete nothing.

## Six new tables in the ledger

| Table | Holds | Why no existing table can |
|---|---|---|
| `missions` | goal, repo, cap, state, current revision | nothing today spans PRs |
| `mission_revisions` | append-only `tasks.json` and hash | the running and the new plan must both exist |
| `mission_cards` | revision, stage, attempt, state, merge, merge_set_by; UNIQUE (mission, stage, attempt) | `card_stage_session` has a row only once a launch exists; a card exists before |
| `mission_card_sessions` | every launch for a card and the launches they started | `card_stage_session` keeps one row per stage and replaces it |
| `mission_entries` | questions, decisions, defaults, review verdicts and results | `events` is an append-only log; an open question needs one current row |
| `mission_merges` | card, head, intent, outcome; one open row per repo | the guard against a double merge must be a constraint |

Board cards live in `views.db`, which is rebuilt, so none of this can live there. Each migration takes the next free number at merge. New events are named `mission.*`.

## API and CLI

| Route | CLI | Who |
|---|---|---|
| `GET /sindri/missions[/{id}]` | `mission list\|show` | anyone; MCP read only |
| `POST /sindri/missions/{id}/entries` | MCP `mission_ask\|default\|propose_plan\|post_review` | the mission agent |
| `POST /sindri/missions` | `mission import <dir>` | you or a session |
| `POST .../approve` | `mission approve` | you only |
| `PUT .../merge` | `mission merge <id> --wave 2 --on-its-own\|--needs-me`; MCP `mission_set_merge` | you or a session |
| `POST .../resume` | `mission resume` | you only |
| `POST .../cancel` | `mission cancel` | you only |
| `POST .../pause\|retry` | same verbs | you or a session |

Writes carry the version the caller saw. A stale write is refused. Every write records who made it: you, a session or the Mate. Verbs take `--json`; writes take `--version`; import takes `--repo` and `--cap`. Exit 0 done, 1 refused or not running, 2 bad input.

## Moving between chat, review page and board

Mission boards are listed under Missions in the board list. During planning the entry opens the chat. A button opens the review page. Approve creates the board, and Chat opens beside it. The phone shows the same chat.

![Mission chat on a phone](2026-12-22-sindri-missions/mockups/7-phone-chat.png)

*Phone, 390 wide.*

![Closing checks on the mission board](2026-12-22-sindri-missions/mockups/5-closing-checks.png)

*The two sweeps.*

![Cancel sheet](2026-12-22-sindri-missions/mockups/6-cancel.png)

*Cancel says what stays.*

## What can go wrong

| Case | What happens |
|---|---|
| Sindri restarts mid-stage | state is re-read; the start key blocks a second run |
| Stage run fails | card shows failed; you retry it as attempt 2 |
| New push after a gate passed | GitHub refuses the pinned head; gates start again |
| Someone merges by hand | recorded as merged; the scheduler carries on |
| Cancel with agents running | they keep running; the sheet lists them |
| Two PRs green alone, red together | one merge at a time plus base-up-to-date catches it for Sindri merges; hand merges are caught by the red-main stop |

## Model checked: flip, cancel and double merge

`specs/MissionMerge` models the switch, a new push, cancel, a red main, the intent row and the GitHub call. TLC passes with 7,608 distinct states. Removing the pinned head breaks `MergedOnlyGatedHead`. Removing the check at intent time breaks `NoIntentAgainstSwitch`.

Not modelled yet: scheduler order, the cap, base-up-to-date and the crash between call and reply as a separate step. PR 3 adds them.

## PR plan

Eleven PRs. PR 1 and 2 build in parallel, then PR 3, then PR 5 and one real packet by CLI, then PR 4 and 8 in parallel, then PR 6 and 7 after PR 8 and the desktop shell change (#5633), then PR 11. Only PR 9 and 10 wait for issue 5222. Each PR's red tests are its rows in the test plan.

### PR 1: system-design writes the stage list

The PR card front matter gains `deps` (card numbers), `writes` (repo globs, as `writeScope`), `size` and `merge_suggest`. The task mapping: `id` is `S<card number>`, `workstream` is the milestone, `title` is the title, `acceptance` is one entry per line under Tests with id `S3.A1` and evidence `test`, `readSeeds` is empty and `budget` is `{}`. `merge_suggest` goes to `plan/mission.json`, because the task schema refuses extra keys. A packet where some cards lack `deps`, `writes` or `size` writes no stage file and names those cards. `write_packet.py` generates `plan/tasks.json` in the `TaskPlan` shape. It also generates `plan/decisions.json` from the D-numbers in `status.md`. A packet without `deps` writes no stage file, so old packets stay valid. Size S. Needs: nothing. PR 2 defines `plan/tasks.json`, `plan/mission.json` and `plan/decisions.json`; this PR only writes packets that match those schemas. Suggested merge when this plan runs as a mission: needs me (agent default). Rollback: Revert the skill change; old cards already ignore unknown keys.

| path:line | change |
|---|---|
| skills/system-design/templates/pr-cards.md | document the four keys |
| skills/system-design/scripts/write_packet.py | generate `plan/tasks.json`; add `tasks` to packet.json |
| skills/autoplan/SKILL.md | lenses read `tasks.json`; a cycle or overlap is a finding |
| skills/specToProvenPR/SKILL.md | take `stages.md` phases and deps from `tasks.json` when present |
| skills/system-design/SKILL.md | document the stage keys and the two generated files |

### PR 2: Mission core: import, waves, ledger

New `Core/Missions`. Import reads `plan/tasks.json` and runs only `PKT-GRAPH-001/002` and `PKT-SCOPE-001/002` as a library. The repo's shared append-only files are left out of the overlap check (Q3). Import also stores the goal, the packet's decisions and each stage's PR card text, so the screens can show them. A revision comes from an imported packet or from the mission chat; both pass the same rules. Waves are computed, never stored. Each card stores who set its merge switch (`merge_set_by`: you, a session id or the Mate; empty while it is the default). An append-only list records every launch that worked on a card (all attempts, builder and fixer) and each launch those sessions started. Size M. Needs: nothing (migration number after 5675). Tables: `missions`, `mission_revisions` (append-only, so a running revision and a new one both exist), `mission_cards` with UNIQUE (mission, stage, attempt), `mission_card_sessions` and `mission_entries`. Migrations take the next free number at merge; a shipped migration is never removed. This PR owns the shape of the three plan files, below. A missing or wrong file is refused with the codes listed there. The profile key `missions.sharedFiles` (per repo, repo globs, empty by default) lists append-only files; an overlap refusal names both stages, the file and the key. Profile keys and defaults: `missions.enabled` true, `missions.agent` true, `missions.autoMerge` false. PR 2 adds the five tables above except `mission_merges`, which PR 10 adds. It records the baselines from the 5561 PRs (owner actions per PR, hours from last dependency merged to next start) under `$AW_DIR/roi/sindri-missions/`. `mission_revisions` has a nullable `fix_stage` column that holds one stage id. PR 2 does not need PR 1: a packet whose three files are written by hand imports. Suggested merge when this plan runs as a mission: needs me (agent default). Rollback: Drop the routes; the new ledger tables stay unused.

| path:line | change |
|---|---|
| src/Sindri/Aw.Sindri.Core/Missions/ (new) | Mission, Revision, Card, WaveRules (pure) |
| src/Sindri/Aw.Sindri.Infrastructure/Ledger/Migrations/00NN_missions.sql (new) | next free at final merge, 0032 or later |
| src/Packets/Aw.Packets.Core | expose the graph and scope rules for one TaskPlan |
| schemas/packets/mission.schema.json, mission-decisions.schema.json (new) | the two new plan files |
| tests/fixtures/missions/example/ (new) | the filled example |
| deps.yaml | new project edge Sindri -> Packets |
| src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs | mission.* events |
| src/Sindri/Aw.Sindri.Core (new JSON context) | SindriJsonContext is full at 300 types |
| docs/csharp/packets.md, AGENTS.md | the import rules and `sindri mission` commands this PR adds |

#### The three plan files (PR 2 owns this contract)

A packet is a folder. An import reads these three files and the stage cards they name. All three are required. A person can write them by hand; PR 1 only has to produce them.

| file | schema | holds |
|---|---|---|
| plan/tasks.json | schemas/packets/tasks.schema.json (on main) | one task per stage; `id` is `S<n>` |
| plan/mission.json | schemas/packets/mission.schema.json (new) | `goal`; `cards`, one path per stage id; `mergeSuggest`, optional, each `"me"` or `"auto"` |
| plan/decisions.json | schemas/packets/mission-decisions.schema.json (new; not the unrelated decisions.schema.json) | `decisions`, each with `id` and `text`; may be empty |

Stage `S2` gets the text of the file at `cards.S2`, stored as written. The path is relative to the packet folder and stays inside it. A card is at most 64 KiB (agent default).

A filled example is committed in `tests/fixtures/missions/example/`: `plan/tasks.json`, `plan/mission.json` (stage S1 suggests `me`, S2 suggests `auto`), `plan/decisions.json` and two cards. PR 2's test imports those files, so the example and the code cannot drift apart.

A refused import stores nothing.

| code | when | text |
|---|---|---|
| SND-MISSION-015 | a file is missing | "The packet is missing plan/mission.json. An import needs plan/tasks.json, plan/mission.json and plan/decisions.json." |
| SND-MISSION-015 | a file does not match its schema | "plan/mission.json is wrong at goal: it is required." |
| SND-MISSION-015 | a stage has no card, or the path is absent or leaves the packet | "Stage S2 has no card. Set cards.S2 in plan/mission.json to a Markdown file inside the packet." |
| SND-MISSION-015 | a graph or scope rule fails | "PKT-SCOPE-002: stages S1 and S2 can run at the same time and both write src/a.cs. Add a dependency, split the scopes, or list the file in missions.sharedFiles." |

### PR 3: The scheduler and its TLA+ model

On each mission, card and PR ledger event the service calls `Scheduler.Next(state)` and starts the returned stages with the key (mission, stage, attempt). Set merge has a route, `sindri mission merge <id> --wave 2 --on-its-own` (or `--stage S5 --needs-me`) and the MCP tool `mission_set_merge`. A person or an agent session may call it (D2), but not on a card that session worked on (D8): SND-MISSION-010 "You worked on S3, so you can't set it to on its own. Ask the owner or another agent." A caller with no verified launch secret that is not a person or the Mate gets SND-MISSION-011 "Sindri can't tell which session is calling, so it won't set a card to on its own. Use the app, or a session Sindri launched." A wave call that holds such a card changes nothing. Until 5222 exists, setting on its own returns SND-MISSION-012 "Merging on its own is off: Sindri can't yet check the review, the proof and CI by itself." The `mission.merge.set` event and the card record who did. `specs/tla/MissionMerge` moves into the repo. Size L. Needs: PR 2. The CLI and the MCP forwarder send the launch secret (in a header, never in argv), and set merge and mission entries check it with `ILaunchFiles.Verify`. Approving a plan or a new revision, resuming after a red main and cancelling are the owner's: the app or a call with the owner token. Any agent session, the Mate included, gets `SND-MISSION-013`. Agents may draft, ask and pause. A box-wide cap of 2 running stages covers all missions. Sindri polls each open PR and the base checks every 60 s; a failed or two-polls-old read holds merges. Every verb takes `--json`, writes take `--version`, import takes `--repo` and `--cap`, and `mission_get` is the MCP read tool. Exit 0 done, 1 refused or not running, 2 bad input. Every refusal has a code and a next step: 010 own card, 011 unknown caller, 012 review not verified, 013 owner only, 014 stale version ("reload and retry"), 015 import refused (names the rule and file), 016 wrong state ("the mission is paused; resume it first"), 017 main still red. `import --cap` lowers one mission's cap; the box cap of 2 still wins and import prints both. While main is red, the scheduler starts nothing except the one fix stage of an approved revision. Its card is `needs me` and cannot be switched. The fix stage is named by the revision, not by `tasks.json`: `mission_revisions.fix_stage` holds one stage id, set by `mission_propose_plan` (`fixStage`), and it counts only once you approve that revision. The Mate is proven by its own credential check (`MateLaunchAuthMiddleware`), never by a header that says so. Suggested merge when this plan runs as a mission: needs me (agent default). Rollback: Turn the service off with `missions.enabled: false`; stored missions stay readable.

| path:line | change |
|---|---|
| src/Sindri/Aw.Sindri.Core/Missions/Scheduler.cs (new) | ready set, cap, pause, breaker |
| src/Sindri/Aw.Sindri.Features/Missions/ (new) | import, approve, set merge, pause, cancel, retry |
| src/Sindri/Aw.Sindri.Host/Endpoints + Commands | `/sindri/missions`, `sindri mission ...` |
| specs/tla/MissionMerge/ (new) | from this packet |
| AGENTS.md, docs/csharp/sindri.md | the `sindri mission` verbs, `--version` and the SND-MISSION codes |

### PR 4: Mission agent session and its tools

Start planning launches one agent session for the mission, the way the Mate starts. MCP tools: `mission_ask`, `mission_default`, `mission_propose_plan`, `mission_post_review`. Sindri stores questions, decisions and defaults, so a restarted agent is briefed from them. An answer is typed into the session and recorded. The proposed plan passes the same graph and scope rules as a packet. The session ends when the mission is done or cancelled. Size L. Needs: PR 3. Built after PR 5 and one real packet run by CLI. It is an ordinary session launch with its own secret, never `human:mate`, in the sandbox: it cannot read the owner token and cannot push. It has a read-only copy of the repo, its run area and the mission tools. An answer counts as yours only when it comes from the question card or a call proven to be yours. Whatever the agent writes down itself, even your typed words, is an agent default. The card stays until you answer it or press Clear. Each review verdict stores the review file and its hash, and only this mission's launch may post it. An open question makes a Needs You row. When a session switches a card to on its own, a Needs You row names the card and the agent that switched it, and has Undo, which sets it back to needs me. After the merge intent, Undo says it is too late. `mission_post_review` takes a one-line reason, shown beside the verdict. `mission_propose_plan` takes an optional `fixStage`, which must name a new stage of that revision. A `fixStage` that needs an unmerged stage is refused, because it could not merge while main is red. Suggested merge when this plan runs as a mission: needs me (agent default). Rollback: Turn off `missions.agent: false`; missions come only from imported packets.

| path:line | change |
|---|---|
| src/Sindri/Aw.Sindri.Infrastructure/Launch/MateStarter.cs:20 | the pattern to reuse for the mission agent |
| src/Sindri/Aw.Sindri.Host/Mcp (new tools) | the four mission tools, text fenced as untrusted |
| src/Sindri/Aw.Sindri.Core/Missions | entries: question, decision, default, review |
| templates/missions/agent-brief.md (new) | how to plan: one decision at a time, defaults apart |
| docs/sindri/missions.md (new) | how planning and the four tools work |

### PR 5: Stage workflow, mission board and cards

Approval creates the mission's own board and one card per stage. Stock template `mission-stage-v1`, always sandboxed so a stage agent cannot read the owner token (D8). Its agent has `allowPush` on the run's own branch only. After the run, Sindri compares the PR's changed files with the stage's write scope (Q4). Size M. Needs: PR 3. It does not need PR 1: a packet written by hand imports. The template has two agent launches: build, then review in a new launch after the last push; a fix needs a new review. Sindri writes the stage's card text as a one-phase plan into the run area, and the build step runs `specToProvenPR` on that file. No skill changes, and a run cannot pick another stage. What the unchanged skill does with that file, from reading its "Under Sindri" part on main (nothing was run):

- It ships the first stage in its `stages.md` that has no PR, then stops. A one-phase plan gives one stage.
- `stages.md` sits under the repo's shared plans folder. The plan's front-matter `id` is `msn-<mission>-s<n>-a<attempt>`, so a run does not pick up another run's stages. Unverified: that the folder name follows the id.
- It lists the closing sweeps only when the plan has them. This plan has none; PR 11 owns the mission's closing checks.
- The template passes only the plan path, not `--approved`. The plan says `status: approved`, or the run stops to wait for approval.
- It runs `/review` and `/prChampion` itself and marks the PR ready. The template's review launch is a second review. The merge stays denied. Every launch for a card, and each launch those sessions start, goes to `mission_card_sessions`, which no revision resets. The template denies `gh pr merge` and merge API calls. A proven `needs me` PR, a held stage and a failed stage each make a Needs You row; the first one reads "S3 is ready: merge it to start S6". Approving a later revision adds a card to the existing board for each new stage and leaves the other cards as they are. Suggested merge when this plan runs as a mission: needs me (agent default). Rollback: Retire the template; cards remain ordinary cards.

| path:line | change |
|---|---|
| templates/workflows/stock/mission-stage-v1.yaml (new) | run_skill specToProvenPR, one stage |
| src/Sindri/Aw.Sindri.Core/Missions/StagePlan.cs (new) | the one-phase plan from a card |
| src/Sindri/Aw.Sindri.Core/Missions/ScopeDrift.cs (new) | changed files vs writeScope |
| src/Sindri/Aw.Sindri.Features/Boards/CreateBoardRequest.cs:10 | approve creates a mission-owned board |
| src/Sindri/Aw.Sindri.Core/Boards | card source = mission stage (issue 5247 identity) |

### PR 6: Review page

One page per mission with Plan, Approve, Build and Checks on top. It shows the goal, the decisions, the five plan-review verdicts and where they disagree, then the waves. A stage row opens to what it does, the files it may write, its needs, proof and review. Setting a wave writes its unmerged cards; a wave with both values says `mixed: N of M on its own`. A switched card says who set it. Until 5222 exists, "On its own" is disabled with the reason beside it. Approve stays enabled with a needs-work verdict; the owner decides (agent default). Size L. Needs: PR 4, and 5633 merged. "Ask the agent" opens the chat with that disagreement typed in. "Open decision log" opens the decision list. While reviews run it says "3 of 5 reviews in" and Approve waits; a lens that failed reads "not run" and does not block. Before 5222 the line reads "All 8 need you. Merging on its own is off: Sindri can't yet check the review, the proof and CI by itself." At 390 wide the page stacks: verdicts, then stages, with switches and Approve. It has a loading line ("Loading the plan...") and a load error with Retry. The header shows revision, stage and wave counts; under the verdicts, "Who merges: 3 on their own, 5 need you". This PR shows the Review page button on the board. The disabled switch is drawn in `mockups/v3/9-review-switch-off.png`. A new revision needs its own five reviews before Approve. A revision that only adds a fix stage does not wait for them; the page says "fix stage, not reviewed". Suggested merge when this plan runs as a mission: needs me (agent default). Rollback: Hide the nav entry; CLI keeps working.

| path:line | change |
|---|---|
| src/Sindri/Aw.Sindri.Ui/Views/Missions/ (new) | review page, wave list, merge toggle |
| src/Sindri/Aw.Sindri.Ui/ViewModels/Missions/ (new) | reads /sindri/missions, live from events |
| src/Sindri/Aw.Sindri.Ui/Views/Shell | route from the mission board and chat |

### PR 7: Mission chat pane

The embedded terminal pane shows the mission session. Under it, a question card drawn by Sindri has answer buttons and Reply. Update rows say what moved. While planning, a side list shows your decisions, the agent defaults and what is still open. While building, the pane opens beside the mission board and can be hidden. Phone layout reuses the same views. Size L. Needs: PR 4, and 5633 merged. "+ New mission" asks for a repo and a goal, then "Start planning"; "Import a packet instead" picks a folder. A failed launch says why and offers "Try again"; a refused import quotes the refusal. Each answer button says what happens to the blocked stage, at both widths. The terminal keeps Tab and Esc, so Ctrl+Shift+Tab leaves it; order is terminal, question card, rows, Hide. On a phone the card and Reply stay above the keyboard. It has a loading line ("Connecting to the mission agent...") and a load error with Retry. The phone terminal is read-only; you answer by button or Reply. The pane header has "Open in Rex" and Hide. The planning header shows the step and where the mission came from. On red main the card asks "Add a stage that fixes main?" with "Draft the fix stage" and "I will fix it"; the draft is a new revision you approve. This PR shows the Chat and Restart agent buttons. The form is drawn in `mockups/v3/8-new-mission.png`. The planning header has "Cancel mission...", which opens PR 8's dialog; until PR 8 merges it is not shown. "Draft the fix stage" starts the mission agent when none is running, also for an imported mission, briefs it from the stored state and sends the ask. With `missions.agent` false the button is not shown. Suggested merge when this plan runs as a mission: needs me (agent default). Rollback: Hide the pane.

| path:line | change |
|---|---|
| src/Sindri/Aw.Sindri.Ui/Views/Terminal/EmbeddedTerminalPane.axaml | used as is for the session |
| src/Sindri/Aw.Sindri.Ui/Views/Missions/ (new) | question card, update rows, decision list |
| src/Sindri/Aw.Sindri.Ui/ViewModels/Missions/ (new) | reads mission entries live |

### PR 8: Mission board screen

The left board list gets a Missions group. A mission board has the usual six columns, empty ones collapsed. Cards show stage, wave, `needs me` or `on its own`, and who set it. The strip shows the step, Next, Review page, Chat, Pause and Cancel, and the red-main banner. When the mission is done or cancelled the board is archived, never deleted. Size M. Needs: PR 5. The cancel dialog shows real counts; with a merge in flight it says "S5 is being merged; cancel cannot stop it". Focus starts on "Keep mission" and Esc keeps. "Archived (n)" lists done and cancelled missions; each opens its board, review page and chat read-only. A card shows why it is held or failed. The strip has one line and one action per state: paused (Resume), replanning (Review changes), agent stopped (Restart agent), load failed (Retry). The phone shows the board and Pause and cancels too; importing a packet and marking closing checks are desktop only and say so. The lines: "Paused: nothing starts or merges." / "The plan changed. Review it to go on." / "The mission agent stopped." / "Could not load this mission." / "Loading mission...". Until PR 4, 6 and 7 merge, Chat, Review page and Restart agent are not shown. On red main the strip shows "stopped: main is red", a banner naming the merge and the check, "Open the failed check", and "Resume (main is red)" disabled. The list entry shows planning, to approve or merged of total; the strip shows merged and needs-you counts. The phone has Board, Chat and Review page tabs. Suggested merge when this plan runs as a mission: needs me (agent default). Rollback: Revert; no data changes.

| path:line | change |
|---|---|
| src/Sindri/Aw.Sindri.Ui/Views/Board/BoardView.axaml | mission strip, card chips |
| src/Sindri/Aw.Sindri.Core/Boards/BoardCardView.cs | mission id, wave, merge |

### PR 9: Stage runs record their authors for review receipts

Receipts and authorship belong to issue 5222 (spec `2026-12-16-pr-readiness-design.md` §3.3). Missions builds neither. This PR only records the sessions a stage launched as `author` or `fixer`, in 5222's format. Size S. Needs: 5222 Ph3 (`session-id.sh` and the author record), not on main. It also stores the review result for the review launch: PR, head, diff digest, verdict, open CRITICAL and HIGH counts, and the review file hash. Missions owns this record; receipts stay 5222's. A head with a commit no recorded session made is held. A stage run is reviewed twice, and only the template's review counts: it runs in its own session, not as the author. The review inside `specToProvenPR` is the builder checking its own work. Do not drop the template's review to save time. Suggested merge when this plan runs as a mission: needs me (agent default). Rollback: stop writing the lines.

| path:line | change |
|---|---|
| src/Sindri/Aw.Sindri.Core/Missions/ | write one author line per stage launch |
| templates/workflows/stock/mission-stage-v1.yaml | review step runs /review, which writes 5222's receipt |

### PR 10: Merge on its own

A gate read fresh at merge time, a recorded intent, `IPullRequests.Merge` pinned to the head, one merge at a time per repo, and a breaker on the base branch. While the base is red, Resume is refused; it unlocks when the base has checks and all are green. Size L. Needs: PR 5, PR 9. "Review clean" needs the receipt and a review result for this head with verdict PASS and no open CRITICAL or HIGH. No result means a hold. This PR also registers the proof reader (`AddProjectProofReader`): a stage is proven when each acceptance item has evidence bound to the head. CI must have run and all of it passed. The base must have checks, all finished and green; with no required check, any failed base check stops the repo. A change to CI workflows, review or readiness policy, hooks or test settings always goes to you. A merge between the base read and the GitHub call can still land untested; the red-main stop is what catches it. This PR adds `mission_merges` and its migration. It adds the two adapters the proof reader needs, `IProjectBriefSource` (stage acceptance) and `IProjectProofSource` (evidence), and the writer: each stage run records evidence per acceptance item with the head it ran at. It flips `missions.autoMerge` to true. After a red main, Resume unlocks only when the base has checks and all are finished and green. The builder only attaches evidence; the review launch marks each entry passed. For a PR no mission owns, both sources answer unavailable, so readiness holds as today. A missing piece (review verdict for this head, a reviewer outside the card's author list, proof, green CI on an up-to-date base) holds the card with that reason on it. Suggested merge when this plan runs as a mission: needs me (agent default). Rollback: Set `missions.autoMerge: false` in the profile: every card behaves as needs me.

PR 10 also waits for 5222 Ph3: `review readiness` on main must read the author record and stop holding with `REVIEW-AUTHORS-UNVERIFIED`.

A card that a session switched on merges under the same gates as one you switched on (D2). The merge intent row records who set the switch. If that setter has since worked on the card, it counts as needs me (D8). This PR turns the "On its own" switch on.

| path:line | change |
|---|---|
| src/Sindri/Aw.Sindri.Core/Missions/MergeGate.cs (new) | pure: facts in, holds out |
| src/Sindri/Aw.Sindri.Features/Missions/MergeStage (new) | intent, merge, reconcile |
| src/Sindri/Aw.Sindri.Core/Forge/IPullRequests.cs:55 | used as is: ExpectedHead |
| src/Sindri/Aw.Sindri.Core/NeedsYou | rows: merge held, main is red |
| src/Sindri/Aw.Sindri.Infrastructure (new) | brief source, proof source, evidence writer |

### PR 11: Closing checks

When every card is merged the mission enters closing checks. The owner starts each sweep, then presses "Mark passed" or "Accept the miss" with a written note. A sweep shows not run, running, failed to start, passed or missed. The mission is done when both pass. Size S. Needs: PR 4, PR 8. It does not wait for the merge PR. The performance sweep opens every mission screen in the real app and times it (shows within 1 s, answers a click within 100 ms). The bug sweep walks import, approve, switch, cancel and red main on a scratch repo. Each is an agent run that writes its result. "Run again" repeats one; Bug sweep "Start" is disabled until the performance sweep passed or its miss was accepted. Suggested merge when this plan runs as a mission: on its own (agent default). Rollback: Revert; missions end at all merged.

| path:line | change |
|---|---|
| src/Sindri/Aw.Sindri.Core/Missions | closing_checks state |
| src/Sindri/Aw.Sindri.Ui/Views/Board | checks panel on the mission board |
| docs/sindri/missions.md (new) | user page |

## Decisions

| Id | Decision (owner, 2026-12-22) |
|---|---|
| D1 | A mission lets the owner say which waves, and which cards in a wave, merge on their own or need the owner. |
| D2 | An agent session may also switch a card to "on its own". |
| D3 | A mission gets its own board. |
| D4 | Each mission has a chat with its own agent. |
| D5 | A review page shows the plan before approval. |
| D6 | A merge that Sindri makes waits for CI. |
| D7 | The mockups in this folder are approved. |
| D8 | An agent may not switch the card it works on to "on its own". The owner may correct this one. |

Two screens came after D7 and the owner has not seen them yet: `8-new-mission.png` and `9-review-switch-off.png`.

These checks guard against honest mistakes. An unsandboxed agent on the owner's account that reads the owner token gets past them. Stage runs are always sandboxed.

## Open questions

Each pick is an agent default.

- **Q1.** May a stage start before the stage it needs merges? Default: after the merge; the plan can mark one edge to stack.
- **Q3.** Two stages share an append-only file. Default: the repo lists such files and the overlap check skips them.
- **Q4.** A PR changes a file outside its stage's scope. Default: hold it if another unmerged stage owns the file, else note it.

## Phases

### Ph1 system-design writes the stage list

### Ph2 Mission core: import, waves, ledger

### Ph3 The scheduler and its TLA+ model

### Ph4 Mission agent session and its tools

### Ph5 Stage workflow, mission board and cards

### Ph6 Review page

### Ph7 Mission chat pane

### Ph8 Mission board screen

### Ph9 Stage runs record their authors for review receipts

### Ph10 Merge on its own

### Ph11 Closing checks

### Ph12 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph13 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When every dependency of a stage is merged and a slot is free, Sindri shall start the stage once.
- **REQ-2** While a mission is paused or cancelled, Sindri shall start no stage and send no merge.
- **REQ-3** When a new plan revision changes a running stage, Sindri shall hold that stage and keep merged stages unchanged.
- **REQ-4** When the changed files of a stage fall inside another unmerged stage's scope, Sindri shall hold the stage.
- **REQ-5** If the caller worked on a card or cannot be identified, then Sindri shall refuse to set that card to on its own.
- **REQ-6** When a card is on its own and every gate holds at its head, Sindri shall merge it once, pinned to that head.
- **REQ-7** If any gate is missing, then Sindri shall not merge the card and shall show the reason to the owner.
- **REQ-8** When a person or an agent session changes who merges a card, Sindri shall record who set it and show it on the card.
- **REQ-9** When the base branch fails a required check after a Sindri merge, Sindri shall stop merging in that repo and start nothing except one fix stage that you approved.
- **REQ-10** When the owner approves a plan, Sindri shall create one board for the mission with one card per stage.
- **REQ-11** If an agent session approves a plan, resumes or cancels a mission, then Sindri shall refuse it.
- **REQ-12** While a question is open, Sindri shall show it with the card it blocks until it is answered once.
- **REQ-13** When a mission ends, Sindri shall archive its board and delete nothing.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | write_packet_emits_tasks: two cards, one dep, the JSON matches schemas/packets/tasks.schema.json | Ph1 |
| TP-2 | write_packet_emits_decisions: D1 and D2 in status.md appear with their words | Ph1 |
| TP-3 | write_packet_old_packet: no deps, no tasks.json, exit 0 | Ph1 |
| TP-4 | write_packet_cycle: a cycle exits 1 and names the path | Ph1 |
| TP-5 | aw_packets_accepts_the_generated_tasks_json | Ph1 |
| TP-6 | merge_suggest_is_in_mission_json_not_tasks_json | Ph1 |
| TP-7 | mixed_cards_names_the_incomplete_ones | Ph1 |
| TP-8 | wave_numbers: 5561 graph gives S1=1, S2..S5=2, S6..S8=3 | Ph2 |
| TP-9 | import_refuses_cycle | Ph2 |
| TP-10 | import_allows_listed_shared_file, rejects_other_overlap | Ph2 |
| TP-11 | import_never_sets_merge: a packet with merge_suggest=auto leaves the card at needs me | Ph2 |
| TP-12 | migration_applies_on_existing_ledger | Ph2 |
| TP-13 | card_keeps_merge_set_by | Ph2 |
| TP-14 | card_session_list_keeps_earlier_attempts | Ph2 |
| TP-15 | new_revision_reset_clears_merge_set_by | Ph2 |
| TP-16 | missing_plan_files_are_named | Ph2 |
| TP-17 | wrong_field_is_refused_with_its_file_and_path | Ph2 |
| TP-18 | stage_without_a_card_is_refused | Ph2 |
| TP-19 | card_path_outside_the_packet_is_refused | Ph2 |
| TP-20 | example_packet_imports | Ph2 |
| TP-21 | wrong_decisions_file_names_the_mission_decisions_schema | Ph2 |
| TP-22 | overlap_refusal_names_both_stages_file_and_key | Ph2 |
| TP-23 | two_revisions_are_kept | Ph2 |
| TP-24 | baseline_file_has_both_numbers_for_5561 | Ph2 |
| TP-25 | duplicate_stage_attempt_row_is_rejected | Ph2 |
| TP-26 | revision_keeps_its_fix_stage | Ph2 |
| TP-27 | hand_written_packet_imports | Ph2 |
| TP-28 | no_start_before_deps_merged | Ph3 |
| TP-29 | cap_two_of_four_ready | Ph3 |
| TP-30 | restart_starts_nothing_twice | Ph3 |
| TP-31 | cancel_then_event_starts_nothing | Ph3 |
| TP-32 | session_writes_are_recorded_with_their_session_id | Ph3 |
| TP-33 | session_and_mate_can_set_merge_and_are_recorded | Ph3 |
| TP-34 | own_card_is_refused_for_current_earlier_and_child_sessions | Ph3 |
| TP-35 | declared_session_without_launch_secret_is_refused | Ph3 |
| TP-36 | wave_holding_own_card_changes_nothing | Ph3 |
| TP-37 | needs_me_is_always_allowed | Ph3 |
| TP-38 | on_its_own_is_refused_until_author_records_exist | Ph3 |
| TP-39 | tlc PASS on MissionMerge; the witness cfg fails | Ph3 |
| TP-40 | another_launch_id_without_its_secret_is_refused | Ph3 |
| TP-41 | two_missions_share_the_box_cap | Ph3 |
| TP-42 | stale_forge_read_holds_merges | Ph3 |
| TP-43 | restart_with_a_merge_in_flight_is_modelled | Ph3 |
| TP-44 | tlc_witness_cfg_fails_on_its_named_invariant | Ph3 |
| TP-45 | every_refusal_has_a_code_and_next_step | Ph3 |
| TP-46 | cap_above_the_box_cap_is_reported | Ph3 |
| TP-47 | only_the_approved_fix_stage_starts_on_red_main | Ph3 |
| TP-48 | fix_stage_cannot_be_on_its_own | Ph3 |
| TP-49 | agent_session_and_mate_cannot_approve_resume_or_cancel | Ph3 |
| TP-50 | caller_without_secret_header_cannot_approve | Ph3 |
| TP-51 | child_of_a_stage_run_cannot_approve | Ph3 |
| TP-52 | agent_may_draft_ask_and_pause | Ph3 |
| TP-53 | fix_stage_counts_only_in_an_approved_revision | Ph3 |
| TP-54 | fake_mate_header_is_refused | Ph3 |
| TP-55 | one_open_question_at_a_time | Ph4 |
| TP-56 | button_answer_records_once | Ph4 |
| TP-57 | typed_answer_leaves_the_card_open | Ph4 |
| TP-58 | restart_briefs_from_stored_decisions | Ph4 |
| TP-59 | proposed_plan_with_a_cycle_is_refused | Ph4 |
| TP-60 | review_verdicts_are_tied_to_a_revision | Ph4 |
| TP-61 | cancel_ends_the_session | Ph4 |
| TP-62 | mission_agent_is_not_human_mate | Ph4 |
| TP-63 | agent_written_entry_is_an_agent_default | Ph4 |
| TP-64 | clear_closes_a_card | Ph4 |
| TP-65 | review_post_from_another_launch_is_refused | Ph4 |
| TP-66 | question_makes_a_needs_you_row | Ph4 |
| TP-67 | mission_agent_runs_sandboxed | Ph4 |
| TP-68 | mission_agent_has_its_own_secret | Ph4 |
| TP-69 | mission_agent_cannot_read_the_owner_token | Ph4 |
| TP-70 | mission_agent_cannot_push | Ph4 |
| TP-71 | fix_stage_must_name_a_new_stage | Ph4 |
| TP-72 | fix_stage_with_an_unmerged_dependency_is_refused | Ph4 |
| TP-73 | switch_row_names_card_and_agent_and_undo_sets_needs_me | Ph4 |
| TP-74 | undo_after_merge_intent_says_too_late | Ph4 |
| TP-75 | approve_creates_one_board_and_one_card_per_stage, approve_twice_creates_none | Ph5 |
| TP-76 | drift_in_other_stage_scope_holds | Ph5 |
| TP-77 | drift_elsewhere_is_noted | Ph5 |
| TP-78 | failed_run_then_retry_is_attempt_2 | Ph5 |
| TP-79 | stage_run_without_sandbox_is_refused | Ph5 |
| TP-80 | stage_launch_is_added_to_the_card_session_list | Ph5 |
| TP-81 | two_stages_in_one_wave_build_their_own_stage | Ph5 |
| TP-82 | hand_written_packet_stage_runs_without_pr_1 | Ph5 |
| TP-83 | stage_plan_is_approved_has_a_run_unique_id_and_no_sweeps | Ph5 |
| TP-84 | review_runs_in_its_own_launch | Ph5 |
| TP-85 | child_launch_is_recorded | Ph5 |
| TP-86 | ready_needs_me_stage_makes_a_needs_you_row | Ph5 |
| TP-87 | held_and_failed_stages_make_rows | Ph5 |
| TP-88 | stage_agent_gh_merge_is_denied | Ph5 |
| TP-89 | approving_a_revision_adds_only_the_new_cards | Ph5 |
| TP-90 | approved_fix_stage_gets_a_card_and_starts_on_red_main | Ph5 |
| TP-91 | wave_toggle_sets_all_cards | Ph6 |
| TP-92 | card_differs_shows_mixed | Ph6 |
| TP-93 | suggestion_is_shown_and_not_applied | Ph6 |
| TP-94 | stale_version_is_refused_and_reloaded | Ph6 |
| TP-95 | merged_cards_have_no_switch | Ph6 |
| TP-96 | card_shows_who_set_the_switch | Ph6 |
| TP-97 | stage_row_opens_with_scope_proof_review_pr | Ph6 |
| TP-98 | five_verdicts_and_disagreements_show | Ph6 |
| TP-99 | on_its_own_is_disabled_with_reason_until_5222 | Ph6 |
| TP-100 | approve_with_needs_work_is_allowed_and_shown | Ph6 |
| TP-101 | keyboard_only_toggle | Ph6 |
| TP-102 | aw-ui-driver before and after shots at 1000 and 1728 | Ph6 |
| TP-103 | approve_waits_for_running_reviews | Ph6 |
| TP-104 | failed_lens_shows_not_run | Ph6 |
| TP-105 | phone_390_review_page_no_sideways_scroll | Ph6 |
| TP-106 | review_page_loading_and_load_error | Ph6 |
| TP-107 | header_and_who_merges_counts_match_the_cards | Ph6 |
| TP-108 | fix_revision_can_be_approved_without_the_five_reviews | Ph6 |
| TP-109 | question_card_answers_and_clears | Ph7 |
| TP-110 | typed_answer_keeps_the_card_and_marks_the_agent_record | Ph7 |
| TP-111 | update_rows_follow_events | Ph7 |
| TP-112 | pane_hide_is_remembered_per_mission | Ph7 |
| TP-113 | phone_width_390_shows_card_without_sideways_scroll | Ph7 |
| TP-114 | aw-ui-driver before and after shots at 390, 1000 and 1728 | Ph7 |
| TP-115 | new_mission_form_starts_planning | Ph7 |
| TP-116 | refused_import_shows_the_reason | Ph7 |
| TP-117 | each_option_names_its_effect_on_the_stage | Ph7 |
| TP-118 | keyboard_only_answer_from_the_terminal | Ph7 |
| TP-119 | phone_keyboard_open_keeps_reply_visible | Ph7 |
| TP-120 | chat_loading_and_load_error | Ph7 |
| TP-121 | phone_terminal_takes_no_input | Ph7 |
| TP-122 | open_in_rex_focuses_the_mission_session | Ph7 |
| TP-123 | draft_fix_stage_makes_a_revision_to_approve | Ph7 |
| TP-124 | planning_header_cancel_opens_the_dialog | Ph7 |
| TP-125 | draft_fix_stage_starts_a_stopped_or_missing_agent | Ph7 |
| TP-126 | no_draft_button_when_the_agent_is_off | Ph7 |
| TP-127 | mission_board_is_listed_under_missions | Ph8 |
| TP-128 | done_or_cancelled_mission_archives_its_board | Ph8 |
| TP-129 | mission_board_cannot_be_deleted | Ph8 |
| TP-130 | card_without_mission_has_no_chip | Ph8 |
| TP-131 | board_api_golden_updated | Ph8 |
| TP-132 | cancel_dialog_default_is_keep | Ph8 |
| TP-133 | cancel_names_an_in_flight_merge | Ph8 |
| TP-134 | archived_mission_opens_read_only | Ph8 |
| TP-135 | each_state_has_its_line_and_action | Ph8 |
| TP-136 | keyboard_only_board_strip | Ph8 |
| TP-137 | phone_390_board_no_sideways_scroll | Ph8 |
| TP-138 | each_state_line_is_shown_verbatim | Ph8 |
| TP-139 | missing_screens_hide_their_buttons | Ph8 |
| TP-140 | red_main_banner_and_disabled_resume | Ph8 |
| TP-141 | list_entry_status_per_phase | Ph8 |
| TP-142 | stage_launch_is_recorded_as_author | Ph9 |
| TP-143 | fix_launch_on_an_open_pr_is_recorded_as_fixer | Ph9 |
| TP-144 | builder_session_cannot_clear_its_own_review | Ph9 |
| TP-145 | review_result_is_bound_to_head_and_diff | Ph9 |
| TP-146 | commit_from_an_unrecorded_session_holds | Ph9 |
| TP-147 | each_missing_gate_makes_a_needs_you_row_and_no_merge (table) | Ph10 |
| TP-148 | flip_before_intent_no_merge; flip_after_intent_is_told_too_late | Ph10 |
| TP-149 | cancel_vs_merge same two orders | Ph10 |
| TP-150 | crash_after_forge_call_reads_the_PR_first | Ph10 |
| TP-151 | head_moved_409_restarts_the_gate | Ph10 |
| TP-152 | red_main_stops_starts_and_merges | Ph10 |
| TP-153 | resume_refused_while_base_red_and_allowed_when_green | Ph10 |
| TP-154 | session_set_switch_merges_under_the_same_gates | Ph10 |
| TP-155 | merge_intent_records_who_set_the_switch | Ph10 |
| TP-156 | setter_that_later_worked_on_the_card_counts_as_needs_me | Ph10 |
| TP-157 | receipt_with_findings_does_not_merge | Ph10 |
| TP-158 | missing_review_result_holds | Ph10 |
| TP-159 | stage_proof_must_name_the_head | Ph10 |
| TP-160 | zero_or_pending_base_checks_hold | Ph10 |
| TP-161 | gate_path_change_needs_the_owner | Ph10 |
| TP-162 | tlc_gates_step_includes_the_review_result | Ph10 |
| TP-163 | proof_gate_passes_through_the_real_host_registration | Ph10 |
| TP-164 | stage_run_writes_evidence_per_acceptance_item | Ph10 |
| TP-165 | resume_stays_locked_with_zero_or_pending_base_checks | Ph10 |
| TP-166 | builder_cannot_mark_its_own_evidence_passed | Ph10 |
| TP-167 | non_mission_pr_proof_is_unavailable | Ph10 |
| TP-168 | each_missing_piece_shows_its_reason_on_the_card | Ph10 |
| TP-169 | not_done_until_both_checks_pass | Ph11 |
| TP-170 | a_miss_needs_an_owner_note | Ph11 |
| TP-171 | bug_sweep_start_waits_for_performance | Ph11 |
| TP-172 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph12 |
| TP-173 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph13 |

