# Sindri (C#) — Callers, auth, and command chain

Part of the [Sindri C# contract](../sindri.md).

## Callers and auth

Every request is classed from its headers before any handler runs (API spec §6). The actor on the events it records is
composed by the host from the class and the client label, never taken from a header.

| Header | Values | Effect |
|---|---|---|
| `X-Sindri-Caller` | `human`; `session` or missing; anything else | `human` or `session` (the default). Any other value, or two values, is 400 `SND-API-007` (logged) |
| `X-Sindri-Terminal` | `1` | Informational (sent with `human` when stdin is a terminal); it decides no authority |
| `X-Sindri-Client` | `cli`, `ui`, `prover`, `mcp` | Names the actor: `human:cli`, `human:ui`, `human:prover`, else `human:http`; `session:cli`, `session:mcp`, else `session:http`. An unknown label counts as none (logged) |
| `X-Sindri-Repo` | a repo name | Scopes the caller (enforced from P3); a malformed name is 400 `SND-API-007` |
| `X-Sindri-Launch` | a launch id (`LCH-…`) | The launch Sindri started this session under (the CLI sends its `AW_SINDRI_LAUNCH`); `CallerContext.Launch` is set for a session caller only, so the engine can tell Sindri's own step children from an owner-started session; it makes the call a session even under `human` (#1002). A malformed id is 400 `SND-API-007`; one with no open launch is 403 `SND-AUTH-003` |
| `X-Sindri-Token` | the per-start token | Required with `human`, on queries too: missing or stale is 403 `SND-AUTH-001` ("restart the app or rerun the command"), never a silent downgrade to `session` |

- **The human token.** `sindri serve` mints `auth/human.token` under the home (32 random bytes, base64url; the file
  0600 in a 0700 `auth/` folder) right after it takes the lease, so a refused second `serve` never replaces the running
  one's token. It removes the file on its way out, after the stop (`control.json` goes first, before the lease is
  released), and only while the file still holds this start's token. The CLI and the app read the file and send it.
- **The prover label.** `X-Sindri-Client: prover` from a `human` caller is honoured only when the process's home, with
  every symbolic link resolved, lies inside the temp directory (`TMPDIR`, else the platform's) or inside a proof folder
  `<state root>/<repo slug>/proof/…` (the state root is `AW_STATE_DIR`, else `~/.agentic-workflow`). Elsewhere, such
  as the owner's real home, it is 403 `SND-AUTH-001`. The label is the only way the server sees the prover marker.
  For the three actions the app confirms (below) the prover is accepted only in a **scratch home**: a home that also holds the
  marker file `.prover-scratch`, which only `scripts/sindri-prove.sh` writes (into a home under the temp root it runs against). The
  owner's default home never carries it; `human:prover` needs no marker any more (owner decision q93).
- **`Origin` on a command.** Every command route (the `commands` route group, later the issue routes) refuses any
  `Origin` header with 403 `SND-API-008` (logged), before the body is bound, so a malformed body still gets the 403.
  Queries keep S1's loopback guard: a loopback `Origin` is answered, any other is the guard's bare 403. The one body query, `QUERY /sindri/context/subgraph`, also refuses a request with an `Origin` header through the same refusal (`SND-API-008`, "a body query from a foreign Origin is refused"; in process only: a cross-site browser request meets the guard's empty 403 first). QUERY is the IETF safe method with a body (draft); clients use `new HttpMethod("QUERY")` or `curl -X QUERY`.
- **Not audited.** `SND-API-007`, `SND-AUTH-001` and `SND-API-008` are refused before the command chain, so they are
  logged, never written as `command.handled`.
- **`Sindri-Api-Version: 1`** is on every answer past the loopback guard, problems included, and `GET /sindri/status`
  reports `apiVersion: 1`.
- **In-process callers.** `serve` makes every call it runs itself (start, the stop on Ctrl-C, SIGTERM or a failed
  listen) as `service:host`, the only place that caller is set; the scheduler runs each service as `service:<name>`
  (`service:heartbeat`). Events written with no caller keep `host:sindri`. Each command attempt under a service caller
  gets its own command id from the chain (`AuditingService`), replacing the run's; the run's correlation is kept.

### How the CLI classes itself

The CLI calls as `human` whenever it can read the per-start token file (`<home>/auth/human.token`), whatever the terminal or
the agent around it: an agent session the owner started is a full caller, as the owner would be. It calls as `session`
only when the token file can't be read (API spec §6). `AW_SINDRI_PROVER=1` (set by `scripts/sindri-prove.sh human`) labels
the CLI `X-Sindri-Client: prover`; it bypasses nothing. The harness lists in `Host/Commands/Probe/PinnedProbe.cs` serve
`sindri doctor --probe` only ("The harness probe" below).

What the CLI sends on every API call:

| | `X-Sindri-Caller` | `X-Sindri-Terminal` | `X-Sindri-Client` | `X-Sindri-Token` | `X-Sindri-Repo` |
|---|---|---|---|---|---|
| token readable | `human` | `1` when stdin is a terminal | `cli` (`prover` under the marker) | `<home>/auth/human.token`, read at each call | the repo, when found |
| token not readable | `session` | — | `cli` | — | the repo, when found |

The repo (API spec §3.1) is the checkout of the working directory, matched against the live profile's repo entries. Both
are real paths (`~` expanded), compared by whole path segments, and the longest containing entry wins. `GitRepoLocator`
finds it so:

- **A main checkout** matches on its own top level.
- **A linked worktree** matches through the git folder it shares with its main checkout or bare repo. That folder must list the
  worktree and point back at it. After you move a worktree by hand, run `git worktree repair` in it.
- **A submodule** counts as the repo around it, unless the profile names the submodule itself. Its worktrees do too.
- **A clove clone** matches the repo it sits beside: anything below `<repo>.clove/`.
- **A `.git` file, a `core.worktree` or an `origin` URL alone** names no repo, because anyone can write one in a scratch folder.
  So a clone elsewhere on disk has no repo until you add it with `sindri repo add <path>`.

`sindri repo status` asks for an exact match, so a clone nested in a profiled repo is not onboarded. Outside git or
outside every entry the header is omitted. A missing token file makes the CLI a session, with no token.

A command the API refuses with `SND-AUTH-002` (no caller context, a `local` row, or a profile or settings write until the settings PR, #2374) exits 2. The CLI no longer appends a "this CLI ran as a session" note: a session is a caller that may run every verb.

**Who starts the control plane** (API spec §7):

| Verb | When it isn't running |
|---|---|
| `sindri`, `sindri --headless` | Starts it, whoever runs the CLI. When it runs, the summary prints as usual |
| `sindri serve` | Runs; a second one is refused by the lease (`SND-LEASE-001`) |
| `sindri profile approve` | Removed: prints `removed: edits apply on save`, exit 0, never starts it |
| `sindri status`, `sindri stop` | Never start it: `not running`, exit 1 |
| `sindri doctor`, `sindri doctor --probe`, `sindri profile validate` | Run locally |


**Checked against real runs (2026-10-11).**

| Harness | Mode | Signal the CLI saw | How it was checked |
|---|---|---|---|
| Claude Code 2.1.296 | its Bash tool | `CLAUDECODE is set` (`CLAUDECODE=1`); with it unset, `parent process claude` | the built `sindri --headless` and `serve` with a temp home, from this session: both refused, nothing launched |
| Codex CLI 0.162.1 | `codex exec -s read-only` | `CODEX_SANDBOX is set` (`CODEX_SANDBOX=seatbelt`; `ps` is refused in the sandbox) | `codex exec` running the built `sindri --headless` with a temp home |
| Codex CLI 0.162.1 | `codex exec -s workspace-write` | `CODEX_SANDBOX is set` (`seatbelt`) | as above |
| Codex CLI 0.162.1 | `codex exec -s danger-full-access` | `parent process codex` (`CODEX_SANDBOX` is unset in this mode, as the spec expected) | as above |
| Cursor's agent (`cursor-agent`) | — | **unverified** (not installed on this Mac): `CURSOR_AGENT` and the `cursor-agent` name are unconfirmed | owner step |

Codex also sets `CODEX_THREAD_ID`, `CODEX_SESSION_ID` and `CODEX_CI=1` in every mode, full access included: a candidate
for the engine probe's list (not read in P1).

### The harness probe

`sindri doctor --probe [--harness <name>]` prints, as JSON and without calling the control plane, what this process
sees (engine §6.2): the **names** of every environment variable set (never a value, so no secret is recorded), the
whole ancestry up to launchd or init as `{name, executable}` (the home directory written `~`), whether stdin and stdout
are a terminal, and the harness's version (from a `…/versions/<v>` executable path, else `<command> --version`).
Without `--harness` it names the harness the pinned probe recognises (`unknown` when none).

One golden per harness lives in `tests/Aw.Sindri.Tests/Golden/Probe/`, either a report or
`{"harness": "...", "pending": "owner probe"}`. `PinnedProbe` reduces each report to markers and ancestry patterns, and
`Agent_variables_match_the_probe` checks the reduction: every marker is in the harness's report and in no human
terminal's; every other variable the harness adds over the plain terminal is listed as excluded with its reason (so a
new variable fails the test until someone decides); every ancestry pattern matches the harness's ancestry and no human
terminal's.

**`sindri doctor --dev`** (the toolkit's developers and CI; #3184). Without it, a user's doctor never sends them to a
toolkit test golden. A version that differs from the pin shows `ok` (`claude 2.1.322 (probe pinned at 2.1.299; the markers
are all set)`, `codex 0.9 installed (probe pinned at 0.8)`), a pending owner probe shows `ok` ("provisional markers"),
and a missing marker stays `warn` with the fix "update the toolkit (./setup.sh) or report it". With `--dev` the old rows
come back: `warn` for each of those, with the fix that writes the golden file.

| Golden | State | Source |
|---|---|---|
| `claude-code.json` | pinned (2026-10-12 at Claude Code 2.1.296; re-probed 2026-10-14 at 2.1.299, same markers and ancestry; its Bash tool in Warp) | `scripts/sindri-prove.sh doctor --probe` from an agent session, `SINDRI="$HOME/.dotnet/dotnet artifacts/bin/Aw.Sindri.Host/debug/sindri.dll"` |
| `plain-terminal.json` | pinned (derived) | the variable names Claude Code was launched with (`ps eww` of the `claude` process: the owner's Warp shell's exported environment) and that shell's ancestry (`-zsh`, Warp, launchd). The owner may replace it with a real probe from a plain terminal |
| `codex-read-only.json`, `codex-workspace-write.json`, `codex-danger-full-access.json` | pending: owner probe | — |
| `cursor-agent.json`, `cursor-terminal.json` | pending: owner probe | — |

**Excluded from Claude Code's markers** (it sets them, a plain terminal doesn't, but they don't mark it reliably):
`AI_AGENT` (a cross-tool marker that an app hosting the human's terminal, like Cursor, may set there too; waits for the
`cursor-terminal` probe); `CLAUDE_CODE_BRIDGE_SESSION_ID`, `CLAUDE_CODE_CHILD_SESSION`, `CLAUDE_CODE_MESSAGING_SOCKET`,
`CLAUDE_CODE_MESSAGING_TOKEN`, `CLAUDE_CODE_SESSION_ATTENDED` (set only in some launch modes); `CLAUDE_EFFORT` (a setting
a human may export); `COREPACK_ENABLE_AUTO_PIN`, `GIT_EDITOR`, `NoDefaultCurrentDirectoryInExePath` (other tools'
settings humans set too); `AW_SINDRI_HOME`, `AW_SINDRI_PORT`, `SINDRI` (set by the prover for the run). Every variable
of the plain terminal is excluded by definition: humans see it.

**`sindri doctor`** adds one line per pinned harness. The harness it runs in is re-probed: `ok` when every marker is
still set and the version matches, else `warn` naming the missing variable or the new version. Every other harness's
installed version (`<command> --version`) is compared with the pinned one: `warn` on a mismatch, `ok` when equal or
not installed. A pending owner probe is always `warn` (so `doctor` exits at least 1 until the owner probes Codex and
Cursor).

**Owner steps.** Build once (`dotnet build src/Sindri/Aw.Sindri.Host`), then in the repo root, inside each harness, ask
it to run (Codex, Cursor's agent) or run yourself (Cursor's integrated terminal):

```bash
H=$(mktemp -d "${TMPDIR:-/tmp}/probe.XXXX")
AW_SINDRI_HOME=$H SINDRI="$HOME/.dotnet/dotnet artifacts/bin/Aw.Sindri.Host/debug/sindri.dll" \
  scripts/sindri-prove.sh doctor --probe --harness <name> | jq . > tests/Aw.Sindri.Tests/Golden/Probe/<file>.json
```

| Where | `<name>` | `<file>` |
|---|---|---|
| `codex exec -s read-only` (or `codex --sandbox read-only`) | `codex:read-only` | `codex-read-only` |
| `codex exec -s workspace-write` | `codex:workspace-write` | `codex-workspace-write` |
| `codex exec -s danger-full-access` | `codex:danger-full-access` | `codex-danger-full-access` |
| Cursor's agent (its terminal tool, or `cursor-agent`) | `cursor-agent` | `cursor-agent` |
| Cursor's integrated terminal, typed by you | `cursor-terminal` | `cursor-terminal` |

Use the prover's **session** mode as written (not `sindri-prove.sh human`, which unsets the exact variables being
probed). In Codex's read-only sandbox the redirect can't write the file: let it print, and save the output yourself.
Then, in `PinnedProbe.cs`, turn the entry's `Owner(...)` into a pinned entry: its version (the report's), its markers
(variables the harness adds over `plain-terminal.json` that only it sets), its ancestry patterns, and every other added
variable under `Excluded` with a reason. Add the new markers to `scripts/sindri-prove.sh`'s `human` unset line and to the host smoke's `unset` line
(`src/Sindri/aot-smoke/run.sh`; a test checks each). `dotnet test --project tests/Aw.Sindri.Tests --filter-namespace "Aw.Sindri.Tests.Commands.Probe"` then
says what is still undecided. Re-probe the same way when `sindri doctor` warns that a version changed.

## Command chain

Every command (`ICommand<T>`) and issue (`IIssue<T>`) is registered through `AddCommand`/`AddIssue`
(`Features/Commands/SindriCommandServiceCollectionExtensions.cs`), so none can skip the chain. Outermost first:

| # | Decorator | What it does |
|---|---|---|
| 1 | `CommandGate` | One command at a time, process-wide. A command that waits 5 s for the gate fails with `SND-API-009` (503) and writes nothing. Records `sindri.command.gate_wait` (seconds) |
| 2 | `AuditingService` | After the rest of the chain ran, appends one `command.handled {commandId, command, class, caller, outcome, code?}` keyed `command.handled:<commandId>` (a self-audited command that didn't end accepted: `command.handled:<commandId>:final`, so it lands after the accepted row RestartProcess writes before its stop; readers take the last row of a command id), under the lease, with the caller's actor and correlation. Outcome: `accepted`; `refused` (`SND-AUTH-*`); `invalid` (an `invalid`-kind error); `failed` (any other error, with its code). A `sindri.command <action>` span and the `sindri.commands` counter carry class, caller and outcome |
| 3 | `AuthorizingService` | Classifies the attempt (`ActionClassifier`) and checks the caller against the authorization table (`Authorization`, below) before validation. A refusal is `SND-AUTH-002`, and now has two causes only: the call has no caller context, or the row is `local` (a CLI-only verb, never through the API). Every other caller class may run every other action class (PR 2 of the agent-first spec); the profile and settings writes keep their own terminal refusals until the settings PR (#2374) |
| 4 | `ValidatingService` (Kernel) | The slice's `IValidator` (`AcceptAllValidator<T>` when it has no rule) |

Queries (`IQuery<T>`, `AddQuery`) get a `sindri.query <name>` span around validation, and nothing else.

- **The stop skips the gate:** `StopProcess` is registered with `AddStopCommand`: the same chain without `CommandGate`, and after validation a `StoppingGate` that cancels the command holding the gate (every gated command runs under the gate's stopping token) and any that would wait for it. So a long command, such as a large review apply, can't keep `sindri stop` behind `SND-API-009`, and a refused caller cancels nothing. A `git worktree remove` runs outside the gate (`RemoveWorktree`, `SweepWorktrees` and `RemoveSessionWorktree` are registered with `AddUngatedCommand`) and waits for git with the same stopping token (`ICommandGate.Stopping`): a stop answers the caller with `SND-API-009`, and git goes on by itself.

- **Self-audited:** `StopProcess`'s accepted path writes no `command.handled`: it releases the lease, and its
  `process.stopped` is the audit. A refused stop is audited like any other command.
- **No caller context** (nothing set it) is refused and audited as caller `none`. `ServeCommand` calls `StopProcess` as
  `service:host`, the one service the catalog grants a desk command.
- **The audit can't be written:** after an accepted command the result stands and the host logs `SND-LEDGER-002`; on any
  other outcome the caller gets `SND-LEDGER-002` (503), whose message starts with the attempt's own code and reason and
  then says why its row wasn't written. Without a held lease no row can be written, so a refusal while the process holds
  no lease answers `SND-LEDGER-002`.
- **Not audited:** requests the host can't bind (400/415), and the refusals before the chain (`SND-AUTH-001`,
  `SND-API-007`, `SND-API-008`); they are logged.

**Classification (fail-closed, UI spec E-12):** a plain command runs as its one catalog row. A command implementing
`IClassifiedCommand` runs as `<Command>:<Variant>`; an unknown variant, protected fields on a row that isn't protected,
or a command with no row of its own run as `protected` and, with no row, as terminal-bound (fail-closed).

**Authorization table (API spec §4.2):**

| Class | human + terminal | human (app) | session (owner-started) | session Sindri launched | service |
|---|---|---|---|---|---|
| `request` | yes | yes | yes | yes | yes |
| `pause` | yes | yes | yes | yes | yes |
| `job` | yes | yes | yes | yes | yes |
| `decision` | yes | yes | yes | yes | no |
| `desk` | yes | yes | yes | yes | only a service the row grants (`service:host` → `StopProcess`) |
| `issue` | yes | yes | yes | yes (its nonce, heartbeat and exit) | no |
| `step-report` | no | no | yes (the service checks the launch secret) | yes | no |
| `local` | never through the API | | | | |

A session Sindri launched is one whose call carries `X-Sindri-Launch` (an open launch) or `X-Sindri-Launch-Secret` (#1002, owner decision q100). Either header makes the call a session before the token check, whatever `X-Sindri-Caller` and `X-Sindri-Token` say, and a launched CLI never reads the human token. The sandbox is what keeps the owner's token from an agent Sindri launches, on Linux and on macOS: inside it, `auth/human.token` can't be read. Without the sandbox, an agent runs as the same user of the computer and can act as the owner. The command list names both kinds of session `session`.

PR 2 of the agent-first spec: the table refuses only `local` (never through the API) and a call with no caller context; a launched session may run every class an owner-started one may. The `protected` class is gone (its rows are `desk`). There is no typed challenge and no per-row terminal or app gate. `NeedsTerminal` survives on the line holdout read alone (hidden scenarios stay from the agent; PR 3), and `AppConfirm` and the `confirm` value stay in the catalog as data for the app, with no effect on authorization. `human:prover` needs no marker.

## Command catalog

`ICommandCatalog` (Core) is implemented by the Host (`Host/Catalog/CommandCatalog.cs`), because routes and CLI forms are
Host facts: `ShellRows` (S1's shipped rows, and P2's `RebuildViews`) and `PendingRows` (API P3–P10a's actions, registered before their phase so
the app and doctor can list them; each phase binds its command type and flips its rows to `ready`). The engine and
context lanes add their own rows (the engine's `ApplyCommand:<variant>` rows land with the engine, not P1).

One row per **action id**: a command (`StopProcess`) or a variant (`CloseItem:cancelled`). A row carries its command
type and variant, action class, the services it grants (desk rows), `NeedsTerminal`, `SelfAudited`, `Destructive` (the
app confirms first), `ReadsViews` (disabled while the views rebuild), an optional `Shortcut`, the method and route, the
CLI form and the UI status: `ready`, `pending:<phase>` or `cli-only:<reason>`.

| Action | Class | Callers | UI |
|---|---|---|---|
| `StopProcess` | desk (destructive, self-audited) | human+terminal, human, service:host | `ready` |
| `RebuildViews` | desk | human+terminal, human | `ready` |
| `RunDoctor`, `ValidateProfile` | local | none (CLI only) | `cli-only:local` |
| P3–P10a actions | per API spec §3.2 | per the table above | `pending:<phase>` |

**Which instance a launch belongs to (API follow-up to P10a).** An engine launch records the instance, Step and attempt it was made for: `launch.started`
and `launch.failed` carry `instance` (the instance address), `state` (the Step's state id) and `attempt` (the Step run's number, from the run token `{entry}.{n}`),
all null for an attended launch (an attach row records no step: it is a person's click, so `GET /launches/{attachId}` reads as unattached even when the session it shows belongs to an engine launch) and for events recorded before the fields existed. `GET /sindri/launches/{launchId}` serves them as `step{instance, state, attempt}`
(a launch already has its own `state`, requested, started or failed, so the three sit in one object, always present, members null when absent), and a session row serves
the same object as `launch` (null when no launch row is known; see `sindri-sessions.md`).

`GET /sindri/commands` (a query: any caller) answers `{rows: [{action, class, allowedCallers, terminal, method, route,
cli, ui, destructive, readsViews, shortcut}]}` sorted by action id. `allowedCallers` comes from the authorization table
(`human+terminal`, `human`, `session`, `service`, `service:<name>`); and
`local` and `step-report` rows list none.

**CLI forms (UI spec E-16):** `CliForm.Parse` accepts `sindri` followed by lower-case words, fixed `--flags`,
`<placeholders>` and `[optional parts]` made of those, and refuses any control, bidi or invisible character (named by
code point, never echoed). `CliForm.Fill(placeholder, id)` substitutes a typed id over text, and only one whose text is
letters, digits, `.`, `_`, `:` and `-`, starting with a letter or digit.

**Checks** (`tests/Aw.Sindri.Tests/Catalog/`, `Cqrs/`): every row's CLI parses; no `shortcut` uses a reserved key
(`G J K O A T B Y C R / ?`); `cli-only` only on terminal-bound or `local` rows; no `pending:<phase>` names a shipped
phase (`CatalogRules.ShippedPhases`, which each phase extends); every non-pending row's route is mapped; every event type
is in `EventCatalog`, and `command.handled` is flagged non-public there (the stream filters on it from P5). The architecture rules (API spec §2.5) run in `Aw.Sindri.Tests`
because they need Host internals: `ARCH-CQRS-001` (every GET serves an `IQuery`, every PUT and DELETE an `ICommand`, every POST an `ICommand`, or an `IIssue`
on the four carve-out routes with `issue` rows; queries are GET or QUERY, a command is never a GET or a QUERY and no POST serves a query, with no carve-out list; over the endpoint data source), `ARCH-CQRS-002` (no query handler takes
`ILedgerStore`, `ILease` or `IApprovals`, also through a handler's own Features helpers, followed one level; `GetStatusService` and `StreamEventsService` are allowlisted until P2's
`ILedgerReader`; the read-only approvals port is `IApprovedProfile`, which the context query handlers already take) and `ARCH-CQRS-003` (every command and issue has its row; a classified command has variant rows).

