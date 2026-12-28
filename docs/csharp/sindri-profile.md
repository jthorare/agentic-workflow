# Sindri profile reference

The profile of the C# Sindri app (`src/Sindri`), schema version 1. It documents the keys of `SindriProfile`
(`src/Sindri/Aw.Sindri.Core/Profile/`), read through `AwJson`. It replaced the TypeScript profile
reference (`sindri/src/profile/schema.ts`, gone), and `docs/sindri/profile.md` points here. Unknown keys are errors;
new optional keys join version 1, renames and removals bump it. `node scripts/check-profile-doc.mjs` fails when a
`SindriProfile` key is missing from this page.

The profile is a YAML file, by default `$AW_SINDRI_HOME/profile/profile.yaml` (`AW_SINDRI_PROFILE`). Edits apply on
save: Sindri reads the live file, so a valid change takes effect at once. There is no approval step (`sindri profile approve` only prints `removed: edits apply on save`); `--if-hash` on the write verbs stays as a check that the file has not moved since you read it (`SND-PROFILE-003`). An invalid live file fails loudly and there is no last-good fallback: a typo stops reads until it is fixed; `sindri doctor` and `sindri status` name the file and the error (`SND-PROFILE-002`). The machine's terminal and extra agent entries are
not in the profile: they live in `launcher.json` (`docs/csharp/sindri-launcher.md`).

## profile.yaml

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `schemaVersion` | `1` | yes |  | The format version; this build reads 1 |
| `user` | string | yes |  | Who runs this Sindri: claim refs `sindri/<user>/<item>` and the event actor's owner |
| `tenant` | string | no | `"local"` | The tenant key every row carries (factory addendum §17.20); one value until team mode |
| `repos` | `RepoEntry[]` | no | none | The repos in the path |
| `services` | map of service name to `ServiceSettings` | no | none | Background services by name, each with its cadence |
| `api` | `ApiSettings` | no | `{ port: 7410 }` | The local API's settings |
| `workflow` | `WorkflowSettings` | no | all defaults | The workflow engine's times (engine spec S1-D11). Left out of the canonical JSON when absent, so a profile without it keeps its hash |
| `context` | object | no | none | The context engine's section (context spec §8.8). Sindri keeps the JSON and the engine checks its keys at validate. `context.sessions.enabled` (bool, default true since owner q93, 2026-10-23; false is the owner's kill switch: every agent-session context read is then SND-CONTEXT-020) lets agent sessions read and work with the context engine. `context.publish.waitForIndexMinutes` (int 0 to 240, default 15; 0 turns the wait off) is how long a refreshed map waits for the code index of its commit before it becomes the current map; outside the range is SND-CONTEXT-001 with the key path (context retrieval spec §8.7a, code index spec §6.4, `docs/csharp/sindri-context.md` F1P). `context.ranker` (S-8, retrieval spec §8.2 steps 5 and 6) holds the query's two optional ranker stages, both off by default until a backtest arm (`sindri context eval backtest --arms ranker`) or the owner turns them on: `context.ranker.features` (bool) re-orders the fused items by five feature scores, `context.ranker.weights` (`cascadeDistance`, `edgeType`, `provenance`, `supersession`, `recency`; each 0 to 10, default 1, 0 turns a feature off) weights them, `context.ranker.pinLeg` (bool, default false until the owner decides from the Q6 backtest) adds a fusion leg of the anchor's concept pin, so records inside that pin rise (concept pins spec §3.3; not used under `concept=` or when the anchors sit in no pin or in two), `context.ranker.rerank` (bool) asks a model to order the top items (the only model call on the query path; a failure leaves the order and lists `rerank` as degraded, SND-CONTEXT-090) and `context.ranker.rerankTop` (int 1 to 50, default 30) is how many it orders; a wrong type or a value outside its range is SND-CONTEXT-001 with the key path. `context.checks` holds the map structure checks' mode and limits (map structure spec §4, `docs/csharp/sindri-context.md`). `context.checks.mode` (`refuse` or `warn`, default `refuse`) is what a map build does when its checks would refuse the map: `refuse` fails the build with SND-CONTEXT-060 or 061 and saves no draft, `warn` saves the draft with a degraded note instead (for a repo of unrelated packages that legitimately trips). The limits are whole percents of leaf home features, set per box: `context.checks.isolated.degradedPercent` (0 to 100, default 5) and `.refusePercent` (0 to 100, default 60) for features with no link to another feature or a table; `context.checks.isolated.minFiles` (1 to 1000, default 5) is the fewest files a feature needs to be measured and `.minFeatures` (1 to 100000, default 20) the fewest such features a map needs for the measure to apply; `context.checks.overCap.degradedPercent` (default 2) and `.refusePercent` (default 10) for features over the file cap, which is the size home features split at (150, not a key). A degraded limit above its refuse limit, a value out of range or any other key is SND-CONTEXT-001 with the key path; the degraded note and the stored reason print the configured limit. `context.docs.globs` (string[], default `docs/**/*.md`, `**/PRD*.md`, `**/TDD*.md`) are the repo-relative globs of the docs the context engine indexes. `context.docs.directoryNames` (string[], default `AGENTS.md`, `README.md`, `CONTEXT.md`; `[]` turns it off; at most 50) are file names that count as docs in any directory, the map's doc record nodes and the doc index and backtest included: a name is a plain file name (letters, digits, `.`, `_`, `-`; no `/` or `*`), none twice, and a bad one is SND-CONTEXT-001 with the key path. It is context-wide: no context key is per-repo yet. `context.cascadeComponentFanOut` (int 1 to 50, default 5) caps how many features one code unit may implement for the opt-in `component` cascade hop to walk through it; a unit over the cap is skipped and reported in `skippedComponents` (scoping station C4, `docs/csharp/sindri-context.md`). `context.labeling.enabled` (bool, default true since owner decision 2026-10-24; false turns off the cluster-naming pass, which sends file paths to a model, and the per-sync decision extraction) and `context.labeling.maxTokensPerSync` (int > 0, default 50000) caps the model tokens one intent-source sync may spend extracting decisions; over it, the rest stays queued (context spec §8.8, `docs/sindri/context.md`). `context.conceptScan` (`{ strongAboveFeatures, strongAbovePromptTokens }`; the concept scan's tier pick, `docs/sindri/context.md`) holds `strongAboveFeatures` (whole number 1 to 10,000,000, default 150) and `strongAbovePromptTokens` (1 to 10,000,000, default 10,000): a scan of a map with more features, or a first prompt with more estimated tokens, asks the strong tier, otherwise the cheap one, and `context.models.names` says which model each tier means; a value out of range or any other key is SND-CONTEXT-001 with the key path, and the old `context.conceptScan.models` is refused with the key that replaced it. `context.conceptSynthesis` (`{ enabled, neighbours, minCosine, maxGroup, minRecords, minSources, maxCharsPerRecord, maxCharsPerCall, coverShare }`; #1597) is the pass the `index-decisions` service runs after its per-record decision read: it groups every stored record (GitHub, Linear, Slack, docs) by how close their embeddings are and has the model name each changed group once, within `context.labeling.maxTokensPerSync` (what does not fit stays queued for the next run); a run groups again only when a record, a vector, a grouping key of this section or a library root's `models` changed since the last run that finished, or when that run left work, and otherwise it loads no vectors; it runs only while `context.labeling.enabled` is on too. Defaults: `enabled` true, `neighbours` 8 (1 to 100), `minCosine` 0.85 (0.1 to 0.99; calibrated on 550 real records with nomic-embed-text, where 0.75 chained 527 of them into one group), `maxGroup` 20 (2 to 200; a bigger group is split at a tighter cosine), `minRecords` 2 (2 to 200), `minSources` 1 (1 to 10), `maxCharsPerRecord` 1500 (100 to 20000), `maxCharsPerCall` 30000 (1000 to 200000), `coverShare` 0.667 (0.5 to 1; #1281: a map build drops a derived package concept when one synthesized concept holds at least this share of its features, and the features it held that the synthesized concept doesn't fall to Other; pins are never dropped); a value out of range or an unknown key is SND-CONTEXT-001 with the key path. `context.eval.adjudicator` (bool, default false) lets `context eval backtest` ask the model to label surfaces no PR touched (two runs in reversed order, agreeing answers only), within 1.5M tokens per run (context spec §9.1, §9.4, `docs/sindri/context.md` S-7A). `context.extract.recognizers` (array of `{ kind, glob, pattern, keyFrom }`, default none, at most 50, a pattern at most 512 characters) adds surface recognizers to the built-in ones: `kind` is a surface kind, `glob` a repo-relative glob (a denied path is never read), `pattern` a regex whose named group `keyFrom` becomes `surface:<kind>/<name>`; matches are suggested, never confirmed; a bad entry is SND-CONTEXT-130, too many or too long is 131 (scoping station C2, `docs/csharp/sindri-context.md`). `context.extract.graphify` (`{ timeoutMinutes, maxSnapshotMB, maxFileMB, maxGraphMB }`, whole numbers, defaults 60, 2048, 16, 256, `0` is no limit; `timeoutMinutes` at most 70,000) bounds the graphify cluster pass of a map build; a negative, fractional or over-the-cap value (`timeoutMinutes` over 70,000, a size over 10,000,000) is SND-CONTEXT-133 at the key path (`docs/sindri/context.md` S-4). `context.code.schemaGlobs` (string[], default migration and schema globs; `[]` turns the schema scan off) and `context.code.testGlobs` (string[], default common test globs) steer the code lens's lexical search (`sindri context code`, context spec S-CL). Globs are repo-relative, at most 50, and never override `denyPaths`. `context.code.deadline` (duration `100ms` to `600s`, default `60s`) is that search's own deadline, apart from the 4s `context.deadline`: it runs one git grep per implementing file and data thing, in turn. `context.history.deadline` (duration `100ms` to `86400s`, default none) is the history lens's opt-in deadline for its git read: with none, only the caller's cancellation bounds the read (owner q93, #1221); when set and reached, the `git-history` row stays `ok` with reason `deadline` and a note naming the deadline and the elapsed ms, and the repos read before it are listed; outside the range is SND-CONTEXT-001 with the key path. The owned index's keys (owned index spec `2026-10-27-sindri-owned-index-design.md` §5.3 to §5.6, §6, §8, Q7), all optional: `context.sources.github` (`{ repos, host, allowPrivateHost, token }`): `repos` is `owner/name`, at most 500, none twice; `host` is an Enterprise API host written alone (`ghe.example.com` or `ghe.example.com:8443`, no scheme, path or user name; left out is api.github.com); an IP address or a local name (`localhost`) is refused unless `allowPrivateHost: true` is set beside it, and a name that only resolves to a private address is refused by the connector when it connects (DNS is not asked here); `token` is a secret pointer (`env:`, `file:`, `keychain:`, `op:`), and anything else is SND-CONTEXT-002 and is never repeated. `context.sources.slack` (`{ channels, retainDays, token, workspace }`): `channels` is a list of `{ id, name }` (`id` is Slack's `C` or `G` channel id; a direct-message id or a duplicate is refused), `retainDays` (whole number 1 to 36,500, default none) replaces `context.index.retainDays` for Slack, `token` as for GitHub, `workspace` is the name in `https://<workspace>.slack.com` (lowercase letters, digits and `-`), which the record permalinks are built from; without it there is no Slack feed. `context.sources.library` (`{ stateDir, models, vaults }`; PR review page spec `2026-11-04-sindri-pr-review-page-design.md` §5.1) names the folders the design-doc library reads, all optional, each a root that docs are keyed under (`doc:<root>/<path>`): `stateDir` (a folder path or `off`; default `$AW_STATE_DIR` when set, else `~/.agentic-workflow`; `off` turns the `aw` root off) is the `aw` root, which reads only `*.md` files with `aw-doc: 1` under `<repo-slug>/plans/`, `<repo-slug>/proof/*/` and `<repo-slug>/system-design/*/`, never the tool state beside them (`bin*/`, `cache/`, `skill-evals/`, `digests/`, `meta/`, logs); `models` (bool, default false) says whether `aw` docs may reach a model call (`LibraryModelRoots`); `vaults` (at most 10) is a list of `{ name, path, deny, models }`: `name` is 1 to 32 lowercase letters, digits or `-`, none twice, not `aw` and not starting with `repo`; `path` is an absolute folder, or one that starts with `~/` (expanded to the home folder first, then checked: absolute, no `..`, the same rule as `sandbox.fs.denyExtra`); `deny` (string[], at most 50 folder-relative globs, no leading `/` or `..`) adds to the built-in deny (`.env*`, `*.pem`, `*.key`, `id_*`, `*.p12`, `**/secrets/**`, `**/.git/**`, and for a vault `.obsidian/`, `.trash/` and any dot folder); `models` (bool, default false). A root may not be `/`, the home folder, or (for a vault) a folder that holds `$AW_SINDRI_HOME`, and no root may sit inside another (compared by real path). A profile with a `context:` section but no `context.sources.library` still reads the `aw` root at its default folder (set `stateDir: off` to stop). The home-dependent rules (`~/`, `/`, the home folder, `$AW_SINDRI_HOME`, roots inside one another by real path) run at validate and again when the feed builds, so a root they refuse is never read. A bad key is `SND-LIB-001` with the key path; a folder that does not exist or can't be read is not a validation error but a degraded `library` row in `sindri doctor`. A symlink is never followed. Downgrading to a Sindri that does not know `context.sources.library` means removing it first. `context.sources.linear.teams` is unchanged (team keys such as `ENG`). `context.index` (`{ windowDays, maxChunks, retainDays, floors, acknowledgeOnyxLeftover }`): `windowDays` (1 to 36,500, default 183) is how far back a first run reads (D12); `maxChunks` (1 to 10,000,000, default 60,000) is a safety ceiling, not the bound; `retainDays` (1 to 36,500, default none = keep) makes the daily reconcile tombstone older records; `floors` (`{ keepDistance, rescueDistance, rescueHits }`, defaults 0.5, 0.75 and 8) is the dense leg's relevance floor: every hit within `keepDistance` (a cosine distance above 0, at most 2) is kept, else the nearest `rescueHits` (0 to 50) within `rescueDistance` (not smaller than `keepDistance`); `acknowledgeOnyxLeftover` (bool, default false) accepts that Onyx's old volumes still hold raw Slack and Linear text. A value out of range or a wrong shape is SND-CONTEXT-001 with the key path. `context.models` (model routing, issue 1567; `docs/sindri/context.md` "Model routing") says which agent CLIs and models each kind of model call uses: `context.models.names.<claude-code|codex|cursor>.<cheap|strong>` (a model name, 1 to 100 letters, digits and `.` `_` `:` `/` `@` `+` `-`, not starting with `-`, no `..`; defaults `haiku`/`sonnet`, `gpt-6-luna`/`gpt-5.5`, `gpt-5.6-luna-none-fast`/`gpt-5`), `context.models.default` and `context.models.<labeling|conceptNaming|decisionExtraction|adjudication|mapCleanup|rerank|workflowPrompt>` (each `{ harnesses, tier, models }`: `harnesses` is 1 to 3 of `claude-code`, `codex`, `cursor`, none twice, default the installed CLIs in that order; `tier` is `cheap` or `strong`, default `cheap`; `models` maps a harness to a model name and wins over the tier; a kind inherits `default` key by key) and `context.models.labeling.pick` (`jev` or `off`, default `off`; `jev` sends each cluster's scrubbed file paths and the model's candidate names to Jev, a third party, and only from the live profile: `docs/sindri/context.md` "The Jev label pick") and `.candidates` (2 to 5, default 3); `context.models.workflowPrompt` (the model a workflow `prompt` node asks; the same `{ harnesses, tier, models }` entry, inheriting `default`) is the eighth kind; `context.models.productSurfaces.pick` (`jev` or `off`, default `off`; the seventh kind, which takes `pick` only: `harnesses`, `tier`, `models` and `candidates` under it are refused, and `default.harnesses` and `default.tier` never apply to it; `jev` sends candidate names, evidence file paths and edges to Jev, from the live profile only: `docs/sindri/context.md` "The Jev product-surface pick"); an unknown kind or key, a wrong type, a duplicate harness or a value out of range is SND-CONTEXT-001 with the key path. Each applies on save |
| `index` | `IndexSettings` | no | none | Deny paths for every repo's map extraction |
| `launch` | `LaunchSettings` | no | none | The launch targets and the confirm window (UI spec E-4). Left out of the canonical JSON when absent, so a profile without it keeps its hash |
| `agents` | `AgentSettings` | no | none | Per-agent budgets and the argv hashes unattended Steps may run (screens spec E-28, launcher L-11). Left out of the canonical JSON when absent |
| `setup` | `SetupSettings` | no | none | What Sindri does on its own while the owner sets it up once (setup-once spec §7.1). Left out of the canonical JSON when absent, so a profile without it keeps its hash |
| `sandbox` | `SandboxSettings` | no | built-in defaults | How a Step's session is confined (sandbox spec §9, `docs/csharp/sindri-sandbox.md`). A profile with no `sandbox:` section is valid and gets the defaults below. Left out of the canonical JSON when absent, so a profile without it keeps its hash |
| `review` | `PrReviewSettings` | no | none | The PR review page's settings (PR review page spec `2026-11-04-sindri-pr-review-page-design.md` §7): your GitHub login, a posting credential, named settings and which repos belong to which project. Not `workflow.review` (the review lens models). Left out of the canonical JSON when absent, so a profile without it keeps its hash. An older Sindri refuses a profile with a `review` key as unknown, so downgrading means removing it first |
| `todo` | `TodoSettings` | no | none | The todo list's settings (todo spec `2026-11-07-sindri-todo-design.md` §4.5). `todo.obsidian` (`{ vault, note }`) is the one Obsidian note the todos sync with: `vault` is the `name` of one of `context.sources.library.vaults`, and `note` is a path inside that vault, such as `Todo.md`: relative, ending `.md`, no `..`, not inside a dot folder, not matched by the vault's `deny` globs. A bad value is `SND-TODO-002` with the key path (`profile validate`, `profile set`, `todo note set` and the Settings card all refuse it). Write both fields with `sindri todo note set <vault> <note>` and take the key out with `sindri todo note stop`; both are live at once. The note must not be a symlink or have more than one hard link, which `POST /sindri/todos/note/check` and the sync check where the file is read. Left out of the canonical JSON when absent, so a profile without it keeps its hash |
| `worktrees` | `WorktreeSettings` | no | none | How Sindri makes the worktrees its launches work in, and the worktree root (boards spec PR 2). `worktrees.strategy` is `git_worktree` (the default, `git worktree add`) or `clove` (a copy-on-write clone through the clove CLI); `worktrees.root` is the folder of per-repo roots; `worktrees.keep_after_run` is how long the worktree of a failed or stopped workflow run stays. A bad value is `SND-PROFILE-002` with the key path. Left out of the canonical JSON when absent, so a profile without it keeps its hash |
| `boards` | `BoardSettings` | no | none | The boards' settings (boards spec `2026-12-15-sindri-clawban-boards`, D14). `boards.prSync` says which open PRs a board shows beside its cards and when one counts as stale. Left out of the canonical JSON when absent, so a profile without it keeps its hash |
| `digest` | `DigestSettings` | no | off | The daily digest and the maintenance notes that stay quiet (issue 5255). Left out of the canonical JSON when absent, so a profile without it keeps its hash |
| `mcp` | `McpProfileSettings` | no | `surface: full` | Which tools `/sindri/mcp` lists (Executor MCP layer, PR 2). `mcp.surface: compact` lists the nine core tools (`sindri_status`, `sindri_queue`, `sindri_item`, `sindri_request`, `sindri_handoff`, `agent_bind`, `worktree_create`, `workflow_run`, `workflow_call`); every other tool stays callable by name, and a request with `X-Sindri-Catalog: full` (an Executor indexing the long tail) lists all of them. `full` lists every tool. Edits apply on save. Left out of the canonical JSON when absent, so a profile without it keeps its hash |
| `harness` | `HarnessProfileSettings` | no | none | Agent-harness runtime settings. `harness.gateway` (`{ enabled }`; `harness.gateway.enabled: true`) turns on the tokenized gateway: `POST /sindri/gateway/tokens` (the owner's; `sindri gateway token`) mints a one-hour bearer token scoped to the profiled repo that holds the caller's directory, and `/sindri/gateway/mcp` serves the same tools as `/sindri/mcp` to a caller that sends it as `Authorization: Bearer <token>`. The repo comes from the token, never from a header. Off by default (`SND-GATEWAY-001`); a missing, unknown or expired token is 401 `SND-GATEWAY-003`. Tokens live in memory, only their SHA-256 is kept, and a restart ends them. Left out of the canonical JSON when absent, so a profile without it keeps its hash |
| `remote` | `RemoteSettings` | no | none | `remote.stayAwake` (bool, default true): Sindri keeps the computer from idle sleep while the remote port is open and the computer is on power. Left out of the canonical JSON when absent, so a profile without it keeps its hash |
| `notifications` | `NotificationSettings` | no | none | `notifications.banners` (bool, default true): whether a banner says that something waits for you (issue 3026). Left out of the canonical JSON when absent, so a profile without it keeps its hash |

### `repos[]`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `name` | string | yes |  | The repo's short name |
| `path` | string | yes |  | The absolute path of its checkout |
| `index` | `IndexSettings` | no | none | This repo's `index:` section; its deny paths join the profile's |

### `services.<name>`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `every` | string | yes |  | The cadence: a whole number and a unit, `s`, `m` or `h` (for example `30s`), from `5s` to `24h` |

### `api`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `port` | integer | no | `7410` | The loopback port; 0 picks a free one |

### `workflow`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `deskTimeout` | duration (`1m`, `4h`, `2d`) | no | `2d` | The floor of every desk Step's timeout (W20) |
| `eventHold` | duration | no | `24h` | How long a buffered event signal waits for its wait before it is dropped with `workflow.expired` (§5.4) |
| `effects` | string[] (`effect.*` block ids) | no | none | The effect allowlist (§5.7, RCP-EFFECT-001): the effects a recipe may dispatch. Absent: RCP-EFFECT-001 is skipped and every recipe effect is refused at dispatch (SND-WF-011). An entry that isn't an `effect.*` id is refused before approval |
| `dispatchDelay` | duration (`5s` to `24h`, unit `s`, `m` or `h`) | no | `10s` | The undo window before each effect's activity runs (§5.7); the dev profile sets `60s` |
| `agent` | object (`target`, `models`, `pin`, `cap`, `pick`) | no | none | The agent runtime (engine spec §6.5, launcher L-14). `agent.target` is the agent that a recipe Step and the Mate use. A workflow step no longer reads it: without an agent of its own it takes the first of Antigravity, Claude Code, Codex that `agent.use` allows and that can start. Without a target, a recipe Step takes that agent too. The target is any `AgentId` (pattern `^[a-z][a-z0-9-]{1,31}$`), checked by pattern only, never against the catalog (the catalog is per box). `sindri profile validate` still accepts any id, but prints `warning: workflow.agent.target '<id>' can't run agent Steps: ...` (and `--json` lists it under `warnings`) when this box's catalog has that entry and its `policy` form is `none`: every unattended Step on it parks with `SND-LAUNCH-013` (issue #1428; an entry with no policy form). `sindri doctor` shows that as an `agent:target` warn row; for any other target the row is ok and says that workflow steps no longer use it. An `agent:use` row names `workflow.agent.use` when more than one agent can start here and the key is not set. A target the catalog doesn't have is not warned about (the catalog is per box) Read from the live profile when an instance starts. Absent, or with no launcher registered: there is no agent runtime, a deskCapable Step runs at the desk and any other parks with `SND-WF-010`. The per-Step permission mode comes from the Step's policy, so the spec's `workflow.agent.permissionMode` is dropped. The model keys are under `workflow.agent` below |
| `judge` | object (`providers`, `parallel`) | no | none | Which providers a Judge Step (`step.judge.choose`) may ask (DT-J plan Q8), and how many judge calls the scoping judge Steps run at once. `judge.providers` is a list of `jev`, `claude-cli`, `codex-cli`, `cursor-cli`, `rules`; absent: `jev`, `claude-cli`, `codex-cli`, `cursor-cli`, `rules` (the judge asks Jev first; owner, 2026-11-03). `rules` is always kept, last. A recipe's own `providers` list only narrows this one and never adds `jev`. A name that is not one of the five is refused when you save it (`workflow.judge.providers[i]`). A repo may set its own list under `repos[].workflow.judge.providers`; it wins over the box's. `judge.parallel` is a whole number from 1 to 16 (issue 1440): how many calls `step.scope.relevance-judge` and `step.scope.gap-judge` run at once when their recipe says `parallel: { profile: workflow.judge.parallel }` (the shipped scoping recipe does). Absent: each Step's own width, 8. Read from the live profile; a recipe that gives a number keeps it. Outside 1 to 16 is refused when you save it (`workflow.judge.parallel`, `repos.<name>.workflow.judge.parallel`). A repo may set `repos[].workflow.judge.parallel`; it wins over the box's |
| `forge` | object | no | none | The forge port's settings: `adapter`, `hosts` and `credential` (see `workflow.forge` below) |
| `pr` | object | no | none | The PR babysitter's settings (see `workflow.pr` below) |
| `route` | object (`startable`) | no | none | The router stub's setting (engine P7 plan D8; see `workflow.route` below). The recipe engine is removed (v2 PR 4b), so nothing routes items now |
| `packs` | object | no | none | The style and lens packs a repo uses and their pins (line spec §5; see `workflow.packs` below) |
| `line` | object | no | none | How many phases run at once, how many pull requests stay open and how deep a stack goes (line spec §8; see `workflow.line` below) |
| `plan` | object | no | none | The size classes and the largest phase size (line spec §6.3; see `workflow.plan` below) |
| `prove` | object (`holdoutMin`) | no | none | The hidden-scenario minimum (line spec §7.3; see `workflow.prove` below) |
| `build` | object (`commands`) | no | none | The commands that check a phase's change (line spec §7.2) |
| `ship` | object (`draft`) | no | none | Whether the line opens draft pull requests (line spec §7.5) |
| `design` | object (`models`) | no | none | The design writer and lens models (line spec §4; see `workflow.design` below) |
| `review` | object (`models`) | no | none | The review lens model (line spec §7.4) |
| `steps` | object (`longMax`) | no | none | The longest a block Step may declare (line spec LN-WF7) |
| `docs` | object (`globs`, `sync`, `livingDocs`) | no | none | Where docs sync may write (line spec §7.6) and whether it runs (`workflow.docs.sync`, below) |
| `scoping` | object (`historyWindow`) | no | none | The scoping recipe's keys (see `workflow.scoping.historyWindow` below) |
| `poll` | object (`intervalSeconds`, `catchUpPages`, `observeBoardPrs`) | no | none | How connections are polled for events that start workflows (`connection_event` trigger, `docs/workflows/blocks/poll.md`); see `workflow.poll.intervalSeconds` and `workflow.poll.catchUpPages` below |
| `http` | object (`hosts`) | no | none | What a workflow `http` node may reach (agent-first PR 9; see `workflow.http.hosts` below) |
| `callDepth` | integer, 1 to 10 | no | `3` | How many calls deep one workflow may start another through `run_workflow` (see `workflow.callDepth` below) |
| `editor` | `sheet` or `steps` | no | `sheet` | Which workflow editor the app opens (Workflows page spec decision 14; `workflow.editor`, below) |
| `waitingNoticeMinutes` | integer, 0 to 10080 | no | `60` | After how long an agent step that waits for its own background command gets a line on Needs you (`workflow.waitingNoticeMinutes`, below) |
| `forEach` | object (`maxItems`, `batchSize`) | no | none | The item cap (a node may only lower it) and the default batch size of the `for_each` workflow block (`workflow.forEach`, below) |
| `budget` | object (`tokens`) | no | none | The token budget of a workflow run whose spec sets no `budget` (`workflow.budget.tokens`, below) |

### `workflow.agent` model keys

Which model an agent step runs on (model-pick spec `2026-10-26-sindri-model-pick-design.md` §8, phase M-1). Each key applies on save. A model id is any plain text matching `^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$` (a dot is allowed, for `gpt-5.1`), checked by that pattern only and never against a catalog, like the agent keys above. The other ids are checked at `profile validate` and on each write against this box: an agent id not in the launcher catalog, or a `pin` state that no embedded or approved recipe has, is `SND-MODEL-001` and names the nearest id ("no state `question` in any recipe; did you mean `questions`?").

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `agent.models` | object: agent id to `{ list, default }` | no | none | Overrides discovery: the models of that agent, cheapest first. A new Claude Code alias goes here |
| `agent.models.<id>.list` | string[] | yes, with `models.<id>` | none | The model ids, cheapest first; at least one |
| `agent.models.<id>.default` | model id | yes, with `models.<id>` | none | The model a step runs on when nothing picks one; must be in `list` (`SND-MODEL-001`) |
| `agent.pin` | object: agent id, or `agent/stateId`, to a model id | no | none | Every step of that agent (or of that state) runs on that model, with no Jev call |
| `agent.cap` | object: agent id to a model id | no | none | No pick goes above this model |
| `agent.pick` | `on` or `off` | no | absent = `off` | `off` is the privacy switch and the old behaviour: nothing is picked and nothing is sent to Jev. `on` takes effect on save: writing it is the consent to send candidate names to Jev |
| `agent.switchOnLimit` | `off` or `on` | no | absent = `on` | `off` stops Sindri continuing a node on another agent when its agent runs out of usage; absent or `on` continues |
| `agent.use` | agent ids with commas between them, such as `claude-code` or `antigravity, claude-code, codex` | no | every installed and signed-in agent | The agents this computer may use. An agent outside the list counts as not installed: Sindri never starts it and no list offers it. An unknown id is refused when you save (`SND-MODEL-001`). The order in the text has no meaning. A start that names no agent takes the first of Antigravity, Claude Code, Codex that is in the list, installed and signed in |
| `agent.minFreeMemory` | a size such as `2GiB`, or `0` | no | `2GiB` | a workflow's start waits while less memory than this is available; `0` turns the brake off. It is not a limit on agents. |

Edit one scalar key without opening the file: `sindri profile set <dotted.key> <value>` (for example `sindri profile set context.models.labeling.pick jev`) changes that line only, checks the result with the same rules as `profile validate`, and the change applies on save. See `docs/csharp/sindri.md`.

`sindri profile validate` prints, for each `pin` and `cap`, what it matches, for example `pin claude-code/questions = haiku: matches workflow.scoping state questions, workflow.design state questions`.

### The line's keys (`workflow.packs`, `.line`, `.plan`, `.prove`, `.build`, `.ship`, `.design`, `.review`, `.steps`, `.docs`)

Line spec Appendix D and LN-WF9. Every key is optional and applies on save. A profile that sets none of them keeps its canonical JSON. A pack or model id takes the id pattern only (a pack: `^[a-z][a-z0-9-]{1,39}$`; an agent: `^[a-z][a-z0-9-]{1,31}$`), never a catalog.

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `workflow.packs.style` | object (`default`, `repos`) | no | `plain` | The style pack the design is written in (line spec §5.1): `default` is the pack id for every repo, `repos` maps a repo name to the pack it uses instead |
| `workflow.packs.lenses` (`lenses`) | object (`design`, `review`) | no | `design-five`, `code-review` | The lens packs (line spec §5.2): `design` and `review` each take `default` and `repos` as `style` does |
| `default` | pack id | no | the pack named above | A pack kind's pack for every repo without its own entry (`workflow.packs.style.default`, `.lenses.design.default`, `.lenses.review.default`) |
| `repos` | map of repo name to pack id | no | none | A repo's pack for that kind (`workflow.packs.style.repos.<repo>` …); a repo name is non-empty text |
| `workflow.packs.pins` (`pins`) | map of `style/<id>` or `lenses/<id>` to `sha256:` and 64 lower-case hex digits | no | `{}` | The hash a machine or repo pack must have (line spec §5.1); a pack with no pin, or another hash, is `SND-PACK-002` |
| `workflow.line.parallel` (`parallel`) | integer, 1 or more | no | `2` | How many phases run at once. **Cross-key rule:** a value above the box's heavy-slot cap (`$AW_STATE_DIR/heavy-slots-cap`, else `AW_HEAVY_SLOTS`) is refused by `profile validate` and each write (`workflow.line.parallel`); a value left out is never held to the cap, and `line doctor` repeats the check when the cap later drops |
| `workflow.line.maxOpenPrs` (`maxOpenPrs`) | integer, 1 or more | no | `4` | How many pull requests the line keeps open |
| `workflow.line.maxStack` (`maxStack`) | integer, 1 or more | no | `4` | How deep a stack of phases may go (`PLN-STACK-001`) |
| `workflow.plan.maxPhaseSize` (`maxPhaseSize`) | `XS`, `S` or `M` | no | `M` | The largest size a phase may be (`PLN-SIZE-001`); a phase larger than `M` is split (LN5) |
| `workflow.plan.sizes` (`sizes`) | map of `XS`, `S`, `M`, `L`, `XL` to `files`, `items` and `budget` | no | spec Q5 | The limits of each size class, written to the sizes file `aw-packets validate --sizes` reads (`PKT-SIZE-001`, LN-PKT3; `LineProfile.SizesFile`). A size or a field left out takes its default: XS 3 files and 2 items, S 8 and 4, M 20 and 8; L (40, 16) and XL (80, 32) are provisional, and so is every budget (XS 100k tokens, 30 turns, 20 minutes; S 400k, 60, 45; M 800k, 100, 90; L 1.6M, 150, 180; XL 3.2M, 200, 360), tuned after LN-P from the merge records |
| `files` | integer, 0 or more | no | per size | `workflow.plan.sizes.<size>.files`: the most files a phase's write scope covers |
| `items` | integer, 0 or more | no | per size | `workflow.plan.sizes.<size>.items`: the most acceptance items a phase holds, hidden scenarios included |
| `budget` | object (`tokens`, `turns`, `wallMinutes`) | no | per size | `workflow.plan.sizes.<size>.budget`: the most a phase may spend |
| `tokens` | integer, 0 or more | no | per size | `…budget.tokens` |
| `turns` | integer, 0 or more | no | per size | `…budget.turns` |
| `wallMinutes` | integer, 0 or more | no | per size | `…budget.wallMinutes` |
| `workflow.prove.holdoutMin` | integer, 1 or more | no | `2` | The fewest hidden scenarios a phase needs besides its canary (`PLN-HOLD-003`, `PRV-HOLD-002`) |
| `workflow.build.commands` | string[] | no | none | The commands that check a phase's change, all in order in the phase worktree, each for at most `workflow.steps.longMax` (and all together within the Step's own 2 h, less 5 min for its report, slot wait included): `step.build.red-check` needs at least one to fail on the red commit, `step.build.checks` and `step.ship.green` need all to pass (green with none listed still greens). Each is one command line of 1 to 1000 characters with no line break, split on spaces and tabs into program and arguments; a "double-quoted" group is one argument; no shell, no escape and no expansion; a quote left open is refused at validation. A list that is there is not empty. `line doctor` asks when it is absent |
| `workflow.ship.draft` | boolean | no | `false` | Whether `effect.pr.open` opens the pull request as a draft |
| `workflow.design.models` | object (`writer`, `lens`) | no | profile roles | The agents that write the design (`writer`) and run its lenses (`lens`); `DSN-LENS-002` warns when they are one model |
| `workflow.review.models` | object (`lens`) | no | profile roles | The agent that runs the review lenses |
| `workflow.steps.longMax` | duration | no | `2h` | The longest `MaxDuration` a block Step may declare (LN-WF7) |
| `workflow.scoping.historyWindow` | object (`since`, `before`) | no | none (all history); `profile init` writes `{}` | The window the scoping recipe's `input.context.history` reads (#399): `since` and `before` are RFC 3339 instants or dates (`2026-01-01`), either may be left out; `{}`, or leaving the key out, is all history. The recipe names this key as `window: { profile: workflow.scoping.historyWindow }`, and the input resolves it from the live profile when it fills; a key the profile leaves out reads the open window |
| `workflow.poll.intervalSeconds` | int | no | `120`, at least `30` | Seconds between two polls of one connection by the built-in `workflow-poll` service (it wakes every 30 seconds and polls the connections that are due). One poll serves every trigger on the same connection and event; a rate-limited answer waits at least its `Retry-After`, and each further failure in a row doubles the wait up to an hour. Below 30 is refused when you save it |
| `workflow.poll.catchUpPages` | int | no | `20`, `1` to `100` | The most provider calls a catch-up makes for one connection and event before it stops, records `catchup.capped` and keeps the cursor where it stopped. A catch-up runs once after the control plane starts and again after the machine wakes (`docs/workflows/blocks/poll.md`). Outside 1 to 100 is refused when you save it |
| `workflow.poll.observeBoardPrs` | bool | no | `false` | Also polls each GitHub connection for merges, submitted reviews, finished checks and new conflicts on the repositories board cards link, and records them as `board.pr.observed` for the Mate watch (issue 5730). It adds provider calls with no workflow trigger. Leave it off until the unattended launch trial of the Mate watch passes; nothing wakes on these rows yet |
| `workflow.http.hosts` | string[] | no | none (every request refused) | The hosts a workflow `http` node may send to: bare lower-case DNS names such as `api.example.com`, at most 50, none twice. No scheme, port or path, no IP address, no `localhost`; a bad entry is refused when you save it (`workflow.http.hosts[i]`). Requests are https only and unauthenticated until connections exist; a redirect to another host is never followed. A change needs a re-approval (it is in the profile diff) |
| `workflow.callDepth` | integer, 1 to 10 | no | `3` | The deepest `run_workflow` chain: a top-level run is depth 0, the run it calls is 1. A call that would pass this is `SND-GRAPH-120`. A run can't start its own workflow or the one that called it (`SND-GRAPH-121`) whatever this says |
| `workflow.budget.tokens` | integer, above 0 | no | none (no cap) | The most tokens one workflow run's `prompt`, `run_agent` and `run_skill` nodes may use when the workflow's spec sets no `budget.tokens` (#3805). A node that would start at or over it fails with `SND-GRAPH-135`. The spec's own budget wins. 0 or less is refused when you save it. A change needs a re-approval (it is in the profile diff) |
| `workflow.editor` | `sheet` or `steps` | no | `sheet` | Which workflow editor the app opens. Any other value is a profile error that names both. `sindri profile set workflow.editor steps` sets it; `GET /sindri/profile` serves it as `workflowEditor` (null when unset) |
| `workflow.waitingNoticeMinutes` | integer, 0 to 10080 | no | `60` | An agent step that ended its turn on its own background command, or whose one tool call has not returned, and has waited this many minutes gets one line on Needs you (issue 6245, `docs/csharp/sindri-graph.md` "A long wait"). `0` is off. Anything outside 0 to 10080 is refused when you save it |
| `workflow.docs.globs` | string[] | no | `docs/**`, `*.md` | The paths docs sync may write (BD5): repo-relative globs with `/` separators and no `..`, as `index.denyPaths` takes them |
| `workflow.docs.livingDocs` | string[] | no | unset (off) | Repo-relative globs of git-tracked living docs, such as `infra/projects/**/*.md`. The repo-docs pass indexes the files they match beside the default doc globs, once per path, and `index.denyPaths` still wins. Same glob rules as `index.denyPaths`. Unset leaves the key out of the canonical JSON, so an existing profile's hash holds. The doc stays a `doc` record: there is no separate `living-doc` kind |

`workflow.effects` gains no key of its own: the line's effects (`effect.line.start-phase`, `effect.line.report`, `effect.pr.open`) are entries of the allowlist. Code reads the values with their defaults through `LineProfile` (`Aw.Sindri.Core.Profile`).

### `repos[].workflow`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `workflow` | object (`judge`, `agentRules`) | no | none | A repo's override of the box `workflow:` settings, read from `workflow.judge.providers`, `workflow.judge.parallel` and `workflow.agentRules`. The repo's judge value wins over the box's for items in that repo (see `judge` above). `workflow.agentRules` is text of at most 4000 characters: your rules for agent steps in this repo, such as a shared build lock or which projects to build. It ends the first message of every `run_agent` session in the repo, so a task no longer has to repeat them. A `run_skill` session gets none: its first message is the skill's one command line, and text after it would become the skill's arguments. Put rules a skill needs in the repo's instruction file. It adds to the step's brief and allows no push or other write. Rules that belong to everybody who works in the repo go into the repo's instruction file instead |

### `workflow.forge`

The forge port's settings (PR babysitter spec W27, §10.2; `docs/csharp/forge.md`). The credential itself is never in the profile.

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `adapter` | `github` or `file` | no | none | Which forge adapter the services and effects use; `file` is the file-backed forge tests and proofs use |
| `hosts` | string[] (host names) | no | none | The forge hosts a link or request may name, such as `github.com`; a host outside the list is refused (`AW-FORGE-002`) before anything is sent |
| `credential` | `env:NAME` or `command:<argv>` | no | `env:AW_FORGE_TOKEN` | A variable that holds a long-lived token, or a program run per call that prints a token (or JSON with `token` and `expiresAt`); cached until five minutes before the expiry, re-run once after a 401 |

### `workflow.pr`

The PR babysitter's settings (PR babysitter spec W27, §4, §5, §6). A change to any key applies on save.

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `bots` | string[] (logins) | no | none | The bot logins whose comments are fixed or declined instead of held; any other bot is untrusted (Q2) |
| `autofixCap` | integer, 1 to 5 | no | `5` | The most CI fixes pushed for one PR; the babysitter stops at the cap (`gate.pr.autofix-cap`) |
| `pollInterval` | delay (`5s` to `24h`, unit `s`, `m` or `h`) | no | `60s` | How often the PR watcher polls the forge |
| `remindAfter` | duration (`1m` and up, unit `m`, `h` or `d`) | no | `14d` | How long a PR waits at ready-to-merge before the desk is reminded |
| `replies` | `desk` or `post` | no | `desk` | Whether the owner sends each reply or Sindri posts it from its account with a footer (Q5) |
| `mergeMethod` | `squash`, `merge` or `rebase` | no | `squash` | The merge method the merge button uses (Q11) |
| `heldBlocksMerge` | boolean | no | `false` | Whether held comments make `gate.revision-bound` refuse the merge (Q13) |
| `docsMergeWait` | duration | no | `30m` | The longest the stacked docs PR is awaited after the merge (BD9) |

The recipes' effects (`effect.pr.push`, `.reply`, `.record`, `.rerun-checks`, `.restack`, `.create-stacked`, `.merge`, `.merge-docs`) must be in `workflow.effects`.

### `workflow.docs.sync`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `sync` | `on` or `off` | no | `on` | `off` opts a repo out: the babysitter skips docs sync (PB spec PB6). `workflow.docs.globs` is in the line's keys above |

### `workflow.route`

What the router stub does with an item it routes (workflow engine spec §12). Real routing replaces it; `gate.route.startable` reads this key.

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `startable` | `all` or `none` | no | `all` | `all` lets every routed item start; `none` stops them at the router (the gate fails; with the recipe engine removed, nothing reads this key now). Any other value is refused when you save it (`workflow.route.startable`) |

### `workflow.forEach`

The defaults of the `for_each` block (`docs/csharp/sindri-graph.md`, "Loops"). A node's own `maxItems` or `batchSize` wins over these. Read from the live profile each time a `for_each` runs.

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `maxItems` | whole number, 1 to 10,000 | no | `200` | The most items one `for_each` takes. A longer list fails the node before any item runs |
| `batchSize` | whole number, 1 to 100 | no | `20` | How many items one child workflow runs. Outside the range is refused when you save it (`workflow.forEach.maxItems`, `workflow.forEach.batchSize`) |

### `setup`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `mcp` | `auto` or `off` | no | `auto` | `auto` lets Sindri register its MCP server in each repo of the live profile on its own (local scope, once consent is given); `off` stops that, and the "Connect your agents" button and `sindri mcp register --apply` still work. Any other value is refused when you save it (`setup.mcp`) |
| `skipAccounts` | `true` | no | absent | The owner skipped the accounts question (first run); the Connect your accounts step then counts as done. Written by `sindri setup skip accounts` and the app; `--undo` removes it. Cleared when GitHub connects |
| `skipFirstWorkflow` | `true` | no | absent | The owner dismissed the hello-sindri step; it then counts as done. Written by `sindri setup skip first-workflow`; `--undo` removes it |
| `oauth.github` | text, one word | no | the id this build ships | The client id of the GitHub OAuth app Sindri signs in through (device flow). Not a secret. Refused when it holds a space (`setup.oauth.github`) |
| `oauth.linear` | text, one word | no | the id this build ships | The client id of the Linear OAuth app (PKCE, loopback sign-in). Not a secret (`setup.oauth.linear`) |

### `review`

The PR review page's block (spec §7). A change to any key applies on save. The spec's examples are in `docs/superpowers/specs/2026-11-04-sindri-pr-review-page-design.md`; a bad key is `SND-REVIEW-001` naming the key path and the allowed values.

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `login` | string | no | none | Your GitHub login (GitHub's name rules: 1 to 39 letters, digits or single hyphens, not starting or ending with a hyphen): which PRs are "yours" and "waiting on you". The Reviews tab's first-run field sets it (`POST /sindri/reviews/login`) |
| `credential` | `env:NAME` or `command:<argv>` | no | `env:AW_REVIEW_GITHUB_TOKEN` | Your own GitHub token, used only to post (spec §8.3), never a value. Same forms as `workflow.forge.credential`. The documented pointer is `command:` (a keychain or `gh auth token` call), which puts nothing in any environment; `env:` is for CI, and only the Steps Sindri launches get its variable emptied (`LaunchEnvironment.Credentials`), not a lane you start by hand from a shell that exports it |
| `settings` | map of name to settings entry | no | none | Named settings; `default` is built in and can't be redefined |
| `projects` | list | no | none | Which repos belong to which project, and the named settings their PRs get |

`review.settings.<name>`:

| Key | Type | Default | Meaning |
|---|---|---|---|
| `extends` | `default` or another entry's name | `default` | Every key left out is taken from it. No cycles; an unknown name is `SND-REVIEW-001` |
| `panels` | list | `requiredChecks, docMap, testPlan, ci, evidence, risk, conversation` | The panels shown, in this order. Each at most once; leaving one out hides it. A list set here replaces the inherited one |
| `groups` | list of `{ name, globs }` | by the first two path segments | File groups; the first match wins and unmatched files go to "Other". `name` is the heading, `globs` the paths in it |
| `collapse` | globs | lock files, `*.min.js`, `*.g.cs`, `**/generated/**` | Files the diff folds by default |
| `risky` | list of `{ globs, why }` | none | Paths a reviewer looks at twice, each with the reason shown beside them |
| `checks` | list | none | The required checks (spec §7.3) |

Globs follow the `index.denyPaths` rules (relative, `/` separators, no `..`). A `risky` entry is `globs` (the paths) and `why` (the reason shown beside them, required); a `groups` entry is `name` and `globs`.

`review.settings.<name>.checks[]`:

| Key | Type | Default | Meaning |
|---|---|---|---|
| `id` | string | none | The check's id, unique within the entry. (The record's field is `key`: the analyzer bans a string named `Id`; the YAML key stays `id`) |
| `title` | string | none | What the page shows |
| `when` | globs | always applies | The check applies when any changed file matches any glob. An empty list is refused (it reads as "never") |
| `need` | object | none | Exactly one of the keys below |

`need` holds exactly one of: `ci` (the name of the CI check run that must succeed on the head sha; with the optional `app`, the GitHub App slug it must come from), `changedWith` (globs; some changed file matches each), `covers` (`true`: the body has a `Covers:` line and every ref resolves), `body` (a .NET regex a body line must match, multiline, at most 512 characters, 1 s timeout; it shows "claimed in body", never "pass") or `manual` (`true`: you tick it on this head). `command` is read only to be refused: `SND-REVIEW-003` "Command checks wait for the sandbox. Use `ci:` with the CI job that runs it."

`review.projects[]`:

| Key | Type | Default | Meaning |
|---|---|---|---|
| `project` | `prj_…` id or `linear:project/<id>` | none | A project on the Projects page; one that isn't is `SND-REVIEW-002` ("No project <id>. `sindri projects` lists them."), checked when you approve |
| `repos` | list of `owner/name` | none | The repos of the project. One that `context.sources.github.repos` doesn't list is `SND-REVIEW-005` (no PR records would come from it) |
| `settings` | `default` or a name in `review.settings` | `default` | The settings those repos' PRs get. A PR gets the settings of the one entry naming its repo; with several entries naming it, the page asks you to pick; with none, `default` |

### `index`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `denyPaths` | string[] | no | none | Repo-relative globs map extraction never reads (`private/**`, `**/*.generated.ts`), added to the built-in secret globs and never replacing them (context spec §6.2). A repo's own are added to the profile's |
| `roles` | map of string to string[] | no | none | File roles of this repo. Their files are denied (not indexed, never cited, as with `denyPaths`) unless `demote` names the role (below): a role name to its repo-relative globs (`cron: ["**/*cron*"]`, `fixture: ["**/fixtures/**"]`; same glob rules as `denyPaths`). The files of a named role are never extracted, clustered, cited or searched, exactly as if their globs were in `denyPaths`; roles are per repo only; a profile-level `index.roles` is refused. A glob that matches a directory covers everything under it (`**/*cron*` denies `src/crons/run.ts`). An entry may instead be `prefix:<text>`, `suffix:<text>` or `regex:<pattern>`, matched against any one path segment (a directory or the file name) ignoring case (`suffix:.generated.ts`, `regex:^v\\d+$`); a bad regex or a `/` in a prefix or suffix is refused with the key path. Roles apply when the map is built and again on every read, so a role added later hides its nodes and evidence at once. There are no built-in roles: without `roles`, nothing extra is hidden |
| `ignore` | string[] | no | none | Role names (keys of this repo's `roles`) whose files are not indexed and never cited, as for `denyPaths`. A role in neither `ignore` nor `demote` is denied exactly as today (not indexed, never cited), so a profile with `roles` and no lists behaves as before. Per repo only (a profile-level `index.ignore` is refused); a name that is not one of the repo's roles, or is blank, is refused with its key path (`repos.web-app.index.ignore[0]`) |
| `demote` | string[] | no | none | Role names (keys of this repo's `roles`) whose files stay indexed and searchable but are never a feature implementer, anchor or scope surface, and rank last in answers and lenses. Per repo only; a name that is not one of the repo's roles, or is blank, is refused with its key path (`repos.web-app.index.demote[1]`), and a role in both `ignore` and `demote` is refused |
| `utilityGlobs` | string[] | no | none | Globs (same rules as `denyPaths`) of internal utility modules; the code index flags their exports `utility`. A repo's own are added to the profile's |
| `maxFileKB` | whole number | no | `4096` | The code index skips larger files as `too-large`. 1 to 102400 |
| `maxTotalMB` | whole number | no | `4096` | Larger tracked code input (code files only; docs, assets and lockfiles do not count) stops a code index build (`SND-CODEIDX-003`). 1 to 102400 |
| `concepts` | list of mappings | no | none | Concepts you pin for the context map, below. A repo's own are added to the profile's |
| `pages` | list of mappings | no | none | Pages you name for the context map, with their actions and the concepts each relates to, below. A repo's own are added to the profile's |
| `embeddings` | mapping | no | none | The code index's embeddings layer, below |
| `graph` | mapping | no | none | The code index's graph layer, below |
| `code` | mapping | no | none | The code index as a whole, for the machine, below |

A repo's `index:` replaces each scalar key it names (and each `embeddings` and `graph` key it names) and adds its list keys to the profile's. Unknown keys fail validation, in `embeddings` and `graph` too; a bad value is refused with its key path (`index.graph.maxMB: must be 1 to 4096`).

#### `index.code`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `enabled` | true or false | no | `true` | `false` turns the code index off: no build and no embedding starts. [Turning the code index off](code-index.md#turning-the-code-index-off) says what else changes |

This key is for the whole machine, because the reason for it is the machine's disk. A repo's `index:` that has `code` is refused (`repos.web-app.index.code: is machine-wide`). Set it with `sindri profile set index.code.enabled false`.

#### `index.ignore` and `index.demote`

A role names a set of files. `ignore` hides them from the code index and the context map; `demote` keeps them indexed and searchable but out of the product picture: a demoted file keeps its node but implements no feature, is never an anchor or a scope surface, and ranks last in answers and lenses.

```yaml
repos:
  - name: web-app
    path: /work/web-app
    index:
      roles:
        test: ["**/*.test.ts", "**/__tests__/**"]
        fixture: ["**/fixtures/**"]
        demo: ["demo/**"]
        generated: ["**/*.generated.ts"]
      ignore: [generated]
      demote: [test, fixture, demo]
```

A change to a role applies on save. The old `profile approve` preview of how many tracked files a changed role matches is gone with the approval step.


#### `index.concepts`

Each entry pins one concept: it takes its members first, derived concepts fill the rest from what is left, and `concept:other` keeps the leftovers. An entry with no members still shows, empty. A change is part of the profile hash, so it needs approval, and the next map build or refresh applies it.

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `id` | text | no | derived from `name` | The slug of the concept's key (`scheduling` pins `concept:scheduling`): lowercase words of letters and digits joined by single `-` or `.` (`tabs.tab-manager` pins a derived id). `other` is reserved; ids are unique across the profile's list and the repo's |
| `name` | text | yes | none | What the map shows. Not empty, up to 200 characters, no control, format or line-separator characters. A rename rebuilds the map |
| `summary` | text | no | none | A line about the concept, up to 280 characters with no control, format or line-separator characters. Shown from the approved profile, so an edit rebuilds no map |
| `features` | string[] | no | none | Feature node keys or key globs (`feature:shifts`, `feature:shifts.*`); each must start with `feature:` |
| `paths` | string[] | no | none | Repo-relative file globs (same rules as `denyPaths`); the features implemented there belong to the concept. A file two entries both match belongs to the first one in the list (the profile's entries, then the repo's); `sindri doctor` warns on a pair that overlaps on real files |
| `dependsOn` | string[] | no | none | Ids of other entries this one depends on (`orders`); each becomes a hand-declared `depends-on` edge between the two concepts, made fresh on every build. An id that names no entry is refused |
| `aliases` | string[] | no | none | Other words you use for the concept (`payments`, `ledger` for billing); a question using one anchors on the concept. Up to 20, each 1 to 60 characters with a letter or digit and no control, format or line-separator characters; a word the matcher skips (`the`, `of`, ...) alone is refused. Compared without case or a plural 's', an alias that equals another entry's id, name or alias is refused, naming both key paths. Not part of the map hash: an alias edit needs approval but rebuilds no map |
| `owns` | string[] | no | none | Names of the data stores this entry owns, as the map names them (`invoices`, `payments_t`); each becomes a hand-declared `writes` edge from the concept to the table. A name with no letter or digit is refused; one the map has no table for is skipped and counted in the build report |

```yaml
index:
  concepts:
    - id: scheduling
      name: Self scheduling
      summary: Shifts, swaps and time off
      features: ["feature:shifts", "feature:shifts.*"]
      paths: ["apps/web/src/Schedule/**"]
      dependsOn: ["orders"]
      owns: ["shifts"]
```

Entries also shape the home features: a directory whose files fall in two entries (or one entry and none) is split into one feature per entry, keyed `feature:<repo>.<dir>~<id>`, and each is `belongs-to` its concept.

A bad entry is refused with its key path (`index.concepts[0].features[1]: must be a feature: key or glob, like 'feature:shifts' or 'feature:shifts.*'`).

#### `index.pages`

Each entry names one page, with the actions on it and the concepts each action relates to. A change is part of the profile hash and applies on save, and the write names a page by id with every field in its row, so an edit to one concept on one action shows. A repo's own `index.pages` belong to that repo (their `repo` must be absent or that repo; anything else is refused with its key path); a page at the top says `repo:` to name one repo, else it applies to every repo.

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `id` | text | no | the `name`, lower-cased, words joined by `-` (`Schedule week` -> `schedule-week`) | Unique among the pages; a clash takes `-2`, `-3` |
| `name` | text | yes | none | What the map shows: 1 to 80 characters after control and format characters are stripped, no leading or trailing space |
| `repo` | text | no | the repo of the surface, else the profile's only repo | The repo the page is in |
| `surface` | text | no | none | The map surface it names (`surface:route/GET:/schedule/week`); left out, it is an owner page |
| `actions` | list of mappings | no | none | The page's actions, at most 40 |

An action takes `id` (unique within the page, derived from `name`), `name` (required, same rules), `action` (the map action it names, `action:SchedulePage.submit-schedule`) and `concepts` (ids of the pins in `index.concepts`, or `concept:<id>` keys of derived concepts; at most 20).

```yaml
index:
  pages:
    - id: schedule-week
      name: Schedule week
      surface: "surface:route/GET:/schedule/week"
      actions:
        - id: submit-schedule
          name: Submit a schedule
          action: "action:SchedulePage.submit-schedule"
          concepts: [scheduling, approval-workflow]
```

Two times the rules apply. At **write** (the CLI and the app, `PageRules.Check`) a concept or key the current map doesn't have is refused (`SND-CONTEXT-250`, `-251`), a surface in several repos needs `repo` (`-252`), the caps are enforced (`-253`: 200 pages, 40 actions, 20 concepts), ids repeat nowhere (`-254`) and names follow the rule above (`-255`). At **read** of the live profile nothing is refused: the engine reads the first 200 pages, 40 actions and 20 concepts and ignores the rest, a key the map no longer has falls back to an owner node and a concept it no longer has drops that edge, so a rebuild after a route rename never makes the profile fail. Page and action names are your input, shown as untrusted text.

#### `index.embeddings`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `enabled` | true or false | no | `true` | `false` leaves the embeddings layer `disabled` |
| `url` | text | no | `http://127.0.0.1:11434` | The embedding server: `http` on `127.0.0.1` or `[::1]`, no credentials (never `localhost`). Anything else is refused (`SND-CODEIDX-005`) |
| `model` | text | no | the code index lock's model | A local Ollama model; a name containing `cloud` is refused |

#### `index.graph`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `enabled` | true or false | no | `true` | `false` leaves the graph layer `disabled` |
| `maxMB` | whole number | no | `1024` | The largest graph file read. 1 to 4096 |

### `launch`

Every key that names an agent takes any `AgentId` (pattern `^[a-z][a-z0-9-]{1,31}$`); the profile checks the pattern and never the
catalog, because the catalog is per box.

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `default` | agent id | no | none | `launch.default`: the default launch target (UI spec E-4) |
| `repos.<repo>.default` | agent id | no | none | `launch.repos.<repo>.default`: a repo's default launch target (UI spec E-4) |
| `confirmWindow` | duration | no | `2h` | `launch.confirmWindow`: how long a started launch asks for confirmation before another (UI spec E-4) |
| `keepOnStop` | `true` or `false` | no | `true` | `launch.keepOnStop`: the agent sessions go on when Sindri stops, and the next start watches them again (issue 6025). A sandboxed session ends with the stop. `sindri stop --agents` ends all of them. `false` ends every session with each stop |

### `agents` (and `agents.<id>`)

A map of agent id to its limits, plus the reserved sibling `softLimit`. An id is lowercase only, so `softLimit` can never collide with one.

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `dailyBudget` | decimal (USD) | no | none | `agents.<id>.dailyBudget`: the agent's daily budget; a target with no usage reader and a budget is refused (`SND-LAUNCH-010`; screens spec E-28) |
| `stepArgvHash` | string or string[] | no | none | `agents.<id>.stepArgvHash`: one `argvHash` or a list, the hashes an unattended Step may run for this agent when its entry isn't built in or a `bin`-only override (SL8; session-launcher spec L-11) |
| `softLimit` | fraction, `0 < x <= 1` | no | `0.8` | `agents.softLimit`: the share of a daily budget that raises the soft warning (screens spec E-28) |

### `sandbox`

In the spec's terms tightening needs no re-approval and loosening (a longer limit, a new group or host, learn mode, `agent-app`, a looser login source) does. **That split is not built yet:** today every change to the `sandbox:` section changes the profile hash and applies on save, as every edit does. The spec's §12 assigns the tighten/loosen split to no phase; it is an open question for the spec lane (default: the launcher phase that first reads the section, SB-5a). A key can only tighten a Step. `sindri doctor` prints "using the built-in sandbox defaults" when the section is absent.

| Key | Type | Default | Meaning |
|---|---|---|---|
| `limits` | `SandboxLimits` | all defaults | The limits below |
| `fs` | `SandboxFs` | detected | Filesystem additions |
| `network` | `SandboxNetwork` | the spec's groups | Host groups and the mode |
| `repos` | map of repo name to `SandboxRepoSettings` | none | Per-repo declarations (spec §3.7) |
| `inner` | `auto`, `on` or `off` | `auto` | The agent CLI's own sandbox inside Sindri's |
| `credentials` | `SandboxCredentials` | `{ github: none }` | GitHub credentials for Steps |
| `login` | `SandboxLogin` | `{ source: owner-copy }` | The model credential source (SB18) |
| `attended` | `SandboxAttended` | `{ wall: off }` | Settings for sessions you open with `sindri open` |

`sandbox.limits`:

| Key | Type | Default | Meaning |
|---|---|---|---|
| `memory` | `auto` or a size (`12GiB`) | `auto` | Per-session memory: 20% of RAM, at most 12 GiB |
| `cpu` | percent, `1%` to `100%` | `50%` | Per-session CPU share of all cores |
| `tasks` | integer, at least 1 | `2048` | Processes per session |
| `sessions` | integer | none | Retired: accepted with any number, and it does nothing. Sindri doesn't count agents; a new start waits only for memory (`workflow.agent.minFreeMemory`) or disk. `sindri profile validate` and `sindri doctor` (row `profile:retired`) say so in one line |
| `total` | percent or a size | `60%` | The parent slice's memory cap, of RAM |
| `wallGrace` | duration (`m`, `h`, `d`) | `10m` | Added to the Step's `timeout` for the wall limit |
| `homeTmpfs` | size | `256MiB` | The size of the `$HOME` tmpfs (counts against the scope's memory) |
| `parkMax` | duration | `24h` | The longest single suspension the scope's ceiling allows beyond the Step's timeout |

`sandbox.fs`:

| Key | Type | Default | Meaning |
|---|---|---|---|
| `homeAllow` | list of `{ path, mode }` | detected | `$HOME` entries bound back in; `path` is relative to `$HOME`, `mode` is `ro` (default) or `rw` |
| `denyExtra` | list of absolute paths | `[]` | More denied paths |

`sandbox.network`:

| Key | Type | Default | Meaning |
|---|---|---|---|
| `groups` | map of group name to host list | the spec's table | Named host groups (`model`, `packages`, `signing`, `releases`, `github`); a host is `name` or `*.name` |
| `mode` | `enforce` or `learn` | `enforce` | Learn mode (owner decision Q13) allows and records every host for a bounded first period; setting `enforce` ends it early |

`sandbox.repos.<repo>`:

| Key | Type | Default | Meaning |
|---|---|---|---|
| `homeAllow` | list of `{ path, mode }` | none | More home entries for this repo |
| `groups` | list of group names | none | Host groups this repo's Steps get |
| `hosts` | list of hosts | none | Extra hosts |
| `cachePaths` | list of relative paths | none | Extra cache paths |
| `login` | `{ source }` | none | This repo's login source; the most specific value wins (repo, then target, then profile) |
| `prepare` | `{ dirs }` | none | The host-side prepare (spec §3.8): `dirs` is a list of `{ dir, tool, allowScripts }` (`tool` is `npm ci`, `allowScripts` the packages whose install scripts may run) |
| `allowPush` | boolean | `false` | Owner approval for sandboxed `run_skill` (with `pushes: true`) and `run_agent` (with `allowPush: true`) steps on this repo to push to their run branch (`wf/<slug>/<short run>/*`) and open PRs |

`sandbox.repos.<repo>.prepare.dirs[]`: `dir` (a path relative to the repo, no `..`), `tool` (`npm ci`, the only prepare tool) and `allowScripts` (the packages whose install scripts may run; none by default).

```yaml
sandbox:
  repos:
    agentic-workflow:
      prepare:
        dirs: [{dir: scripts, tool: npm ci}]   # this repo's only lockfile is scripts/package-lock.json
```

`sandbox.credentials`: `github` is `none` (default), `agent-app` (SB-7: mints a 1 h GitHub App installation token), or `profile-token` (resolves `context.sources.github.token` host-side via `ISecretPointers` and hands it to the `gh` and `git-credential-sindri` shims via the same 0600 token file).

`sandbox.login`: `source` is `owner-copy` (default) or `separate-login`; `targets` is a map of agent id to source (a per-agent override). A
recipe or Step may ask for a stricter source and never a looser one (`owner-copy` < `separate-login`). An unknown source id is a profile
error. The earlier `sandbox.agentHome` key is retired.

`sandbox.attended`: `wall` is `off` (default) or a duration, a wall-clock ceiling for sessions you open yourself.

### `todo`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `obsidian` | `{ vault, note }` | no | none | The one Obsidian note the todos sync with. Absent: no sync. `sindri todo note set` writes it and `sindri todo note stop` removes it, live at once. |
| `vault` | string | no | none | Under `todo.obsidian`: the name of a vault in `context.sources.library.vaults`. |
| `note` | string | no | none | Under `todo.obsidian`: the note's path inside that vault, such as `Todo.md`. |

### `worktrees`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `strategy` | `git_worktree` or `clove` | no | `git_worktree` | How a launch's worktree is made. `clove` runs `clove new --no-fetch --no-cd --no-setup --json` at the caller's path and removes with `clove remove --keep-branch --keep-forks`; a tree with uncommitted, untracked or unpushed work is never removed (`SND-WT-004`). Rollback: set it back to `git_worktree`. |
| `root` | string | no | none | The folder that holds one worktree root per repo: a repo's root is `<root>/<repo>`. Absolute, or starting with `~/`; no `..`. The root is resolved on the host only, first match wins: `$AW_WORKTREE_ROOT` (as it is, the same as `skills/_shared/worktree-path.sh`), then this key, then `~/repos/aw-wt/<repo>`. A repo's `.agentic-workflow/worktrees.json` is never read for it. The sandbox accepts a worktree outside the repo only under this root or under `<repo>.clove/` (by real path); any other folder is `SND-LAUNCH-015`. |
| `keep_after_run` | duration | no | `24h` | How long the worktree of a workflow run that did not succeed stays after the run ends (`90m`, `24h`, `2d`). |

### `boards`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `prSync` | `{ filter, authors, staleHours }` | no | none | Which open PRs a board's open-PR radar shows. The PRs come from the GitHub source's stored records (`context.sources.github.repos`); nothing calls GitHub for them. |
| `filter` | `mine` or `all` | no | `mine` | Under `boards.prSync`. `mine`: PRs whose author is `review.login` or one of `authors`, plus PRs a tracked worktree, session or card is bound to. `all`: every open PR of the synced repos. An unknown value is a profile error. |
| `authors` | list of strings | no | none | Under `boards.prSync`: more GitHub logins whose PRs count as mine, such as a bot account. |
| `staleHours` | whole number | no | `24` | Under `boards.prSync`: hours without activity before an open PR counts as stale (`stale_idle`). A value of 0 or less reads as 24. |
| `babysitter` | `{ allowedReviewers }` | no | none | Guardrails for the PR babysitter workflow templates (`pr-babysitter-*`). |
| `allowedReviewers` | list of strings | no | none | Under `boards.babysitter` (`boards.babysitter.allowedReviewers`): GitHub logins whose PR review comments may trigger automated `address-review` runs. Comments from any login outside this list are ignored (fail closed). |
| `trustedIssueAuthors` | list of strings | no | none | GitHub logins, besides the repo's writers, whose issue text a workflow may read (`board_card` with `issueText`). A GitHub App is named `name[bot]`. Case is ignored. An edited text also needs its last editor to be a writer or in this list. |
| `triage` | `{ enabled, connection, assigneeId, bugLabelId, allowedStateIds, allowedStateTypes, workflowSlug, defaultRepo, teamRepos, boardId }` | no | none | On-call Linear triage and assignee auto-start settings (`boards.triage`). |
| `enabled` | `true` or `false` | no | `false` | Under `boards.triage`: whether incoming on-call Linear bug assignments auto-start the configured workflow (`bug-to-pr` by default). Disabling preserves existing cards, decisions and history. |
| `connection` | string | no | none | Under `boards.triage`: Linear connection name to poll (for example `linear:work`). |
| `assigneeId` | string | no | viewer | Under `boards.triage` (`assignee`): immutable Linear user ID watched for on-call assignment; defaults to the connected Linear viewer. |
| `bugLabelId` | string | no | none | Under `boards.triage` (`bugLabel`): immutable Linear label ID required before auto-starting the workflow. |
| `allowedStateIds` | list of strings | no | none | Under `boards.triage` (`allowedStates`): immutable Linear workflow state IDs eligible for auto-start. |
| `allowedStateTypes` | list of strings | no | non-terminal | Under `boards.triage`: Linear workflow state types eligible for auto-start (for example `triage`, `backlog`, `unstarted`). |
| `workflowSlug` | string | no | `bug-to-pr` | Under `boards.triage`: workflow slug started for matching on-call bugs. |
| `defaultRepo` | string | no | none | Under `boards.triage`: destination repository name when no team mapping matches. |
| `teamRepos` | mapping of string to string | no | none | Under `boards.triage`: map of immutable Linear team ID (or team key) to destination repository name; ambiguous repos escalate to the owner instead of guessing. |
| `boardId` | string | no | none | Under `boards.triage` (`board`): optional destination board ID passed to the workflow payload. |

### `digest`

| Key | Type | Required | Default | Meaning |
|---|---|---|---|---|
| `enabled` | bool | no | `false` | Turns on the digest and the `quiet` list. While it is off, the other keys are checked and do nothing. |
| `timezone` | IANA id | no | the machine's timezone | The timezone of `at` and `quietHours`, such as `America/Los_Angeles`. |
| `at` | `HH:mm` | no | `09:00` | The local time of the digest. A time that a clock change skips is delivered at the first minute after the gap. A time that comes twice is delivered the first time only. |
| `quietHours` | `HH:mm-HH:mm` | no | none | A local span with no digest; it may cross midnight. A digest due inside it is delivered when it ends. It holds back the digest only: failures, approvals and questions show at once. |
| `quiet` | list of `<workflow>/<notify node>` | no | none | The success notes that raise no Needs You row, such as `nightly/all-good`. The note stays on its run. Each entry names one notify node, so another note of the same workflow still shows. |

```yaml
digest:
  enabled: true
  timezone: America/Los_Angeles
  at: "08:30"
  quietHours: "22:00-07:00"
  quiet: [nightly/all-good]
```
