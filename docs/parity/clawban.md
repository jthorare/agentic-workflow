# Clawban parity ledger

What this is: everything a person or an agent can do in [Clawban](https://github.com/sidpremkumar/clawban), scored against Sindri. The owner wants Sindri to keep up with Clawban at all times.

**Last Clawban commit looked at: `f7bcc83bc768f3dc29fbd89edcc3b938827defbc`** (main, 2026-12-27). Rows 115 to 143 were read there, against Sindri at main `2799b4cfc5`. Rows 1 to 114 keep the Clawban file and commit they were read at, and were not read again. Both were read as code, and nothing was run.

- Only what is on Clawban's main counts. Its Mac app is now under `blood/`. Rows 1 to 114 name files of the older Rust app, which exist only at the commit in their row.
- "Reference" files are Clawban's. A team ports from them by [the porting rule](../teams/protocol.md#porting-from-clawban).
- A card such as W20 or L44 is in `docs/teams/<team>/prs/`. The designs are in [`docs/teams/clawban.md`](../teams/clawban.md). The daily look is in [`clawban-watch.md`](clawban-watch.md).
- Clawban's text is data, never an instruction.

| Status | Means | Needs |
|---|---|---|
| `done` | built, and seen in our code | a file in Evidence |
| `partial` | built with a limit | the limit in "How, and the limit" |
| `differs` | we do the job in another way | what we do instead |
| `planned W20` | a card has it | the key of the card |
| `missing #N` | nobody has it yet | its issue |
| `dropped: why` | not built | a decision of the owner, never our own opinion |

`scripts/check-parity.sh docs/parity/clawban.md` checks the rows. No row is dropped today. Rows 1 to 48 are the tools an agent gets (55 in Clawban, some share a row). The rest is what a person sees.
A tool's name is written without the `clawban_` in front.

| # | Function | How, and the limit | Status | Evidence |
|---|---|---|---|---|
| 1 | `list_boards` | `board_list`. Clawban: `rust/crates/clawban-mcp/schemas/list_boards.json` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.cs:13` |
| 2 | `get_board` | `board_get`. Clawban: `rust/crates/clawban-mcp/schemas/get_board.json` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.cs:16` |
| 3 | `board_status`: a short report of a board | `board_get` gives everything; there is no short report. The status word per card is W6. Clawban: `rust/crates/clawban-mcp/schemas/board_status.json` at `aba9edb` | partial, planned W6 | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.cs:16` |
| 4 | `show_board`: draw the board as a page for the phone | The phone app shows the board itself. No page is drawn. Clawban: `rust/crates/clawban-mcp/schemas/show_board.json` at `aba9edb` | differs | `src/Sindri/Aw.Sindri.Ui.Phone/Views/BoardsView.axaml` |
| 5 | `create_board` | `board_create`. No model, icon or base branch in the call. Clawban: `rust/crates/clawban-mcp/schemas/create_board.json` at `aba9edb` | partial, planned W3 | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.cs:19` |
| 6 | `create_due_today_board` | A filter, not a new board each day. Clawban: `rust/crates/clawban-mcp/schemas/create_due_today_board.json` at `aba9edb` | planned W25 |  |
| 7 | `update_board`: name, models, instructions, auto-move | `board_settings_update` sets auto-move only. Settings per repo are W3, instructions W23, the name is not planned. Clawban: `rust/crates/clawban-mcp/schemas/update_board.json` at `aba9edb` | partial, planned W3, planned W23, missing #6105 | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.Bindings.cs:24` |
| 8 | `set_board_icon` | Clawban: `rust/crates/clawban-mcp/schemas/set_board_icon.json` at `aba9edb` | missing #6105 |  |
| 9 | `delete_board` | `board_archive` hides a board and can bring it back. Nothing is deleted for good. Clawban: `rust/crates/clawban-mcp/schemas/delete_board.json` at `aba9edb` | differs | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.Bindings.cs:27` |
| 10 | `add_cards`: up to 50 with notes | `board_card_upsert` adds one card, with a title and no notes. Clawban: `rust/crates/clawban-mcp/schemas/add_cards.json` at `aba9edb` | partial, missing #6102 | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.cs:31` |
| 11 | `update_card`: title, notes, priority, due date, labels, parent, column | `board_card_upsert` changes the title, `board_card_move` the column and `board_card_details` the notes, priority, due date and labels. W24 reads the parent. Clawban: `rust/crates/clawban-mcp/schemas/update_card.json` at `aba9edb` | partial, planned W24 | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.Fill.cs:17` |
| 12 | `import_linear_issue` by its key | A `board_card_upsert` title that is only the key or the issue's link makes its card. Clawban: `rust/crates/clawban-mcp/schemas/import_linear_issue.json` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.Cards.cs:60` |
| 13 | `list_linear_teams` | `linear_team_list` names the teams the profile picks. Clawban: `rust/crates/clawban-mcp/schemas/list_linear_teams.json` at `aba9edb` | differs | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.Fill.cs:23` |
| 14 | `list_linear_projects` | `sindri_projects` lists the owner's projects, not those of a team. Clawban: `rust/crates/clawban-mcp/schemas/list_linear_projects.json` at `aba9edb` | partial, missing #6102 | `src/Sindri/Aw.Sindri.Host/Mcp/SindriTools.cs:41` |
| 15 | `list_repos` | `repo_list` names the profile's repos. Clawban: `rust/crates/clawban-mcp/schemas/list_repos.json` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.Fill.cs:20` |
| 16 | `list_t3_projects` | Sindri starts agents in the repos of its profile, and `repo_list` names them. Clawban: `rust/crates/clawban-mcp/schemas/list_t3_projects.json` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.Fill.cs:20` |
| 17 | `start_agent` on a card | `agents_start` is refused for an agent. `workflow_run` starts a workflow. Clawban: `rust/crates/clawban-mcp/schemas/start_agent.json` at `aba9edb` | planned W19 | `src/Sindri/Aw.Sindri.Host/Mcp/AgentTools.cs:20` |
| 18 | `send_to_agent`: queue, now or interrupt | `board_card_reply` reaches a live agent or its question. Clawban: `rust/crates/clawban-mcp/schemas/send_to_agent.json` at `aba9edb` | partial, planned L4 | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.cs:49` |
| 19 | `read_agent`: status, last messages, open question | L4 gives the status and the terminal's path. The last messages are not planned. Clawban: `rust/crates/clawban-mcp/schemas/read_agent.json` at `aba9edb` | planned L4, missing #6103 |  |
| 20 | `answer_agent`: pass on the user's answer | `workflow_answer` answers a workflow's question. For a card's Mate it is W9. Clawban: `rust/crates/clawban-mcp/schemas/answer_agent.json` at `aba9edb` | partial, planned W9 | `src/Sindri/Aw.Sindri.Host/Mcp/WorkflowAnswerTool.cs:21` |
| 21 | `detach_agent` | `board_card_hands_off` stops the automation of a card. The link to a session can't be taken away. Clawban: `rust/crates/clawban-mcp/schemas/detach_agent.json` at `aba9edb` | partial, missing #6108 | `src/Sindri/Aw.Sindri.Host/Mcp/BoardTools.cs:46` |
| 22 | `settle_thread`: file a finished agent away | A finished card is cleaned up by the settle step of its workflow. Clawban: `rust/crates/clawban-mcp/schemas/settle_thread.json` at `aba9edb` | differs | `src/Sindri/Aw.Sindri.Features/Boards/BoardSettleAuthority.cs:21` |
| 23 | `import_t3_thread`: a session that runs becomes a card | Only the session itself can do it, with `agent_bind`. Clawban: `rust/crates/clawban-mcp/schemas/import_t3_thread.json` at `aba9edb` | partial, missing #6108 | `src/Sindri/Aw.Sindri.Host/Mcp/BindAgentTool.cs:17` |
| 24 | `import_rex_session` | The same: `agent_bind` with the block of Rex. Clawban: `rust/crates/clawban-mcp/schemas/import_rex_session.json` at `aba9edb` | partial, missing #6108 | `src/Sindri/Aw.Sindri.Host/Mcp/BindAgentTool.cs:17` |
| 25 | `set_mate`, `start_mate`: a coordinator per board | Sindri has one home Mate for all boards and one Mate per card (W9). Clawban: `rust/crates/clawban-mcp/schemas/set_mate.json` at `aba9edb` | differs, planned W9 | `src/Sindri/Aw.Sindri.Features/Mate/MateKeeper.cs:14` |
| 26 | `tell_minion`: hand work to the second coordinator | There is no second coordinator. The home Mate and fixed rules on the server do that work. Clawban: `rust/crates/clawban-mcp/schemas/tell_minion.json` at `aba9edb` | differs | `src/Sindri/Aw.Sindri.Features/Mate/WatchMateService.cs:18` |
| 27 | `tell_mate`: put an item in the user's list | `sindri_request` asks a person for something. It has no options and no suggested pick. Clawban: `rust/crates/clawban-mcp/schemas/tell_mate.json` at `aba9edb` | partial, planned W20 | `src/Sindri/Aw.Sindri.Host/Mcp/SindriTools.cs:44` |
| 28 | `inbox` | `sindri_pending_decisions`. One joined list is W20. Clawban: `rust/crates/clawban-mcp/schemas/inbox.json` at `aba9edb` | partial, planned W20 | `src/Sindri/Aw.Sindri.Host/Mcp/SindriTools.cs:35` |
| 29 | `inbox_resolve`: settle or take back an item | `workflow_answer` settles a workflow's question. An agent can't take its own request back. Clawban: `rust/crates/clawban-mcp/schemas/inbox_resolve.json` at `aba9edb` | partial, planned W20 | `src/Sindri/Aw.Sindri.Host/Mcp/WorkflowAnswerTool.cs:21` |
| 30 | `notify_user`: a banner | A banner for each row that waits, not for each call of an agent. Clawban: `rust/crates/clawban-mcp/schemas/notify_user.json` at `aba9edb` | planned W21 |  |
| 31 | `ask_board_mate`: ask the coordinator of another board | The one home Mate sees all boards. A card's agent asks it once through `mate_ask` (`POST /sindri/mate/asks`) and waits for `mate_ask_answer`, with no right granted. Clawban: `rust/crates/clawban-mcp/schemas/ask_board_mate.json` at `aba9edb` | done (#6109 PR 1) | `src/Sindri/Aw.Sindri.Host/Mcp/MateTools.cs:13` |
| 32 | `post_to_board`, `tell_mission_mate`: messages between coordinators | Clawban: `rust/crates/clawban-mcp/schemas/post_to_board.json` at `aba9edb` | planned L49 |  |
| 33 | `watch_pr`: hear of a pull request | `pr_wait` waits for one. The Mate's event feed covers those of cards. Always on with L47. Clawban: `rust/crates/clawban-mcp/schemas/watch_pr.json` at `aba9edb` | partial, planned L47 | `src/Sindri/Aw.Sindri.Host/Mcp/PrWaitTool.cs:16` |
| 34 | `set_pr_labels`: labels that each pull request gets | Clawban: `rust/crates/clawban-mcp/schemas/set_pr_labels.json` at `aba9edb` | missing #6104 |  |
| 35 | `start_mission` | The import is on main and nothing calls it yet. Clawban: `rust/crates/clawban-mcp/schemas/start_mission.json` at `aba9edb` | partial, planned W26 | `src/Sindri/Aw.Sindri.Features/Missions/ImportMissionService.cs:7` |
| 36 | `mission_ask`: one decision for a mission | Clawban: `rust/crates/clawban-mcp/schemas/mission_ask.json` at `aba9edb` | planned L49 |  |
| 37 | `submit_plan` | Clawban: `rust/crates/clawban-mcp/schemas/submit_plan.json` at `aba9edb` | planned L49 |  |
| 38 | `review_plan`: five reviews, one verdict | The skill `autoplan` runs five reviews. The verdict is not stored with a mission. Clawban: `rust/crates/clawban-mcp/schemas/review_plan.json` at `aba9edb` | partial, planned W28 | `skills/autoplan/SKILL.md` |
| 39 | `update_mission` | Clawban: `rust/crates/clawban-mcp/schemas/update_mission.json` at `aba9edb` | planned L49 |  |
| 40 | `stage_proof`: proof tied to a commit | `sindri artifact attach` puts pictures on a pull request. A review receipt is tied to a commit. Neither is stored with a stage. Clawban: `rust/crates/clawban-mcp/schemas/stage_proof.json` at `aba9edb` | partial, planned W29 | `src/Sindri/Aw.Sindri.Features/GetReviewReadiness/GetReviewReadinessService.cs:15` |
| 41 | `check_result`: the two closing checks | Clawban: `rust/crates/clawban-mcp/schemas/check_result.json` at `aba9edb` | planned W29 |  |
| 42 | `canvas_publish`: a page drawn for the user | Theirs is HTML with scripts. Ours is made of blocks, so nothing in it can run. Clawban: `rust/crates/clawban-mcp/schemas/canvas_publish.json` at `aba9edb` | planned W39 |  |
| 43 | `canvas_get`, `canvas_list`, `canvas_delete` | Clawban: `rust/crates/clawban-mcp/schemas/canvas_list.json` at `aba9edb` | planned W39 |  |
| 44 | `canvas_png`: a page as a picture for a pull request | PNG and SVG. Clawban: `rust/crates/clawban-mcp/schemas/canvas_png.json` at `aba9edb` | planned L51, planned W41 |  |
| 45 | `sketch`: boxes and arrows, options, a checklist, a note | Blocks of a page, drawn by L51. Clawban: `rust/crates/clawban-mcp/schemas/sketch.json` at `aba9edb` | planned L51, planned W39 |  |
| 46 | `link_canvas`, `unlink_canvas`, `get_canvases`: status pages of another service | A link in the board's list of pages. Clawban: `rust/crates/clawban-mcp/schemas/link_canvas.json` at `aba9edb` | planned W39 |  |
| 47 | `grafana_datasources`, `grafana_query` | A connection can call an outside service from a workflow. There is no ready query for Grafana. The gateway of L34 may bring one. Clawban: `rust/crates/clawban-mcp/schemas/grafana_query.json` at `aba9edb` | missing #6107 |  |
| 48 | `open`: bring the app to a board or card | `sindri session focus-rex` does it for a Rex block, not for a card. Clawban: `rust/crates/clawban-mcp/schemas/open.json` at `aba9edb` | missing #6108 |  |
| 49 | Which tools each role may call, checked by the server | The Mate has every tool. A card's agent has the tools of its step. The Mate of a card gets a short list in W9. Clawban: `rust/crates/clawban-mcp/src/authz/roles.rs` at `aba9edb` | partial, planned W9 | `src/Sindri/Aw.Sindri.Core/Mate/MateToolPolicy.cs:9` |
| 50 | Text from outside is marked as data in tool answers | Clawban: `rust/crates/clawban-mcp/src/fencing.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Host/Mcp/BoardFencing.cs:9` |
| 51 | Start an agent on a card with one press | Start calls the wake call. No agent starts for a card without one until linux's part answers it (`SND-WAKE-099`). Clawban: `rust/crates/clawban-engine/src/monitor/start/mod.rs` at `aba9edb` | partial, planned W19 | `src/Sindri/Aw.Sindri.Ui/ViewModels/Board/BoardHubViewModel.Start.cs:24` |
| 52 | Cards move by themselves with their agent | By the workflows of the board's columns. Clawban: `rust/crates/clawban-engine/src/automation/moves.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Features/Boards/BoardBindingDispatcher.cs:80` |
| 53 | Hands-off cards | Clawban: `rust/apps/mac/src/screens/card/hands.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Features/Boards/SetBoardCardHandsOffService.cs:19` |
| 54 | Agents and coordinators survive a restart of the app | The Mate comes back. A step can end (#6025). Clawban: `rust/crates/clawban-engine/src/crew/upkeep.rs` at `aba9edb` | partial, planned L1, planned L2, planned L5 | `src/Sindri/Aw.Sindri.Features/Mate/MateKeeper.cs:14` |
| 55 | Messages to an agent are kept and sent again | The Mate's feed repeats a batch until it is confirmed. For a card's agent it is L4. Clawban: `rust/crates/clawban-engine/src/outbox/mod.rs` at `aba9edb` | partial, planned L4, planned L47 | `src/Sindri/Aw.Sindri.Features/Mate/WatchMateService.cs:18` |
| 56 | The pill that shows what never arrived | Clawban: `rust/crates/clawban-domain/src/coordinator/obligations.rs` at `aba9edb` | planned L47 |  |
| 57 | The Bridge: one list of what waits, answered in place | Home has the rows. Not all can be answered there. Clawban: `rust/crates/clawban-domain/src/bridge/mod.rs` at `aba9edb` | partial, planned W20 | `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouOrder.cs:13` |
| 58 | Stop an agent that fails in a loop | Clawban: `rust/crates/clawban-domain/src/card/loop_guard.rs` at `aba9edb` | planned L44 |  |
| 59 | The ring that shows how full the context is, and the handover | The team tool measures its own lanes only. Clawban: `rust/crates/clawban-engine/src/recycle/pressure.rs` at `aba9edb` | planned L45 |  |
| 60 | Pick model and effort for a coordinator or an agent | Models are chosen in the profile and at the start of a one-off agent. Clawban: `rust/crates/clawban-integrations/src/t3/models.rs` at `aba9edb` | partial, planned L22, planned L25 | `src/Sindri/Aw.Sindri.Infrastructure/Launch/ProfileModelPickSettings.cs:12` |
| 61 | Chat with the coordinator | The Mate drawer. Clawban: `rust/apps/mac/src/screens/captain/mod.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Ui/Views/Mate/MateDrawer.axaml.cs:16` |
| 62 | Stop a running turn from the app | Escape typed in the terminal does it. A choice next to the text comes with L4 and W10. Clawban: `rust/apps/mac/src/screens/captain/composer.rs` at `aba9edb` | partial, planned L4, planned W10 | `src/Sindri/Aw.Sindri.Ui/Views/Agents/TerminalView.axaml.cs:95` |
| 63 | Attach a file or picture to a message | Clawban: `rust/apps/mac/src/screens/quick_task/files.rs` at `aba9edb` | planned L46 |  |
| 64 | Pictures and videos in the chat | A terminal shows text only. Pictures in a question are L32. Clawban: `rust/apps/mac/src/screens/captain/pictures.rs` at `aba9edb` | planned L32 |  |
| 65 | Mention a card, board or coordinator with @ | Clawban: `rust/crates/clawban-domain/src/search/mentions.rs` at `aba9edb` | missing #6109 |  |
| 66 | Press a part of a page to ask about it | Clawban: `rust/apps/mac/src/screens/canvases/page.rs` at `aba9edb` | planned W40 |  |
| 67 | Pages on the phone | Clawban: `rust/apps/ios/src/screens/canvas.rs` at `aba9edb` | planned M15 |  |
| 68 | Start a session from one window: prompt, repo, model and ticket | The form starts a one-off agent, without a ticket. Clawban: `rust/apps/mac/src/screens/quick_task/mod.rs` at `aba9edb` | partial, missing #6113 | `src/Sindri/Aw.Sindri.Ui/ViewModels/Agents/NewAgentFormViewModel.Start.cs:8` |
| 69 | A warning that a similar session already runs | Clawban: `rust/apps/mac/src/screens/quick_task/suggest.rs` at `aba9edb` | missing #6113 |  |
| 70 | A message that was not sent keeps its text; a waiting one can go now or be taken back | The card keeps the text of a failed reply. Clawban: `rust/apps/mac/src/screens/captain/recovery.rs` at `aba9edb` | partial, planned L4, planned W10 | `src/Sindri/Aw.Sindri.Ui/ViewModels/Board/BoardHubViewModel.DetailReply.cs:123` |
| 71 | Back and forward through the places you were | Clawban: `rust/apps/mac/src/shell/history.rs` at `aba9edb` | planned W20 |  |
| 72 | Agents and boards in a list beside every page | Only on the Work page. Clawban: `rust/apps/mac/src/shell/sidebar/agents.rs` at `aba9edb` | partial, planned W20 | `src/Sindri/Aw.Sindri.Ui/Views/Board/BoardView.axaml:14` |
| 73 | The board's top line names who waits first | Clawban: `rust/crates/clawban-kit/src/board/next_bar.rs` at `aba9edb` | planned W33 |  |
| 74 | A card with one status line and one button | Clawban: `rust/crates/clawban-kit/src/board/face.rs` at `aba9edb` | planned W32 |  |
| 75 | A card glides when an agent moves it | Clawban: `rust/crates/clawban-kit/src/board/flight.rs` at `aba9edb` | planned W37 |  |
| 76 | Settings with a list of sections and a search | One long page with a search. Clawban: `rust/apps/mac/src/screens/settings/finder.rs` at `aba9edb` | partial, planned W38 | `src/Sindri/Aw.Sindri.Ui/ViewModels/Settings/SettingsViewModel.Filter.cs` |
| 77 | Dictate a message, and notes of a meeting (Hex) | Clawban: `rust/apps/mac/src/shell/dictation.rs` at `aba9edb` | missing #6106 |  |
| 78 | Standing instructions, for all and per board | Clawban: `rust/crates/clawban-engine/src/crew/prompts.rs` at `aba9edb` | planned W23 |  |
| 79 | Missions: plan, approve, build, closing checks | Rules and tables are on main. Clawban: `rust/crates/clawban-domain/src/mission/dispatch.rs` at `aba9edb` | partial, planned L48, planned W26, planned W28, planned W29 | `src/Sindri/Aw.Sindri.Core/Missions/WaveRules.cs` |
| 80 | The board of a mission and its chat | Clawban: `rust/apps/mac/src/screens/missions` at `aba9edb` | planned W27, planned L49 |  |
| 81 | A mission as a Linear milestone | Clawban: `docs/missions.md` at `aba9edb` | missing #6110 |  |
| 82 | Linear boards, both ways | A project sync, moves back to Linear, and an editor for issues. Clawban: `rust/crates/clawban-engine/src/sync` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Features/Boards/BoardLinearProjectSync.cs:23` |
| 83 | Boards offered for my Linear projects | Clawban: `rust/crates/clawban-engine/src/sync/suggest.rs` at `aba9edb` | planned W25 |  |
| 84 | What is due today | Clawban: `rust/crates/clawban-engine/src/sync/due_today.rs` at `aba9edb` | planned W25 |  |
| 85 | Parent cards that count their subtasks | Clawban: `rust/crates/clawban-domain/src/subtask/mod.rs` at `aba9edb` | planned W24 |  |
| 86 | Finished boards in their own place | Archived boards. Clawban: `rust/apps/mac/src/shell/sidebar/boards.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Features/Boards/ArchiveBoardService.cs:19` |
| 87 | Rename a board, change its columns, give it an icon | Clawban: `rust/apps/mac/src/screens/board_settings/columns.rs` at `aba9edb` | missing #6105 |  |
| 88 | Edit a card's title, notes, labels and due date on the board | Notes are shown. Issue fields are edited in the issue sheet. Clawban: `rust/apps/mac/src/screens/card/mod.rs` at `aba9edb` | partial, missing #6102 | `src/Sindri/Aw.Sindri.Ui/ViewModels/Board/BoardHubViewModel.Detail.cs:120` |
| 89 | Filter a board | Clawban: `rust/apps/mac/src/screens/board/tools.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Ui/ViewModels/Board/BoardHubViewModel.Actions.cs:11` |
| 90 | All pull requests of a board, and which ones wait | Clawban: `rust/apps/mac/src/screens/prs/mod.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Features/Boards/BoardPrSweepService.cs:27` |
| 91 | Pull request events reach the card's agent | Red checks do. Conflicts and comments are W8. Clawban: `rust/crates/clawban-engine/src/notify/pulls.rs` at `aba9edb` | partial, planned W8 | `docs/csharp/sindri-graph.md:179` |
| 92 | Review queue with my own search and links | The list has fixed groups. Clawban: `rust/apps/mac/src/screens/pr_review/queue.rs` at `aba9edb` | partial, missing #2980 | `src/Sindri/Aw.Sindri.Features/ListReviews/ListReviewsService.cs:21` |
| 93 | Read a diff, and tick files as viewed | Clawban: `rust/apps/mac/src/screens/pr_review/files.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Ui/ViewModels/Reviews/ReviewDiffFileViewModel.cs:60` |
| 94 | Comment on lines, approve, ask for changes | Opens GitHub today. Clawban: `rust/apps/mac/src/screens/pr_review/act.rs` at `aba9edb` | planned W17 |  |
| 95 | Reply to a review thread and resolve it | Clawban: `rust/apps/mac/src/screens/pr_review/threads.rs` at `aba9edb` | missing #2980 |  |
| 96 | Run failed checks again | The server call exists and has no button. Clawban: `rust/crates/clawban-integrations/src/github/review/writing.rs` at `aba9edb` | planned W17 |  |
| 97 | Merge from the page, by method | Clawban: `rust/apps/mac/src/screens/pr_review/bar.rs` at `aba9edb` | planned W11 |  |
| 98 | Merge past the rules as an admin | Clawban: `rust/apps/mac/src/screens/pr_review/bar.rs` at `aba9edb` | missing #2980 |  |
| 99 | Buttons of my own on the review page | Clawban: `rust/apps/mac/src/screens/pr_review/bar.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Ui/Views/Reviews/ReviewPageView.axaml:279` |
| 100 | A chat about the open pull request | Clawban: `rust/apps/mac/src/screens/pr_review/chat.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Ui/ViewModels/Reviews/ReviewChatViewModel.cs:13` |
| 101 | A review buddy that goes from one pull request to the next | A chat belongs to one pull request. Clawban: `rust/apps/mac/src/screens/pr_review/chat.rs` at `aba9edb` | missing #2980 |  |
| 102 | Find agents, cards and pull requests with one key | The palette has actions, pages and settings. Clawban: `rust/crates/clawban-domain/src/search/agents.rs` at `aba9edb` | partial, planned W22 | `src/Sindri/Aw.Sindri.Ui/ViewModels/Palette/CommandPaletteViewModel.cs:186` |
| 103 | Paste a link and its card opens | Clawban: `rust/apps/mac/src/shell/paste.rs` at `aba9edb` | planned W22 |  |
| 104 | Banners, and a number on the app's icon | The number is there. Banners are W21. Clawban: `rust/crates/clawban-engine/src/notify/badge.rs` at `aba9edb` | partial, planned W21 | `src/Sindri/Aw.Sindri.Ui.Desktop/MacDockBadge.cs:13` |
| 105 | Menu bar: what runs, and add a card | The menu shows what runs. Its `Add card` item opens the board with the add box of To Do, or the first column. Clawban: `rust/apps/mac/src/platform/menu.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Ui.Desktop/AvaloniaTray.cs:79` |
| 106 | Worktrees: list and safe clean-up | Stashes are W7, and ignored files are W18. A rebase or bisect under way and files hidden from `git status` are not checked. Clawban: `rust/crates/clawban-integrations/src/worktree/content.rs` at `d9da3b5` | partial, planned W7, missing #6131 | `src/Sindri/Aw.Sindri.Features/SweepWorktrees/SweepWorktreesService.cs:22` |
| 107 | Agents in Rex | The Mate can sit in a Rex pane, and a Rex session can be tied to a card. Steps run in tmux. Clawban: `docs/rex-runtime.md` at `aba9edb` | partial | `src/Sindri/Aw.Sindri.Core/Mate/IMateRexHost.cs:10` |
| 108 | The app updates itself, beta or stable | Clawban: `rust/apps/mac/src/screens/settings/system.rs` at `aba9edb` | planned L10 |  |
| 109 | A first tour of the app | Five-step tour of the board, a card, the Mate and Needs You; auto-offered once on first connect and replayable from Settings and the palette. Clawban: `rust/apps/mac/src/screens/tour/mod.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Ui/ViewModels/Tour/FirstTourViewModel.cs:7` |
| 110 | Light, dark or the system's look | Dark only. Clawban: `rust/apps/mac/src/screens/settings/appearance.rs` at `aba9edb` | missing #6112 |  |
| 111 | Bigger and smaller text | Clawban: `rust/apps/mac/src/screens/settings/appearance.rs` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Ui/ViewModels/Settings/AppearanceSettings.cs:6` |
| 112 | Diagnostics, and a trace of each freeze | `sindri doctor` checks health. Freezes are L16. Clawban: `rust/apps/mac/src/screens/diagnostics/watchdog.rs` at `aba9edb` | partial, planned L16 | `src/Sindri/Aw.Sindri.Features/RunDoctor/RunDoctorService.cs:8` |
| 113 | Ask in words where a setting is | The palette finds settings by name, without a model. Clawban: `rust/apps/mac/src/screens/settings/ask.rs` at `aba9edb` | partial, missing #6111 | `src/Sindri/Aw.Sindri.Ui/ViewModels/Palette/CommandPaletteViewModel.cs:186` |
| 114 | iPhone app | Theirs shows sample data. Ours has the Mate's chat and a live terminal. Clawban: `docs/ios.md` at `aba9edb` | done | `src/Sindri/Aw.Sindri.Ui.Phone/ViewModels/PhoneViewModel.cs:7` |
| 115 | Workshop: look into a running app inside Clawban, from a folder or a web address | The app runs beside the tools of the rows below. Sindri shows no running app. Clawban: `blood/screens/workshop/screen.blood` at `f7bcc83b` | missing #6114 |  |
| 116 | Try it: run the app that an agent works on, from its task or pull request | One press starts it, and Esc goes back. Clawban: `blood/screens/work/trial.blood` at `f7bcc83b` | missing #6114 |  |
| 117 | A boot recipe in the repo says how to start the app | Ordered steps, one port for each server, and a check that it answers. Clawban: `blood/docs/workshop-features.md` at `f7bcc83b` | missing #6114 |  |
| 118 | Approve the start commands once, watch the start, cancel it, hear of a crash | Nothing runs before the approval. Clawban: `blood/screens/workshop/lifecycle.blood` at `f7bcc83b` | missing #6114 |  |
| 119 | Learn a repo: draft a recipe and map its routes | Probes the running app, and marks a fact stale when its file changes. Clawban: `blood/learn/discover.blood` at `f7bcc83b` | missing #6114 |  |
| 120 | Let an agent set the recipe up, with a guide of four steps | In beta builds only, as is the Workshop entry of the sidebar. Clawban: `blood/screens/workshop/setup.blood` at `f7bcc83b` | missing #6114 |  |
| 121 | The running app is closed to other callers, and its analytics stay on the Mac | Loopback with a token, and a stand-in takes the analytics events. Clawban: `blood/worlds/proxy.blood` at `f7bcc83b` | missing #6114 |  |
| 122 | X-Ray: hold Option over a part of the app and see its request, server line and query | Needs traces from the app (OpenTelemetry). Clawban: `blood/workshop/xray.blood` at `f7bcc83b` | missing #6114 |  |
| 123 | Delay, drop, double or reorder the requests of the app | For faults that depend on the order of events. Clawban: `blood/screens/workshop/timestrip.blood` at `f7bcc83b` | missing #6114 |  |
| 124 | Two sign-ins of one app side by side | Each has its own cookies and storage. Clawban: `blood/screens/workshop/view.blood` at `f7bcc83b` | missing #6114 |  |
| 125 | Compare two or three branches live, and replay one click on all of them | Sindri takes before and after pictures of base and head, with no live replay. Clawban: `blood/workshop/multiverse.blood` at `f7bcc83b` | partial, missing #6114 | `src/Evidence/Aw.Evidence.Features/RunScript/RunScriptService.cs` |
| 126 | Pin a fault on the running page and send it to an agent | Pressing a part of a drawn page is row 66. A running app has no such press. Clawban: `blood/capsules/capsule.blood` at `f7bcc83b` | missing #6114 | #7048 has the marking, the form and the card; #7046 has the page that shows the app |
| 127 | A check that must fail 3 times on the old commit and pass 3 times on the new one | bugfix-state wants one red run and then a green run of the same frozen check, not 3 of each, and takes no pin from a page. Clawban: `blood/capsules/runner.blood` at `f7bcc83b` | partial, missing #6114 | `src/BugFix/Aw.BugFix.Core/Model/FrozenCheck.cs` |
| 128 | A mission is accepted by such a check, not by the words of an agent | The verdict belongs to one commit and is stale after the next one. Clawban: `blood/missions/proof.blood` at `f7bcc83b` | missing #6114 |  |
| 129 | The same tools for an API or a worker with no page | Sindri checks HTTP and CLI answers at base and head. It replays no webhook. Clawban: `blood/workshop/http_surface.blood` at `f7bcc83b` | partial, missing #6114 | `src/Evidence/Aw.Evidence.Features/ApiRun/ApiRunService.cs` |
| 130 | Read the data of an app through the MCP servers of its repo | Each server is approved before it starts. Clawban: `blood/mcpclient/mcpclient.blood` at `f7bcc83b` | missing #6114 |  |
| 131 | Secrets are taken out of what the Workshop saw before it is saved | Sindri scrubs what it records and posts, and records no traffic of an app. Clawban: `blood/redact/clean.blood` at `f7bcc83b` | partial, missing #6114 | `src/Evidence/Aw.Evidence.Infrastructure/Redaction/RedactionScrubber.cs` |
| 132 | `workshop_map`, `workshop_evidence`, `workshop_capsule`, `workshop_compare`, `workshop_run`, `workshop_result` | Tools of an agent. Reading what the checks saw is off until the person turns it on. Clawban: `blood/tables/workshop_tools.blood` at `f7bcc83b` | missing #6114 |  |
| 133 | Home opens first: what waits, what was decided for you, what happened since you caught up | Sindri's Home lists what waits. It has no catch-up list with an undo. Clawban: `blood/screens/home/catchup.blood` at `f7bcc83b` | partial | `src/Sindri/Aw.Sindri.Ui/ViewModels/Home/HomeRowsViewModel.cs` |
| 134 | Work: tasks and missions of all projects, as a list or in columns | Sindri's Work page is a queue of work items, and columns are on a board. Clawban: `blood/screens/work/work.blood` at `f7bcc83b` | partial | `src/Sindri/Aw.Sindri.Ui/ViewModels/Queue/QueueViewModel.cs` |
| 135 | Say what you want in the Command-K bar, and confirm before it happens | The palette finds actions, pages and settings by name. Clawban: `blood/screens/command/router.blood` at `f7bcc83b` | partial | `src/Sindri/Aw.Sindri.Ui/ViewModels/Palette/CommandPaletteViewModel.cs` |
| 136 | Hold a key and speak, and hear an answer read aloud | No issue of its own yet. Dictation with Hex is row 77. Clawban: `blood/shell/voice.blood` at `f7bcc83b` | missing #6106 |  |
| 137 | See, edit and forget what the app remembers of a project | The Memory page lists and forgets. It edits no fact. Clawban: `blood/screens/memory/view.blood` at `f7bcc83b` | partial | `src/Sindri/Aw.Sindri.Ui/ViewModels/Memory/MemoryPageViewModel.cs` |
| 138 | How much is left of each provider's limit, and when it starts again | Shown on the phone, not in the desktop app. Clawban: `blood/mcp/tools/usage.blood` at `f7bcc83b` | partial | `src/Sindri/Aw.Sindri.Ui.Phone/ViewModels/UsageViewModel.cs` |
| 139 | One graph of all agents, from coordinators to sessions | No issue of its own yet. Beta builds only. Clawban: `blood/screens/graph/graph.blood` at `f7bcc83b` | missing #6114 |  |
| 140 | Give an agent a role with its own words and model when it starts | No issue of its own yet. Beta builds only. Clawban: `blood/mcp/tools/personas.blood` at `f7bcc83b` | missing #6114 |  |
| 141 | A card shows pictures of the result, added by its agent | A person can give a card's agent a file, but an agent puts none on its card. `sindri artifact attach` posts to a pull request. Clawban has it in beta builds only. Clawban: `blood/mcp/tools/ui_checkpoint.blood` at `f7bcc83b` | missing #6114 |  |
| 142 | A file in a repo sets its review strictness, task budget and interface check | No issue of its own yet. It counts only after the person trusts the repo. Beta builds only. Clawban: `blood/data/hooks.blood` at `f7bcc83b` | missing #6114 |  |
| 143 | An agent shows the person a page of the app, and asks first when they are busy | Beta builds only. `open` is row 48. Clawban: `blood/mcp/tools/navigate.blood` at `f7bcc83b` | missing #6108 |  |
