# Sindri (C#) — Core errors

Part of the [Sindri C# contract](../sindri.md).

## Errors

**Extension members (RFC 9457 §3.2).** A slice may attach typed members to its `Error` with `error.WithExtension(name, value, typeInfo)` (or a `JsonElement` built with its own source-generated type info; `Aw.Kernel.ErrorExtensions`). The names are camelCase, at most 64 characters and not `type`, `title`, `status`, `detail`, `instance` or `traceId` (a bad or repeated name throws `ArgumentException`: a bug in the slice). `HttpResults.Problem` writes them as top-level members of the ProblemDetails body in the order attached, after the standard ones (ASP.NET's `traceId` follows), and cleans every string in them (values, and member names inside objects) with `SafeText.Clean`: scrubbed, escaped, one line, at most 200 characters; sessions and the human get the same body. An error without extensions answers byte for byte as before. The writer caps each array at 100 items and ends it with a `"…(N more)"` string item, and gives object member names that clean to the same text a `~2`, `~3` suffix; a slice should still bound its own lists. The middleware refusals that carry an `Error` (read-your-writes, caller context) go through `ApiProblems.Write(context, error, status)` and carry them too. The CLI (`Output.Error`) and the UI client (`SindriApiClient.Refusal`) ignore them and use the code and message. Each code that uses them lists the members in its row below. Not carried over MCP tool errors or the event stream's 400 yet.

| Code | When |
|---|---|
| `SND-TRIAGE-001` | A service, or a caller with no device, answered a high-risk question (push, merge, deploy, delete, extra usage, or an `action` the triage doesn't know as harmless), or one whose risk the views can't confirm yet: it stays for a person or an agent session. A paired device counts as a person. Any caller may answer a low-risk question. The owner's reopen of a high-risk row gets the same code: the triage workflow never answers it |
| `SND-TRIAGE-002` | Reopen of an inbox-triage row that is already settled |
| `SND-TRIAGE-003` | Reopen of an inbox-triage row that is not held |
| `SND-TRIAGE-004` | No inbox-triage row for that question key, or the views haven't folded it yet (the dispatcher waits and tries again) |
| `SND-LEASE-001` | Another live process holds the lease |
| `SND-LEASE-002` | This process lost the lease (another took it after expiry) |
| `SND-LEASE-003` | A write carried a stale epoch |
| `SND-LEASE-004` | Nothing is saved right now: the ledger was too busy to renew the lease. Sindri goes on by itself |
| `SND-LIB-001` | A bad `context.sources.library` key (the message names the key path and the allowed values), including a root at `/`, the home folder, or (for a vault) a folder holding `$AW_SINDRI_HOME`, or a root inside another |
| `SND-LIB-404` | No design doc the caller may read has that id: "No design doc '<id>'; `sindri library list` names them" (`GET /sindri/library/{doc}`, 404; PR review page spec §9) |
| `SND-LINEAR-002` | A Linear write with no usable write key (403): "Sindri has no Linear write key (fix: Settings, Connections, Linear, add a write key)" |
| `SND-LINEAR-003` | `GET /sindri/linear/lookups/{team}` for a team Context holds nothing for while the profile picks teams (403): "Sindri only reads teams you picked; OPS isn't one (fix: Settings, Connections, Linear, add OPS)" |
| `SND-LINEAR-006` | A Linear edit, comment or new issue named an id the issue's team doesn't have, or an edit changed a field without sending the value it opened (400): "stateId isn't one of ENG's states (fix: read the lookups again and pick a state from them)", "title has no opened value (fix: send the value you opened with each field you change)" |
| `SND-LINEAR-011` | A Linear write when Linear never confirmed them and the one re-read didn't find them (504, with `outcome: "unknown"` and `clientId`): "Linear didn't confirm the comment on ENG-12 (fix: retry; the same client id is never posted twice)" |
| `SND-LINEAR-404` | The same read when the profile picks no Linear team (404): "Sindri has nothing stored for OPS yet" |
| `SND-MATE-001` | The Centralized Mate is not running, so there is no session to attach to (404; fix: `sindri mate restart`) |
| `SND-MATE-002` | The Mate session could not be started: no claude-code entry in the agent catalog, the Mate folder or launch secret could not be written, tmux refused, the restart took over 90 s, or an earlier start has not ended yet (503) |
| `SND-MATE-003` | The Mate forwarder is not listening, so the Mate would have no route to Sindri; a listener that is not up after 20 s ends with this too (503) |
| `SND-MATE-008` | A start with `onlyIfStopped`, or the recovery after a control plane restart: Rex or tmux did not say in time whether the Mate runs, so nothing was started or stopped (503; try again) |
| `SND-MATE-004` | The Mate watch could not scan the ledger (its scratch store is full or unwritable); nothing is offered and the next scan starts over (503) |
| `SND-MATE-005` | A Mate watch is already running; a home has one (409; CLI exit 3) |
| `SND-MATE-006` | The watch's `--after` is neither an older cursor nor the offered one (400; CLI exit 2) |
| `SND-MATE-007` | The saved watch progress can't be read, saved or matched to the ledger; it is never reset (503; CLI exit 5) |
| `SND-MATE-009` | The Mate has no chat: it isn't running, Sindri has not seen its session yet, its agent has no transcript to follow, its terminal takes no input, or it has not reported its start yet (open its terminal and see what it is waiting for); nothing was typed (503) |
| `SND-MATE-010` | The message was written for the Mate's conversation before a restart or a cleared session; nothing was typed (409) |
| `SND-MATE-011` | The Mate shows a list to pick from, so Enter would pick an option; nothing was typed (409; answer in its terminal) |
| `SND-MATE-012` | The message id was used for another text, or it is older than every receipt Sindri keeps; nothing was typed (409; send with a new id) |
| `SND-MATE-013` | The message receipts can't be read or saved; nothing was typed, and the file is never reset (503; on the computer, run `sindri mate restart`, then move `mate/messages.json` away) |
| `SND-MATE-014` | The place in `before` is not one in the Mate's transcript, or the transcript can't be read (409; ask again without `before`) |
| `SND-MATE-015` | No question to the Mate has that id (404) |
| `SND-MATE-016` | The question id was reused for another card or question, is too old, or was already answered with another text (409) |
| `SND-MSG-011` | The conversation or thread root is not in `messages.db` (404; CLI exit 1): the sync writes a conversation before its messages (messages spec §10) |
| `SND-MSG-025` | `messages.db` is newer than this build, or damaged (503; CLI exit 1); the message keeps the store's own `AW-DATA-*` code (messages spec §10) |
| `SND-PROFILE-001` | No profile file |
| `SND-PROFILE-002` | The profile doesn't parse or doesn't match the schema (file, key path, expected type, fix) |
| `SND-PROFILE-004` | The profile file exists but can't be read (permissions or an I/O error; fix: `chmod 600 <path>`). Not "no profile": `sindri repo add` refuses it instead of writing a fresh profile over it, and the setup step shows it as failed |
| `SND-PROFILE-005` | A profile write (`profile set`, a token or key edit) couldn't write the file (permissions or an I/O error) |
| `SND-MODEL-001` | A `workflow.agent` model key names an agent that isn't in the launcher catalog, a `pin` state that no embedded or approved recipe has, or a `models` default that isn't in its list; the message names the nearest id (`profile validate`) |
| `SND-PROFILE-003` | The `--if-hash` isn't the live profile's: the file changed since you read it |
| `SND-LEDGER-001` | The ledger's schema doesn't match this build |
| `SND-LEDGER-002` | The ledger can't be opened or written, or the human token file can't be written |
| `SND-API-001` | The control plane isn't running (no endpoint record, or nothing answers at it) |
| `SND-API-002` | It accepted the connection but didn't answer the ping within 15 s (the probe connects within 2 s; a refused or timed-out connect is `SND-API-001`), the CLI couldn't connect within 2 s, or the call outlasted `AW_SINDRI_CLI_TIMEOUT` (no cap unless set) |
| `SND-API-003` | `sindri serve` can't listen on the API port: another program has it, it is refused, or the host failed to start listening (the stop is recorded and the lease released) |
| `SND-API-004` | The API answered an error without a catalogue code (an unknown route, a wrong method or `Content-Type`; the HTTP status is named) |
| `SND-API-005` | A handler failed with an unexpected exception; the control plane logged it |
| `SND-API-007` | An unknown `X-Sindri-Caller` value, or a malformed `X-Sindri-Repo` (400; logged, not audited) |
| `SND-API-008` | A command carried an `Origin` header (403; logged, not audited) |
| `SND-API-009` | The command gate wasn't acquired within 5 s: another command is running (503) |
| `SND-API-010` | A command that reads views was refused while the views rebuild; it wasn't run, retry (503) |
| `SND-API-011` | The views didn't reach the sequence in time: an `X-Sindri-After` query waited 2 s, or a command waited for the head; at once while the projector is stalled (503) |
| `SND-API-012` | Every event stream the caller may open is open: 64 in all (429); re-query every 5 s instead |
| `SND-API-013` | A query parameter outside its set: a stats or list `window` that is not `7d`, `30d` or `90d`, a stats `hash` that is not a recipe hash, an engine instances `stuck` that is not `true` or `false`, or an engine history `page` below 1 (400) |
| `SND-ENGINE-001` | The Temporal server, or the SDK call to it, didn't answer: the engine routes answer 503 (fix: `sindri doctor`; `sindri serve` starts the dev server). `GET /status` never fails with it: it counts no stuck instance then (API P13, E-30) |
| `SND-ENGINE-002` | Not an error a call returns: the health problem `GET /status` lists when one or more workflow instances are stuck waiting on a signal or update with no timer, which makes a healthy `health.word` `degraded` (API P13, E-30) |
| `SND-ENGINE-003` | Retired with the recipe engine (v2 PR 4b): no instance parks as `unavailable` any more and `GET /status` no longer lists this problem; the code stays reserved |
| `SND-BUILD-001` | Not an error a call returns: the health problem `GET /status` lists when the running control plane is not the build `bin/cs/current` names ("stale build: serving A, installed B; fix: sindri stop && sindri"); it makes a healthy `health.word` `degraded`, so `sindri status` exits 1. Both stamps are the folder names under `bin/cs/`; a process not running from one (`dotnet run`, a test) has none, and then there is no problem (#1032) |
| `SND-ENGINE-004` | Not an error a call returns: the health problem `GET /status` lists when one or more agent runs have a live session whose turn ended at least 120 s ago (`LaunchRules.IdleAfter`) with no report and the idle sweep hasn't ended it, which makes a healthy `health.word` `degraded`; a `park:` row in Needs you carries each (issue #1000) |
| `SND-ENGINE-005` | Not an error a call returns: the health problem `GET /status` lists ("N agents idle, no report") when the `launches` view has a launch whose session the idle sweep ended as `idle` for a workflow Step and no newer launch of that instance exists (the engine's retry), within 24 h of its end (`StalledLaunches`), and whose instance hasn't moved past it: the item's engine part in the `items` view still holds the instance's root live and, for the root itself, in the launch's state (an ended or cancelled instance, or one in another state, drops it; an item with no engine part keeps it); it makes a healthy `health.word` `degraded`, and `sindri doctor` names each in a `launcher:stalled` warn row. It counts ended sessions, so it never overlaps `SND-ENGINE-004`, which counts live ones (issue #1265) |
| `SND-ENGINE-404` | Temporal has no execution for that address or instance id: a retention edge, or one that never ran (404; `GET /engine/instances/{id}/history`) |
| `SND-GW-001` | A line on `sindri gateway stdio`'s input was not a JSON-RPC request (not JSON, or `method` is not a string); the client sees `-32700` or `-32600` |
| `SND-GW-003` | Sindri answered the stdio gateway with a body that is not a JSON-RPC reply; the client sees `-32603`. Tools are not affected on the next call |
| `SND-GW-002` | The MCP stdio gateway (`sindri gateway stdio`) got no answer from Sindri within its 30 s call deadline; the client sees JSON-RPC error `-32001`. The gateway keeps retrying (100 ms doubling to 5 s) and tells the client `notifications/tools/list_changed` once Sindri is back |
| `SND-AUTH-001` | A `human` caller without the valid per-start token: missing or stale (403; restart the app or rerun the command), or a `prover` label outside a temp or proof home |
| `SND-AUTH-002` | The caller may not run the command: no caller, or one of Sindri's own services on a command it has no grant for. Agent sessions are not refused; see "Agent sessions" below |
| `SND-AUTH-003` | The launch secret doesn't match an open launch, or its launch already ended (403; API P10a, `session wrap` calls; a takeover check on the secret arrives with `step-report` in a later phase) |
| `SND-CLI-001` | Unknown command |
| `SND-CLI-002` | `sindri serve` didn't come up after starting it, or serve couldn't bring up the Temporal dev server (the pinned CLI is missing, it exited, or it didn't answer within 30 s), or `sindri stop` couldn't stop it |
| `SND-CLI-003` | Bad input: a CLI argument or setting that is malformed (a profile hash that isn't 64 hex digits, an `AW_SINDRI_PORT` that isn't 0..65535), or an API request body or value the control plane refused (a 400) |
| `SND-SCHED-001` | A background service run failed |
| `SND-ITEM-404` | No item has that id or alias (404) |
| `SND-ITEM-409` | The item changed since the caller looked (a stale `itemVersion`, or another close won the fact key), or it is already done or cancelled (409) |
| `SND-PROJECT-001` | The Linear project is already on the Projects page, attached or led (409) |
| `SND-PROJECT-002` | Linear and GitHub data unavailable: Context can't answer the Projects page's facts read (503). The page itself still builds from the owner's own state; this is what the facts port returns and what the freshness line reports |
| `SND-PROJECT-003` | Reserved for `--linear` naming a project the store doesn't hold (the check comes with `sindri projects`) |
| `SND-PROJECT-004` | A project field is invalid; the message starts with the field (`name`, `linear`, `state`, `links`, `notes`, `target`, `change`, `branches`, `items`) (400) |
| `SND-PROJECT-404` | No project has that id (404) |
| `SND-PROJECT-409` | The project changed since the caller read it, or another command won the version key (409) |
| `SND-TODO-001` | A todo's text is empty or over 280 characters, a rule the MCP schema can't say (`change` with no field or no version), or a bad client id (400) |
| `SND-TODO-002` | A bad `todo.obsidian` key, or an import that names a vault or note the profile's key doesn't (400) |
| `SND-TODO-003` | A bad date or due word (400) |
| `SND-TODO-004` | A link of no known shape, a PR url on another host, or more than 10 links (400) |
| `SND-TODO-005` | `keep` on a todo with no conflict, an Undo with nothing to undo, or a hold pick with no hold open (409) |
| `SND-TODO-006` | Adding past 500 open todos (409) |
| `SND-TODO-007` | A forbidden character (Control, Format, line or paragraph separator), a note marker or a markdown link in a todo's text (400) |
| `SND-TODO-008` | `import` with nothing to import: the note has no importable open line (409) |
| `SND-TODO-010` | An id prefix that matches several todos (CLI only) |
| `SND-TODO-404` | No such todo (404) |
| `SND-TODO-409` | The todo changed since the caller read it (a stale version), or the note moved since the caller's view (409) |
| `SND-TODO-423` | A write to a todo with an open both-places conflict; a version has to be picked first (423) |
| `SND-TODO-429` | The 21st add in an hour from one session, or from one piped CLI caller; carries `retryAfter` (429) |
| `SND-REVIEW-001` | A bad `review` profile key: a login, panel, glob or regex, a duplicate check id, an unknown `settings` or `extends`, a cycle, `when: []`, or a `need` with other than one key (names the key path and the allowed values) |
| `SND-REVIEW-002` | A `review.projects[].project` that isn't on the Projects page: "No project <id>. `sindri projects` lists them." (checked at approve) |
| `SND-REVIEW-003` | A `command:` need: "Command checks wait for the sandbox. Use `ci:` with the CI job that runs it." |
| `SND-REVIEW-004` | A review route for a repo Sindri doesn't sync: "Sindri doesn't sync <owner/repo>. Add it to `context.sources.github.repos`." (409) |
| `SND-REVIEW-005` | A `review.projects[].repos` entry that `context.sources.github.repos` doesn't list (names the key path) |
| `SND-REVIEW-006` | A fix task's item was created but its thread wasn't posted; answered inside the 200 body as `postCode`, never as an error status |
| `SND-REVIEW-007` | A review route before `review.login` is set: "Set your GitHub login on the Reviews tab first." (409) |
| `SND-REVIEW-404` | A review route for a PR the forge does not have: "PR not found" (404) |
| `SND-REVIEW-503` | Offline, and this PR isn't cached yet: "Offline, and this PR isn't cached yet" (ProblemDetails, HTTP 503) |
| `SND-REQ-001` | A request has an unknown kind, no text, or more than 65,536 characters (400; API P4) |
| `SND-REQ-002` | Too many open requests: 200 in the repo or 500 in all, counted for a `session` caller (429; API P4) |
| `SND-DEC-404` | No decision has that id (404; API P4) |
| `SND-DEC-001` | The choice isn't one of the decision's options, or the note is over 65,536 characters (400; API P4) |
| `SND-LAUNCH-001` | The terminal viewer didn't open the launch (503). On a tmux host the session keeps running and the code is on `launch.started`'s `viewer`; with no host it is a `launch.failed` (API P10a) |
| `SND-LAUNCH-002` | No terminal viewer is available here: no Warp, the template's binary isn't on `PATH`, or no GUI session (503; API P10a) |
| `SND-LAUNCH-003` | The agent CLI isn't on the login `PATH`, or the target isn't in the catalog (`detail: not-in-catalog`) (404; API P10a) |
| `SND-LAUNCH-004` | The item's repo isn't on disk (404; API P10a) |
| `SND-LAUNCH-006` | No session to resume or attach to; the mode falls back to Open (404; API P10a). `-005` is unassigned and stays unused |
| `SND-LAUNCH-007` | The launch was interrupted: Sindri restarted mid-launch, or the request waited 5 min in the launcher's queue, or did not start within 60 s of leaving it. A launch is never retried; a card's message whose first start ended this way asks for a new launch, 3 starts at most (503; API P10a) |
| `SND-LAUNCH-008` | A launch is already in progress for the item (409; API P10a) |
| `SND-LAUNCH-009` | The launch timed out, or tmux could not start the session: the 15 s host start or tmux problem (`launch.failed`, `detail.stage: host`), the viewer's window (a viewer outcome), or E-1's backstop (`stage: backstop`): 30 s for the launch, and 120 s of its own for the worktree (504; API P10a) |
| `SND-LAUNCH-010` | The target's spend today reached its `dailyBudget`, or a `dailyBudget` is set on a target with `usage: none` (`detail: no-usage-reader`) (429; API P10a). The budget states on `GET /launch/targets` are `none`, `ok`, `soft`, `hard`, `no-usage-reader` and `counting`: `counting` means a budget is set and the agent's first spend read of the day hasn't landed, so the list answers at once and refuses nothing; an open still waits on the real read (#3418). |
| `SND-QUOTA-001` | A stream's worst-case cost plus what is spent and held would pass the daily cap, so it does not start (`QuotaLedger.Reserve`). A held reservation is released only by a settle, or by an abort after its lease ran out |
| `SND-QUOTA-002` | A usage reader could not say how much of an allotment is used. The billing governor fails closed: it never moves to extra usage on a read it could not make |
| `SND-QUOTA-003` | A quota reservation was asked for an amount that is not above zero |
| `SND-QUOTA-004` | The owner answered for a launch that has no ask today, or that ended |
| `SND-LAUNCH-011` | `launcher.json` (or an agent entry in it) isn't valid: an unknown key in a section, a bad kind, a placeholder outside the closed set, an entry that lacks `label`, `bin`, `open` or `sessionId`, a `sessions.pollSeconds` outside 1 to 30. The collector reads the built-in agents and the default settings instead and shows one problem row (collector CO-2a). Each error names the section and key at fault (`sessions.pollSeconds is 1 to 30`), so a fix is per section even though the fallback is the whole file |
| `SND-LAUNCH-012` | The agent entry isn't approved for unattended Steps: `detail.reason` is `not-approved` or `hash-changed`, with the `current` and `approved` hashes (403; launcher SL8; API P10a) |
| `SND-LAUNCH-013` | A Step asked for a model or a policy and the entry's matching form is `none`; nothing launches (400; launcher L-17; API P10a) |
| `SND-LAUNCH-014` | The sandbox isn't available on this box; `detail.reason` is `no-bwrap`, `no-user-namespace`, `no-user-manager`, `no-cgroup-controllers`, `no-forwarder` or `unsupported-platform`. Kind **no runtime**: a deskCapable Step takes the `runtime.unavailable` transition, any other parks NoRuntime (503; sandbox spec SB11, §6) |
| `SND-LAUNCH-015` | The target or its form can't be confined to the Step's policy; `reason` is `form-none`, `form-reserved`, `tool-not-expressible`, `bin-denied`, `path-hidden`, `host-not-tmux`, `worktree-outside-repo` or `no-stored-plan`. Kind **launch park**: Resume starts a new run (409) |
| `SND-LAUNCH-016` | The sandbox self-check failed; `reason` is the canary (`fs-deny`, `fs-write`, `path-look`, `git-ref`, `env`, `login`, `hooks-run`, `net-forward`, `net-deny`). Kind **launch park** (409) |
| `SND-LAUNCH-017` | The target's model login isn't available from the chosen credential source; `detail.reason` is `no-login`, `expired` or `source-unsupported`, `detail.source` is `owner-copy` or `separate-login`. Kind **no runtime**; never falls back to another source (409) |
| `SND-LAUNCH-018` | The agent GitHub App token couldn't be minted (`reason`: `no-key`, `http-<status>`, `no-network`). Kind **step failure** (503) |
| `SND-LAUNCH-019` | A sandbox limit ended the session (`reason`: `memory`, `wall`). Kind **step failure** (`step.failed(limit)`), never auto-retried. Catalogue only: it rides on `session.ended` and `step.failed` and has no HTTP class |
| `SND-LAUNCH-020` | The cap on concurrent sandboxed sessions is reached (`reason`: `sessions`). Kind **resource wait**: the launch activity retries until the state timeout; an attended open is refused at once (503) |
| `SND-LAUNCH-021` | The host-side prepare of the repo's packages failed (`reason`: `install-failed`, `lockfile-missing`, `timeout`). Kind **step failure** (503) |
| `SND-LAUNCH-022` | The `pre-push` guard of a Step's worktree couldn't be written, so the Step isn't launched without it (409) |
| `SND-SANDBOX-001` | The Allow button can't allow that (`POST /sindri/sandbox/allow`): a blocked tool, a path that is never allowed, a host or path nothing was blocked on in that run, a path outside the home, or a run whose item has no repo. The detail is the owner's sentence. Kind **conflict** (409) |
| `SND-LAUNCH-025` | The launcher's host is `t3` and T3 Code can't be reached: not running, its `t3` CLI missing, or a tool call failed or answered something Sindri can't read; nothing starts, or a stop records nothing (`docs/csharp/sindri-launcher.md` "The t3 host") |
| `SND-LAUNCH-026` | The launcher's host is `t3` and no T3 Code project's folder holds the item's repo; nothing starts (fix: `t3 project add <repo>`) |
| `SND-LAUNCH-027` | The launcher's host is `t3` and T3 Code has no enabled provider for the launch's agent (`claude-code` → Claude, `codex` → Codex, `cursor` → Cursor); nothing starts (fix: enable it in T3's settings, or open with another `--agent`) |
| `SND-LAUNCH-028` | No agent in the catalog may run an unattended Step, so a challenger (the scoping second opinion) has nowhere to run; the Step parks (fix: `sindri launch show`, put an agent's argvHash under `agents.<id>.stepArgvHash`; the edit applies on save). With one usable agent the challenger stays on it and the model pick takes the drafter's model out of the candidates (`SND-MODEL-003` when none is left) |
| `SND-LAUNCH-029` | A fact a Step reads would be written over a file git tracks in the Step's worktree; the launch is refused and the file is left as it is (`docs/csharp/sindri-launcher.md` "Fact files"; fix: rename or untrack that file, or the fact) |
| `SND-LAUNCH-030` | The agent entry's `sessionIdPattern` timed out on a session id (2 s limit, non-backtracking), so the id was refused unjudged, not as a mismatch: an argv build (open or resume) fails with it, a heartbeat or exit report that carries the id returns it (the heartbeat still counts and the exit still ends the session), and `session wrap` prints it on stderr when a hook file or a scanned file hit the limit. `-014` is reserved by the sandbox spec (a gap, not a reuse) (launcher L-9) |
| `SND-LAUNCH-404` | No launch has that id: `GET /sindri/launches/{launchId}` (404; API P10a) |
| `SND-MODEL-004` | The launch probe couldn't read an agent's model list (`codex debug models` failed or took over 5 s, or the agent has no list: Cursor, an added entry). Informational: the target shows `no-model-list` in its limits, the agent's models stay empty, nothing is invented and no launch fails; a pick for that agent is the agent's own default (model-pick spec §3) |
| `SND-MODEL-005` | A person picked another agent or model for a session whose agent can't be replaced: no `run_agent` step, held by a person, ended, or the run has switched four times. The message says which; the session goes on |
| `SND-MSG-001` | Messages has no Slack connection (409, CLI exit 1) (messages spec §10) |
| `SND-MSG-002` | Slack refused the Messages token: HTTP 401 or `ok:false` with `invalid_auth`, `not_authed`, `token_revoked`, `token_expired` or `account_inactive` (403: its kind is Forbidden, like every refused credential; CLI exit 1); the message names the Slack method and slug |
| `SND-MSG-003` | `ok:false` `missing_scope`: the message names the scope Slack's `needed` field gives (403, CLI exit 1) |
| `SND-MSG-005` | Slack rate-limited a method (a 429, or `ok:false` `ratelimited`), or the method is still held from one: only that method waits, every other method goes on; the message and the `retryAfter` extension carry the seconds (Retry-After, 60 when Slack sends none) (429, CLI exit 1) |
| `SND-MSG-019` | The workspace blocks the Slack app: `ok:false` `team_access_not_granted`, `access_denied`, `ekm_access_denied`, `org_login_required` or `app_restricted` (guessed slugs until the P0 probe reads the real ones) (403, CLI exit 1) |
| `SND-MSG-024` | The token belongs to a different Slack workspace than the `slack:messages` connection (409, CLI exit 1) |
| `SND-MSG-030` | A pasted token is not a User OAuth Token: a bot (`xoxb-`), app-level (`xapp-`) or cookie (`xoxc-`) token, or anything not `xoxp-`, refused by prefix before any call; also Slack's `not_allowed_token_type` (400, CLI exit 2) |
| `SND-MSG-033` | Slack could not be reached (no network, DNS, a timeout); nothing was read (503, CLI exit 1). A redirect, an HTTP 5xx or a reply that is not Slack's JSON is `SND-CONN-012` |
