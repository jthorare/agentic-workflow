# Seams of the work team

Version 5, 2026-12-24. Written against `main` at 451af9508d, with the merges up to fef41f835f worked in. `work` owns this file.
`linux/seams.md` comes first: it holds the wake contract, the seat of a card and the shared files table. This file adds only what `work` builds and others read.
To change a seam here: open an issue titled `[seam] <name>` with the label `team:work`.
Everything here is an agent default unless it says "owner decision".

| # | Seam | Built by | Used by |
|---|---|---|---|
| A | The status line of a card | work W6 | mac (phone board and card page), work (board, panel, sidebar) |
| B | The permission to merge | work W11 | work (card's Mate, merge step), mac (shows it) |
| C | The shared board: file format and settings | work W1, W3 | linux (runs the same board), all (improvements) |
| D | The result of a stage | work W12 | templates, the card's Mate, linux (run page may show it) |
| E | The check for public text | work W1 | all three teams may run it; `work` must |
| F | A mission and its stages | work (types and routes), W26 (the service) | work (board, review page, chat), mac (phone, later) |
| G | Who may remove a card | work | all |

## A. The status line of a card

One field on every card of `GET /sindri/boards/{board}` and `GET /sindri/board-cards/{card}`: `status`. Screens draw it and work nothing out themselves.

| Field | Type | Meaning |
|---|---|---|
| `word` | one of the words below | what the chip says |
| `tone` | `quiet`, `active`, `waiting`, `failed`, `ok` | the colour |
| `line` | text, 90 characters at most | the one small line, for example `Build · step 3 of 6 · 12 min` |
| `since` | UTC time, or null | when an agent began to work or ask, or the run ended; the screen counts the minutes from it |
| `needsYou` | boolean | true only when a person must act |
| `stage`, `step`, `steps` | text, number, number, or null | the place in the workflow |

The server takes the first row that fits:

| # | When | `word` | `tone` |
|---|---|---|---|
| 1 | hands-off | `Hands-off` | quiet |
| 2 | a question is open, or the seat is `asking` | `Needs you` | waiting |
| 3 | `recovery.state` is `needs-check` | `Needs you` | waiting |
| 4 | `recovery.state` is `reconnecting` or `continuing` | `Running` | active |
| 5 | the seat is `working` or `starting`, by a step | `Running` | active |
| 6 | the seat is `working` or `starting`, by the card's Mate | `Mate` | active |
| 7 | a run waits on something outside, such as checks, or is queued behind another run | `Waiting` | quiet |
| 8 | the card is in the last column and shipped | `Shipped` | ok |
| 9 | the card is in the last column | `Merged` when its pull request merged, else `Done` | quiet |
| 10 | the last run failed, or `recovery.state` is `failed` | `Stopped` | failed |
| 11 | anything else | `Idle` | quiet |

Row 4 uses the texts of seam 4 in `linux/seams.md`. A card in the last column is never `failed`, because rows 8 and 9 come before row 10.
Text from outside (a title, a question) in `line` goes through the same fence as the title of the card.

The words of this table are settled by W6. What the panel shows for each state of the seat is settled by W10. Both only add fields to the board routes (`status`, `setup`, `merge`, `stages`); none is renamed or removed.

## B. The permission to merge

Owner decision: a card's Mate merges on its own only where the owner allowed it for that board or card.

- Board: `merge` is `ask` (default) or `alone`. Card: `inherit` (default), `ask` or `alone`. The card wins.
- `POST /sindri/boards/{board}/merge-permission` and `POST /sindri/board-cards/merge-permission`. Class `owner`: an agent session gets `SND-AUTH-002`, except on a mission's card, through the mission's own route. A paired phone may read it, not change it.
- `POST /sindri/board-cards/merge` with `{card, pull, base, head, requestId}` is the only merge step in Sindri. A card, the review page and a mission (W29) use it. A pull request without a card always counts as `ask`. Effect `checked` (seam 5 of `linux/seams.md`): before it merges, it reads whether the pull request already merged.

Built so far: the owner's press on a card, with the pull request, base and head the app showed. Not built: a pull request without a card, drag to Done (`how`), the merge permission, the list of `reasons`, and replay by `requestId` (a repeated press answers as merged when the pull request merged at that head).

It merges when all of these hold at that moment. Otherwise it answers with the first reason, in a plain sentence:

| Code | Reason |
|---|---|
| `SND-MERGE-001` | The permission is `ask` and the call is not the owner's own press on Merge or drag to Done. |
| `SND-MERGE-002` | `head`, `base` or `pull` is not what the card has now. |
| `SND-MERGE-003` | No finished review of this head: an approval by somebody who can write to the repository (no bot), or a verified review receipt. Or changes were asked for. |
| `SND-MERGE-004` | The card has an open question. |
| `SND-MERGE-005` | Draft, conflict, checks not green, none, or none that ran to a pass, no single open pull request, or one outside the board's repository (a board without a repository merges nothing). |
| `SND-MERGE-006` | The forge's answer was lost and the pull request can't be read, so it may have merged. |
| `SND-BOARD-003` | Hands-off or removed. |

Each merge records who allowed it: the owner's press or drag, or the permission, its date and who gave it. The request says which in `how` (`press`, the default, or `drag`); it counts only on the owner's own call. Each entry of `reasons` holds `code`, `reason` and, for the review's own reasons, `details`.

Who allowed it is stored before the forge call. Only a merge that happened is replayed for the same `requestId`; a refusal is checked again. The same request means the same `card` or `pull`, `head` and `how`. When the process died after the forge merged, a retry reads that the pull request merged and answers as a merge that happened.

Owner decision: on a card of a mission, an agent session may set "on its own", but never on a card it worked on (D2 and D8 of the missions spec). The home Mate counts as an agent session and is named. Outside missions only the owner gives the permission.

Owner decision: the owner's drag to Done merges, without another question. It calls this route with the head on the screen. If a check fails, the card stays in its column with every reason, and nothing merges later by itself. A move by an agent or a workflow is never a yes. Neither is the answer of an agent session to the question before a merge: only the owner's own answer counts, in the app or on the paired phone.

Owner decision: where the permission is `alone`, the route takes a pull request out of draft itself, after all checks passed. Where it is `ask`, the route does that only after the owner's press or drag, right before the merge. A pull request marked as partly proven stays a draft.

Owner decision: a card's Mate may answer review comments on its own pull request, about any change in it.

The permission is read at the merge and never copied into a prompt as the truth.

## C. The shared board

A folder `templates/boards/<id>/`: `board.yaml`, `workflows/<slug>.yaml`, `CHANGES.md`. The full format is in `prs/pr-01.md`.
- `version` is a whole number. It grows by 1 with every change of the folder, and the merger takes the next number at the merge, as for a ledger migration.
- A place that differs per repo is written `@board.<setting>@`. Sindri replaces it when the board is applied, before the workflow is saved. The engine never sees it, so no engine change is needed.
- Settings are saved in the ledger of that computer. They never go into this repo.
- `linux` runs the same board for this repo, with its own settings.

## D. The result of a stage

`board.card.stage.finished` (`card`, `stage`, `run`, `outcome`, `values`, `by`) is public without `values`.
`GET /sindri/board-cards/{card}` gives `stages[]`: the newest result per stage. `board_card` gives the same as `stages`.
`values` holds only declared names: `design` (path or link), `approvedBy`, `branch`, `commit`, `pull`, `notProven[]`, `openPoints[]`. Each text is 2,000 characters at most.

## E. The check for public text

`sindri public check <file or folder>... [--board <id>] [--json]`: exit 0 clean, 1 hits, 2 could not check. Exit 2 stops a push, like a hit.
It prints the file, the line and the rule. It never prints the text it found.

## F. A mission and its stages

No route here is served now. The stubs that refused every call are gone, and `GET /sindri/missions` answers 404. The shape below stays the contract for the routes when they are built, with the owner-only check and its code `SND-MISSION-013`. The owner decides that with the mission import.

`GET /sindri/missions` gives `missions[]`, the newest first. `GET /sindri/missions/{id}` and every write on a mission give `mission` and `stages[]`, by wave and then by id. A field marked "may be absent" is left out when it has no value.

| `mission` field | Meaning |
|---|---|
| `id`, `repo`, `goal` | `goal` comes from the packet, so it is fenced for an agent session |
| `state` | `planning`, `to-approve`, `building`, `paused`, `replanning`, `closing-checks`, `done`, `cancelled` |
| `revision` | the plan revision in force, from 1 |
| `version` | every write sends the one it saw |
| `merged`, `total`, `needsYou` | counts of stages merged, stages, and rows that wait for the owner |
| `board` | may be absent until the approval |
| `proposedRevision` | may be absent; set while `replanning` |
| `cap` | may be absent. The mission's own limit on stages that run at once, set at import; null means no limit. |
| `redMain` | may be absent; `pull` and `check` while the base is red |

| Stage field | Meaning |
|---|---|
| `stage`, `title`, `wave`, `deps`, `attempt` | from the plan |
| `state` | `waiting`, `running`, `pr-open`, `proven`, `merged`, `held`, `failed` |
| `merge`, `suggested` | `me` or `auto` |
| `mergeSetBy`, `card`, `pull`, `why` | may be absent |

Writes: `POST .../approve`, `pause`, `resume`, `cancel` with `{version}`, `POST .../retry` with `{version, stage}`, and `PUT .../merge` with `{version, merge}` and exactly one of `stage` or `wave`. Approve accepts the first plan or the proposed revision. Resume lets a paused mission go on. Approve, resume and cancel are the owner's: an agent session, the Mate included, gets `SND-MISSION-013`. Missions are closed to a paired phone; opening reads, pause and cancel is a later change with `linux`.

## G. Who may remove a card

Owner decision: a card's own agent never removes that card (#6774). The home Mate, other agents, the owner and a paired phone may.
`POST /sindri/board-cards/archive` with `archived: true`, `sindri board card remove` and `board_card_remove` answer the card's own agent `SND-AUTH-002`. A restore is not refused. A Cursor agent, or a sandboxed Antigravity agent, isn't refused over MCP yet, because its calls don't name its launch, and neither is an Antigravity agent that calls the plain `sindri` server where it isn't denied; its `sindri` command is refused. Who counts as the card's agent is in `docs/csharp/sindri.md`, "Remove from board and restore".

## Shared files

The table of `linux/seams.md`, part 8, copied as it is. The original counts.

| File | Owner | Rule |
|---|---|---|
| `Infrastructure/Ledger/Migrations/00NN_*.sql` | the merger | Work with the name `00NN_<topic>.sql` in the PR text. Take the next free number only in the last commit before the merge. After the merge the file never changes, comments included. |
| `Core/Views/ViewSchema.cs`, `ViewRowShapeTests.cs` | the merger | Take main's number plus 1 at the merge. Never two version steps in one PR. |
| `*/PublicAPI.Unshipped*.txt` | nobody | Only the five packages with `AwTrackPublicApi=true` have one (`.agents/rules/csharp-types-errors.md`). Merged by union. After a merge of main, build and fix what the analyzer names. |
| `Host/SindriJsonContext.cs` | linux | Closed for new types from L0 on. New types go in the context of your area: `SindriBoardsJsonContext.cs` (work), `SindriRemoteJsonContext.cs` (mac), `SindriEngineJsonContext.cs` (linux). Until L0 is merged: linux only. |
| `Core/Events/EventCatalog.cs`, `Core/SindriErrors.cs`, `Host/Mcp/FencePlan.cs`, `Ui/ViewModels/Labels.Actions.cs`, `Host/Commands/Usage.cs` | linux | Add your lines in a partial file of your area. If the class has none, make one. Touch the main file only with one line. |
| `SindriApiContract.cs` | the merger | Take main's version plus 1 at the merge. |
| Goldens (`commands/catalog.json`, `workflows-blocks/listed.json`, `tools-list/default.json`, `allowed-routes.txt`) | the merger | Never merge by hand. Take main's file, run with `AW_GOLDEN_UPDATE=1`, read the diff. |
| `src/Sindri/aot-smoke/expected.txt` | linux | Others change only the line their PR causes, and say so in the PR. |
| `docs/csharp/sindri.md`, `sindri-graph.md`, `sindri-launcher.md` | linux | Others put new text in their own page and add one link. |
| `docs/workflows/**`, `templates/workflows/**`, `Host/Catalog/BoardRows.cs`, `Features/Boards/**`, `Ui/**/Board/**` | work | Linux touches them only for seam 1 to 5 and for `stock/main-red.yaml`, in a PR that work has seen. |
| `Aw.Sindri.Host/Remote/**`, `Core/Remote/RemoteScope.cs` | linux | `mac` may add the rows `PUT` and `DELETE /app/push`; a device changes only its own row. Linux reads that PR. |
| `Features/PhonePush/**`, `Infrastructure/PhonePush/**` (new) | mac | Two nullable columns on `paired_devices` are fine. The migration follows the first row of this table. |
| `BoardSignature.cs` | work | A new card field must be added here, with a test. A field that is missing here stays old on the screen. |
| `docs/ios/**`, `Ui.Phone/**`, `Ui.iOS.Host/**`, `scripts/ios-*`, `scripts/mac/**` | mac | - |
| `Ui/**/Mate/**`, `Ui/**/Terminal/**`, `Workflows/**`, `Features/Launching/**`, `Infrastructure/Launch/**` | linux | - |
| `AGENTS.md`, `docs/testing/bash-suites.md`, `.env.example` | nobody | One new line beside its neighbours. Never reflow. |
| Service registration files | nobody | One new line at the end of your area's block. |
| `deps.yaml`, `packages.lock.json` | the merger | Take main's file and generate again. |
| `global.json`, `Directory.Packages.props`, `.editorconfig` | linux | Ask first. |
| `scripts/install-cs.sh`, `setup.sh`, `.github/workflows/**` | linux | Ask first. `ios-*.yml` is mac's. |

When two PRs meet in a file of this table, the one that is merged second does the work.

## Wishes to `linux/seams.md`

1. Settled in `linux/seams.md`: one block, `board_card_wake`. It is on main (#6037). `linux` changes the block, `work` changes the workflows that use it.
2. Settled: the block leaves by `skip` when no card holds the pull request. So two computers never answer the same event: only the one whose board holds the card acts.
3. Settled: while a question is open and no agent runs, `route` is `wake` and the seat carries `question {id, choices}`. Buttons call `reply`, typing calls `wake`.
4. Settled: the seat carries `ownerPrompt` with an id and a time, for a Mate's launch too. An answer passes only when it is later than the question. It never allows a merge or spend.
5. Settled: a good version is a plain git tag `good/<yyyymmdd>T<hhmm>Z` (seam 6). Nothing is set up by hand on the work computer. W12 fetches the tags with `--prune` and asks which one holds the merge commit. No tag means not yet.
