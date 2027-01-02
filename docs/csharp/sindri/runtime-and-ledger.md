# Sindri (C#) — Runtime, profile, lease, and ledger

Part of the [Sindri C# contract](../sindri.md).

Sindri is built new in C# as one application (factory addendum §17.29, decision Q7), not ported from the TS
`sindri/`, which is gone. This page is the C#
contract for stage S1, the app shell: the `sindri` binary, the control-plane process, the host lease, the ledger, the
profile, the command layer and its API, the scheduler and `doctor`. The workflow engine (S2), context retrieval (S3),
blocks and workflows come later and plug into it. The Avalonia UI is its own package, `SindriUi` (stage S1b, `docs/csharp/sindri-ui.md`).

Tier 3 in `deps.yaml` (`src/Sindri`, full shape: Core · Features · Infrastructure · Host). It is the installed Sindri:
`setup.sh` runs `scripts/install-cs.sh`. It no longer runs `sindri onyx up`: `--no-onyx` and `--with-sindri` are accepted and do nothing. Sources are connected afterwards with `sindri index connect` (`docs/sindri/sources.md`).

`scripts/install-cs.sh` publishes the host and the UI with the other binaries into `$AW_STATE_DIR/bin/cs/<stamp>/`; `--publish`
stops after the publish and leaves `current` alone (exit 0 published or current, 1 a failed publish, 2 usage), and `--link`
switches `current` and writes the `~/.local/bin` wrappers. The build stamp includes the commit, and the build dir holds it in `build-info`. The stamp covers every input, so any change makes a new build dir. Inside it, only the binaries whose own inputs changed are published (#3041): a binary's inputs are its project's `ProjectReference` closure plus the root build files, and each build keeps the hash per binary in `inputs/<name>.sha256`. A binary whose hash equals the one in the `current` build is copied from it (`install-cs: reusing judge from <stamp>`); `--rebuild` publishes all of them. A tree that is not a git checkout is refused.

## Agent sessions

An agent session may run most commands over HTTP, MCP and the CLI, with the owner's authority. The ledger still records which session acted (`session:...`).
A command that refuses a session says so. Examples: the chat with the Mate, a context map import, and `remote pair` from a sandbox.
The Context engine keeps its own limits on what a session reads and writes. These rules also stay, because they are not owner-only gates:

- a card's hands-off flag stops automation on it;
- version checks refuse a stale write;
- one agent per step: a Step is completed with its own launch secret, and a workflow Step's session can't create or remove worktrees;
- a session releases only the worktrees it made;
- Sindri's own services keep their grants, and text shown to a session is still fenced and scrubbed.

## Files

`AW_SINDRI_HOME`, default `$AW_STATE_DIR/sindri-app` (`$AW_STATE_DIR` defaults to `~/.agentic-workflow`). No TS state is read. Each directory Sindri asks for (the home,
`logs`) is made 0700 when Sindri creates it; parents created along the way keep the umask, and an existing
directory keeps its mode; files are 0600.

| Path | What |
|---|---|
| `ledger.db` | The ledger (SQLite, WAL, through `Aw.Kernel.Data`): `events`, `lease`, `outbox_commands` |
| `views.db` | The projector's views (SQLite, WAL): `projector_state` (cursor, schema version, stall) and one `view_<name>(key, row_json, seq)` table per view (`services`, `profile`, and since API P3 `items`, `item-aliases`, `item-timeline`, since API P6 `jobs` (`view_jobs`, migration `0004_jobs.sql`), since API P12 `recipe-stats` (`view_recipe_stats`, migration `0006_recipe_stats.sql`: a cache the stats reads fill, keyed `<recipe>/<window>/<hash or ->`, emptied by the projector when a run starts or ends and by a rebuild), since CI-9 `code-index` (`view_code_index`, migration `0007_code_index.sql`: the newest built index per repo, folded from `codeindex.built`), since model-pick M-4 `model-history` (`view_model_history`, migration `0008_model_history.sql`: one row per recipe, version, state and model with lifetime counters and the last 20 outcomes, folded from `launch.started`'s model and the old `workflow.*` rows the removed recipe engine wrote (history only; nothing writes new ones); read through `IModelHistory`) with `model-runs` (`view_model_runs`, the fold's own join rows); `view_items` also has a nullable `owner` column, reserved for multi-user, README X61). Schema version 11 (migrations `0002_items.sql`, `0003` for requests, decisions and needs-you, and `0004_jobs.sql`; the next free number, because the spec's per-phase ranges clash with the migration runner's no-gap rule). Derived state: deleting it, a schema change or `sindri views rebuild` rebuilds it from the ledger. An upgrade needs no human step (#959): `ViewSchema.Version` is bumped with any change to a view row record's shape, a unit test (`ViewRowShapeTests`) pins a fingerprint of every row record to that number so a shape change without a bump fails the build, and the projector rebuilds the views from the ledger on start when the stored version differs. As a second line, a fold that reads back a stored row it can't deserialize (written by an older build) sees it as absent, and the projector logs one warning and rebuilds the views once, right after that pass, instead of stalling (`SND-VIEW-001`) on a retry that can never succeed |
| `auth/human.token` | This start's human token (0600, in a 0700 `auth/` folder): minted by `serve` after it takes the lease, removed on stop (see Callers and auth). Also read, at each call, by the Sindri app (`SindriUi`, a declared file edge; `docs/csharp/sindri-ui.md`) |
| `control.json` | The running control plane's endpoint: `url`, `pid`, `epoch`, and `temporal` (the dev server's `pid`, `port` and `uiPort`; absent while the server is down and serve starts it again). Written once it listens, removed on stop before the lease is released. A client checks the pid and epoch against `/sindri/ping`, so a stale record reads as "not running". Also read by the Sindri app (`SindriUi`, a declared file edge; `docs/csharp/sindri-ui.md`): a change to its fields is a contract change. |
| `logs/serve.log` | The detached control plane's output (0600: written under umask 077, and an older log is narrowed after each start) |
| `temporal.db` | The Temporal dev server's SQLite file (`--db-filename`); the server is found by it, so one home has one server |
| `logs/temporal.log` | The dev server's output (`--log-level warn`, appended under umask 077). The server runs detached in its own session, never as serve's child, so it outlives a serve that dies and the next start adopts it. When it dies while serve runs, serve starts it again |
| `workflow/events.cursor` | P4: the ledger-to-Temporal bridge's last delivered ledger sequence |
| `workflow/facts/<sha256>` | P4: the fact files `StartInstance` takes as inputs and `CompleteStep` takes as outputs, stored 0600 and named by their SHA-256 |
| `profile/profile.yaml` | The live profile (`AW_SINDRI_PROFILE` overrides the path) |

## Profile

YAML, typed through AwJson (owner decision 2026-10-11): the YamlDotNet parser and representation model (no reflection)
turn the file into JSON, which AwJson reads into `SindriProfile`. Scalars follow a subset of the YAML 1.2 core schema
(null, booleans, decimal integers and decimals; everything else is a string, so `yes` and `no` stay strings);
anchors, aliases, tags and duplicate keys are refused; unknown keys are errors.

```yaml
schemaVersion: 1          # required; this build reads 1
user: thor                # required
tenant: local             # optional, default local (the tenant key on every row until team mode)
repos:                    # optional
  - { name: agentic-workflow, path: /Users/thor/repos/agentic-workflow }
services:                 # optional: background services by name, each with a cadence
  heartbeat: { every: 30s }   # <n>s|m|h, 5s to 24h
api: { port: 7410 }       # optional, default 7410; 0 (a free port) or 1024..65535; AW_SINDRI_PORT overrides it
workflow:                 # optional (engine S1-D11); the times are durations <n>m|h|d
  deskTimeout: 2d         # default 2d: the floor of every desk Step's timeout
  eventHold: 24h          # default 24h: how long a buffered event waits for its wait
  effects: [effect.notify.desk]   # engine P6: the effect allowlist (effect.* ids); absent, RCP-EFFECT-001 is skipped and every recipe effect is refused (SND-WF-011)
  dispatchDelay: 10s      # engine P6: default 10s, the undo window before each effect runs (<n>s|m|h, 5s to 24h, like a cadence)
context: { ... }          # optional: the context engine's section, checked by the engine (docs/sindri/context.md)
```

The profile hash is SHA-256 over the canonical JSON (the checked record, repos and services sorted, and the
`context:` section's keys sorted at every level), so comments and key order don't change it. A profile without a
`workflow:` block or a `context:` section leaves it out of the JSON entirely, so its hash is unchanged. The hash is
only the `--if-hash` check on a write and what `status` and `doctor` print; nothing is approved against it.

Edits apply on save (#2258 PR 1). Every reader (the scheduler, the code index, the context engine, the launcher) takes the live
file, validated, through `IApprovedProfile.Latest` (the name stays for one release; `LiveApprovedProfile` wraps `IProfileSource`).
A file that doesn't load is `SND-PROFILE-001/002` for the writer and a `profile` row of `doctor`; `status`'s `profile.problem` names
only a live file that doesn't load, and `profile.modelPick` (`on` or `off`) comes from the live `workflow.agent.pick`. The old
`<home>/approved` folder is removed once at the first start, after one ledger note, and `profile.approved` events already in the
ledger stay as history (the projector reads and ignores them).

## Metering sandboxed inference calls

To opt in, set the following variables on the process that starts `sindri serve` and restart it.
Leave both provider pointers unset to retain the existing launch behavior.

| Variable | Value |
|---|---|
| `AW_SINDRI_PROXY_ANTHROPIC` | A Sindri connection secret pointer for Claude Code, such as `keychain:sindri-connection/anthropic.work` |
| `AW_SINDRI_PROXY_OPENAI` | A Sindri connection secret pointer for Codex |
| `AW_SINDRI_PROXY_DAILY_USD` | The shared daily budget in USD, required when either pointer is set |

Use a pointer to a stored Sindri token set. Never put a raw upstream key in these variables.
For configured providers, the sandbox supplies the launch-specific base URL through the same channel as the launch secret.
The host binds a separate loopback listener on a free port. It accepts POST requests to the provider's inference path only.
A metered launch can't reach its provider's API host any other way: the egress proxy denies `api.anthropic.com` (Claude Code) or
`api.openai.com` (Codex), in learn mode too. `chatgpt.com` stays open for Codex, so a ChatGPT sign-in isn't metered.
An unusable proxy setting stops `serve` with `SND-QUOTA-002`. An event stream that doesn't report a successful end counts at the
reservation amount.
An invalid launch proof returns 403. An unreadable credential or unavailable database returns 503.

Before forwarding a request, the proxy reserves enough for input at the highest input or cache rate and output at the model's output rate.
For plain text it counts one token per request byte, plus 1,024 tokens for framing and 32 per message.
For media, tools, references and other expanded inputs it budgets 1,048,576 input tokens.
It uses Anthropic's `max_tokens` or OpenAI's `max_output_tokens` for output, budgeting 1,048,576 tokens when omitted.
These bounds assume supported models stay within that context size. A missing price or invalid limit returns 400.
A request that cannot fit the remaining daily budget returns 429 without contacting the provider.

The proxy renews the lease every minute and writes usage and settlement together in
`telemetry.db`. It uses the local `Budgets` price table. OpenAI input excludes its cached portion before pricing.
A response settles at its reported cost, also when that is above its reservation. The proxy doesn't cut such a response: both
providers report the final count after the text, when the call is already billed.
Calls, asks and approvals older than 30 days are deleted with the first reservation after a start and of each UTC day.
Reservations go one day later, because a call and an approval name theirs.
A Claude subscription token (`sk-ant-oat…`) goes to Anthropic as a bearer token with the `oauth-2025-04-20` beta flag. Any other
Anthropic credential goes in `x-api-key`.
An interrupted call or a successful response without a usable price or usage report counts against the budget at the reservation
amount. The `error_summary` column identifies these estimates. This measures requests that reach the proxy. It does not query
the provider's remaining subscription balance.

### An agent at the daily cap

A request that doesn't fit the budget gets a 429, and the proxy asks the owner (#5696). One ask stands per launch and UTC day.
The ledger gets one `quota.alert`, however often the agent retries. The app shows a sheet, and the Live Wall a chip.

| Answer | What happens |
|---|---|
| Pause | No request of this launch goes out until midnight UTC. No other agent takes the work over by itself |
| Fallback | Another agent takes the step over after this turn, as `sindri wf switch` does. Only a `run_agent` step can |
| Approve | One request of this launch may pass the cap, up to `maxMicroUsd`. The next one that doesn't fit asks again |
| None for 5 minutes | The launch stays inside the cap. An automatic switch to another agent still runs |

Each answer writes `quota.decision` and undoes the one before it. An agent that stopped retrying needs a new prompt after an approval.
An open ask ends when a request as big as the refused one fits, and its unused approval ends with it. Every ask and every unused approval ends at midnight UTC.

## Host lease

One control plane per host (design spec §9.1, factory addendum §17.22 D2). The lease is one row in `ledger.db`: holder
(host, pid, pid start time to the second, boot id), epoch, acquired and expiry times, released flag. TTL 60 s, renewed
every 20 s.

- **Acquire** (in one `BEGIN IMMEDIATE`): free or released → taken with epoch + 1. A holder that is provably dead on
  this machine (another boot, no such pid, or the pid reused by a later process) → taken at once, so `kill -9` doesn't
  cost a 60 s wait. A holder proven alive on this machine → refused with `SND-LEASE-001 held by <host>/<pid> since
  <time> (epoch N)`, even past expiry (its renewals are only late). A holder on another machine, whose liveness can't be
  proven → refused until the lease expires, then taken. Start times that differ by at most 2 s count as the same
  process (Linux derives them from boot time and clock ticks, so they jitter).
- **Renew** succeeds while the row still names this holder at this epoch, even past expiry (a process that slept, when
  nobody took over, lost nothing to fencing). Once another process took the lease, renew fails with `SND-LEASE-002` and
  the process stops (exit 1): it must not write under a stale epoch. Any other renewal error (a busy or unreadable
  ledger) is logged and retried until the grant expires. Past expiry a busy ledger pauses the writes (next point), and a
  ledger with an unknown schema (`SND-LEDGER-001`) stops the process. A stop
  records `process.stopped`, removes `control.json` while it still holds the grant, clears the grant, requests the
  shutdown, and only then releases the lease. So `/sindri/ping` answers epoch 0 (after the clear, until the port
  closes) only once `control.json` is gone, and no client finds `control.json` once the lease is free for another
  process (unless removing it failed: the stop then answers that error, and serve removes it again on its way out). A renewal that finishes afterwards doesn't hold the grant again, and one that lost to the release ends
  quietly (a stop, not a loss: exit 0).
- **Pause** (issue 7057): the grant ran out and the ledger was too busy to renew it. Sindri forgets the grant and refuses
  every write to `ledger.db` with `SND-LEASE-004`. The check runs again after SQLite gave the write lock, so a write that
  waited for the lock is refused too. Every 5 s the renewer reclaims the lease in one `BEGIN IMMEDIATE`:
  - The row still names this process: it gets epoch + 1, `control.json` gets the new epoch, and the writes open again.
  - The row names another holder, or it was released: another host took the lease in the pause. The process stops
    (`SND-LEASE-002`, exit 1) and leaves the row as it is.

  A job that ends in the pause waits, and records its end when the writes open again.

  A workflow run lives through a pause. What it records waits inside its attempt (`PauseInterceptor`), so a refused write
  costs none of the ten attempts (about 51 s) that end a run. The next step also waits before it starts. One wait lasts up
  to 30 minutes. After that a step fails with `SND-LEASE-004` and says that the computer was too busy, and `sindri wf rerun`
  runs it again. A record that waited 30 minutes counts one of its ten attempts. The `notify` and `ask_owner` steps wait
  also when the pause begins while they write. Any other step that itself writes to the ledger at the moment the pause
  begins fails: it may have effects outside Sindri, so it never runs twice.

  A stop ends these waits at once (`StoppedBeforeStart`, issue 7119), so the worker stops as fast as without a pause. The
  record counts one of its ten attempts and runs again after the next start. When it was the last attempt, the run asks
  for the record again with ten new ones (`AskAgainInterceptor`). A step whose block had not started did nothing yet, so
  the run asks for it again too, also without a pause. A step whose block had started never runs twice: it fails with
  "Worker is shutting down and this activity did not complete in time", and only a `run_workflow` wait goes on.

  In a pause `/sindri/ping` and `/sindri/status` answer the epoch that ran out, so no client takes Sindri for stopped.
  Status names the pause, and for 12 hours after it how long nothing was saved. A person's stop ends the renewer, so a
  Sindri that was stopped in a pause stays stopped.

  A stop does the same during a pause: it ends what this process started, removes `control.json`, stops the Temporal server,
  releases the lease and answers with the process and the epoch that ran out. Only `process.stopped` is missing in the
  ledger, because nothing can be saved. When the ledger is still locked, the lease row stays. It ran out already, so the
  next start takes it.
- **Fencing:** every ledger append checks, in its own transaction, that the writer's grant is the current epoch;
  otherwise `SND-LEASE-003` and nothing is written.

## Ledger

`ILedgerStore` (Core port; SQLite adapter in Infrastructure; contract suite `LedgerStoreContract`, passed by the
in-memory store and the SQLite adapter). Append-only, idempotent and fenced.

| Column | |
|---|---|
| `seq` | position, every consumer's cursor |
| `id`, `type`, `schema_version`, `occurred_at`, `actor`, `tenant`, `ring`, `correlation_id`, `causation_id`, `trace_id` | the §17.21 envelope (`Aw.Kernel.Events.EventEnvelope`) |
| `item` | the work item, when there is one (S2+) |
| `epoch` | the writer's lease epoch |
| `idempotency_key` | unique: a second append with the same key writes nothing and returns the first event's position |
| `payload_json` | the payload record, through AwJson |
| `temporal_event_id` | nullable (migration 0005, UI E-30): on a row the Temporal mirror (`RecordEvent`) wrote, the id of the Temporal activity it ran as, which is the third part of its `idempotency_key` (`workflow:<workflow id>:<run id>:<activity id>`), so the column and the key never disagree; null on every other row. Indexed with the payload's `instance` (`events_instance_temporal`, mirrored rows only), so `GET /engine/instances/{address}/history` joins a page of event ids to ledger sequences with one query. The join is on `idempotency_key`, which carries the run id (the row for (run, activity id) is the newest row whose key is `workflow:<workflow id>:<run id>:<activity id>` or starts with it and `:`, since a replayed activity that mirrored a different event keeps its own `…:<content hash>` row); `(instance, temporal_event_id)` alone is not unique across a reset (a new run reuses the activity ids), so nothing may treat it as a key |

S1 events and their keys: `process.started` (`process.started:<epoch>`), `process.stopped` (`process.stopped:<epoch>`),
`service.heartbeat` (`service.heartbeat:<epoch>:<slot>`), and from API P1
`command.handled` (`command.handled:<commandId>`, or `command.handled:<commandId>:final` for a self-audited command that didn't end accepted, #4024; the command chain's audit row, see Command chain). It is flagged
non-public in `EventCatalog`, so the event stream never sends it and only a human's `GET /sindri/ledger` shows it (see Event stream). P4a's Temporal mirror adds
seven mirrored types: `workflow.started`, `workflow.transition`, `workflow.refused`, `workflow.expired`, `workflow.shifted`,
`workflow.notified` and `workflow.heavy` (a heavy-job slot taken or given up, LN-WF3; trigger `heavy.held` or `heavy.released`, no state change), each keyed `workflow:<workflow id>:<run id>:<activity id>[:<content hash>]` (the RecordEvent activity id;
engine spec rev 8.1 §5.6). The suffix appears only when a workflow-task retry replayed the same activity id with a different
event: the first row keeps the plain key and the different one is recorded under the key plus the first 12 hex digits of
SHA-256 over its type and serialized payload. The join rule, stated once: the row for (run, activity id) is the newest row
whose `idempotency_key` is that key, or starts with that key and `:`; a content-hash row supersedes the plain one. A service's
run event is `service.<name>`. `outbox_commands` is Kernel.Data's outbox table (migration 3), empty in S1: outward
actions join it in later stages.

