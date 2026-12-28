# Ideas from Clawban: how it builds them, and how Sindri will

Clawban at `aba9edb`, Sindri at main `aaf11dccb1`. Both were read, nothing was run.
Paths: `crates/` is `rust/crates/`, `mac/` is `rust/apps/mac/src/` in Clawban. `Core/`, `Features/`, `Infrastructure/`, `Host/`, `Ui/` are `src/Sindri/Aw.Sindri.<name>/` in ours.
We port from Clawban by [the porting rule](protocol.md#porting-from-clawban): the same behaviour, written new in our C#, with no copied file, line, text, icon or picture.
The cards are in `linux/prs/`, `work/prs/` and `mac/prs/`. Every function of Clawban, also those without a card, is in [the parity list](../parity/clawban.md).

**Three differences that hold everywhere**
- Clawban runs no agents. T3 Code or Rex does. Sindri runs them itself, so it must also bring them back.
- Clawban keeps its state in JSON files. Sindri writes to the ledger, and a workflow or a service reads it from there.
- Clawban trusts its coordinator with most tools. In Sindri the server checks each right, and an agent never approves its own work.

---

## 1. Start an agent on a card (W19)

**You get:** press Start and an agent works. The card moves by itself.

**Clawban** (`crates/clawban-engine/src/monitor/start/mod.rs`, `Monitor::start_agent`)
1. It claims the card, in memory. A second press is refused.
2. It checks: no agent runs, the board has a folder, the mission allows it.
3. It picks folder and model: the card's own, then the board's, then the general setting.
4. It makes a branch. If the name is taken, it tries `-2`, `-3`, up to 20. It never reuses a branch.
5. One write stores the agent and moves the card. The start itself is no news to the coordinator.

The card then moves forward only: In Progress at the start, Review with a pull request, Done when all are merged (`automation/moves.rs`). A crash between 4 and 5 leaves a branch with no card.

**Sindri today:** `StartCardAsync` (`Ui/ViewModels/Board/BoardHubViewModel.Actions.cs:156`) creates an item without a repo and moves the card one column. An agent runs only when that column has a workflow.

**Our design**
- `POST /sindri/board-cards/start` with `card` and `requestId`. The server moves the card into the board's start column, and that column's workflow runs. No second way to start an agent.
- The seat of L4 is the claim. It is a database rule, so it also holds over a restart.
- Missing repo, workflow or free agent: the answer says which one, with a button to fix it. The card stays.
- No separate item is made.

**Left out:** starting from a prompt outside a workflow, because then the card has no stages.

**Tests:** two presses, one agent · no workflow in the column: refused, the card stays · hands-off: refused · a restart after the move: the run goes on, no second one · a taken branch name is left alone.

---

## 2. One list of what waits for you (W20)

**You get:** everything that waits for you in one list. Answer there, and the next one opens.

**Clawban** (`crates/clawban-domain/src/bridge/mod.rs`)
- No list is kept on disk. Each look reads the boards again, so an old entry can't stay behind.
- Two groups: "blocks work" and "to look at". Inside: what frees the most work, then the longest wait.
- A card with an open question shows once, not twice.
- The choice stays on the same item when the list changes. After an answer it moves on (`resolved_selection`).
- An open request is read from the agent at that moment. A typed draft is kept (`mac/screens/bridge/requests.rs`).
- The agent gets the answer first. Only then does the row close (`bridge/act.rs`). A failed send keeps the row.
- It reminds the coordinator after 4 hours, then daily, 3 times at most (`bridge/focus.rs`).

**Sindri today:** `GET /sindri/needs-you` has ten kinds (`Core/NeedsYou/NeedsYouKind.cs`) and an order (`NeedsYouOrder.cs:13`). Home decisions are a second list (`Features/HomeDecisions/`). A workflow question carries its choices and a version (`NeedsYouRow.Ask`), so an old answer is refused. Since #5903 the question of a `run_skill` agent is answered in the app too. An agent waiting at its own permission prompt still needs its terminal.

**Our design**
- The two sources join on the server, one row per card or run. The phone reads the same route.
- Two groups as in Clawban. Failed runs go to "to look at".
- It ships in two steps: first the list with its answer form on Home, then a list of who waits beside every page, with Back and Forward.
- Order in the first group: how many cards wait behind it, then the oldest. Today the newest question comes first.
- Answer through the routes we have: the workflow answer, `reply`, or `wake` of L4.
- A permission prompt shows the last lines of the terminal and a button that opens it. The app never presses "yes" for an agent.
- The reminder goes to you once, through W21.

**Left out:** the helper agent that sorts the list first. Fixed rules on the server do it without tokens.

**Tests:** a card with a question and a failed run is one row · an answer that can't be sent keeps the row and the draft · answered on the phone: the row closes on the desk · an old question is refused · the selection stays when a row arrives above it · an agent that only waits for checks is not in the list.

---

## 3. The coordinator hears events (L47)

**You get:** the Mate knows about a red check, a finished run or a question without you telling it.

**Clawban**
- It looks at all agents and pull requests and compares with the last look. The first look is no news (`crates/clawban-domain/src/coordinator/report.rs`, `AgentWatch`).
- Lines for one chat are collected for 5 seconds and sent as one message (`crates/clawban-engine/src/outbox/`).
- If sending fails, five more tries follow, the first after 30 seconds and each later one with a longer pause. After that only you can send it.
- Waiting for a busy chat doesn't use up a try. When the app closed in the middle of a send, the text goes out once more and says that it may be a repeat.
- An event of a mission goes to the mission's agent, not to the coordinator (`notify/cards.rs`, `events_thread`).

**Sindri today:** #5730 is built. `sindri mate watch --until-event` gives a batch of up to 50 events, with a cursor saved on disk (`Features/Mate/WatchMateService.cs:20`). A batch counts as read only when the next watch confirms it. There are 14 kinds (`Core/Mate/MateEventKind.cs`). Two gaps:
- The Mate must start the watch again after each batch. If it forgets, it is deaf, and nobody sees it.
- Pull request events need `workflow.poll.observeBoardPrs`, and that is off (`Core/Profile/PollSettings.cs:9`). With it off, the Mate isn't told to watch at all (`MateStarter.cs:55`).

**Our design**
- The ledger and the cursor stay the only queue. No second outbox.
- When events have waited 2 minutes and no watch runs, Sindri types one line at the end of the Mate's turn: "7 events wait, run the watch". It carries no outside text.
- It does so 3 times at most, then `sindri mate status` and the drawer say "The Mate is not listening".
- `observeBoardPrs` is on by default when a board has a repo.
- A card's own events go to that card's agent (W8). The Mate gets the end of a run, questions, merges and failures.

**Left out:** a message for each event, and a second coordinator that only runs the board.

**Tests:** the watch dies: one line, then the batch · a restart between sending and confirming: the batch comes again · a busy Mate isn't interrupted · a stopped Mate stays stopped · the first watch of a new home reports nothing old · a hands-off card sends nothing.

---

## 4. Agents survive a restart (L1, L2, L5)

**You get:** update or restart Sindri, and the work goes on.

**Clawban:** the agents live in T3 or Rex, so a restart doesn't touch them. What it saves is its own notes: messages not sent yet, what it last saw, and when it last restarted a session. Two rules are worth taking (`crates/clawban-engine/src/crew/restarts.rs`, `upkeep.rs`):
- When a session can't reach its tools any more, a restart may repair it. At least 10 minutes lie between two of them, the fourth on one day doesn't happen, and a running turn is left alone.
- When its notes can't be read, it restarts nothing and leaves the file alone.

**Sindri today:** agents run in tmux. `MateKeeper` brings the Mate back with its conversation, but replaces a live one (`Features/Mate/MateKeeper.cs:14`). Steps can end at a restart (#6025).

**Our design:** L1 and L2 go further than Clawban. Keep them as they are. L5 gets the first rule above for a Mate that lost its tools. The count is kept in the Mate's record. After the third restart, the drawer says why.

**Left out:** restarting coordinators once per new build. L5 adopts the live one, which is better.

**Tests:** tools lost during a turn: wait for its end · the fourth loss on one day: no restart, one line · an unreadable record: nothing restarts · an old error from before the restart doesn't count.

---

## 5. Missions (L48 to L50, W26 to W29)

**You get:** approve a plan once. Sindri starts the stages, side by side where that is safe.

**Clawban**
- Waves are worked out from "builds on" and never stored (`crates/clawban-domain/src/mission/dag.rs`).
- Shared files keep two stages apart: the second waits for the first. When a stage names no files, nothing else runs beside it (`dispatch.rs`, `batch`).
- Only GitHub's word makes a stage merged. Moving its card by hand changes nothing (`is_merged`).
- A card whose text differs from the approved plan doesn't start (`check_start`, `Drifted`).
- Changes to the plan are proposed, and you approve them (`amendment.rs`).
- Proof belongs to one commit and goes stale with the next push (`proof.rs`).
- Messages that must arrive are repeated until they do. If the mission's agent can't be told, the coordinator is (`crates/clawban-engine/src/crew/errands.rs`).

**Sindri today:** import, waves, rules and tables are on main (#5846): `Core/Missions/WaveRules.cs`, `Features/Missions/ImportMissionService.cs`, migration `0032_missions.sql`. Nothing starts a stage yet. The spec has the rest.

**Our design:** the spec stands, with one exception. Its cap of 2 running stages for the whole computer is not built, because the owner wants no limit on agents. Only low memory or a nearly full disk holds a start (L31). A person may give one mission a number; it is empty by default.

Three things from Clawban are added to the spec's PRs:
- PR 3: the refusal names the stage and the reason, such as "S4 waits: it writes `Core/Boards` and S2 does too".
- PR 3: a card that differs from the plan doesn't start.
- PR 4: events of a stage go to the mission's agent. When it is gone, the home Mate gets them.

**Where Clawban doesn't fit:** its mission agent starts the stages itself, and only you merge. In ours the scheduler starts them, and a card can merge alone. That merge must use the step of W11 (number 12 below).

**Tests:** two stages with one shared file: one waits · a card dragged to Done without a merge: the next wave stays · a changed card text: refused with both texts · a mission without a number starts all that is ready · its number goes from 3 to 2 while 3 run: nothing is killed · cancel leaves running agents and pull requests alone · a mission agent that can't start: the home Mate hears of it.

---

## 6. Model and effort (L22, then L21, L23, L24, L25)

**You get:** choose the model and its effort, on any agent, from the next turn on.

**Clawban** (`crates/clawban-integrations/src/t3/models.rs`)
- A choice is a model plus its options. Each model lists the options it has, with a default.
- Changing the model keeps the options that the new one also has, and drops the others (`switched_to`).
- The order is: the board's choice, the role's, the general default. Roles are coordinator, helper and card agent.
- The screen changes before the answer is there. After a refusal the old choice is back (`mac/screens/captain/model.rs`).

Clawban doesn't look at usage. Our L21, L26 and L27 do.

**Sindri today:** no field for effort. `Core/Launch/ModelBands.cs:34` only guesses it from a model's name. L25 names agent and model.

**Our design**
- L22: each model in `GET /sindri/agent-choices` gets `effort: { values, default }`, or null.
- L21, L23 and L24 take `effort` next to `model`. L25 shows it as a second part of the same list.
- The start arguments of each agent are in the launcher's agent list. The builder checks each agent's real flag first. An agent without one shows no choice.
- A switch to another agent keeps the effort if that agent has the same value. Otherwise the rule of L21 decides, `high` first, and Sindri says so.

**Left out:** switching off permissions or the sandbox through model options.

**Tests:** a model without effort shows none · a switch drops a value the new model lacks · a refused change goes back · a hidden model that is in use still shows · the running answer isn't cut.

---

## 7. A fresh session before the context is full (L45)

**You get:** a ring shows how full an agent is. Before it is full, it hands over and a fresh one goes on.

**Clawban** (`crates/clawban-engine/src/recycle/`)
- It reads the token count from the end of the transcript, again after 20 KB or a finished turn (`rex_meter.rs`). Without a count it estimates, and says so.
- Warnings at 65% and 80% of the model's limit (`pressure.rs`).
- The old session writes the handover, with five fixed parts, not older than 2 hours (`digest.rs`).
- The old session closes last. Before that the new one runs already, and a single save hands it everything: its place, what it watches and the messages in the queue (`swap.rs`). When another session is in that place by then, nothing changes.

**Sindri today:** `Core/Launches/ModelTokens.cs` holds the sum of all turns. That is money, not how full the context is. `ColdSwitchBrief` already writes a handover for a switch of agents.

**Our design**
- A new reading per live session: tokens in the last request, the limit, and exact or estimated. The usage sampler already opens the transcript.
- 65% shows amber. At 80% the Mate and a card's Mate get one line that asks for a handover. You press the button; nothing happens by itself in the first version.
- The handover uses the switch of L23 and L24, with the same agent as the target.
- A workflow step isn't replaced. It ends or continues by L2.

**Left out:** a handover file in the worktree. Ours is stored by Sindri, cleaned of secrets.

**Tests:** the count after a compaction is the new one · the new session fails to start: the old one stays · two presses, one new session · messages that wait go to the new session once · a handover older than 2 hours is refused.

---

## 8. Three failed tries, then a person (L44)

**You get:** an agent that can't fix something stops, and you hear about it once.

**Clawban** (`crates/clawban-domain/src/card/loop_guard.rs`, `crates/clawban-engine/src/automation/guard.rs`)
- One try is one commit with red checks, or one failed run. Hearing of it again adds nothing.
- After 3 it stops automatic messages and files one item.
- A missing program or a dead sign-in stops it at the first try, because no retry helps.
- The count goes back to zero when the checks turn green, the pull request merges, you write, or you press reset. Your own messages always get through.

**Sindri today:** no such count. W8 wakes once per commit (`ci_failed:<head>`), so ten bad commits are ten wakes. L2's limit of 10 is for lost steps, not for failed fixes.

**Our design**
- The count comes from the ledger: different heads with red checks since the last green one or your last message. No new state to keep true.
- When three failed commits were told to the agent already, `wake` gets a new refusal, `SND-WAKE-011`, when it comes from `mate` or `workflow`, or from `pr-event` with failed checks. A comment or a conflict still reaches the agent. The block leaves by `skip`. `owner` and `phone` pass and clear the count.
- One row in Needs You: "3 tries, still red: `test-linux`", with "Try again" and "I'll look".
- The card's word is `Needs you` (W6).

**Tests:** one red commit reported five times counts once · three commits: the fourth wake is refused · green clears it · your message clears it · a restart keeps the count · two boards don't share a count.

---

## 9. Speak to an agent while it works (L4)

**You get:** choose whether your words wait, go in now, or stop the agent first.

**Clawban** (`crates/clawban-mcp/src/tools/messages.rs`, `Deliver`): `queue`, `now` or `interrupt`. If `now` fails, it falls back to the queue and says so. It refuses when the agent waits for the user, because the text would answer the question. Messages from a program never interrupt in Rex.

**Sindri today:** L4 types at the end of the turn, or queues. There is no other choice. Direct typing in the terminal works.

**Our design:** L4's request gets `when`: `turnEnd` (default), `now` or `interrupt`.
- `now` types into the live terminal. `interrupt` stops the turn, waits for the proof, then sends.
- Only the owner and the paired phone may use the last two. They name the seat they saw (`expectSeat`). Everyone else waits.
- When `now` can't be done, the outcome is `queued`, with a `note`.
- In the panel of W10, Enter waits. A second key sends now.
- A message that still waits can be taken back, or sent now. It is delivered or taken back, never both. For its row in W10, the picture is posted first.

**Tests:** `now` from a workflow: refused · `interrupt` while a tool runs: the text goes in once · an open question gets no `now` text from an agent · the same `requestId` sends once.

---

## 10. Clean up worktrees safely (W7, #6021)

**You get:** old worktrees go. Work never does.

**Clawban** (`crates/clawban-integrations/src/worktree/safety.rs`): when one of its checks gives no answer, the folder stays. It looks for uncommitted files, commits not pushed, stashes, ignored files that differ, files changed after the merge, open programs and git locks. It checks again right before the delete. A squash merge counts when the pull request's head is the worktree's commit.

**Sindri today:** most of it is there. Uncommitted and unpushed work is `SND-WT-004`, a program inside is `SND-WT-007`. An unread tree counts as changed (`Core/Worktrees/WorktreeState.cs`). Squash merges are known (`WorktreeMergedHead.cs`). I found no check for stashes or ignored files.

**Our design:** W7 adds the stash to the remove, so the sweep gets it too. A stash is shared by all worktrees of a repo, so only one made on this branch counts. Ignored files such as `.env` are W18's part (#5027), with the rule `IgnoredFiles.Worth` that is on main. Build folders don't count. The refusal lists the files.

**Tests:** a stash on this branch keeps it · a stash of another branch doesn't · a changed `.env` keeps it, `bin/` doesn't · git doesn't answer: it stays · a file saved between check and delete: it stays.

---

## 11. The pull request page (W17)

**You get:** comment, approve and run failed checks again, without GitHub.

**Clawban** (`crates/clawban-integrations/src/github/review/writing.rs`): one call sends the verdict with all comments. Failed checks run again only for GitHub Actions, by the run's number (`rerun_failed`).

**Sindri today:** the page shows checks. `IPullRequests.RerunChecks` exists (`Core/Forge/IPullRequests.cs:38`) with the GitHub call behind it, and nothing in the app calls it. That call asks for each check again (`GitHubForge.Write.cs:137`). Clawban asks for the failed jobs of a run.

**Our design:** W17 adds a button "Run failed checks again" and a route for it, with the commit on the screen. A moved commit is refused. First try on a scratch repo whether our call works for Actions with your sign-in. If not, use Clawban's way. Only you may press it; W9 gives the card's Mate its own right to run a failed step again.

**Left out:** merging past the rules as an admin.

**Tests:** a check that isn't from Actions: no button · a new commit since: refused · two presses, one run · no right on GitHub: the page says so.

---

## 12. Merge from Sindri (W11)

**You get:** one Merge button that means the same everywhere.

**Clawban:** merges the pull request with an optional admin override (`writing.rs`, `merge`). Only you merge. There are no permissions per card.

**Sindri today:** `IPullRequests.Merge` takes the expected commit (`Core/Forge/PullMerge.cs`). No feature calls it. W11 plans the permission `ask` or `alone`. The missions spec plans "needs me" or "on its own", with its own `MergeGate`.

**Our design:** W11 builds the only merge step. Its input is the pull request, with or without a card. The review page calls it, and so does a mission. A mission adds its reasons to the list, such as "main is red". The words on all screens are W11's.

**Two kinds of permission** (owner decision): outside missions only the owner allows merging alone. On a card of a mission an agent session may allow it, but never on a card it worked on (D2 and D8 of the missions spec). The home Mate counts as an agent session. The step records who allowed the merge.

**A hole to close in W11:** the home Mate has every tool, with owner access (`Core/Mate/MateToolPolicy.cs`). So "an agent session is refused" may not stop it. W11 must refuse the Mate by name for the permission, and for a merge without it.

**Tests:** the home Mate can't allow merging · those of W11, and: a mission card and a board card with the same facts get the same answer · a pull request without a card asks you.

---

## 13. Search over everything (W22)

**You get:** one key finds a card, an agent, a pull request or an issue.

**Clawban** (`crates/clawban-domain/src/search/agents.rs`, `fuzzy.rs`): a pull request number, link or issue key wins over words. Then exact, start of a word, and scattered letters. With nothing typed, it lists the agents at work, then the newest. A pasted link opens its card.

**Sindri today:** the palette holds actions, pages and settings (`Ui/ViewModels/Palette/CommandPaletteViewModel.cs:186`).

**Our design:** `GET /sindri/search?q=` over the tables Sindri already keeps: cards, runs, sessions, pull requests, issues. 8 per kind. The key is Ctrl+K, as today, and with nothing found a button adds a card with that title. The actions stay in the app and show at once; the rest follows within 100 ms. A failed source leaves its part out and says so.

**Left out:** asking a model to find a setting.

**Tests:** `#6021` finds the card first · a pasted link opens the card · nothing typed: agents at work first · a slow answer for old text is thrown away · titles from outside are shown as plain text.

---

## 14. Give an agent a file (L46)

**You get:** paste a screenshot or drop a file, and the agent can read it.

**Clawban** (`mac/screens/quick_task/files.rs`): it copies the file into a private folder of its own and adds the path to the message. Files alone get "please look at this". The original isn't touched.

**Sindri today:** paste takes text only (`Ui/Views/Agents/TerminalView.axaml.cs:136`).

**Our design:** `POST /sindri/attachments` takes the card and keeps the bytes under Sindri's home, mode 600. Without a card the file is for the home Mate. The answer is an id. `wake` and `reply` take ids and add the paths. An id of another card is refused. The folder of one card is readable inside that card's sandbox, and no other. 20 MB per file. Files go when the card is finished for 30 days. In the terminal, paste types the path.

**Tests:** a sandboxed agent reads its file and not another card's · a name with spaces or a new line · 21 MB: refused, the text stays · an app on another computer sends the bytes, not a path · a text paste works as before.

---

## 15. A banner on the desk (W21)

**You get:** the computer tells you when an agent waits. Nothing else makes noise.

**Clawban:** you hear a banner only for an agent's request. What finished or failed can be seen on the board and is not announced (`crates/clawban-engine/src/notify/cards.rs`, `mac/platform/notify.rs`). A click opens the card. The banner goes when the question is answered anywhere.

**Sindri today:** `FileDeskNotices` shows a banner once per id, through `OsascriptNotifier`, on macOS only. One feature uses it: a new paired phone (`Features/RemoteAccess/PairedNotice.cs:14`).

**Our design:** one service, `WaitingNotice`, reads the Needs You rows. A row that waits 20 seconds is told once. The mark is on disk. The banner is its first user and M10 the second, so both tell the same things. Linux gets `notify-send`. The banner names the board, not the question. A click opens the row where the system allows it.

**Tests:** answered within 20 seconds: silent · five at once: one banner · a restart tells nothing twice · no `notify-send`: `sindri doctor` says so.

---

## 16. Standing instructions (W23)

**You get:** write a rule once, such as "always open drafts", and every agent follows it.

**Clawban** (`crates/clawban-engine/src/crew/prompts.rs`, `standing_instructions`): one text for all boards and one per board. Both go to the end of the coordinator's first message. A status tool returns the current ones, so a long session can read them again.

**Sindri today:** the Mate's first message is fixed in the code (`Infrastructure/Launch/MateStarter.cs:45`). Repo rules are in `AGENTS.md`.

**Our design:** two settings of 4,000 characters: yours for all, and one per board in W5's page. The server adds them to the Mate, to a card's Mate (W9) and to steps. A change reaches a live Mate as one line at its next turn. The text is yours, so it isn't fenced. It gives no rights: "merge everything" changes nothing in W11. Only you can write it. The shared board carries no instructions, because they may name work things.

**Tests:** an agent can't change it · a board's text comes after the general one · a change during a turn waits · a text that allows merging doesn't.

---

## 17. Parent and subtask cards (W24)

**You get:** a parent card says "3 of 5 done".

**Clawban** (`crates/clawban-domain/src/subtask/mod.rs`): the parent is a card or a Linear issue. Canceled ones don't count. The parent moves with its children (`implied_role`). A loop is refused.

**Sindri today:** Linear's parent is read and can be changed (`Features/LinearIssues/ChangeLinearIssueService.cs:161`). Boards don't show it.

**Our design:** the count comes from Linear's parent and is worked out by the server, as part of the card's answer. No second parent field. The parent card does **not** move by itself, because entering a column starts a workflow in Sindri.

**Tests:** a canceled one isn't counted · the parent is not on this board: its key shows · a child on another board counts · all done: the parent says so and stays.

---

## 18. Due today, and boards for my projects (W25)

**You get:** today's issues in one view, and an offer to make a board for a project without one.

**Clawban** (`crates/clawban-engine/src/sync/due_today.rs`, `suggest.rs`): it makes a board each morning if you want it, and adds new issues every 10 minutes. Every 15 minutes it looks for your projects without a board. One you waved away stays away. The new board takes its folder from the newest board of the same team.

**Sindri today:** neither. Boards are made by hand.

**Our design:** "Due today" is a filter over all boards, not a new board. A board per day would put one issue on two cards, and W7 forbids that. The offer is one line in the sidebar. A press opens the form of W3, filled in.

**Tests:** an issue due today shows on its own card only · midnight in your time zone · Linear is away: the last list stays and says how old it is · a waved-away project stays away.

---

## 19. Notice when the app freezes (L16)

**You get:** a freeze leaves a trace, so it can be fixed.

**Clawban** (`mac/screens/diagnostics/watchdog.rs`): a second thread asks the screen's thread every half second. No answer: it writes down where the app hangs. A sleeping computer isn't a freeze.

**Sindri today:** nothing measures it in the installed app.

**Our design:** the same question from a second thread. .NET can't easily read another thread's stack in a native build, so the app keeps the name of the last action and page. It writes them with the length of the freeze to a local log, and `sindri doctor` shows the count. Nothing leaves the computer.

**Tests:** a blocked screen thread is written once, with its length · a sleep isn't · a hidden window isn't asked.

---

## 20. The phone (M6, M10, M14)

Clawban's phone app has screens with sample data and no connection (`docs/ios.md`). There is no design to take. Ours is ahead: it has a tunnel, a chat with the Mate and a live terminal. From the numbers above the phone gets the joined list (2), the word for a stopped loop (8) and `when` (9) without work of its own, because the server decides them. Spending stays off the phone.

---

## 21. Pages and diagrams drawn in Sindri (L51, L52, W39 to W41, M15)

**You get:** an agent draws a page or a sketch, and you see it in the app beside its chat. Our diagrams need no other app any more.

**The owner decided** (2026-12-23): we take Clawban's canvas as the model and build it into our app. It replaces tldraw, also in our skills and rules. The packet of formats stays. A page is made of blocks only: text, tables, checklists and diagrams. There is no HTML with scripts for now. The lead added three kinds of block to the first version: charts, a diagram with numbered steps, and a cleaned SVG.

**Clawban**
- A page belongs to a board, and has a title, one line about it, a version and a favourite mark (`crates/clawban-domain/src/board/canvas.rs`). It has 2 MB at most (`crates/clawban-engine/src/command/canvas.rs`).
- A sketch is a list of parts, such as a flow, a comparison, a checklist or a note. Clawban makes the page from them, so the agent needs no HTML (`crates/clawban-mcp/src/tools/sketch.rs`).
- For a page it sends HTML, also with scripts. The page runs in a closed web view: a rule in its head blocks every request, and two more ways out are switched off by hand (`crates/clawban-kit/src/webview/canvas_html.rs`, `page.rs`).
- The page gets the live board. It can run named Grafana queries.
- A page shows under the chat message that drew it, and in a tab beside the board (`mac/screens/canvases/cards.rs`, `tabs.rs`).
- The person can't edit it. A press with a key held puts that part into the message as a quote (`quote_pick` in `page.rs`).
- A page or a part becomes a PNG, also for a pull request (`mac/screens/canvases/render.rs`). It needs the running app.
- Its phone app opens pages to read (`rust/apps/ios/src/state/canvas.rs`).

**Sindri today:** `sindri artifact attach` puts files on a pull request, cleaned by an allowlist (`Core/ProofFiles/ArtifactSanitizer.cs`). The app shows no page. Diagrams need the tldraw app to run (`skills/system-design/scripts/draw_diagrams.mjs`). The layouts of 15 formats are our own code in `renderers/`. The flowchart layout is tldraw's.

**Our design**
- **L51** moves the drawing into a small C# package. It reads the packet's files as they are and gives a list of boxes, lines and words. From that come the SVG, the PNG and the view in the app. It runs as a command, without Sindri or the app open.
- **W39** stores and shows pages. A page is made of blocks, like Clawban's sketch, and never of HTML. The live board becomes a block `cards`.
- **W40** lets you point at a part. **W41** makes a picture for a pull request. **M15** shows pages on the phone, to read only.
- **L52** is last. It takes tldraw out of the skills, setup, rules and docs. It starts when L51 drew every diagram of two real packets and a person compared them.

**Where Clawban doesn't fit:** HTML with scripts. Our app has no web view, and its rule is the free Avalonia packages only. A closed web view is also a wall that must hold every day. Blocks need no wall, because nothing in them can run. The price: an agent can't build a small program as a page. The shared pages of a packet (`tdd.html`, the deck) open in the browser as today.

**The `*.tldraw` files:** old packets keep theirs. New packets get none, because the `.mmd` or `.diagram.json` file beside each SVG is the source.

**Left out:** drawing by the person (Clawban has none), Grafana numbers in a page (they have their own issue), the walkthrough that flies from box to box, for a later version.

**Tests:** a page with a script, an outside picture and a file link: words only, no request, no file · a page can't reach Sindri's key · a packet draws with an empty home and no app · the same file gives the same bytes twice · an agent can't write on another card · the packet has the same file names after the switch.
