# Sindri (C#) — Remote access, cohorts, hooks, and repairs

Part of the [Sindri C# contract](../sindri.md).

## Remote access (issue 5561)

Whenever Sindri runs, it opens a second port on `127.0.0.1` (default 7411, `AW_SINDRI_REMOTE_PORT`), unless someone ran `sindri remote off`. Another machine reaches it through `ssh -N -L 7411:127.0.0.1:7411 <user>@<host>`. The full rules are in `docs/sindri/remote.md`.

| Command | What it does | Exit |
|---|---|---|
| `sindri remote status [--json]` | Prints on or off, why a port is closed, the ssh tunnel command, the address and each paired device. `GET /sindri/remote`. Never starts serve. Works over `ssh <host> sindri remote status --json`. | 0 on and listening, 1 off or not running, 2 refused |
| `sindri remote on [--json]` | Opens the port again after an `off` and records it. `POST /sindri/remote/on`. | 0 ok, 1 not running, 2 refused |
| `sindri remote off [--json]` | Ends every open remote connection and closes the port. The pairings stay. The choice holds over restarts and upgrades. `POST /sindri/remote/off`. | 0 ok, 1 not running, 2 refused |
| `sindri remote pair [--json]` | Prints a pair code that lives 5 minutes. `POST /sindri/remote/pair-codes`. | 0 ok, 1 not running, 2 refused (`SND-REMOTE-004` when off, `SND-REMOTE-024` while the port opens) |
| `sindri remote revoke <device> [--json]` | Revokes the device and ends its open connections. `POST /sindri/remote/devices/{id}/revoke`. | 0 ok, 1 not running, 2 refused or `SND-REMOTE-007` |
| `sindri serve install-daemon [--remove] [--dry-run]` | macOS: installs or removes the launchd job that runs `sindri serve` at login. In process. | 0 ok, 1 `launchctl` failed, 2 usage or not macOS (`SND-REMOTE-006`) |

`off` and `revoke` are open to a person and to every agent session. `status`, `on` and `pair` are open to a person and to a session that sends this start's token, so not to a sandboxed one (`SND-AUTH-002`). A paired device gets `SND-AUTH-002` for all five.

The remote port serves these routes of its own. A paired device also reaches the API routes on the allow list in `RemoteScope`.

| Route | Credential | What it answers |
|---|---|---|
| `GET /app`, `GET /app/{path}` | none | The page files. They hold no data. |
| `GET /app/ready` | none | `{"service":"sindri-remote","installId":"..."}` |
| `POST /app/pair` | the pair code | `{deviceId, name, token}`. The client keeps the token and sends it in a header. |
| `POST /app/ticket` | the device | `{ticket, expiresAt}`: one WebSocket on the named path within 30 seconds. |
| `GET /app/session` | the device | `{deviceId, name}` of the calling device. |

Ledger table `paired_devices` (migration 0033) holds each device's id, name, credential hash and times. A device unused for 30 days has to pair again. `pair_codes` holds each code's hash, its expiry and whether it was used or burned. `remote_state` holds on or off. `remote_install` holds the install id.

## Outcome cohort contract (issue 5262, PR 1)

`Aw.Sindri.Core.Outcomes` says how outcome metrics count their units. It is pure code: nothing registers it, stores it or shows it yet.

- `OutcomeMetric` is one versioned definition: name, version, cohort, eligibility rule name, policy revision, unit, clock, horizon, exclusions, numerator and minimum sample.
- `OutcomeObservation` is one fact about one unit: enrolled, attempt, success or failure, with the ledger sequence and time of its source event.
- `OutcomeCohort.Count(metric, bounds, observations, missing)` returns an `OutcomeResult`. `OutcomeBounds` holds the half-open UTC window `[from, to)`, the inclusive cutoff sequence and that event's time.

The rules of the count:

1. A unit is eligible when its first enrollment at or below the cutoff falls in the window and no exclusion label matches. Attempts and outcomes without an enrollment add no unit.
2. Each eligible unit is in exactly one of four counts: `success`, `failure`, `unknown` (no confirmed outcome, horizon passed) or `pending` (no confirmed outcome, still within the horizon). The latest confirmed outcome by sequence decides.
3. A retry adds to `attempts` and never to `eligible`. A session shared by two units adds 1 to `sessions`.
4. `rate` is the numerator over the confirmed units. It is null when no unit is confirmed, when fewer are confirmed than the minimum sample, or when the result is incomplete. `coverage` is the confirmed units over the eligible ones.
5. A non-empty `missing` list makes the result incomplete: it keeps the counts of what was read and has no `rate` and no `coverage`.
6. Evidence above the cutoff is not read, so a count at the same cutoff gives the same result after late evidence arrives. A later cutoff gives a result with another `Key`.

Example: 20 eligible pull requests, 16 with a confirmed review, 2 of those corrected. With the numerator `failure` the result has `rate` 2 of 16 and `coverage` 16 of 20, and the 4 unreviewed ones stay in `unknown`.

`OutcomeCohort.Read` reads a result payload and refuses a `contract` other than 1 with `SND-OBS-004`. The pinned payload is `tests/Aw.Sindri.Tests/Golden/Outcomes/OutcomeCohort.v1.json`. Rollback: revert the PR; nothing reads these types.

## Hook contract

The `Hooks → Sindri` cli edge in `deps.yaml` (sindri-nudge) is this binary's: the hook runs `sindri repo status --nudge`
and reads one line or silence, exit 0 (`config/lib/tests/sindri-cs-hook-surface.test.sh` checks it against the real hook).

## Checks

```bash
dotnet test --project tests/Aw.Sindri.Tests --filter-trait "Lane=unit"          # domain, slices, CLI text
dotnet test --project tests/Aw.Sindri.Tests --filter-trait "Lane=integration"   # SQLite contracts, YAML files, the API on loopback, the scheduler
dotnet test --project tests/Aw.Sindri.Engine.Tests --filter-trait "Lane=integration"   # the real-Temporal suites (Workflows, CompleteStep, ApplyCommand), split out for LANE-PKG-001
scripts/binaries-lock.sh fetch temporal && scripts/binaries-lock.sh fetch temporal-test-server   # the Temporal tests and the smoke run these pins
bash src/Sindri/aot-smoke/run.sh                                                # publish framework-dependent and drive the published apphost (expected.txt)
```

The item detail route (`GET /sindri/items/{itemId}`) carries a `launch` block (modes, default agent, attach and resume targets, confirm, blockers; UI spec E-2), and doctor prints `launcher`, `launcher:agents` and `launcher:adoption` rows (and a `launcher:stalled` warn row naming each agent session that went idle with no report and was not relaunched, `SND-ENGINE-005`, and a `launcher:tmux` row when tmux can't run an agent). The session launcher (`launcher.json`, the agent catalog, terminal templates and the T3 Code fallback) is in `docs/csharp/sindri-launcher.md`; the profile reference is in `docs/csharp/sindri-profile.md`.

### Startup timing for automatic maintenance

The scheduler leaves the first two minutes free of scheduled index builds and map refreshes. Reads can use the last published map. The earliest automatic starts, measured from scheduler creation, are code indexing at 120 seconds, map refresh at 150, concept scan at 180, source sync at 210, embedding at 240 and decisions, docs refresh and upkeep at 270. A later due time still wins. Reloading the profile keeps the original deadlines. Manual runs and workflow timers keep their usual behavior.

## MCP stdio gateway

`sindri mcp register --apply` uses stdio for new entries and keeps existing HTTP registrations on HTTP. It updates Claude Code’s local scope by default. Add `--providers all` to include Cursor and Codex. To switch existing entries, run `sindri mcp register --providers all --transport stdio --apply`. To go back to direct HTTP, use `--transport http`. Omit `--apply` for a preview.

The provider starts `sindri gateway stdio --repo NAME`. Without `--repo`, the gateway uses the repo of the working directory. Pass `--surface compact|full` to override the profile for this client. The gateway forwards each JSON-RPC line to the stateless `/sindri/mcp`. It probes the control plane on every try and never starts Sindri. A retry waits 100 ms, then doubles up to 5 s. The 30 s deadline includes discovery and reading the answer. A tool call that might have run is never replayed. An unanswered request gets `SND-GW-002` (-32001). Closing stdin or sending SIGTERM cancels outstanding work. Only JSON-RPC frames go to stdout.

The gateway accepts 32 concurrent requests. Further requests get a busy error (-32000) so the gateway can still read EOF. Retry when a call finishes. For `pr_wait`, `workflow_wait`, `workflow_call` and `mate_ask`, the gateway caps a valid wait at 25 seconds. This leaves five seconds for discovery and the reply. For `workflow_call` and `mate_ask`, use the same `requestId` when waiting again. Direct HTTP keeps the tools’ normal timeouts.

After initialization, the gateway subscribes to the loopback event stream at `GET /sindri/mcp/catalog-stream`. The first event gives the current revision. Later revisions and reconnects trigger `notifications/tools/list_changed`. Toolkit changes publish immediately. While clients are connected, one monitor checks the profile surface and local Executor deployment timestamps every 200 ms. It checks the enabled installation’s `server.json` and the app directories under `apps-host/versions` in Executor’s data directory. It never reads their contents. Older servers that return 404 use the two-second `tools/list` poll.

## Replying from a board card

The box under a stored card's detail panel, `sindri board card reply <card> (--text <text> | --stdin) [--reply-id <uuid>]`, the MCP tool `board_card_reply` and
`POST /sindri/boards/cards/{card}/reply` send one reply. It goes to the question the card's run is asking, else to the terminal of one live launch (tmux only,
one line). Nothing is started or resumed. Exit 0 delivered, 3 delivery unknown, 2 refused and nothing sent.

A workflow step links its agent's session and branch on the run's card. While the views rebuild, the step waits and links them afterwards.
Two kinds of message pick a launch differently:

1. A person's reply goes to the agent that a person linked last. Without one, it goes to the open run's agent, then to any other linked agent.
2. A message that Sindri sends by itself (red checks) goes to the run's own agent while it is live. Only when no run's agent is live does it go to the
   agent that a person linked.

To pick between two agents, link the one you want again. Sindri records the pick, also when the card holds that link already.
The card names the agent that gets the next reply. `sindri board card show` prints `next: ready via terminal to claude-code/<session>`, in the words of
the card's session link, and adds the run and step for a step's agent. The read has it as `reply.agent`. A reply that was typed answers with the same
name: `delivered <id> to claude-code/<session>` (`to` in the JSON). A repeated reply id types nothing and names no agent.
An agent session that links a session the card holds already gets a success with `Changed: false`, and the replies don't move.

A send is reserved in the ledger before it leaves and recorded once it arrived, so repeating a reply id never sends twice. An unknown delivery blocks the
destination until someone checks the conversation and runs `sindri board card reply <card> --release <uuid>` (or presses "Release after checking").
`sindri board card show <card>` lists the delivered replies and where the next one would go.

Before Sindri types a line to Claude Code, it reads the screen (issue 7089). The same steps hold for a card's reply, a wake, a reminder, a workflow's line and the Mate:

1. A draft in the input box stops the send. Sindri types nothing, says so and leaves the draft alone. A prompt that Claude only suggests, in dim text, is no draft.
2. The prompt can use vim keys. In visual mode Sindri presses Escape, but only when the agent has reported the end of its turn, because Escape stops a running turn. Without that report, and for the Mate, it types nothing and says so. Then it types `i` where no `-- INSERT --` shows, and takes the letter out again when it was text.
3. Sindri types the line and looks for it in the input box. When the line isn't there, Sindri presses no Enter and the delivery is unknown.
4. After Enter the line must be gone from the box. Only then the message is `delivered`.

When a delivered message begins no turn, the card's next message goes in after 30 seconds, once the input box shows and is empty.

In the app, typed text is meant for the destination the box showed (#5942). When another agent or question takes over before Send, the box says so, and the
first press only accepts the new destination.

## Proving a repair

A card can carry a check that shows its fault (issue 7049). Sindri runs the check and writes the verdict. No route, command or
MCP tool takes a verdict.

1. Write a `ui-evidence` run script (`docs/csharp/evidence.md`). The first step is a `goto`. A later step shows the fault. The
   script can't sign in.
2. Hand it in with `sindri board card proof-check <card> --file <path>`. Sindri keeps a copy with its SHA-256. Another script
   starts over. Sindri checks the digest before each run and again before it saves the verdict. If the check changes,
   the job stops with `SND-PROOF-001` and writes no verdict.
3. Run `sindri board card prove <card>`. The new commit is the head of the card's pull request. A card without one uses
   the commit of its newest worktree. The old commit is where the repair left the branch it goes into, as the forge knows that
   branch. You can name another one with `--old`.
4. Read the result with `sindri board card proof <card>`, or on the card. The exit code is 0 only for a "fixed" that is up to date.

| Verdict | When |
|---|---|
| fixed | The check fails 3 of 3 times on the old commit and passes 3 of 3 times on the new one. |
| still there | The check fails 3 of 3 times on both commits. |
| the check doesn't show the fault | The check passes 3 of 3 times on the old commit. |
| comes and goes | The check fails once or twice out of 3 on either commit. |
| can't tell | A run says nothing. The reason names the commit and the step. |

A run says nothing when the app doesn't start, when a step can't be made, when the `goto` misses its page, or when a model had to
guess a step's target. It also says nothing when a page answers with an error status, or crashes and shows nothing. Sindri stops at the first such run.

The card shows what was checked, how often, and which two commits.

A proof belongs to one check and one commit. It is out of date after the next commit or a changed check. Sindri works that out at
each read. The commit is the pull request's head when the card has one. The files are in `$AW_SINDRI_HOME/proofs/cards/<card>/`: `check.json`, `proofs.jsonl`, `starts`, `old.png` and `new.png`.

The JSON response gives the proof's SHA-256 digest in `proof.checkHash` and the tested head in `proof.newCommit`.
The top-level `status` is `proven` only for a current fix. A changed check or commit makes it `stale`.
Mixed results, a failed run environment or an unknown head give `inconclusive`. The other verdicts give `unproven`.
A card with no proof has a null status.

Sindri checks out each commit in its own temporary local clone. Workshop starts only steps a person approved
for that repo. Both commits need a [Workshop file](../../sindri/workshop.md) and any settings it names.
Sindri checks that the server still owns its port after each run, then stops the app before removing its checkout.

Ported from Clawban, blood/capsules/runner.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
Ported from Clawban, blood/missions/capsule.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.

The sample page tests (`SampleAppProofTests`) need `ui-evidence` and its browser, so GitHub skips them. Run them on your computer
before a push, with a `ui-evidence` built from the same commit:

```bash
dotnet build src/Evidence/Aw.Evidence.Host
AW_UI_EVIDENCE_BIN="$PWD/artifacts/bin/Aw.Evidence.Host/debug/ui-evidence" dotnet test --project tests/Aw.Sindri.Tests --filter-class "*.SampleAppProofTests"
```

## Waking a card's agent

`sindri board card wake (<card> | --pr <owner/name#n>) (--text <text> | --stdin) [--repo <repo>] [--agent <claude-code|codex|antigravity> [--seat <n>]] [--request-id <uuid>]`, the MCP tool `card_agent_wake` and
`POST /sindri/agents/wake` send text to the agent that runs for a card, a workflow step's agent too. The agent gets the text now or when its turn ends.
The command prints `delivered` or `queued` with the card and the request id. The contract is `docs/teams/linux/seams.md`, section 1.

- Repeat a `--request-id` to try again: Sindri never sends the same id twice. Without the flag the command makes an id, and a refusal prints it.
- `--agent` chooses the agent that starts. The command reads the card's seat first and sends its number, so a card that got another agent meanwhile refuses with `SND-WAKE-004` and starts nothing. `--seat <n>` sends a number you give; add the printed one when you repeat a `--request-id`. `--agent` needs the card: it doesn't work with `--pr`.
- `--agent` with another agent than the card's own one switches it, also while it is alive (issue 5696). Sindri stops the old agent and starts the new one in the same worktree and branch. It cleans nothing, so uncommitted work stays. The new agent gets the card, the branch, the last pushed commit and the old agent's last message, then your text.
- A working agent is not cut off: the command refuses with `SND-WAKE-020` and says what to wait for. When only a command runs in the background, it says since when; send the switch again to end the agent and that command. An agent of a workflow step is switched with `sindri wf switch`.
- `sindri board card wake --cancel <uuid>` takes a message back while it waits. Only the owner or the paired phone may do that.
- `sindri board card agent <card>` (MCP `card_agent_get`) reads who works there, where typed text goes and how many messages wait. It starts nothing. For an idle agent whose own work runs in the background it adds `work runs in the background since <time>` (`backgroundSince` in the JSON).
- In the app, the Add card form lists the agents under **Add and start** (`GET /sindri/boards/{board}/agents`), with the same lines as an opened card. The agent that a plain Start takes is marked. Change nothing, and the start names no agent. Enter adds the card without a start; the card then keeps the agent you picked, and its next Start takes it (`agent` of `POST /sindri/board-cards/details`, which takes only an agent that the card's own list offers now).
- A card that never had an agent gets one: Claude Code, in a worktree of its own, with the card and your text as its first message. Two calls at the same moment start one agent.
- A card whose agent ended (exit, ended by a person, its limit, a stop by Sindri, as idle, or a loss that a later scan confirms) resumes the same conversation. When that conversation is gone, a new agent starts. While the resume starts, the card reads `starting`.
- The last workflow step's agent goes on once the card's runs are over, in the step's worktree, as a session of the card. The finished run stays as it is. It can't go on when that worktree was removed.
- An agent that ended as idle is stopped first, with its processes. Sindri refuses with `SND-WAKE-001` and keeps the message when a terminal has that session open.
- A message sent after an idle end and before the run closes prints `queued`, and Sindri resumes the agent once the run is closed.
- An agent that a wake resumed ends again when it is idle and no terminal is open on it, and its session is stopped.
- A text in the first message of an agent that starts is not taken back.
- Sindri refuses with `SND-WAKE-017` when neither the card, its board nor the call names a repo of this computer, and with `SND-WAKE-009` when Claude Code is not installed or signed in. A kept message that meets `SND-WAKE-017` later (its agent can't be resumed and the card names no repo) is taken back once, and the card's history says why.
- A card with a pull request or a branch: a new agent is told to check it out first. `--repo` names the repo for a card that names none.
- `--text` is required on the command line. The app and `POST /sindri/agents/wake` may leave the text empty, which only starts or resumes the agent.
- A workflow step that starts on a card waits for the card's own agent, with no time limit. It never cuts a turn short. It also waits while the agent asks
  you something, runs background work or has a message to take. It waits while a terminal is open on the agent, and for 5 minutes after you sent it a prompt.
  It waits 10 minutes after a text whose turn has not begun, or one you typed in Sindri's terminal and did not submit. When the agent rests, Sindri stops it, keeps its conversation and writes `board.card.agent.stopped`. The step's
  node says what the step waits for. You can stop the agent or cancel the run.
- A card has one seat. A second step waits for the first one's agent, also a step of the same run, and says which step or workflow it waits for. A run that a
  step called doesn't wait for the runs above it.
- A run that the card's agent asked for is its tool: its steps don't wait for that agent and never stop it, and messages still go to that agent. Runs by
  anyone else wait while it goes on.
- An agent that was started with no words counts as at rest after 10 minutes. A terminal that is open and not typed in for 30 minutes holds nothing.
- A message that the terminal refused 5 times is not sent again. It stays on the card with its text, and it holds back no later message. Take it back and
  send it again.

- When an agent is brought back, the outcome `resumed` or `started` speaks of the agent alone. `text` in the JSON, and `text queued` on the printed line, say
  what became of your message. Repeat the call with the same `--request-id` to read it again.
- Sindri types into a resumed Claude Code only after its input box shows, because a long conversation takes seconds to load. While no box
  shows, the message waits, and after 2 minutes the card asks you to open the terminal.
- When the screen does not prove that a message arrived, Sindri looks for it in the agent's own conversation. A message that is there counts as delivered.
  One line proves only one message, and only when it is from after Sindri typed that message.
  Sindri sends a message again by itself only when it is certain that the message is not there. Only plain text goes out again, at most once more. Any other
  message stays uncertain and blocks the card. The card says what Sindri knows about it, and you release it or send it again.

Exit 0 delivered or waiting, 1 Sindri is not running, 2 refused and nothing sent, 3 delivery unknown. After exit 3, repeat the call with the same
`--request-id` after a minute. If the answer is still `uncertain`, look at the agent's terminal. Then the owner runs
`sindri board card reply <card> --release <uuid>` with the request id, and Sindri never sends that message again.

### Agents that ended together

When the terminals of many agents close at the same moment, or the computer restarts, Home and the board show one line: "31 agents ended at 04:57, because their
terminals were closed. 12 can come back. The others: 18 were on finished cards, 1 comes back only with Resume on its card." One button brings those 12 back, and
"Not now" takes the line away. After the press the line says how many are back, how many are still to come, and which card's agent did not come back, with the reason. The line goes
away when all are back and no agent needs you. An agent that did not come back keeps the line for a week, or until you hide it. `sindri board card wake --together` does the same as the button. Run it again to read how far it is.
`GET /sindri/agents/ended-together` reads the line and starts nothing.

- Agents ended together when each one ended at most 10 seconds after the one before, in the last 24 hours. One agent alone makes no line.
- Only an agent that lost its terminal, or that Sindri lost, counts. One that finished, that a person ended or that Sindri stopped does not.
- An agent comes back when its card is neither finished nor merged and its conversation can go on. Agents other than Claude Code come back by the button on
  their own card.
- 3 agents start at a time. None starts while less memory is free than `workflow.agent.minFreeMemory`. The others wait and follow by themselves.
- Each agent gets one sentence that says what happened. A second press sends nothing, and the answer says so.
- An agent that exits before it took its sentence stays ended. Sindri can't tell a person's stop from a crash there. Resume on its card brings it back.
- Only a person may press. Sindri refuses an agent session and a paired device.
