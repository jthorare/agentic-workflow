# Seams of the linux team

Version 4, 2026-12-23. Written against `main` at 4e27e631d5 and the branch `fix/pr-ci-failed-filter` at eee26033cf. `linux` owns this file. `work` and `mac` build on it.
To change a seam: message `t5-packet-linux` now, or later open an issue titled `[seam] <name>` with the label of the linux team. A seam changes only in this file, and only after the teams named in it have answered.
Words: a **seat** is the one place on a card where an agent may work. A **step agent** is the agent a workflow step started. A **card's Mate** is the agent that takes typing when no step agent runs. A **launch** is one started agent session, with an id `LCH-...`.
Everything here is an agent default unless it says "owner decision".

| # | Seam | Built by | Used by |
|---|---|---|---|
| 1 | Wake the agent of a card | linux L4 | work (card panel, card's Mate, event workflows), mac (phone card page) |
| 2 | Read the seat of a card | linux L4 | work, mac |
| 3 | The card's Mate: who fills in what | linux gives the seat, work gives the Mate | work |
| 4 | What a step shows after a restart | linux L2 | work (card), mac (phone), linux (run page) |
| 5 | A step that must not run twice | linux L3 | work (blocks in templates) |
| 6 | The mark of a good version | linux L6 | mac (`scripts/ios-release.sh`), linux (automatic updates) |
| 7 | The Mate drawer's server routes, and who started a terminal's session | linux L5, L16 | mac |
| 8 | Shared files | rule table | all |
| 9 | The five numbers of each week | work gives the command, linux an event | all |

## 1. Wake the agent of a card

`POST /sindri/agents/wake` (`WakeCardAgent`, class `desk`). CLI `sindri board card wake <card> | --pr <owner/name#N> [--text T | --stdin] [--request-id UUID] [--json]`. MCP `card_agent_wake`. Workflow block: `board_card_wake`, see "The block" below.

Request:

| Field | Type | Rule |
|---|---|---|
| `requestId` | lower-case UUID | Required. The same id with the same text gives the first answer again and sends nothing. |
| `card` | card id | Exactly one of `card` and `pull` |
| `pull` | `owner/name#N` | The server finds the card. No card, or more than one, is a refusal, never a guess. |
| `text` | 1 to 4,000 characters | Required. What the agent is told. Stored redacted. Text from a PR or an issue is fenced as untrusted by the server. |
| `source` | `owner`, `phone`, `pr-event`, `mate`, `workflow` | Required. Decides the fence and the wording. It grants nothing: rights come from the caller. |
| `eventKey` | text, 200 characters at most | Required for `pr-event`: for example `ci_failed:<head sha>` or `conflict:<head sha>:<base sha>`. One wake per card and key, whoever asks. |
| `expectSeat` | integer | Optional. The `generation` the caller saw. If it differs, nothing is sent. |

Answer `200` (repeated requests too) or `202` while the agent starts:

| Field | Values |
|---|---|
| `requestId`, `card` | as sent or found |
| `outcome` | `delivered` (typed into the live agent), `queued` (kept in order; goes in at the end of the turn, or when the agent is back), `resumed` (the old conversation goes on in a new session), `started` (a new agent began), `answered` (the text answered the question the agent waits on), `uncertain` (sent, arrival not proven; nothing else is sent until someone looks) |
| `occupant` | `step` or `mate` |
| `launch`, `run`, `node` | the launch; run and node only for a step |
| `conversation` | `same` or `new` |
| `note` | why the conversation is new, else null |
| `generation` | the seat's number after this call; it grows with each new session |

What the server does, in this order, under the card's lock (`CardAutomationGate`):

1. The card is hands-off or removed: refuse.
2. The request id or the event key is known: give the first answer again.
3. The step agent lives and waits on a question, and `source` is `owner` or `phone`: the text answers it (`answered`). Any other source: `queued`.
4. The step agent lives: type the text at the end of its turn (`delivered` or `queued`).
5. The step is being continued after a restart: `queued`. The text goes in with the continuation.
6. The run waits with no agent (an `ask_owner` question, a PR wait): the card's Mate gets it. The question stays open. For `pr-event`, a PR wait that waits on this same event keeps it, and the answer is `queued` with the run's id.
7. Nothing runs: the card's Mate takes it. It resumes the Mate's own conversation (`resumed`); without one, the last step agent's conversation on the card's saved branch (`resumed`); without that, it starts new with the branch, the PR and the last step's end (`started`).

Refusals. Each is a problem body with `code`, `detail` and a `fix` line:

| Code | HTTP | When |
|---|---|---|
| `SND-WAKE-001` | 409 | The card already has an agent that Sindri can't type into (scroll mode, or its state is unknown). Nothing starts beside it. Holds `launch`. |
| `SND-WAKE-002` | 404 | No card holds that pull request. |
| `SND-WAKE-003` | 409 | More than one card holds it. Holds `cards`. |
| `SND-WAKE-004` | 409 | `expectSeat` is old. Holds the new `generation`. |
| `SND-WAKE-005` | 409 | The request id was used for another text. |
| `SND-WAKE-006` | 409 | The queue of the card is full: 32 messages or 1 MiB (the limits of `card_stage_turn`). |
| `SND-WAKE-007` | 403 | An agent session asks for a card that is not its own. |
| `SND-WAKE-008` | 409 | An earlier message to this card is `uncertain`. Look at the terminal, then release it. |
| `SND-BOARD-003` | 409 | Hands-off or removed (exists today). |
| `SND-LAUNCH-020` | 503 | No free session slot. The message is kept and the agent starts when a slot is free. The answer has `Retry-After`. |
| `SND-API-010`, `SND-API-011` | 503 | The views rebuild or lag (exist today). Try again. |

### The block `board_card_wake`

It exists on the branch `fix/pr-ci-failed-filter` (#5979, #5974, #5978) and is not on main yet. It takes `pr` and `headSha`, and leaves by `told`, `start` or `skip`. The work team merges that branch as it is. There is no second block: this is the only name. `wake_card_agent` of the first version of this file is dropped. If another branch brings a block for the same job, it is not merged; what it does better goes into this one. `event-pr-conflict` and `event-pr-review-comment` (#6003) use this block too and start no agent of their own.

L4 then adds to it. A graph written for the first form keeps its meaning:

| Addition | Meaning |
|---|---|
| config `event` | `checks` (default), `conflict` or `comment`. It picks the sentence the agent reads (#6003). |
| config `eventKey` | Default `<event>:<headSha>`. For a comment, use the comment id, so that two comments on one commit are two events (#6003). |
| config `whenNone` | `leave` (default): leave by `start`, and the workflow starts the agent, as today. `wake`: the server resumes or starts the card's Mate itself and the block leaves by `told`. |
| output `launch`, `conversation` | as in the answer above |

The block turns three refusals into the branch `skip` with a reason: no card, more than one card, hands-off. The HTTP route refuses instead, because a person asked. While a step is being continued (seam 4), the block leaves by `told`, because the text is queued.
`linux` changes the block, `work` changes the workflows that use it.

Promises:

- At most one agent per card is starting, live or stopping. A database constraint holds this, not only the lock: a partial unique index on `card_stage_session(card_id)` for the states `starting`, `live` and `stopping`. A card's Mate uses the reserved stage `@mate` in the same table. No new table.
- The parts of a run that work on one card at the same time (a `for_each` body, a reviewer beside a builder) belong to the run, not to the seat. Only the run's newest writing step holds the seat. Reviewers are never woken.
- One event key wakes at most one agent, also when two workflows see the same event and across a restart.
- `POST /sindri/boards/cards/{card}/reply` stays as it is for a question and a live terminal. It never starts an agent. The card panel uses `reply` while `GET .../agent` says `route: reply`, and `wake` when it says `route: wake`.

## 2. Read the seat of a card

`GET /sindri/boards/cards/{card}/agent` (MCP `card_agent_get`, `sindri board card agent <card> --json`). A read: it starts nothing. The same object is the field `agent` of `GET /sindri/board-cards/{card}`, so the panel needs no second call.

| Field | Values |
|---|---|
| `generation` | integer, 0 when the card never had an agent |
| `occupant` | `step`, `mate` or `none` |
| `state` | `none`, `starting`, `working`, `asking`, `idle`, `reconnecting`, `continuing`, `paused` (needs a person), `ended` |
| `route` | `reply`, `wake` or `none`: where typed text goes now |
| `refusal` | `{code, detail, fix}` when `route` is `none` |
| `provider` | `claude-code`, `codex`, `cursor`, `antigravity` or null |
| `launch`, `run`, `node` | as in seam 1 |
| `terminal` | the path of the live terminal route, or null |
| `lastTerminal` | the last output of an ended session, or null |
| `resumable` | true when the old conversation can go on |
| `question` | `{id, choices}` while a question is open, else null |
| `ownerPrompt` | `{id, at}` of the owner's last own prompt in this session, or null |
| `recovery` | the object of seam 4, or null |
| `queued` | how many messages wait |

A question is open and no agent runs (an `ask_owner` step): `route` is `wake` and `question` is set. The buttons call `reply` with the question's id. Typed text goes to `wake`, so the card's Mate gets it and the question stays open.

`ownerPrompt` comes from the prompt hook of #5998, which writes `.owner-prompted` only for the owner's own prompt. L4 writes it for a Mate's launch too, with an id and a time. The card's Mate may pass on an answer only when `ownerPrompt.at` is later than the question. The file stops honest mistakes. It is no proof against an agent that wants to cheat, so it never allows a merge or spend by itself.

Event: `card.agent.changed` (public: `card`, `generation`, `occupant`, `state`). It invalidates the `card` view. Text is never in it.

The paired phone may call both routes. `linux` adds them to `RemoteScope` and to the golden file `allowed-routes.txt` in the same PR.

## 3. The card's Mate

Owner decisions: the panel shows the step agent's terminal while it runs; otherwise the same place takes typing and goes to the card's own Mate. It merges alone only where the owner allowed it for that board or card. It asks before deploying, deleting, extra spend or writing to people outside.

| Part | Who | Where |
|---|---|---|
| Seat, start, resume, stop, message queue, restart | linux | `Infrastructure/Launch/CardStageLaunches.cs`, `Features/WakeCardAgent/` |
| What the Mate is told, its tools, which repo folder it gets | work | port `ICardMateBrief` in `Core/Boards`, implementation in `Features/Boards` |
| The setting "may merge", per board and card, and its check | work | board settings; read at each merge, never cached in a prompt |
| Panel, words, pictures | work (desktop), mac (phone) | - |

`ICardMateBrief.For(card, cause)` returns `{ Instructions, FirstLine, Tools, Worktree, AllowPush, Provider, Model }` or a refusal. `linux` ships a plain default (reads the card and its PR, writes nothing), so L4 works before the work team's PR. The card's Mate runs in the same sandbox as a step on the card's saved branch. It is not the home's Mate (`snd-mate`) and shares no conversation with it.

A new step agent has priority: when a workflow step starts on the card, the card's Mate is asked to stop at the end of its turn (60 s at most, then it is stopped). Its conversation is kept. The step starts only after the Mate's end is proven.

## 4. What a step shows after a restart

`recovery` on a node run (`GET /sindri/workflow-runs/{run}`), on the seat (seam 2) and on the card's run summary:

| Field | Values |
|---|---|
| `state` | `reconnecting`, `continuing`, `waiting-owner`, `needs-check`, `failed` |
| `try` | 0, 1 or 2 |
| `tries` | 2 (owner decision: red only after two failed tries) |
| `conversation` | `same`, `new` or null while not known |
| `since` | when Sindri lost the session |
| `nextAt` | when the next try starts, or null |
| `reason` | one line in plain words |
| `check` | for `needs-check`: `{what, found, question}` |

Words to show. All screens use these words:

| `state` | Text |
|---|---|
| `reconnecting` | Reconnecting to the agent |
| `continuing`, `same` | Continuing where it stopped |
| `continuing`, `new` | Continuing with a new agent. The old conversation could not be opened. |
| `waiting-owner` | Waiting for your answer. The agent starts again when you answer. |
| `needs-check` | Sindri stopped in the middle of this step. Did it happen? |
| `failed` | Tried twice. Needs you. |

The status of the node stays `running` in the first three states, so no list turns red. `needs-check` and `failed` are Needs You rows. Red is only for `failed`.
`continuing` on a card is not a stop: the PRs #5989 (Continue button) and #5998 (terminal only) keep their behaviour. The button shows only for `failed`.

## 5. A step that must not run twice

A block declares its `effect` in its manifest:

| `effect` | Meaning | After a cut |
|---|---|---|
| `read` | changes nothing outside | runs again by itself |
| `keyed` | the target takes a key, so a second call does nothing | runs again with the same key |
| `checked` | the block can look whether it already happened | looks first, then goes on or runs |
| `once` | nobody can tell | asks the owner: `needs-check` |

Default for a block without the field: `once`. A shell command (`command_gate`) is `once`, unless the node sets `effect: read`. Merge, push, open a PR, comment and Linear writes are `checked`. A model call is `read` with a cost: it counts against the run's budget again.

Every block in the code and every step that needs it in a shipped template gets its `effect` in L3, the same PR that adds the field. A check fails when a shipped template has a `command_gate` step without `effect`. The work team does the same for each board workflow it brings into the repo, and never works around it with a retry node.

How many steps would still ask, if they are cut in the middle? Counted by reading the 14 templates on main, 107 steps:

| | Steps that ask |
|---|---|
| The field exists and nobody fills it in | 50 |
| After L3 | 2: `terraform apply` in `infra-gated-apply-v1`, and "save the document" in `linear-triage-to-spec-v1` |

The 7 board templates have none of the two. The other 57 steps are triggers, questions, conditions, loops and agent steps, which seam 4 covers. `terraform plan` is a command that sets `effect: read`. `notify` is `keyed`, with the run and node as its key. Not counted: the owner's own board workflows, because they are not in the repo yet. `work` counts them when it brings them in.

## 6. The mark of a good version

A good version is a commit of `main` that passed the full run on the Linux box. The mark is a signed git tag. It needs no GitHub check and no GitHub API.

- Name: `good/<yyyymmdd>T<hhmm>Z-<first 12 hex of the commit>`. It is an annotated tag on that commit.
- Signature: SSH, with a key that is only on the Linux box. Principal `good-version`, namespace `git`.
- Message, one field per line, in this order: `good-version: 1`, `commit: <40 hex>`, `finished: <UTC time>`, `passed: <n>`, `skipped: <n>`, `failed: 0`, `suites: <comma list>`.
- Taking it back: a tag `bad/<same rest>` with `bad-version: 1`, `commit:`, `reason:`, signed the same way. A commit with a valid `bad/` tag is never used, whatever `good/` says.

A push to this repo proves nothing, because all machines share one GitHub login. The signature does. The reader's list of trusted keys (`allowed-signers`) is a file outside the repo, put there once by hand: `$AW_STATE_DIR/good-version/allowed-signers`, the same path on all three computers. It holds public keys only. The work computer needs it too, for `newest --after <merge commit>`.

The owner said yes to the key on 2026-12-23, only for good-version marks. The first TestFlight build does not wait for it. `linux` writes the `good` comment of the protocol on State of main, in this fixed form:

```
good
commit: <40 hex>
passed: <n>
skipped: <n>
failed: 0
```

The names and the order stay as in the tag's message, one field per line. Free text may follow after an empty line. The comment is for people and for `mac`'s first PR. The hourly release reads only the tag. The owner then names that commit in a terminal on the Mac (`ios-release.sh --commit`, the first PR of `mac`).

`scripts/good-version.sh` (linux owns it; bash 3.2; needs git 2.34 or newer and `ssh-keygen`):

| Call | Prints | Exit |
|---|---|---|
| `newest --repo <bare clone> --signers <file> [--after <sha>]` | the commit and the tag | 0 found, 1 none, 2 can't tell |
| `check <sha> --repo <clone> --signers <file>` | the tag, or why not | 0 good, 1 not marked or taken back, 2 can't tell |
| `mark`, `revoke` | - | Linux box only |

`newest` takes only commits on the first-parent line of `refs/heads/main`. It checks the signature, that `commit:` is the commit the tag points at, and `failed: 0`. It never trusts a tag's name or date. Exit 2 must stop a release.
The `mac` team owns `scripts/ios-release.sh`: it fetches `refs/tags/good/*` and `refs/tags/bad/*`, and calls `newest` in place of `ci_state`. Its own iPhone build and tests still run: this mark says nothing about iOS.
How often: up to 4 times a day. If the newest mark is older than 24 hours, the Linux team opens an issue `[main] no good version for <n> h`.

## 7. The Mate drawer's server routes, and the terminal's first message

Routes: `GET /sindri/mate`, `POST /sindri/mate/restart?onlyIfStopped=&fresh=`, and the terminal route. #5873 is on main (4e27e631d5) and has `onlyIfStopped`. #6001 (branch `fix/5966-mate-survives`) adds `fresh` and `note`.

`linux` finishes and merges all of these, in this order: #5874 (the phone's Mate tab), then #6001 on top, then `team5/mate-chat-routes`, then `team5/phone-mate-chat-next`. After that, `mac` owns the phone files.

What the 5966 side had to change to fit #5873. All of it is in its head 4819d01a92, which a second agent read and found OK. Nothing of it has been built or run:

1. The request takes both words by name, `OnlyIfStopped` and `Fresh`. Both were the first yes/no value, so a call could change its meaning without an error.
2. `onlyIfStopped` is checked inside the one start lock. A Mate whose agent ended counts as stopped.
3. "Can't tell" (`SND-MATE-008`) is never read as "no Mate". Otherwise a second Mate starts.
4. A restart runs to its end when the phone hangs up.
5. A paired phone gets `state` and `session` only. `note` never reaches it.
6. The Rex session is looked up with the label of its own home, or the build breaks.

`team5/mate-chat-routes` adds `GET` and `POST /sindri/mate/messages`. It also has a class named `MateSeat`, as #6001 does. It is merged second, so it renames its own.

New later, additive: `POST /sindri/mate/stop` (L5). A stopped Mate stays stopped.
The first message of every terminal stream gets `startedBySindri` (boolean), in the first commit of L16. `mac` needs it for #6008. A client that does not find the field treats it as unknown.

## 8. Shared files

The same table is in all three packets. This is the original.

| File | Owner | Rule |
|---|---|---|
| `Infrastructure/Ledger/Migrations/00NN_*.sql` | the merger | Work with the name `00NN_<topic>.sql` in the PR text. Take the next free number only in the last commit before the merge. After the merge the file never changes, comments included. |
| `Core/Views/ViewSchema.cs`, `ViewRowShapeTests.cs` | the merger | Take main's number plus 1 at the merge. Never two version steps in one PR. |
| `*/PublicAPI.Unshipped.txt` | nobody | Merged by union. After a merge of main, build and fix what the analyzer names. |
| `Host/SindriJsonContext.cs` | linux | Closed for new types from L0 on. New types go in the context of your area: `SindriJsonContext.Boards.cs` (work), `.Remote.cs` (mac), `.Engine.cs` (linux). Until L0 is merged: linux only. |
| `Core/Events/EventCatalog.cs`, `Core/SindriErrors.cs`, `Host/Mcp/FencePlan.cs`, `Ui/ViewModels/Labels.Actions.cs`, `Host/Commands/Usage.cs` | linux | Add your lines in a partial file of your area. If the class has none, make one. Touch the main file only with one line. |
| `SindriApiContract.cs` | the merger | Take main's version plus 1 at the merge. |
| Goldens (`commands/catalog.json`, `workflows-blocks/listed.json`, `tools-list/default.json`, `allowed-routes.txt`) | the merger | Never merge by hand. Take main's file, run with `AW_GOLDEN_UPDATE=1`, read the diff. |
| `src/Sindri/aot-smoke/expected.txt` | linux | Others change only the line their PR causes, and say so in the PR. |
| `docs/csharp/sindri.md`, `sindri-graph.md`, `sindri-launcher.md` | linux | Others put new text in their own page and add one link. |
| `docs/workflows/**`, `templates/workflows/**`, `Host/Catalog/BoardRows.cs`, `Features/Boards/**`, `Ui/**/Board/**` | work | Linux touches them only for seam 1 to 5, in a PR that work has seen. |
| `Aw.Sindri.Host/Remote/**`, `Core/Remote/RemoteScope.cs` | linux | `mac` may add the rows `PUT` and `DELETE /app/push`; a device changes only its own row. Linux reads that PR. |
| `Features/PhonePush/**`, `Infrastructure/PhonePush/**` (new) | mac | Two nullable columns on `paired_devices` are fine. The migration follows the first row of this table. |
| `docs/ios/**`, `Ui.Phone/**`, `Ui.iOS.Host/**`, `scripts/ios-*`, `scripts/mac/**` | mac | - |
| `Ui/**/Mate/**`, `Ui/**/Terminal/**`, `Workflows/**`, `Features/Launching/**`, `Infrastructure/Launch/**` | linux | - |
| `AGENTS.md`, `docs/testing/bash-suites.md`, `.env.example` | nobody | One new line beside its neighbours. Never reflow. |
| Service registration files | nobody | One new line at the end of your area's block. |
| `deps.yaml`, `packages.lock.json` | the merger | Take main's file and generate again. |
| `global.json`, `Directory.Packages.props`, `.editorconfig` | linux | Ask first. |
| `scripts/install-cs.sh`, `setup.sh`, `.github/workflows/**` | linux | Ask first. `ios-*.yml` is mac's. |

When two PRs meet in a file of this table, the one that is merged second does the work.
Open phone PRs of team 5 stay with linux until they are merged. After that the files are mac's.

`sindri remote status --json` gets `updating` (yes or no) and `since` from L10. The command reads `<home>/update.json` itself, so it answers while Sindri is down. An entry older than 15 minutes reads as not updating. Until L10 the fields are missing, and a client treats that as unknown.

## 9. The five numbers of each week

| Question | Answer |
|---|---|
| Who records | Each team, for its own board. The session that picks the team's next work does it each Monday. |
| Where | The comment `week` on the Main issue (protocol, section 7). Numbers only, no titles. `linux` then copies the numbers of all teams into the table at the end of that issue, with "?" for not measured. |
| With what | `sindri board numbers <board> --since 7d --public` (work, its PR 15). Until that is on main: `sindri wf runs`, `sindri ledger` and `gh issue list`, by hand. |
| What linux adds | The event `workflow.run.continued` with `by: person` or `by: sindri` (L2). A step that Sindri continued by itself is not a rescue. |
| Not known | Write "not measured". Never a guess. |
