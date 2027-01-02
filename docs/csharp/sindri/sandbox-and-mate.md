# Sindri (C#) — Sandbox, scrub, Mate, and self-heal

Part of the [Sindri C# contract](../sindri.md).

## Sandbox contract (sandbox spec; SB-0)

The sandbox's types, codes, goldens and profile keys are specified in `docs/csharp/sindri-sandbox.md`. In this page's terms: `session.ended` gains
the reason `limit` with `kind`, `limit`, `peak` and `peaks` (all left out of the JSON when null), `launch.started` gains an optional `sandbox`
summary, and `sandbox.denied` and `sandbox.limit-hit` are public events that invalidate the `launch` and `item` views; `sandbox.learn-ended` (from `sindri sandbox learn off`) is public and invalidates none. The codes `-014` to
`-021` are in the table above. No sandbox behavior exists before SB-1; the product Host refuses every Step launch with `-014` until SB-5a.

## Scrub and the pre-commit hook (cutover unit 4.1)

`sindri scrub` is local (no control plane). Its scan is `Aw.Scrub`, which `sindri-server` also calls before it pushes. Bare, it redacts standard input through `Aw.Redaction`; `--staged` scans the added lines of `git diff --cached --unified=0` and exits 1 with `SND-SCRUB-002` on a finding (each line alone, plus the consecutive lines after a `-----BEGIN ` line as one text for the `private-key` rule, reported at the BEGIN line; the pre-commit hook turns that into a refused commit); `--install-pre-commit [--repo PATH] [--bin PATH]` writes the hook at `git rev-parse --git-path hooks/pre-commit`. `--pushed <sha>[:<remote sha>]...` scans the commits a push would send (issue 5377): for each ref, every commit that no remote-tracking branch holds and the remote sha does not reach, one commit at a time, because a secret added in one commit and removed in the next still reaches the remote. A merge counts only for the lines that are new against every parent. A finding exits 1 with `SND-SCRUB-007` and names the commit, file and line, never the value; a commit list or a diff it can't read in full exits 2 with `SND-SCRUB-008`. Its caller is the sandbox's agent-app pre-push hook ([sindri-sandbox.md](../sindri-sandbox.md), "GitHub (agent-app)"). `SND-SCRUB-003` is a foreign hook or a `core.hooksPath` (nothing is written there), `-004` not a repo, `-005` a failed `git diff`. The hook body is v3 (marker `# sindri-pre-commit v3`, no shape line, the stable `~/.local/bin/sindri` baked in, fails closed with `sindri-scrub: ... not found` and a fix naming `./setup.sh`); the installer replaces v2 (`# sindri-pre-commit v2`) and v1 (`# sindri-scrub-pre-commit v1`) and refuses anything else. `repo onboard` installs it through `IRepoHooks` after approval, and doctor reports one `pre-commit:<repo>` line per profile repo (`IRepoHookStates`). Git is reached through the `IPreCommitGit` port (`GitPreCommit` in Infrastructure, over `GitProcess`: the hook path, `core.hooksPath` counts as foreign unless it sits in the git directory, and the staged added lines), and the installer is the `IPreCommitInstaller` port (`PreCommitInstaller` in the scrub slice) so that `PreCommitRepoHooks` (the `IRepoHooks` adapter; it bakes in the stable `~/.local/bin/sindri`) and `RepoHookStates` (the doctor's reader) reach it without crossing slices. `NoSecretCheckHook` is no longer registered.

## Centralized Mate (Boards PR 8)

The Mate is one persistent, repo-less coordinator agent. It has the owner's rights on every board and repo: it moves cards, runs workflows and starts agents (`agents_start`). The ledger names it `human:mate`. A few actions stay with the owner in person, such as `sindri mate switch` and merge permissions (`OwnerCaller`).

1. `sindri mate restart [--fresh]` (or Start in the drawer, `POST /sindri/mate/restart`) starts the **Mate forwarder**, stops the old `snd-mate` tmux session, mints a fresh launch secret and starts the agent in `<home>/mate/`. Each agent gets Sindri's tools its own way (`MateArguments`, `MateFolder`), see the table below. In tmux its environment is a fixed list of variables, without Sindri's tokens and `GH_TOKEN`.
2. The forwarder (`MateForwarderService`) is a second loopback listener on a free port. It answers only `POST /sindri/mate/mcp`, adds the Mate's launch id and secret itself and forwards to the control plane. The Mate's config names the forwarder's URL and holds no secret.
3. The control plane's `/sindri/mate/mcp` route is guarded by `MateLaunchAuthMiddleware`, which runs before `UseMcpCaller` (that middleware strips the secret header). It needs the Mate launch id and the secret that matches the stored hash. Anything else is `403 SND-AUTH-003` and never reaches MCP. Another launch's secret is refused too.
4. On that route `tools/list` shows every Sindri tool and the tools of running toolkits (`MateToolPolicy`). The verified call is a person with `IsMate` set. Only this route sets `IsMate`, so an agent that the Mate starts is an ordinary session.
5. `sindri mate status [--json]` (`GET /sindri/mate`) reads the session and the forwarder port and starts nothing. The terminal route `GET /sindri/sessions/claude-code/snd-mate/terminal` streams the session. The state is `running`, `stale` (the agent runs but this control plane has no forwarder for it) or `stopped`. A Mate whose agent ended reads `stopped` and keeps its `attach` command, so its last output stays readable (issue 5955).
6. The listener closes and the secret expires when the control plane restarts. The surviving Mate loses its tools. Sindri brings it back by itself (issue 5966, below).

| Agent | Sindri's tools | Instructions | Your own MCP servers |
|---|---|---|---|
| Claude Code | `--mcp-config <home>/mate/mcp.json --strict-mcp-config` | `--append-system-prompt` | not loaded |
| Codex | `-c mcp_servers.sindri.url=…` | `AGENTS.md` | loaded |
| Antigravity | the workspace plugin `sindri-mate` | `AGENTS.md` | loaded |
| Any other, such as Cursor | refused with `SND-MATE-002` before a folder, a secret or a session is made | | |

### Across a control plane restart (issue 5966)

Each start saves `wanted`, the `agent`, its `conversation` id and a `note` in `<home>/mate/state.json`.
It also saves the MCP port (`forwarderPort`), the launch ID (`launch`) and the block Rex created (`rexBlock`). The secret stays in memory.
A live Mate reads `stale` until the port and launch ID match the current forwarder. This also covers older records and port reuse.
When Rex reports a placed block, its ID must match too. The status response still shows the current listener's port and the live session's attach command.

- **Resume.** `sindri mate restart` hands the saved id to the agent's own resume command from the launcher catalog: `claude --resume <id>`, `codex resume <id>`, `agy --conversation <id>`. Claude Code gets an id Sindri chose (`--session-id`) at the first start. Codex and Antigravity report theirs: every 30 seconds the record takes the id the session collector sees for the agent in `<home>/mate` (a session tmux reports must be `snd-mate`).
- **Fresh.** `sindri mate restart --fresh` (`POST /sindri/mate/restart?fresh=true`) begins a new conversation.
- **By itself.** After serve starts and holds the lease, `MateHost` waits for the collector's first pass (20 seconds at most). A Mate with `wanted: true` whose agent still runs, or whose tmux session is gone with the computer's restart, is then replaced by a start that resumes its conversation, with a new forwarder port and secret. A manual restart that already restored the Mate prevents a second start. If Rex shows a stale block later, the next 30-second check replaces it while the Mate is still wanted.
- **Stays stopped.** A Mate whose agent ended is recorded as `wanted: false` and is not started. Only the 30-second look and the recovery record that, after Rex and tmux both said so twice: a host that does not answer ends nothing (`SND-MATE-008`, tried again). A Rex session whose block is not placed yet counts as a running Mate. A home from before `state.json` starts only a Mate that still runs.
- **Can't resume.** A start that can't resume (no conversation with that agent, no id, an id that fails the catalog's pattern) begins a new conversation. A resumed agent that ends within 3 seconds is followed by one new conversation, never by a second resume. Both put the reason in `note` of the status; the drawer shows it under the title.
- **Failure.** Nothing is stopped or started while the forwarder can't listen (`SND-MATE-003`) or Rex or tmux don't answer (`SND-MATE-008`), tried 5 times, 2 seconds apart. Any other failure is one warning in serve's log: run `sindri mate restart`.

Not yet proven on real providers: the argument order `codex -c … resume <id>` and `agy --conversation <id> --prompt-interactive <task>`.

### Another agent goes on as the Mate (issue 5696)

**Which agent starts.** Resume keeps the conversation’s agent. A new conversation uses your `sindri mate switch` pick or the first installed, signed-in agent with usage left:

1. Antigravity on its CLI default
2. Claude Code on Opus
3. Codex on its newest Astra model

`workflow.agent.pin.<agent>` overrides the default. Antigravity takes `--model` only for a pick or pin listed by `agy models`. If none can start, Sindri tries `workflow.agent.target` or Claude Code.

**At a usage limit.** `MateHost` looks at the Mate every 30 seconds. When the last turn ended at a usage limit, the next agent of the order goes on. Nobody is asked, and `note` in `GET /sindri/mate` says who answers now and why.

- With `workflow.agent.switchOnLimit: off`, Sindri starts nothing. The session stays open, and `note` says until when the agent is out, if Sindri knows. The same holds when no other agent can start.
- An agent that hit its limit is left out until its limit ends. When nobody knows the end, it is left out for an hour. An agent that could not start is left out for an hour too.
- When every other agent fails to start, the old agent comes back on its own conversation.
- A Mate that ended or that you stopped stays stopped.

Claude Code reports its limit (and a local-proxy `API Error: 400 unknown provider for model` outage) through a hook that writes `<home>/mate/limit`, with a transcript fallback for that outage. For Codex, Sindri reads the session file. Antigravity gives no sign that Sindri knows, so at its limit you switch by hand.

**On demand.** `sindri mate switch [<agent>] [--model <id>] [--effort <effort>]` is `POST /sindri/mate/switch` with `{"provider", "model", "effort"}`. Each field may be left out. With none, the next agent of the order goes on. Only you can call it at this computer: an agent session, the Mate and a paired device are refused (`SND-AUTH-002`).

- While the Mate answers, the switch waits. It runs within a few seconds after the answer ends.
- Sindri refuses an agent that can't start (`SND-WAKE-009`), one that is out of usage (`SND-WAKE-010`), and an effort the agent doesn't have (`SND-WAKE-015`). Then nothing stops.
- An Antigravity model has its effort in its id, so `--effort low` takes the `-low` model of the same family.
- When the new agent can't start, the old one comes back on its conversation, and the answer is `SND-MATE-002`.

**What the new agent knows.** `state.json` keeps one conversation per agent, so an agent that was the Mate before resumes its own conversation. Sindri writes `<home>/mate/handoff.md` with the last messages, the cards they name, the open question and your message without an answer. What was said is fenced as untrusted, and none of it is on a command line. Your message is handed over for an answer once, by its id. If the second agent stops too, the third one is told that another agent already got the message.

Sindri can't read an Antigravity conversation yet. The handoff then says so.

### Names per home (issues 5792, 5954)

The default home (`$AW_STATE_DIR/sindri-app`, else `~/.agentic-workflow/sindri-app`) keeps the tmux socket `sindri-launch` and the Rex label `sindri-mate`. Any other home adds `-` and the first 8 hex digits of the SHA-256 of its full path: `sindri-launch-1a2b3c4d`, `sindri-mate-1a2b3c4d` (`HomeScope.Suffix`). A second Sindri on the box no longer finds, stops or replaces the first one's Mate and agents.

A Sindri with its own `HOME` or `AW_STATE_DIR` has a default home of its own. It gets the plain names only when the account has no Sindri installed (issue 7062). Sindri looks for the folder `.agentic-workflow/sindri-app` in the account's own home folder. `HOME` doesn't count there: Linux reads `/etc/passwd`, macOS takes `/Users/<account>`. If that folder exists, only that Sindri has the plain names, and every other home gets the hash. Before this rule a scratch Sindri with its own `HOME` used `sindri-launch` too. tmux falls back to `/tmp` without a word when the folder in `TMUX_TMPDIR` is missing, so that scratch Sindri reached the installed one's server.

### The chat with the Mate (issue 5668)

`GET /sindri/mate/messages?after=&conversation=&before=` reads what you and the Mate said, and `POST /sindri/mate/messages` with `{id, text, conversation}` types one line into its terminal. `sindri mate say <text>` does both from the command line.

A card's agent asks the Mate one question with `mate_ask` (`sindri mate ask <card> <question>`), and the Mate or you answer with `mate_ask_answer` (`sindri mate answer <id> <answer>`). Sindri types one fixed line with the two ids into the Mate's terminal; the question is read with `mate_ask_get`, fenced. A card has one open question at a time, and a restart of Sindri forgets the open ones.

- **Who:** only the owner, at the computer or on a paired device. Both services refuse every agent session, the Mate too (`SND-AUTH-002`). An agent outside a sandbox can still read the same words in the transcript file.
- **Which session:** the Claude Code, Codex or Antigravity process that runs in the Mate's terminal right now. Sindri asks its own tmux server for the process in `snd-mate`, for each read and again right before the text and before Enter. In Rex, the process must run and carry the Mate's block (`REX_BLOCK`). A replaced Mate never gets the text. The oldest agent in the terminal is the Mate; an agent it started never is.
- **Two Sindris on one computer:** another Sindri's Mate never gets the text. Each home has its own tmux server and its own Rex label (above).
- **No chat:** Cursor, and a Codex process that writes to another transcript than its session id says.
- **Known gap:** `/clear` keeps the process. Until Sindri's next look at the sessions (2 to 30 seconds), a text for the cleared conversation can land in the new one. In the same seconds after a start, a process that sets the Mate's `REX_BLOCK` by hand can show its own conversation as the Mate's; the text still goes to the Mate's block.
- **Reading:** the newest 50 messages, or up to 50 after the place `after`. `conversation` names the agent session and its process, without their ids. When it changes, the Mate started again, and a text for the old name is refused. A Mate that resumed the old transcript answers `continues: true`: the messages still follow `after`. In a new transcript `after` doesn't count.
- **Older messages (issue 6039):** `before` answers with up to 50 messages before a place, oldest first. It needs `conversation` and comes without `after` (`SND-CLI-003`). Start with the `seq` of the oldest message you have. While `earlier` is true, send the answer's `before` as the next one. `more` is false in it. An answer without `before` in the request has that field only when it holds no message and `earlier` is true.
- **A page can be short, or empty:** Sindri reads backwards from the place, at most 4 MB for one answer. A huge tool result can use that up. Go on while `earlier` is true; each `before` is lower than the last. A message whose own line is over 4 MB is left out.
- **A huge tool result at the end (issue 6936):** when the last 4 MB hold no message, the newest read goes on backwards until it finds one. It stops after 16 steps of at most 4 MB and then gives the place in `before`.
- **Refused places:** `SND-MATE-014` when no whole line starts there or the transcript can't be read, `SND-MATE-010` for another conversation, and `SND-MATE-009` without a Mate. Then read again without `before`. A rewritten file in which a line still starts at that place is not told apart.
- **An older Sindri** ignores `before` and answers with the newest messages. A client stops when a message's `seq` is not lower than the `before` it sent.
- **The text:** from the agent's transcript, as plain text. Control characters go first, then secrets, then the start of a text over 20,000 characters (`cut`).
- **Sending once:** `id` is a UUID version 7. The receipt is saved in `<home>/mate/messages.json` (mode 0600, no text) before the first key. A repeat of an id answers the saved outcome while its receipt is kept, and it never types.
- **Outcomes:** `delivered` (the input box showed the message, and Enter took it away), `sent` (typed, but the box could not be read back) or `uncertain` (it may have arrived). After `uncertain`, look in the terminal first: the text can still stand in the input box, and the next message would be added to it.
- **Limits:** 500 receipts stay. An id at or below the youngest removed one is refused, so an old message is never typed twice. A text is one line of at most 4,000 characters. A text that starts with `/` or `!` is refused: such commands only work in the terminal. `exit` or `quit` alone (any case) is refused too, because it ends the agent. For Claude Code, `?` as the first character is refused too, because it opens the help.

### The chat with any other session (issue 7040)

The owner reads and writes a session with `GET` and `POST /sindri/sessions/{provider}/{id}/messages`. The shapes are the Mate's chat's. The rules for the text, the receipt and older messages are the same too.

- **Who:** only the owner. Both services refuse every agent session. A paired device reaches both routes until the owner revokes it. The ledger names the device for each send.
- **Read:** `?after=&before=&conversation=` gives `{conversation, state, messages: [{seq, from, at, text, cut}], earlier, more, continues, canSend, before?}`. `from` is `you` or `agent`. `state` is `idle`, `working`, `asking`, `unknown` or `ended`.
- **Which transcripts:** Claude Code, Codex and Antigravity, for a live session or one that ended in the last 10 minutes. `conversation` is null for other agents, and while the transcript isn't there.
- **`canSend`:** true only for a live session on Sindri's own tmux server whose process is in the pane. It is false for Rex, for your own tmux, for an agent that another one started in the same terminal, and for the Mate.
- **Send:** `{id, text, conversation}` answers `{id, outcome}`. A repeat of an id answers the same and never types. The receipts are in `<home>/sessions/messages.json`.
- **Never a blind Enter:** Sindri types nothing when the screen shows a question or the session is reported as `asking` (`SND-CHAT-003`), a draft (`SND-CHAT-008`) or no input box it can read (`SND-CHAT-007`). It sends Enter only when the box shows the text. A box without a frame is read for Codex only; any other agent gets `SND-CHAT-007` there. It must show exactly that text, over the model (the first part of the footer) it had before. In every other case it sends no Enter and answers `uncertain`, and the text can stay in the box.

### Watching for events (issue 5730)

`sindri mate watch --until-event [--after CURSOR] [--for DURATION] [--json]` (`GET /sindri/mate/events?after=&for=`) waits for one batch, prints it with its cursor and exits. Nothing is read while nothing is appended to the ledger; events within 500 ms of the first are one batch. What wakes it: a card's run ending or waiting for the owner, card moves, blocked moves, link conflicts and primary PR changes, every pending decision and workflow question, and merged, reviewed, checked or conflicting PRs that a card links (the PR ones need `workflow.poll.observeBoardPrs: true`).

- Passing the printed cursor as `--after` on the next watch acknowledges the batch. Without it the same batch is delivered again. An older cursor reads history and moves nothing (`historyAfter` is the next page).
- The first watch of a home starts at the ledger's head. Progress is in `<home>/mate/cursor.json`; a damaged file is never reset (`SND-MATE-007`).
- One watch at a time per home (`SND-MATE-005`). Any caller may watch, and may act on what it sees with any Sindri command: an event grants and removes nothing.
- Exit codes: 0 a batch or history, 1 `--for` passed (silent), 2 usage or a refused cursor, 3 a watch already runs, 4 disconnected or Sindri not running, 5 the progress or scan store can't be used. `--for` takes `30s`, `5m` or `2h`.
- With `workflow.poll.observeBoardPrs: true`, `sindri mate restart` gives the Mate the watch instructions and a first task that starts it. Not yet proven on real providers: that each of Claude Code, Codex and Antigravity resumes on the command's exit without polling.

`board_pr_radar` (MCP, read-only) lists the open PRs on the boards with CI and conflict state, oldest first; `FencePlan.BoardPrRadar` puts each PR title, author, ref and board name inside the untrusted fence.

Limit: the Mate session is a plain Rex or tmux session. It is not inside the Step sandbox, because the sandbox plan needs a repo and git paths and the Mate has none.

## Self-heal (Boards spec PR 9, REQ-13)

Self-heal has two tiers. Tier 1 is `scripts/sindri-self-heal.sh`. An agent, or the toolkit's scaffolding, runs it when Sindri looks degraded. It reads `sindri status --json`, then runs at most 2 fixes, each at most 3 times:

| What is wrong | The fix |
|---|---|
| `status --json` gives no status (the control plane is down) | `sindri --headless` |
| `views.stalled` with a `stalledAt` (the views stopped on an event) | `sindri views rebuild` |

That table is the whole allowlist (`HEAL_ALLOWED` in the script). The script picks a fix by name. No text from the command line or from Sindri's answers becomes a command. It never runs `sindri restart`, `sindri mcp register --apply` or `sindri repo onboard`. A repo that isn't onboarded has no Tier-1 fix: `sindri repo status` reads `onboarded` for every repo in the profile, so no answer names a repo to onboard. `--check <word...>` says whether the allowlist lets a command line run (exit 0) or not (exit 3), and runs nothing. The guards, in order:

1. `AW_SINDRI_DISABLE=1`: one line, exit 0.
2. `AW_SINDRI_SELF_HEAL_DEPTH` set and not 0: exit 3, so a run never starts another. The script sets it to 1 for every `sindri` it runs.
3. `$AW_STATE_DIR/self-heal.lock`: its first line is the last run's start time in epoch seconds. A run within 5 minutes of that exits 3 and says how long to wait.

Exit codes: 0 healed or nothing to do, 1 still degraded, 2 usage, 3 refused. A stall that comes from the ledger (no `stalledAt`) is not a Tier-1 fix, and neither is any other health problem. Those go to Tier 2 and exit 1.

Tier 2 is `sindri self-heal draft [--json]` (slice `WriteSelfHealDraft`). It runs in process and never starts or calls serve.

It reads the failure on standard input and scrubs it through `ITextScrubber` (`Aw.Redaction`). Then it writes the draft to `$AW_STATE_DIR/self-heal/drafts/<sha256>.md` through the `ISelfHealDrafts` port (`FileSelfHealDrafts`: folder 0700, file 0600). The name is the SHA-256 of the scrubbed text, with line ends and trailing blanks evened out. So the same failure gives one file, and a second run leaves it as it is.

Tier 1 sends each problem's code and `clause`, not its `text`. A text can carry an age ("Service index failed 9 min ago"), and that would make a new file each run. Nothing posts a draft anywhere.

A failure that names an expected policy refusal gets no draft: the list is `SelfHealDraft.ExpectedRefusals` in Core (`SND-AUTH-002`, `SND-BOARD-003`, `SND-SETUP-009`, `SND-WT-004`, `SND-QUOTA-001`, `SND-REMOTE-001` to `-004`). It prints `draft written: <path>`, `draft already there: <path>` or `no draft: <code> is an expected refusal, not a fault`, all exit 0. Empty input is `SND-CLI-003`, exit 2. `--json` prints `{path, created, refusal}`.

`GET /sindri/status` says what the folder holds (#5152). Its `selfHeal` field is `{count, newestAt, folder, unreadable}`, read through `ISelfHealDrafts.Status`:

- `count` is the number of files named like a draft: 64 lower-case hex digits, then `.md` (`SelfHealDraft.IsName`). A half-written `.tmp-<pid>` file and a file a person put there are not counted.
- `newestAt` is the latest write time among those files.
- `folder` is the full path.
- `unreadable` is true when the folder is there and Sindri can't list it. `count` is then 0 and means "not known".

The status leaves `selfHeal` out while there is no draft and the folder can be read, or is not there yet. A draft is not a health problem: `health.word` does not change. The System page shows the field as one line and a toast (`docs/csharp/sindri-ui.md`, "What the Health page shows").

