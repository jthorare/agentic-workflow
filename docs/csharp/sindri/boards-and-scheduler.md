# Sindri (C#) — Boards and scheduler

Part of the [Sindri C# contract](../sindri.md).

## Assigned to me boards

A board can follow the open Linear issues assigned to the person whose key the profile holds, from every team and
project. It binds the workspace id and user id, never the display name.

| What | CLI | API | MCP |
|---|---|---|---|
| Make one | `sindri board create <name> --assigned-to-me` | `POST /sindri/boards` with `"assignedToMe": true` | `board_create` with `assignedToMe: true` |
| Connect a manual board | `sindri board assign <board>` | `POST /sindri/boards/{board}/assignee` | none |
| Refresh | `sindri board sync <board>` | `POST /sindri/boards/{board}/sync-linear` | `board_sync_linear` |

In the app, choose **Assigned to me** in Add board, or **Follow my Linear assignments** in a board's settings.
The `board-linear-sync` service refreshes these boards every two minutes.

- The board shows only the cards of the last completed read. It shows no PR-only and no session-only cards.
- Triage and backlog issues go to Backlog, unstarted to To Do, started to In Progress, and a started state whose
  name has "review" to In Review. Completed, canceled and duplicate issues aren't on the board.
- An issue that is unassigned or closed leaves the board. Its card, links and history are kept, and the same card
  returns with the issue. Board settings lists kept cards under **Saved cards**.
- A failed or partial read changes nothing. The read stops at 100 pages, 5,000 issues or 30 seconds.
- The owner and any agent session can make, connect, read and sync such a board.
- A card can't be added by hand. Triage and project boards can't be connected.
- Sindri only reads from Linear.

## Board cards (`sindri board card`)

One piece of work is one card. Its id comes from the board and the work (the Linear issue's id, or `--local-key` for work with no ticket), so the same work sent twice is one card. `IBoardCards` is the only writer: the verbs, MCP `board_*` tools, workflows (`board_create`, `board_card_upsert`, `board_card_move`) and the PR sweep all write through it. Both the owner and an authenticated agent session may run every board and card verb, with two exceptions: a card's own agent can't remove it (see "Remove from board and restore"), and only the owner merges a card's pull request (`docs/teams/work/seams.md`); every ledger event carries the real caller (`human:*`, `session:*`, or `service:workflow`). Background automation (workflow runs, PR sweep, revert watch) still obeys `hands_off` (`SND-BOARD-003`).

MCP gives an agent the same card work as a person, apart from the one removal above, through these `board_*` tools: `board_list`, `board_get`, `board_create`, `board_card_get`, `board_card_upsert`, `board_card_link`, `board_card_move`, `board_card_reopen`, `board_card_remove`, `board_card_hands_off`, and `board_card_details` (notes, priority, due date and labels; an empty text clears a field). A `board_card_upsert` title that is only an issue key or link makes that issue's card. Such a title takes no `pr`, `localKey` or `issueKey`. It leaves a removed card removed for an agent session, and `board_card_remove` with `restore` puts it back. `repo_list` names the profile's repos and `linear_team_list` the Linear teams it picks. Every MCP board and card response fences untrusted names, titles, issue keys, reasons, links and PR text (`FencePlan.Boards`, `FencePlan.BoardCreated`, `FencePlan.BoardCard`). Workflows can create boards and upsert cards with the `board_create` and `board_card_upsert` output blocks (fenced under `sindri wf test`).

| Verb | Route | What it does |
|---|---|---|
| `sindri board card add <board> --title <text>` | `POST /sindri/board-cards` | Adds a card, or updates the title and key of the card that work already has. It never moves the column. The board's add box also sends `titleMayNameIssue` (see "Adding an issue from the add box"). |
| `sindri board card link <card> --pr\|--run\|--session\|--branch\|--evidence <ref>` | `POST /sindri/board-cards/link` | Links a card. `--primary` makes the PR the primary one. What another card holds is `SND-CARD-001`. |
| `sindri board card reopen <card> --reason <text>` | `POST /sindri/board-cards/reopen` | Reopens the same card. `--revert-pr` links the PR that reverted the fix. |
| `sindri board card details <card> [--notes <text>] [--priority <p>] [--due <date>] [--labels <text>]` | `POST /sindri/board-cards/details` | Sets the card's own fields. A field you leave out stays as it is, and an empty text clears it. The card's version stays the same. |
| `sindri board card hands-off <card> --on\|--off` | `POST /sindri/board-cards/hands-off` | Takes the card out of automation, or puts it back. |
| `sindri board card move <card> --column <column>` | `POST /sindri/board-cards/move` | Moves the card by hand, also when it is hands-off. A column the board doesn't have is `SND-CLI-003`. |
| `sindri board card remove <card>` | `POST /sindri/board-cards/archive` | Takes the card off its board. Nothing is deleted. The card's own agent is refused. |
| `sindri board card restore <card>` | `POST /sindri/board-cards/archive` | Puts a card that was removed, or that cleanup archived, back in its column. |
| `sindri board card proof-check <card> --file <path>` | `POST /sindri/board-cards/proof-check` | Hands in the card's check. See "Proving a repair". |
| `sindri board card prove <card> [--old <commit>]` | `POST /sindri/board-cards/prove` | Runs the check on the old and the new commit, as a job. |
| `sindri board card proof <card>` | `GET /sindri/board-cards/{card}/proof` | Prints the newest verdict. |
| `sindri board card wake <card> --text <text>` | `POST /sindri/agents/wake` | Sends text to the agent that runs for the card. See "Waking a card's agent". |
| `sindri board card wake --cancel <uuid>` | `POST /sindri/agents/wake/cancel` | Takes a waiting message back. |
| `sindri board card agent <card>` | `GET /sindri/boards/cards/{card}/agent` | Prints who works on the card and where typed text goes. |
| `sindri board card show <card>` | `GET /sindri/board-cards/{card}` | Prints the card, its links and its history. |

`--version <n>` on `link`, `reopen`, `hands-off`, `move`, `remove` and `restore` refuses a card that changed since you read it (`SND-CARD-409`). A move, a hands-off flag, a reopen and a new primary PR each bump the version. They share one ledger key, `board.card:<card>:v<version>`, so two writers can't both record the same version.

### One card per issue

A card made by hand from an issue key (the add box, `sindri session bind --issue`) exists before Sindri knows the issue's Linear id. A project sync uses that card and records the Linear id on it, so a later change of the key doesn't make a second card. The card keeps its id, notes and links, and takes the issue's title. Its old title stays in the history. It keeps its column until the issue is finished, then it moves to Done. A hands-off or archived card gets the id and no other change. A card that only shows the key, such as a review of the issue, is its own work: the issue gets its own card. When two cards on a board both stand for one issue, nothing is joined, and each card names the other.

### Adding an issue from the add box

A title that is only an issue key or an issue link makes the card of that issue, with the issue's title and key: `AW-12` or a Linear issue link, and `#34`, `GH-34` or a GitHub issue link of the board's repository. A link may end in a query or a comment anchor, such as `#issuecomment-345`. Any other text is a plain title. So is a GitHub link to another repository, and any GitHub link on a board that names no repository.

1. The board has a card of that issue: that card stays as it is.
2. The card was removed, or cleanup archived it: it comes back in the column you typed in.
3. The board has no card: Sindri adds one. When no tracker gives a title within 3 seconds, the card keeps the text you pasted.

In the app's add box you can write on after an issue link, on the same line or below it. The link makes the issue's card, and your text goes into its notes. A link with a query or a comment anchor goes into the notes too, because it names the comment. A link further on in the text changes nothing.

A new or returning card of a closed issue goes hands-off, as after a restore, so cleanup leaves it on the board.

### Remove from board and restore

The card menu's **Remove from board** (with **Undo**), MCP `board_card_remove` and `sindri board card remove` record one event, `board.card.archive.set`. The card, its column, links and history stay, so `sindri views rebuild` keeps it removed. Sindri never touches the Linear issue, pull request, branch, worktree or run history.

While a card is removed:

- A move or a reopen is refused (`SND-CARD-409`), and automation treats it like a hands-off card (`SND-BOARD-003`), so no run starts on it.
- Linear sync, an upsert and `sindri session bind` don't bring it back; pasting its issue into the board's add box does. Its open PR doesn't come back as a PR-only card.
- The board lists it: **Removed (N)** on the page, the `Removed` block of `sindri board show`, and `board.removed` in the API.

The agent of a card can't remove that card (`SND-AUTH-002`); it can move it back a column, and it can restore it. The agent of a card is a session Sindri launched that a session link of the card names, that a run of the card started, or that Start made from the card. A resume of it counts too. Every other caller can remove the card: you, a paired phone, a service, the Mate and every other agent session. Sindri can't tell that a session it didn't launch works on a card, so such a session isn't refused, also after `sindri session bind`. A Cursor agent, or a sandboxed Antigravity agent, isn't refused over MCP yet, because its calls don't name its launch, and neither is an Antigravity agent that calls the plain `sindri` server where it isn't denied; its `sindri` command is refused.

A card with a queued, running or waiting run isn't removed (`SND-CARD-409`); wait or `sindri wf cancel` first. A card that automatic cleanup already took off isn't turned into a removed one. A hands-off card can be removed and keeps the flag.

`restore` puts the card back and starts nothing. If its issue is closed, or can't be read, the restore also turns hands-off on, so cleanup doesn't take the card straight back off.

### Limiting agents at a time

A person can move 40 cards into a column whose rule sends a skill. Without a limit, Sindri starts 40 agents at once. That is the default.

| Limit | Where | Counts |
|---|---|---|
| `boards.maxConcurrentAgents` in the profile | `sindri profile set boards.maxConcurrentAgents 4` | the agents that work, of every board on this computer |
| `boards.maxOpenAgents` in the profile | `sindri profile set boards.maxOpenAgents 40` | the open sessions of every board on this computer, the idle ones too |
| A board's own limit | `sindri board settings <board> --max-agents 2`, `POST /sindri/boards/{board}/settings` with `{"maxConcurrentAgents":2}`, or MCP `board_settings_update` | the agents of that board's cards |

All limits hold that are set, so a board's limit can only be the lower one. A value of 0 means no limit.

1. A card enters the column. Sindri keeps the skill in the card's message queue.
2. When every slot is taken, no agent starts. The card says `Queued (slot 2 of 7)`: it is second of the seven cards that wait for the same limit.
3. The delivery pass asks again every 2 seconds. The card that waits longest gets the next free slot.

These agents take a slot:

- A card's own agent, from the request for it until it ends.
- The agent of a workflow step on a card.

A slot becomes free when the agent ends, when its turn ends with no background work left, when its turn is over and its background work has run for 10 minutes, or when its card moves to a column named Done, Merged, Shipped or Closed. An agent that starts for a skill of such a column takes a slot like any other. Background work that runs longer than 10 minutes is a watch, such as one on a pull request's checks. An agent with a message on its way counts as working. An agent that does not report the end of its turns keeps its slot until it ends.

The limit holds back only an agent that a column's skill starts or resumes. It does not hold back:

- A person who presses Start or sends a message.
- A step of a workflow. Its agent takes a slot, but the step does not wait for one. A column's workflow that names no `concurrency` already runs one card at a time.
- An idle agent that gets its next message. More agents than the limit can work for that time.

#### A busy computer

A column's next agent also waits while the computer is busy, with or without a limit. `HostPressure` checks four numbers, and the card says which one holds it:

| Number | Waits when | Key |
|---|---|---|
| Free memory | less than 2 GiB is available | `workflow.agent.minFreeMemory` |
| Swap | more than 32 MiB a second is written to swap | `boards.hostPressure.maxSwapOutMiB` |
| CPU | the one-minute load average is above 200% of the CPUs | `boards.hostPressure.maxLoadPercent` |
| Builds | more than 6 builds and tests wait for a slot of the `heavy` lock | `boards.hostPressure.maxHeavyWaiting` |

The swap in use doesn't count: it stays high for hours after the memory is free again. A number that can't be read holds nothing, and a key set to 0 turns its check off. No running agent is stopped.

When there is room again, the cards that waited start one at a time, oldest first, a minute apart. An agent takes most of its memory in its first minute, so ten starts at once would fill the computer again.

The place in the queue is not stored. After a restart, Sindri orders the waiting cards by the time their skills were kept. The code is in `src/Sindri/Aw.Sindri.Features/Boards/WipQueue/`.

### Cleanup of finished cards

The `board-pr-sweep` service clears finished cards every 5 minutes (`BoardClosedIssueSweep`). A finished column is one named Done, Merged, Shipped or Closed.

1. A card whose GitHub or Linear issue is closed moves to Done. A card you reopen goes back to Done while its issue is closed, unless you turn hands-off on.
2. A finished card on which nothing happened for 24 hours is archived where it stands (`BoardRestingCards`). It doesn't matter whether a person, a sync or a workflow moved it.

The 24 hours are fixed; there is no setting. They start again with each change of the card, each link, each reply, each end of a run and each state change of a linked session.
In a last column with another name, only a card with a closed issue is archived.

These cards stay on the board:

- a hands-off card, until `sindri board card hands-off <card> --off` or `remove`;
- a card with a queued, running or waiting run;
- a card with a failed run that started after the card entered the finished column, until you mark that run as seen;
- a card with a session that isn't idle;
- a card with a PR, until a stored record says that the PR is closed or merged.

Without a session scan from the last minute, no card is archived in that pass.

The board lists the archived cards, newest first: **Finished (N)** under the Done column, the `Finished` block of `sindri board show`, and `board.finished` in the API. A read sends the newest 2, without notes; `?finished=<n>` asks for up to 200, and older ones are not listed. An assigned-to-me board lists only the cards of its last sync. **Reopen** there is `sindri board card restore <card>`: the card comes back in its column, and hands-off goes on when its issue is closed.

Archiving deletes nothing and stops nothing. Linear sync leaves an archived card alone, and `sindri board card restore` brings it back.

The same tick marks old failed runs as seen (`BoardDoneRunsSweep`), so they leave Home and Needs you. It marks only runs that started before the card entered its finished column, and only
after the card stood there for an hour. A run that Done itself started, such as a merge gate, stays there until you mark it as seen.

### Hands-off

While a card is hands-off, Sindri starts no run bound to it and moves it nowhere on its own. Both are refused with `SND-BOARD-003`. A run is bound to the card its trigger names in `payload.cardId`. A run started by a `run_workflow` step takes the card of the run that called it.

`hands-off --on` works in this order:

1. It takes the card's lock (`ICardAutomationGate`). A start or an automated move in flight on that card finishes first.
2. It records the flag. Every later start is refused.
3. It cancels the card's queued, running and waiting runs, through the same cancel as `sindri wf cancel`.
4. It frees the lock and prints each run it cancelled.

A cancel that fails doesn't stop the others. The card stays hands-off, the verb prints each run that is left and exits 1. Run the verb again to retry. The `board-pr-sweep` service also retries on every tick.

- **Starts.** Every trigger goes through `GraphRunStarter.Start`: `wf run`, a re-run, a test, a schedule, a poll and a workflow call. For a bound run it checks the flag, records the run and launches it with the lock held. A queued run is checked again when its turn comes, and a refused one ends cancelled.
- **Linear moves.** A `linear_move_state` step moves the card's Linear issue with the lock held, so a hands-off card's issue stays where it is.
- **Reverts.** A merged revert reopens its card, but not while the card is hands-off. The sweep reopens it after `--off`.
- **Restart.** The lock is process memory, so a restart frees it. The flag is a ledger event, so a hands-off card still refuses after a restart.
- **Called runs.** `run_workflow` writes the calling run's card as `cardId` beside `parentRun` in the new run's trigger. So hands-off refuses and cancels called runs too, at any depth. A card in the call's own payload wins. When Sindri can't read the calling run, the step fails and starts nothing.
- **Runs an agent session starts.** A session of a card-bound run can start, re-run or test a workflow itself. So can a card's own agent: its first agent, a resume of an agent of the card (by a wake or by a person), or an agent a person opens on the work item that exactly one card holds. The new run then takes the session's card, as `launchCard` in its trigger. A session of one card cannot start such a run for another card (`SND-BOARD-003`). A person who types in that agent's terminal is held to the card too. An agent an older build started names no card; a resume ties it. When Sindri can't tell which run launched the session, nothing starts. A run the owner starts takes no card.

### Auto-move

A column can start a workflow when a card enters it, and name the column the card goes to when that workflow succeeds (the outcome column). Sindri makes that move only while the board's Auto-move is on.

When a run that a column started succeeds, `IBoardRunOutcomes.Settle` does this:

1. It takes the card's lock and reads the card's history since the run started.
2. It moves the card, or decides why not. The move carries the run's id.
3. It starts the workflows that watch the card leave its old column, then the ones that watch it enter the new column. A move by hand does the same.
4. It records the decision once per run, as `board.binding.settled`.

The run's finish calls it. `BoardRunOutcomesHost` also does a pass at serve start and every minute, so a crash between two steps only delays the rest. A move that landed before a crash is recorded as a move, also when the card is hands-off by then. The finish never fails because of this step.

- **A person's move wins.** A card that a person moved or reopened during the run stays where it is, also when they put it back in the same column.
- **Other reasons to stay.** The card was hands-off during the run, something else moved it (when it was another workflow, the card says so), or the binding changed after it started the run.
- **The card says why.** A card that stayed for one of these reasons shows one sentence. The sentence goes when the card moves.
- **A column with skills.** The card's agent ends a skill with MCP `board_card_finish` and one word: `done`, `findings`, `clean`, `ready`, `merged`, `blocked` or `needs-answer`. An agent whose turn ended or failed without that word gets one reminder after 2 minutes. If it stays idle for 10 more minutes, the card waits for you on Needs you (`IdleCardAgents`). Sindri types no reminder into a terminal that you have open or an agent at its usage limit.
  - `done` sends the column's next skill. After the last skill it moves the card to the rule's `outcomeRoutes["done"]` or `outcomeDestination`.
  - `outcomeRoutes` of the rule names a column for each moving word (`done`, `findings`, `clean`, `ready`, `merged`), for example `{"findings": "Address review", "clean": "Ship"}` (`POST /sindri/boards/{board}/bindings`, MCP `board_binding_save`). A non-`done` routed word moves the card right away even when more skills remain. A save that leaves it out keeps the routes, and `{}` takes them away.
  - The move happens also with Auto-move off, and its actor is `service:columns`. It sends the next column's skill and starts no workflow there.
  - `blocked`, `needs-answer` and a word without a column leave the card where it is. The card shows the agent's note, and Needs you has a row for it. A card that already went through the column on its own stays too.
- **A workflow before the skills.** A column's own rule can pin a workflow beside its skills, for example a check that needs no agent. When a card enters, only the workflow starts. How it says it ended (its [`run_outcome`](../../workflows/block-run_outcome.md) step) decides what follows:
  - `done` moves the card to `outcomeDestination` while Auto-move is on, as for any other workflow.
  - `needs_skill` sends the column's first skill, also with Auto-move off. Sindri checks under the card's lock that nobody moved the card, set it hands-off or changed the rule since the run started. The skill goes out once per stay in the column.
  - Any other word leaves the card where it is. So does a run that failed.
  - A move that a skill's outcome made starts no workflow, so it sends the skills at once.
- **Saving such a rule.** Send `workflow` and `skills` together, or `workflow` with `workflowOrder: "beforeSkills"` to add one to a saved rule. `beforeSkills` is the only order. A save that leaves `workflow` out keeps it, at the revision it was approved at. `workflow: ""` takes it away and keeps the skills, guidance and offered workflows. Such a column takes no second workflow rule on `enter`.
- **Who may change it.** Only a person makes, changes, pauses or switches a rule that pins a workflow. An agent session gets `SND-AUTH-002`. A column rule with no workflow stays open to agents.
- **Two outcome columns.** One move can start two workflows, and both can name an outcome column. The first one that succeeds moves the card. The card then says that another workflow moved it.
- **A second card.** A column's workflow that names no `concurrency` runs one card at a time, and the next card waits for its turn. A card that leaves the column before its turn is not worked. With `one-per-workflow` in the workflow, the second card says that nothing started.
- **Circles are refused.** Bindings that bring a card back to the same move are `SND-BOARD-008`. Sindri checks this on save, on preview and when a binding is switched back on. The check follows "on enter" and "on exit" bindings. An "on exit" binding without an outcome column is never refused.
- **A counted loop is allowed.** A rule on event `enter` takes `maxAutoEntries`, 1 to 5 (default 1): how many times a card may enter the column on its own before a person has to move it. When every column of a circle has 2 or more, Sindri saves the circle. Give Review and Address review `maxAutoEntries: 3` and a card goes round three times. One column without a limit makes it a refused circle again. When a column has more than one rule, the highest number counts; paused rules don't. Pausing the rule that holds the number is never refused: the loop then stops at the first repeat. Set it with `POST /sindri/boards/{board}/bindings` or the MCP tool `board_binding_save`. A save replaces the whole rule, so send the number again each time; the app's rule form doesn't send it yet.
- **Circles saved earlier.** They still load and run until the stop below. While Auto-move is on, the board shows the chip "workflows go in a circle". The Workflows drawer names the columns and the bindings. `GET /sindri/boards/{board}/bindings` returns the same sentences in `circles`.
- **A stop for what the check can't see.** An edit while a run is open can still close a circle. So Sindri starts no workflow, for the column left or the column entered, when a card enters a column on its own more often than its limit (once, or `maxAutoEntries`) since a person last moved it. The card says so, Needs you shows it as a `card-stopped` row, and a move by hand starts it again with a new count.
- **Old runs.** A run that started before this feature has no card version in its trigger. Sindri never moves a card for it.

The TLA+ model is `specs/tla/BoardAutoMove`.

The counts of a board over a period: [sindri-board-numbers.md](../sindri-board-numbers.md).

## Scheduler

The control plane runs the services the live profile names, on their cadence. It re-reads the profile once a
second, so an edit takes effect without a restart. Missed slots after a sleep are skipped, not replayed in a burst. Whenever the schedule is built (a start, or a change to the profile), each service's first slot is anchored on its latest recorded `service.ran` (scheduled or manual, any outcome): a service that ran less than one cadence ago waits out the rest of the period, one that is overdue runs once at once, one with no recorded run runs at once, and a ledger that can't be read gives every service "at once" (logged `SND-SCHED-001`). An idle run after an ok one writes no `service.ran`, so such a service may catch up once when the schedule is built (a start or a profile change). A
failed run (an error or an exception) is logged (`SND-SCHED-001`) and the next slot still runs. A run that loses the command gate (`SND-API-009`, another command held it for 5 s) is busy, not failed: it records no `service.ran` and logs no `SND-SCHED-001`, so health doesn't turn Degraded, and it runs again on the next beat for the same slot (one Information line per busy stretch). A run that meets a rebuild of the views (`SND-API-010`, mostly the first start after an update) is treated the same way, except that it runs again when the views are built. A run by hand then answers `SND-API-010` and records no `service.ran`. A profile it can't read
is logged once (`SND-SCHED-001`) and the current schedule keeps running. A profile service this build doesn't have is logged and recorded as a failed `service.ran` with `SND-SVC-404` (not `SND-SCHED-001`): its needs-you row has no `RunService` (running it answers the same 404), offers only `PauseService`, and points at `sindri profile validate` and the profile (remove or rename the service); health still lists it as a failed service. Nothing runs while the process holds no lease. S1
ships one service, `heartbeat` (API P6 adds the opt-in `job-probe`, see Jobs), which records `service.heartbeat` per slot; the index, intake and scorer join later as
blocks.


## Card proof outcomes

`GET /sindri/board-cards/{card}/proof` returns the latest check or verification pack.
A `ProofOutcome` compares a metric or an invariant, such as three failures before a repair
and three passes after it. A proof holds up to eight comparisons. The card's optional
`proofSummary` holds one comparison and counts. The [board report](../sindri-board-numbers.md)
replays these from the ledger. Session responses fence the comparison text.

`GET /sindri/board-cards/{card}/proof` also answers `evidence`: one entry for each file the outcomes name, with the folder (`root`) and the full `path`. `path` is `null` when Sindri doesn't keep the file. It keeps `pack.json` and the two pictures.

Older `proofs.jsonl` rows default to `fixCheck` with no outcomes. The frozen `check.json`
and the runs still determine the verdict. A `verificationPack` instead names a Sindri run
as `sindri:<run>`. Sindri checks the SHA-256 digest, card, head, verdict and outcomes
against `proofs/staging/<run>/pack.json`. A signature lies beside it in `pack.sig`. It is an HMAC of the card, head, digest
and run with a key that only the running Sindri process holds. So a pack that another program wrote there is refused. Only the owner can set `autoMergeProven`,
`closePolicy` or `proofRunner` on the board settings endpoint. The runner command is an
argument array and the timeout defaults to 300 seconds (range 10 to 900).

Under the card lock, Sindri stages the redacted history and pictures and writes a pending
marker before appending `board.card.proof.recorded`. The ledger key identifies the card,
head and check hash or pack digest. A retry reuses the proof. A changed verdict on a
later run gets a separate history entry. After interruption, the next proof read or write
checks the marker against the ledger before publishing or discarding the staged files.

| Code | Action |
|---|---|
| `SND-PROOF-007` | The head, provenance or digest does not match. Rerun the proof on the live PR head. |
| `SND-PROOF-008` | Supply a valid objective before and after comparison or invariant with a local evidence reference. |

### Who can prove and merge a card

| Command | Route | Who | Exit codes |
|---|---|---|---|
| `sindri board card proof-run <card> --head <sha>` | `POST /sindri/board-cards/proof-run` (a job) | you, or a `proof_evaluate` step | 0 proven, 1 refused or failed, 2 error or a broken command |
| `sindri board card proof-policy <card> --mode <mode>` | `POST /sindri/board-cards/proof-policy` | you, at this computer | 0 set, 1 refused, 2 error |
| `sindri board card proof-accept-baseline <card> --head <sha>` | `POST /sindri/board-cards/{card}/proof/accept-baseline` | you, also on a paired phone | 0 accepted, 1 refused, 2 error |
| `sindri board card proof-ingest <card> --pack <path> --owner-attest` | `POST /sindri/board-cards/proof-ingest` | you | 0 proven, 1 refused, 2 error |
| `sindri board card merge <card> --head <sha>` | `POST /sindri/board-cards/merge` | you, or a `board_card_merge` step | 0 merged, 1 held, 2 error |
| `sindri board enable-proof-gate <board>` | `POST /sindri/boards/{board}/proof-gate` | you | 0 on, 1 refused, 2 error |
| `sindri board outcomes <board>` | `GET /sindri/boards/{board}/outcomes`, MCP `board_outcomes` | anyone (fenced for sessions) | 0 all proven or exempt, 1 not all, 2 error |

An agent session and the home Mate get `SND-AUTH-002` for the first two and for `enable-proof-gate`, and `SND-MERGE-001` for the merge.

`DeterministicProofRunner` runs the board's command. What it does, step by step, is on the [`proof_evaluate`](../../workflows/blocks/proof_evaluate.md) page.
It never runs the check that an agent froze on the card. `proof-ingest` sends the pack's text and no path, so the service opens no file that a caller names.
What a merge by a workflow needs is on the [`board_card_merge`](../../workflows/blocks/board_card_merge.md) page. `OwnerWorkflowAuthority` is the check that you turned the workflow on.

### Turn the proof gate on for a board

`sindri board enable-proof-gate <board> --auto-merge-proven --proof-runner-cmd bash /path/to/prove.sh` does this, in order:

1. It makes five workflows for the board's own repository, named after the first 8 characters of the board's id. `proof-gate-…`, `merge-proven-…` and `close-proof-…` are turned on. `build-proof-…` and `review-2x-…` start agents, so they stay off until you turn them on.
2. It saves the settings you named and adds the column `Proof Gate` before `Ready to merge`, or before the last column. It only switches things on. `sindri board settings` switches one off.
3. It binds `Proof Gate` and `Ready to merge` to their workflows, and adds the action `Verify & Close Board` to the last column. A column that has a rule for that event keeps it.

You can run it again. It keeps the workflows and rules it finds, also when you edited them. If a step fails, correct the cause and run it again. The board needs a repository that is in the profile.

`merge-proven-…` proves the head again and then merges when the board allows it (`--auto-merge-proven`). Otherwise it asks you. `close-proof-…` checks that your checkout is at `origin/main`, every card is proven, every pull request is merged, and the sweeps (`--require-sweeps`) and pictures (`--require-live-app-pack`) are there. It needs `jq` and `gh`.

It also needs a proven card named `Post-Ship Perf & Sprawl Audit`, on every board and with no setting to turn that off. The newest proof of that card must hold three objective outcomes, found by the first word of their `metric`:

| `metric` starts with | What it must show |
|---|---|
| `Live delivery` | The main flow works end to end in the running product. A unit test doesn't count. Sindri can't tell the two apart, so the reviewer of the audit checks that. |
| `Sprawl` | `after` is 0: no dead shim, duplicate code or duplicate docs is left in the merged diff. |
| `Perf` | A value before and a value after: latency, memory, build time or tokens. |

How to do the audit is in [`closing-sweeps.md`](../../../skills/_shared/closing-sweeps.md). `packet_cards.py` makes the card. Sindri doesn't stop you from archiving a board without this check.

### How long proof screenshots stay

The built-in service `proof-images-expire` runs once a day. It deletes PNG files older than 30 days under `proofs/staging` and `proofs/cards` in Sindri's folder, and under each repo's `verification` folder in `~/.agentic-workflow`. It follows no link. The before and after values in `proofs.jsonl` stay, and the card's newest proof then says `artifactPruned: true`.

Each card with a proof also has its `verdict`. The outcomes route reads the cards' own rows. It opens no proof file, runs no git and asks no forge. Finished cards are included; removed ones are not.
`sindri board show <board> --finished <n>` shows up to 200 finished cards instead of 2.

## Many agents asked for at once

The launcher sets up 2 starts at a time (`LaunchTimings.AtOnce`). Each start checks out the whole repo, so eight at once made each one pass its limit.

- The other requests wait in order in `LaunchWork`. `LaunchWork.TakeDue` takes the oldest one out when a place is free.
- A start's 60 s deadline counts from the moment it leaves the queue. One launch may take 30 s of it.
- The checkout does not count: it may take 120 s (`LaunchRules.CheckoutLimit`), and the 30 s start over after it. So a request has its result after 530 s at most (`LaunchRules.SettledWithin`).
- A request that waits 5 minutes (`LaunchRules.QueueLimit`) fails with `SND-LAUNCH-007`.
- An attach makes no checkout, so it does not wait.
- A workflow step's launch does not go through this queue.
- When a card's first start runs out of time, `CardColumnStarts.Again` asks for a new one with the same message. After 3 starts the card says "the agent didn't start", and the message waits for a press of Start.
