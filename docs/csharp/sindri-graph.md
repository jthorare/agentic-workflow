# Workflow graphs (Sindri, issue 2258 PR 5)

A workflow is a JSON document Sindri stores as revisions. This page covers what PR 5 ships: the spec, the validator,
`{{...}}` interpolation and the revision store. Nothing runs a graph yet (PR 6).

## The spec

```json
{ "version": 1, "name": "Contract drift check", "concurrency": "one-per-workflow",
  "nodes": [ { "id": "daily", "type": "schedule", "config": { "cron": "0 7 * * 1-5", "timezone": "America/Los_Angeles" } },
             { "id": "tell", "type": "notify", "config": { "title": "Drifted" } } ],
  "edges": [ { "from": "daily", "to": "tell" } ] }
```

- `version` is 1. Unknown members are refused (`SND-GRAPH-001`).
- A node may set `effect` beside `type` and `config`: `read`, `keyed`, `checked` or `once` (teams seam 5). A node without it keeps its block's own, and a block that declares none is `once`, so a missing word never means safe to run twice. No run reads it yet, so a block's `once` is not a statement about that block. The `set_effect` op changes a step's word. The op must write `effect`, and `null` takes the field away. A Sindri from before this field refuses a file that holds it.
- A node id is a lowercase letter, then lowercase letters, digits and `_` (at most 64), because references use it.
- An edge leaves by `output` (default `out`; a `condition` has `true` and `false`).
- Config strings take `{{node.field}}`, `{{trigger.*}}`, `{{item}}` and `{{itemIndex}}` (inside a `for_each`; `itemIndex` counts from 1) and `{{workflow.*}}`. A string that is exactly one
  reference keeps the referenced value's type; inside other text, objects and arrays render as compact JSON and null as nothing.

## Validation (`GraphValidator`, `sindri wf validate <file> [--json]`)

| Code | Finding |
|---|---|
| `GRAPH-TRIGGER-001` / `-002` | more than one trigger (names all) / none |
| `GRAPH-CALL-001` / `-002` | a `run_workflow` step comes back to its own workflow, directly or through active revisions (activation, and validation by slug) / a graph file calls its own name (a warning). A target that holds a reference is not checked before the run |
| `GRAPH-WIRING-001` | a node no trigger reaches |
| `GRAPH-CYCLE-001` | a loop, with its path in spec order (`a -> b -> c -> a`) |
| `GRAPH-REF-001` / `-002` / `-003` / `-004` / `-005` | a reference that can be empty at run time: to a node that is not upstream, to a node that can be skipped on a path to the reader (it sits on one branch of a condition that later joins), to a loop-body node from outside its for_each body (read the collect), or `{{item}}` / `{{itemIndex}}` outside a for_each body / to an output name the node does not have, or a `{{workflow.<field>}}` a run does not have (`id`, `name`, `runId`, `revision`) / to no node / a `{{` that is never closed (a `{{` inside a string literal of a condition is text, not a reference) / an output whose type does not fit the field it fills |
| `GRAPH-REF-006` | warning: a reference reads a node with `onFailure: continue`. When that node fails, the reader fails too (`SND-GRAPH-131`), so the run does not go on |
| `GRAPH-BLOCK-001`, `GRAPH-CONFIG-001` | unknown block type, config that fails the block's schema |
| `GRAPH-CRON-001`, `GRAPH-COND-001` | unreadable cron or timezone (a timezone or cron that is not text too), unreadable condition |
| `GRAPH-REPO-001`, `GRAPH-NAME-001` | repo, connection or memory that does not exist (`-002` is the warning when nobody can answer yet) |
| `GRAPH-LOOP-003` | retired (#2470): a `run_agent` node in a `for_each` body runs one agent per item; only a run that started on the old walk still fails it |
| `GRAPH-LOOP-001` / `-002` | a `for_each` that can't run as a loop: no `collect` after it, more than one, a loop inside it, or a node of the loop also fed from outside it / a `collect` no `for_each` reaches |
| `GRAPH-NODE-001` / `-002`, `GRAPH-EDGE-001` / `-002` | repeated node id / a node id that is `trigger`, `item`, `itemIndex` or `workflow` (reserved reference roots), edge to a missing node, edge by an output the block lacks (an edge with no `output` leaves by `out`) |
| `GRAPH-NODE-003` | an `onFailure` value other than `stop`, `continue` or `skip-item`; write `stop` (halt the run when the node fails, the default), `continue` (keep walking) or `skip-item` (on a for_each body node: drop the item and go on with the next) |
| `GRAPH-NODE-004` | `onFailure: continue` on a node with no single `out` output, such as a condition. A failed node takes no named branch, so the nodes after it never run. Put the condition's work in a step with `onFailure: continue`, or remove `onFailure` |
| `GRAPH-NODE-005` | `onFailure: skip-item` on a node that is not in a for_each body: outside every loop, on the `for_each` node, or on the `collect` itself. Only a body node has an item to drop. Put it on the body node that can fail, or write `stop` or `continue` |
| `GRAPH-NODE-006` | an `effect` value other than `read`, `keyed`, `checked` or `once` (teams seam 5); write one of the four or remove `effect` |
| `GRAPH-NODE-007` | an `effect` weaker than the block's own (`read` < `keyed` < `checked` < `once`); `command_gate` is the exception and takes any of the four |
| `GRAPH-RERUN-001` | `rerunFrom` of an `ask_owner` names no step that runs before the question, or the question or that step is in a `for_each`. A wrong `rerunOn`, or only one of the two fields, is `GRAPH-CONFIG-001` |
| `GRAPH-BUDGET-001` | a `budget` whose `tokens` is missing, 0 or less (#3805); write a whole number above 0 or remove `budget` |
| `GRAPH-CONCURRENCY-001` | a `maxRuns` below 1, or set on a workflow whose `concurrency` is not `queue` (#6050) |
| `GRAPH-RESULT-001` | the top-level `result` names no node of the graph; name the node whose output is the run's result, or clear `result` with `set_meta` and `"result": ""` (a `remove_node` of the result node needs that op in the same batch) (#3807) |
| `GRAPH-PROMPT-001` | warning: a `prompt` whose question (`config.prompt`) has no `{{...}}` reference and whose only parents are triggers, so the model answers about no data. Add a step before it and read its output with `{{step.field}}` |
| `GRAPH-NOCHANGE-001` | warning: a step that can end as `noChange` (a `run_skill` of `address-review`) has outgoing edges and none for `noChange`, so a run where it has nothing to change fails |

`GRAPH-TRIGGER-001` / `-002`, `GRAPH-CYCLE-001` and `GRAPH-WIRING-001` are node-level findings: they name nodes and have no field.

The validator checks that a referenced output exists, and that a whole-value reference (`"{{a.n}}"` as the entire string) has a type the field takes (`GRAPH-REF-005`; every `run_skill` input takes text). A reference inside longer text is always text, so it is not type-checked.

A document with a missing or null node, edge, `id`, `type`, `config`, `from` or `to` is refused by `GraphJson.Parse` as `SND-GRAPH-001` naming the JSON path (such as `nodes[2].type`); neither `Parse` nor `wf validate` throws on any text.

`wf validate` reads `config.when` with `ConditionExpression` (references, comparisons, `and`/`or`/`not`, `exists(x)`); a parse error comes back with its column as `GRAPH-COND-001`, and the references it reads are checked for being upstream like any other.

A **draft** save keeps wiring gaps (`GRAPH-TRIGGER-002`, `GRAPH-WIRING-001`); **activation** refuses every error. Warnings never
block. `wf validate` always checks as for activation. The block catalog is empty in this build, so every node type reads as unknown
until the blocks arrive.

## Storage

`workflow` and `workflow_revision` in ledger.db (migration 0008). A save is a new immutable revision with its `spec_hash`;
saving on a revision that is no longer the latest is `SND-GRAPH-007`; `Activate` pins the revision triggers run.

## Error codes

`SND-GRAPH-001..011` (definitions) and `SND-GRAPH-100..111` (runs, below), listed in `docs/sindri/errors.md`.

## The `prompt` block's `output` schema

`prompt` asks the model once and checks the answer against its `output` JSON schema, with a hand-written subset (Core has no JSON-schema library). **It checks exactly this:** the answer is a JSON object (a ``` fence around it is removed); every name in `required` is present (names must be text); and every property that has a `type` has a value of that type, where `type` is `string`, `number`, `integer`, `boolean`, `object` or `array` (`integer` accepts any number, so `1.5` passes), or a list of type names, of which the first one other than `"null"` is used. **It does not check:** `enum`, nested `properties` or `items`, `additionalProperties`, `null`/union members beyond the first type, formats or ranges. An `output: {}` accepts any JSON object. A `type` that is not text or lists only `"null"`, or a non-text `required` entry, is a `GRAPH-CONFIG-001` finding when the workflow is validated and `SND-GRAPH-103` when the node runs (before the model is asked). Only the schema's `properties` become the node's outputs. The model is also asked for two implicit fields, `couldNotAnswer` (boolean) and `couldNotAnswerWhy` (text); when `couldNotAnswer` is `true` the node fails with `SND-GRAPH-133` and `couldNotAnswerWhy` (cut at 200 characters) in the message, before the shape is checked. A missing `couldNotAnswer` counts as false, and neither field is an output, and a field of your own named `why` is not touched. Without `output`, the answer isn't read and the node has no outputs.

## Runs (PR 6)

A run is a row in `workflow_run` (ledger migration `0009_workflow_runs`; the number is renumbered at the final main merge). Its id is `<slug>@<revision>:<occurrence>`, the primary key, so a second insert of the same id is refused with `SND-GRAPH-100`. Statuses: `queued`, `running`, `waiting`, `succeeded`, `failed`, `cancelled`. `workflow_node_run` holds one row per node and item index; a node's input and output are each cut at 64 KB (UTF-8). `truncated` is set only when the output was cut: a cut input is kept for display and never hides a whole output (#3896).

`GraphRunStarter.Start` turns a trigger into a run by the workflow's `concurrency`: `one-per-workflow` (the default) skips and logs a trigger while another run is in flight, `queue` records it as `queued` without starting it, `unlimited` starts every trigger. A failed launch marks the run `failed`.

**Run limit (#6050).** A `queue` workflow may set the top-level `maxRuns`, a whole number above 0: that many runs work at the same time. Without it the number is one. `maxRuns` with another `concurrency`, or below 1, is `GRAPH-CONCURRENCY-001`; a value that is not a whole number is `SND-GRAPH-001`. `set_meta` sets it, and `"maxRuns": 0` clears it there.

1. The limit is read from the active revision inside the admit and promote writes, so a newly activated number also covers runs already queued. A workflow with no active revision uses the run's own revision.
2. A run stopped on a person takes no place. Stopped means that every step it has going has a newest question with no answer. An agent's question counts only while the session that asked it is the step's session. Without `maxRuns` the run keeps its place, as before.
3. An answered run goes on at once, even when its place was taken. More than `maxRuns` runs work until one ends, and no queued run starts in that time.
4. A question starts no queued run by itself. The next trigger, the next run end, or the sweep that runs every minute uses the free place. Each run end and each sweep pass starts at most one queued run.
5. A queued run that is older than a new trigger goes first: the trigger queues when the runs in flight and in the queue fill the places.
6. A build without `maxRuns` can't read a revision that sets it. Set it only after the new build is installed, and don't roll back past that build.

**Walking a run.** A started run is one Temporal workflow, `GraphWorkflow`, with the run id as its workflow id (`TemporalGraphRunLauncher`). It walks the revision's nodes in edge order through activities (`GraphRunActivities`), records every node in `workflow_node_run` and mirrors each transition into the ledger (`workflow.run.started`, `.finished` and `.cancelled` and `workflow.node.started`, `.finished` and `.failed` are public and carry ids only; `workflow.node.taken-over`, `workflow.node.handed-back` and `workflow.notify` stay private; `workflow.notes.cleared` is public and carries the run only). Its end sets the run's status (`succeeded`, `failed` or `cancelled`). The run's own writes (load, begin, the re-run's read of the earlier steps, each node's `running` and final row, the block commit and the finish) are local activities under the patch `graph-local-activities-1`: they run in the worker without a task-queue round trip, with the same timeout and retry as before (#3685); a retry wait over one second is a workflow timer, not a sleep in the worker. Once a patched run exists, an older build can't replay it (it does not know the marker), so don't roll back past this change while such a run is in flight. Block runs stay ordinary activities, and a run that started before the patch replays the old calls.

**The run's result (#3807).** A succeeded run's `outputs` (what `run_workflow` with `wait` and `workflow_result` read) are built by `GraphResultOutputs.Build` in `GraphRunActivities.FinishAsync`: an object keyed by node id holding the node the spec's top-level `result` (`GraphSpec.Result`) names, or, with no `result`, every node no edge leaves, in spec order, that succeeded. A for_each body node (rows at items 1 to N, none at 0) gives an array in item order. A `collect` gives its own row at item 0 only (`items`, `count`, `skipped`), never its item rows (#4093; before, it gave `[own result, item 1, item 2, ...]`). The 64 KB cap (`NodeRunLimits.PayloadBytes`) applies to that result on its own, not to the sum of every node row. A result node whose row is `truncated`, or a result over the cap, is stored as `RunResultMarker` (`{"truncated":true,"bytes":N}`; `RunResultMarker.IsMarker` matches only that shape, `truncated` true with an optional `bytes` and no other key, so a step output such as GitHub's tree body `{"truncated":true,"tree":[...]}` is not one, #4089), and both blocks fail with `SND-GRAPH-108` (`RunResultMarker.Refusal`) instead of handing it on. Before #3807 the outputs held every succeeded node and were `null` past 64 KB together; runs already stored keep that shape. The run read (`GET /sindri/workflow-runs/{run}`) still lists every node row. An edit sets `result` with the `set_meta` op (`{"op":"set_meta","result":"rank"}`; `""` clears it), and `rename` carries it along.

**A run's notes (#5368).** A `notify` row stays on Needs you after its run finishes; a cancelled run's row goes, and an open question goes with any ended run. `sindri wf seen <run>` (`POST /sindri/workflow-runs/{run}/seen`, the owner or a session) clears the run's notes. The app sends it when you open an ended run. The clear is the ledger event `workflow.notes.cleared {run, through, by}`, so `sindri views rebuild` folds it again and the note stays gone. `through` is the newest note's sequence: a note posted after it stays. `sindri wf clear-notes` (`POST /sindri/needs-you/notices/clear`, body `{"notices":[{"id","since"}]}`) clears the listed notes in one request, one event per run. Dismiss sends only the selected note to that endpoint. Each event includes the selected ledger `sequences` so replay leaves older, unselected notes alone. A note that arrived or changed after you read the list stays, and so do questions and failed runs. Home lists notes in their own list under Needs you, with Clear all, and doesn't count them.

**The queue moves on.** When a run ends, and when a launch fails, `IGraphQueueAdvance.StartNextQueued` starts the oldest `queued` run of the workflow, once a place is free (see the run limit above). `IWorkflowRunStore.PromoteOldestQueued` checks and promotes in one transaction, so two runs ending together cannot take one place twice. A queued run whose own launch fails is marked `failed` and the next one gets the turn. Queued runs are not in `view_workflow_runs` until they start.

**By hand.** `sindri wf run <slug> [--revision <n>] [--payload JSON] [--json]` (`POST /sindri/workflows/{slug}/runs`, body `{"payload","revision"}`, MCP `workflow_run`) starts a run of the active revision with trigger `{"kind":"manual",...}`: it answers started, queued or skipped by the concurrency. `revision` (#3691) runs that saved revision once instead, so a revision that is not live can be tried as a real run: the active revision does not change, the workflow must still have one (a paused or never-activated workflow is `SND-GRAPH-105`, as for a plain run), the revision must exist (`SND-GRAPH-008`, 404) and it must pass the activation checks (`SND-GRAPH-002` with the findings, as activate refuses them). The run's id (`<slug>@<revision>:<occurrence>`) and its row carry the revision it ran, and `GET /sindri/workflow-runs/{run}` returns it as `revision`. The engine already reads each run's spec by the row's revision, so nothing changed there. A session may run a revision as it may run the active one. `sindri wf cancel <run> [--json]` (`POST /sindri/workflow-runs/{run}/cancel`) asks a run in flight to stop (Temporal cancel); a queued run is cancelled in place and never starts. `sindri wf takeover <run> <node> [--item <index>] [--json]` (`POST /sindri/workflow-runs/{run}/nodes/{node}/takeover`) takes over the `run_agent` node the run waits on (its timeout pauses, only the human reports it) and `sindri wf handback ...` (`.../handback`) gives it back; both answer `{"run","node","itemIndex","agent"}` with `agent` `taken_over` or `waiting`, and both are open to a human and to an agent session alike. A node the run isn't waiting on is `SND-GRAPH-110`, a handback of a node nobody holds `SND-GRAPH-111`. Each takeover that changed the node and each handback appends a ledger event about the run's item (`workflow.node.taken-over`, `workflow.node.handed-back`: run, node, itemIndex, `by` the caller's actor; not public), which the item's timeline shows; a takeover of a node already held answers the same and appends nothing (#2497). `GET /sindri/workflow-runs/{run}` marks such a node row with `agent`: `waiting`, `taken_over` or null.

**Test run.** `sindri wf test <slug> [--revision <n>] [--payload JSON] [--with-model] [--with-agents] [--json]` (`POST /sindri/workflows/{slug}/test`, body `{"revision","trigger","withModel","withAgents"}`, MCP `workflow_test`) starts a run with `mode` `test` (Workflows page spec §3.2, §5; #3198). The revision is the newest saved one unless `revision` names another, and it must pass the activation checks first (`SND-GRAPH-002`, the findings), but the workflow may be paused or never activated. The trigger is `{"kind":"manual","payload":<trigger>}`. The run number comes from `IWorkflowRunStore.NextTestOccurrence` (1,000,000,000 and up, per workflow revision, test rows only), so a test never takes a live run's number or a one-per-workflow slot, and the run id's occurrence is ten digits wide. The row keeps `{"withModel","withAgents"}` in `test_options`. A session may set `withModel` and `withAgents`. `triggerEvent` and `pins` are not built yet (`SND-GRAPH-119`). The CLI follows the run and exits 0 passed, 3 ran and failed, 2 refused, 1 not running; the tool answers the run and the caller reads it with `workflow_run_get`. `GET /sindri/workflows/{slug}` carries `tested`: `{"run","mode"}` (`fenced`, `model` or `agents`) when the newest ended test of the shown revision passed, else null; a later failed test clears it. A run's detail carries `mode` (`live` or `test`).

**Codes.** `SND-GRAPH-100` the run id is used, `101` no such run, `102` a block could not finish, `103` a prompt answer does not fit its schema, `105` the workflow is not active, `106` a manual payload is not a JSON object, `107` the run already ended, `108` a referenced node output was cut at 64 KB, `109` a run of this workflow can't start the workflow again, `110` the run is not waiting on an agent at that node, `111` that agent node is not taken over, `114` the workflow is active so it can't be deleted, `115` a run of the workflow is still going so it can't be deleted, `135` a `prompt`, `run_agent` or `run_skill` node did not start because the run's token budget was used up.

**Token budget (#3805).** `GraphWorkflow` keeps the run's token total as workflow state built from activity results only: `GraphLoad` returns the spec with the profile's `workflow.budget.tokens` filled in when the spec sets no `budget` (through `IRunBudgetSource`), and each `GraphBlockOutcome.Tokens` adds to the total (a prompt's model calls through `BlockContext.CountTokens`, a `run_agent` or `run_skill` node's measured session). A loop batch gets the budget and the total in `GraphIterationInput` and returns its part in `GraphIterationResult.Tokens`. Before a `prompt`, `run_agent` or `run_skill` node starts, `GraphTokenBudget.Refuse` compares the total with the budget; at or over it the node fails `SND-GRAPH-135` without its block activity. The check adds no command (except for an over-budget `run_skill`, which records `graph-run-skill-budget-1`), so a run with no budget replays the same history and needs no patch. A `run_skill` node over the budget is refused only behind the `graph-run-skill-budget-1` marker (#5029), so a run recorded before that change, whose over-budget `run_skill` session started, replays that start. Each node run keeps its tokens as `usage` (`{"tokens":N}`, `NodeRunUsage`), and the run read sums them. Only `prompt`, `run_agent` and `run_skill` nodes carry tokens (every other block adds 0, and a node with no measured usage counts 0). A re-run's copied rows count: `RestoredAsync` returns their tokens (`GraphRestoredNode.Tokens`, `NodeRunUsage.Total`) and the walk starts its total there, so the walk and the run read sum the same rows. The first `GraphLoad` of a run keeps the budget it resolved in `workflow_run.token_budget` (migration 0025, `IFrozenRunBudgets`), and the run read shows that one; a run from before 0025, or one whose parent load never kept one, shows the budget of the revision it walked and else none (`budget: null`, the app's "548 tokens"), never the profile's current one (#4657). The run read's `tokens` is `{used, budget, overBudget}`: `overBudget` is true when the run ended on its own budget (the first code of its error is `SND-GRAPH-135`), and false for a run whose called run ended on that run's budget (#4657). The app colours the tokens line from that flag and reads no error text. An agent node's token count (`LedgerAgentSessions.Usage`, read at close) is fresh input plus output plus cache reads at 0.10 (`CacheReadWeight`, #5511). The daily `dailyBudget` of a launch target (SND-LAUNCH-010) is priced from the price table and doesn't use this weight.

## Re-run from a step (Workflows page P7, #3204)

A run that ended can start again from one of its steps. The steps before it keep their stored output, so nothing that already ran runs a second time.

- **Route, CLI, tool.** `POST /sindri/workflow-runs/{run}/rerun` with `{"fromNode": "<node id>", "input": {...}}` (`input` is a JSON object, as in the MCP tool; before, the route took it as a string holding JSON, #4205; a value that is not an object is `SND-GRAPH-106`); `sindri wf rerun <run> --from <node> [--input JSON] [--continue] [--json]`; MCP `workflow_rerun` (`run`, `from`, `input`, `continue`). An agent session may run all three. The answer is `started`, `queued` or `skipped` like `wf run`, plus the source run, the steps restored and the steps that run again.
- **Continue.** With `continue`, an `interrupted:`, `lost:` or `idle:` agent step is finished, not started over: the new run's step takes the earlier step's worktree (uncommitted files included) or, when that folder is gone, a new one on the saved branch, and the agent is told what is done, to reuse an existing pull request and to carry on from the saved question. Refused (`SND-GRAPH-136`) when the step ended another way, its launch has no recorded end, the session host says it exists or can't say, a process works in the worktree, the folder of an agent process can't be read, or a run already continues it. The check covers every session the step had and is made again right before the new agent starts; there a refusal fails the step and starts nothing. A step that ended `waiting:` is continued only with the owner's answer in `--input '{"answer":"..."}'`, which the new agent is told. The question and the answer each sit in their own untrusted fence, as data and never as instructions. Without one, and from a session or the home Mate, it is refused: a question may ask for a person's yes. A session may continue a pushing skill step.
- **What happens.** `RerunWorkflowRunService` splits the graph with `RerunPlan.Restored`: the chosen step and every step reachable from it run again. Every other step is restored when the steps it reads from are restored and its rows say it is done: it succeeded, or it was skipped on a branch the restored steps did not take. The walk also writes `skipped` for every step still pending when a failure or a cancel ends the run; such a step runs again. A restored step's branch comes from its own stored row (`RerunPlan.Branches`): a condition's `result`, an ask_owner's `answeredBy` (`timeout` or answered), `out` for every other step. A branching step whose whole row does not say runs again. A restored branching step whose row was cut at 64 KB can't say its branch either, and running it again would ask an ask_owner's question a second time, so the re-run is refused with SND-GRAPH-108; re-run from that step instead. The walk's `GraphRestored` reads the branch the same way from the copied rows, so it never counts a branch as taken because the step after it has no row. A `for_each` is restored only with every body and collect row succeeded or skipped, and the walk then decides its body and collect with it; otherwise the whole loop runs again. A step after a step that runs again runs again too. The restored node runs (every item row of a repeated step) are copied to the new run, and `GraphRunStarter` stores them right after it admits the run, before the walk starts or the run leaves the queue. The walk's patched `GraphRestored` activity marks those steps decided and gives each the branches it took, so the steps that run again read their output as before.
- **The new run.** It walks the source run's revision, not the active one. It keeps the source run's mode: a re-run of a test run is a test run with the same test options, numbered in the test band (`NextTestOccurrence`), so it makes no real writes and takes no live run's number. Its trigger has kind `rerun`, `of` (the source run id), `fromNode`, `by`, `input` (what the caller sent, up to 16,000 characters), the source trigger's fields at the top level (so `{{trigger.payload.repo}}` still resolves) and the first run's trigger as `original`: for a re-run of a re-run it is the source's own `original`, so it stays one level deep (`RerunWorkflowRunService.First`). Live manual runs and re-runs share one run number count (`WorkflowRunNumbers.Next`: one more than the highest live manual run or re-run of the workflow), so neither starts inside the other's numbers. Hashed connection and call runs start at 100,000,000, so they never hold a counted number. Only two starts at once can read the same number: on a used number the re-run tries the next, up to 50 times, and a manual run tries once more.
- **Refusals.** `SND-GRAPH-101` no such run; `008` the workflow was deleted; `001` the revision has no such step, or the step sits inside a `for_each` body; `125` the run has not ended; `126` a step before the chosen one did not succeed (re-run from that step instead); `127` every step the chosen one reads from was skipped on a branch nobody took (see below); `108` a step to restore had its output cut at 64 KB (a cut step before the chosen one says to re-run from it; a cut step that is not before the chosen one says so, because re-running from it would not run the chosen step); `106` the input is not a JSON object.
- **The input.** A step reads it as `{{trigger.input}}`. A run without one reads it as empty, so one template serves the first run and a re-run. A prompt gets it fenced as data.
- **Re-running a skipped step.** Re-running from a step the source run skipped, on a branch it did not take, runs that step on purpose: the restored steps before it count as having taken their edges into it (`RerunPlan.WithChosen`, from the trigger's `fromNode`), because the owner asked for the step. That holds only while one parent of the chosen step ran. When every parent was skipped (graph: `c` says true to `a` and false to `p`, `p` -> `x`; `c` said true; re-run from `x`), `p` has no output and `{{p.*}}` would resolve empty, so the re-run is refused with `SND-GRAPH-127` (`RerunWorkflowRunService.BranchRefusal`). The refusal names the skipped parent to re-run from instead (`p`: it was skipped because the branch to it was not taken, and re-running from it runs that branch on purpose, since its own parent `c` ran). When the dead branch is nested (`p1` -> `p2` -> `x`, every one skipped), it names the first skipped ancestor whose parent ran (`p1`); when no single ancestor qualifies, the line stays generic: re-run from a step on the branch that ran.
- **Restored rows in the run read (#4785).** `GET /sindri/workflow-runs/{run}` gives each node row `restored: true` when the run is a re-run and the step was copied, not run again (the field is left out when false). Nothing new is stored: the read takes the trigger's `of` and `fromNode`, reads the source run's rows and asks `RerunPlan.Restored` again (`RestoredSteps`). The run page shows "Reused from run #N" on those rows' chips, and the chip opens the source run.
- **On an answer (#6370).** An `ask_owner` with `rerunOn` and `rerunFrom` starts this re-run itself ([page](../workflows/blocks/ask_owner.md)). The finish step asks `IAnswerReruns`, and `AnswerRerunHost` asks again for every run that succeeded in the last seven days. The start holds the command gate, as a hand re-run does, and calls the same service as the person who answered. Only the owner's or a paired phone's answer starts it; any other leaves the note. It writes no command audit row. A refused start writes `workflow.notify` for the run and the question node, and that ledger key stops a second try.
- **Known limits.** A step inside a `for_each` body can't be the start: re-run from the `for_each` step. Restored steps write no `workflow.node.finished` events, so the Runs view's last-step field does not move for them.

## An agent step's last message (#6762)

`GET /sindri/workflow-runs/{run}/last-message` answers what an agent step (`run_agent` or `run_skill`) said last. With `node` (and `item` in a `for_each`) it answers that step. Without them it answers the agent step that ended last, also while a later step runs. The answer holds `state`, `node`, `item`, `title`, `text` and `cut`.

| `state` | Meaning |
|---|---|
| `said` | `text` is the message, with secrets removed. `cut` is true when it was longer than 20,000 characters: only its end is there. |
| `missing` | Sindri knows the conversation and found no message. The agent wrote none, or its file is no longer on this computer. |
| `unrecorded` | Sindri has no session id for the step's launch, or the conversation is not known to be the step's own (see below). |
| `running` | The agent step that was asked for still runs or waits, or one does and none has ended. Nothing is read. |
| `none` | No such agent step has ended. |

- **Which conversation.** The session id comes from the step's newest launch in the `launches` view, as Sindri chose it or the session host reported it. A `sessionId` in the step's output is never read. A step that a re-run copied answers from the run it ran in.
- **Whose conversation.** It counts as the step's own only when it began in the folder Sindri started the agent in, at or after the step's start. Links in both paths are resolved first. What a transcript does not say counts as no, so the answer is `unrecorded`. Cursor's transcripts name no folder, so a Cursor step always answers `unrecorded`. Antigravity names the folder in its summary database and gives times in whole seconds.
- **Which text.** The text after the agent's last tool use. When it wrote nothing after it, the text before it. The question on a card's reply uses the same reader.
- **Who reads it.** A person and the Mate read every step. An agent session reads only a step whose agent started in the session's repo; any other step is `SND-AUTH-002`. An agent gets `title` and `text` fenced as untrusted. The route is closed to a paired device.
- **In the app.** The run page shows "Its last message" on each ended agent step: the last one is read at once, the others at a press. The open card shows a "Last message" button beside its run, which opens the text over the panel. Both draw plain text, without Markdown or links.

## The `run_agent` block (PR 7)

One node run is one agent session on the existing launcher and agent runtime. Config: `repo` and `prompt` (required); `readOnlyRepos`, `agent` (`claude-code`, `codex` or `cursor`; the profile's `workflow.agent.target` when left out), `outputs` (declared fields: `{"drifted":"boolean","summary":"string?"}`; a name is a lowercase letter then letters and digits, a type is `string`, `number`, `boolean`, `object` or `array`, and a trailing `?` makes it optional), `timeout` (`45m`; default `2h`), `connections` and `resources` (`wall`). The node's outputs are the declared fields plus `status`, `branch`, `commit`, `sessionId` and `usage` (`{tokens, emptyDiff}`).

**Launch.** `NodeRunAddress` (workflow, run, node, item index) replaces the Step's instance and run token in `LaunchRequest` (`Node`, `Task`; an attended open keeps both null). The launch id is `LCH-` and 32 hex digits of SHA-256 of `agent-launch:<run>:<node>:<index>`, so a replay reuses the session. A run id holds `:` and `@`, so the session name stays `snd-<launch id>` and the branch is `wf/<slug>/<revision>-<occurrence>-<node>` (`-<index>` after it for an item of a `for_each`): the node is in it because two agent nodes of one run need two branches. The worktree is `<repo>/.claude/worktrees/wf-<slug>-<short run>`, started from the repo's default branch; the checked-out branch is `wf/<slug>/<short run>/work` and the session may write refs under `wf/<slug>/<short run>/` only (its own node run; the sandbox makes that path a ref directory, so the branch sits one level inside it). The sandbox adds the host group `github` for a node that names a repo, plus each named connection's group once PR 10 supplies them (`GroupsInput.AddGroups`). A run no item started gets an item id made from its run id.

**Wait.** `GraphWorkflow` runs the node itself (`GraphWorkflow.Agent.cs`): `LaunchAgentNode`, then `WatchAgentNode` (a heartbeating activity) raced against the node's timeout, then `CloseAgentNode` (usage, diff signal, HEAD, stop). A takeover (`agent-takeover` update) stops the timeout clock, a handback (`agent-handback`) starts it again with what was left, and the idle sweep leaves a held session alone (`ILaunchFiles.MarkTakenOver`). The sandbox wall stops too: the session's watchdog counts only unsuspended time, and `LedgerRunSuspensions` reads the node's `workflow.node.taken-over` and `workflow.node.handed-back` rows (about the run's item) as a suspension, so a takeover longer than the wall is not killed as `limit`. A session that ends without a report fails the node with `exit`, `lost`, `idle` or `limit` (a limit, or a report the engine refused it for, never recovers); the timeout fails it with `timeout`. A cancel stops the session. The time Sindri was stopped does not count against the timeout: the agent's session goes on then (issue 6025). At the limit, the node reads the ledger's `process.stopped` and `process.started` events and gets the time between each stop and the next start back. A crash records no stop, so it gives nothing back.

**Background work (issue 6198).** A turn that ends while the agent's own background command or subagent still runs is not idle. Claude Code names that work in `background_tasks` on the Stop hook's stdin, and the hook keeps `launches/<launch>.background-work` while the list has an entry. Health and Needs you leave such a session alone. The idle sweep never ends it, and after 10 minutes it types one reminder to report if the work is done. A skill block with no result yet is not a wait on you. The work's end wakes the agent, and its next turn end is read as usual. The node's timeout still ends a session whose work never finishes. Codex and Antigravity get no mark from this.

**A long wait (issue 6245).** A background command that never ends used to leave the step waiting with nobody told. The Stop hook now writes `launches/<launch>.background-since` at the first turn end that leaves background work. A tool call, a turn end with nothing running and an API error delete it. A prompt does not, so the 10 minute reminder does not restart the wait. After `workflow.waitingNoticeMinutes` (default 60, 0 is off) Needs you gets one line, `Step <node> of <workflow> has waited since <HH:MM> for its own background command`, which opens the run. A command that hangs in the foreground never ends the turn, so the Stop hook writes nothing. For it the start is the time of `launches/<launch>.tool-running`, the file of the tool call in flight: after the same limit the line reads `... has waited since <HH:MM> for one command or tool call to return`, and it goes when the call returns. A later tool call of the session starts that time again. Inside a `for_each` each item has its own line, `Step <node> (item <n>) of ...`, and the event carries `item`. The launch records the item (`loopItem`), so a session a timer resumed keeps its item's line. Sindri ends, stops and answers nothing. The line is a `workflow.notify` event with `waiting: true`, one per wait, so a restart does not write it twice. It leaves when the agent uses a tool or ends a turn with nothing running (`workflow.notes.cleared`), when the step or the run ends, and when you dismiss it (`sindri wf seen <run>`).

It does not notice these:
- Codex and Antigravity sessions, which report no background work. Their hung foreground command gets the line.
- A hung foreground command of a session that starts another tool call beside it: the later call starts the time again.
- Two items of a `for_each` that wait at once share one row. The end of any item also removes it.
- Sindri stops between writing the line and noting it, and the agent goes on before Sindri is back. That line stays until the step ends or you dismiss it.
- A command that waits for a `heavy` slot looks the same as any other wait.
- A session that keeps using tools while it waits, or a background subagent that does, restarts the clock each time.
- A step that waits on a timer of its own, one that asked you a question and one you took over get no line.

**Report.** The agent reports with `sindri workflow complete <run id> --run <token> --outcome done --output fact:<field>=<file>...` (the exact line is in its brief); the token is `<node position>.<item index + 1>` (`RunAgentWire`). `CompleteStepService` finds the node, decides who may report it (`AgentReportAuthority.DecideNode`: the launched session with its launch secret, or the human of a taken-over node; a wrong secret is `SND-AUTH-003`), checks the report against the declared outputs (`RunAgentReport`: a missing, undeclared or mistyped field is refused and named, and the agent may report again; a string output is the file's text, any other type is JSON) and sends the values to the run's workflow (`agent-report` update). A session that ended unreported completes the node from `.sindri-out` only when every declared output (except optional ones) is there (`AgentRecovery.DecideNode`).

**No question at the terminal (issue 6647).** Nobody sits at the terminal of a `run_agent` step. Its brief tells the agent to write a question into an output of its report and to run the report command. A node that declares a boolean output `blocked` is told to report it as true. For Claude Code, the step's settings file also denies the tool `AskUserQuestion` (`StepPolicy.DeniedTools`, set by `RunAgentLaunches.RequestFor`). A `run_skill` session keeps the tool, because its owner answers it.

**Switching agents (#5696).** A `run_agent` or `run_skill` node can continue once on another agent: `codex` after `claude-code`, else `claude-code`. The node closes the first session, confirms with the launcher that it is stopped, and starts the continuation in the same worktree and branch, with its own launch id, its own model pick, a five-line handoff and what is left of the node's timeout. If the first session left every declared output (or a finished skill result), the node completes from it instead. A node a person holds is left alone.

It starts in two ways:

- **Usage limit.** Claude Code's `StopFailure` hook writes `limit` into the launch's `.turn-failed` file when the error type is `rate_limit` or `billing_error`, or when a local proxy returns HTTP 400 `unknown provider for model <model>`. Codex has no such hook: the watch reads the session's rollout for a `task_complete` whose `codex_error_info` is `usage_limit_exceeded`. Cursor and Antigravity report an error with no type that names a usage limit, so their limits are not detected. `workflow.agent.switchOnLimit: off` in the profile turns this off; the session then ends as before.
- **By hand.** `sindri wf switch <run> <node> [--item <index>]` writes a marker the node's watch reads. The profile setting doesn't block it.

Not built: quota metering and budgets in the choice, more than one switch, a switch on a stall, and a choice of the target agent.

**Agent state events (#3151).** Each `run_agent` node run writes a `workflow.node.agent.changed` ledger event about the run's item every time its session changes state, waiting-on text or last tool (`NodeAgentRecorder`). The Agents page reads these to show a workflow session as a row. The public shape carries only `runId`, `nodeId` and `itemIndex`; the full payload (`WorkflowNodeAgentChangedPayload`) is private. The private payload has these fields: `runId`, `nodeId`, `itemIndex` (0 outside a loop), `state` (below), `waitingOn` (text or null), `lastTool` and `lastToolAt` (or null), `launchId` (null before launch), `branch`, `deadline` (null before launch) and `by` (who recorded it). The idempotency key is `workflow.node.agent.changed:<run>:<node>:<item index>:<sequence>`. The sequence is counted in the workflow, so a replay writes the same keys and the ledger keeps each event once. A history recorded before the events (patch `node-agent-events-1`) writes none.

| `state` | When | `waitingOn` |
|---|---|---|
| `waiting-for-slot` | the launch cap is full; the node's timeout has not started | `launch slot (waiting)` (no queue position yet) |
| `launching` | the launch is under way | null |
| `working` | the session runs | null |
| `waiting-on-you` | the session's aw:fleet state file says it asks for an approval | `permission prompt` |
| `ended-succeeded`, `ended-failed`, `ended-timed-out` | the node finished; the failure text picks one (`timeout:` gives timed out) | null |
| `limited` | defined, not recorded yet | |

The workflow watches the permission prompt with one long call at a time (activity `AskingAgentNode`, patch `node-agent-ask-1`), beside the wait on the session. The activity finds the session through the launch's row and reads that session's aw:fleet state file every 2 s, heartbeating on each read. It takes the ask the workflow last saw (tool and time, or none) and returns as soon as the file says something different, or after a 10 minute cap with nothing new. The workflow records the change and starts the next call. It stops the call when the wait ends (report, session end, timeout) and while a person holds the node. One call per cap, not one per few seconds, keeps a 2 h node to about a dozen history events for the ask, far from Temporal's 51,200 limit. A read that fails counts as no ask. A call that fails ends the watching and the node goes on as working. The node's timeout is exact: it is not cut into slices. `lastTool` and `lastToolAt` are the tool that approval asks for and when the hook saw it. They stay on the events after the person answers the prompt. The tool name is dropped from the event when it does not match the hook's own pattern (letters, digits, `_ . : -`, at most 64 characters), and the event writer scrubs it like `waitingOn`. They are null until the first approval, because the hook records no tool for a working session: PostToolUse writes nothing unless the file says asking (`config/hooks/fleet-state.sh`). A lane row has the same rule, so a lane row and a workflow row never disagree (Agents page spec §3.1 note, open question 3). Each event links the session: `launchId` (from launch on), `branch` (the branch the session may push) and `deadline`. The deadline is launch time plus the node's timeout. The clock stops while a person holds the node, so a handback moves the deadline to now plus the time left and writes a new `working` event that carries it.

A cancelled run writes `ended-failed` as its last event for the node (written detached, so the cancel does not cancel it).

## The `run_skill` block (#4915)

One node run is one skill block's session (`skills/<name>/block.yaml`), launched as a `run_agent` session is, with the skill's invocation alone as its seed; the page is [`run_skill`](../workflows/blocks/run_skill.md). `RunSkillBlock` (Core) checks the config against `ISkillBlocks`: a literal kebab-case block id (a camelCase or folder name gets the kebab hint), the required inputs and fixed values, a literal `timeout` of at most 48 h, `agent` `claude-code` or `codex`. Its branches are `out` and each outcome the block maps, so `GRAPH-EDGE-002` catches an edge on an unmapped name. `sindri wf validate --skills <dir>` reads another skills folder.

**Ending without a pull request.** A node with `reportVersion: 1` also reads the result's `report` object (`skills/_shared/output-contract.md`, "`report`"). Without it the result is read as before, so a graph saved earlier behaves as it did.

- `done` finishes the step with outcome `no_code`. The node takes no handle, so nothing after it runs. The run succeeds, and a board binding records `done-without-code` instead of moving the card.
- A `done` over uncommitted or unpushed changes does not finish the step. The step fails with `waiting: ready to publish, not finished` and names the branch.
- A `done` inside a called workflow holds the caller's card too.
- `waiting`, `blocked` and `ready_local` are owner questions that carry the reason, shown on the card while the session lives. The node's timeout still runs.
- A report that names a pull request, a `done` that names a branch or commit, or a missing required field completes nothing.
- With or without `reportVersion`, a session that ends after asking a question fails `waiting: <question>`, not `idle:`.

The branch and commit of `ready_local` are the agent's claim; the host does not check them against the checkout yet. To upgrade a saved workflow, add `reportVersion: 1` to its `run_skill` nodes that have no independent work after them, as `templates/workflows/boards/bug-to-pr.yaml` and `idea-to-pr.yaml` do. A node inside a `for_each` body should not opt in.

**Run.** `GraphWorkflow` and `GraphIterationWorkflow` hand a `run_skill` node to `GraphAgentLoop.RunSkill` behind `Workflow.Patched("graph-run-skill-1")`; the marker is asked only when such a node is about to run, so a history from before it replays its old path. The `LaunchSkillNode` activity (`SkillNodeLaunching`) reads the node, fences each text input that read a reference (`FencedPrompt.Render` with the model port's fence) and marks it file-only (`SkillLaunch.FileOnly`, so `SkillSeed` names `$AW_SINDRI_RUN_DIR/<key>.json` and never the text), places the session as `run_agent` does and builds the request with `RunSkillLaunches.RequestFor`: turn markers on, every input a `<key>.json` fact, and the `github` host group and the push credential only when the block pushes and its push is approved (not built yet, so never today). The `WatchSkillNode` activity (`SkillNodeWatching`) reads the result file at each settled turn end through `SkillResultReader`, records `launch.owner-waiting` with the question redacted, and marks the launch `<id>.owner-waiting` so `IdleSessions` leaves a waiting session alone; the node's timeout still runs. A prompt later than that record ends the wait on the card and on Home, so an answered question is not shown again; a prompted turn that ends without rewriting the result records a new `noResult` wait with no question. A finished result closes the run and leaves by `out` and the outcome; a block-author bug or an end with no result fails the node. A test run without `--with-agents` gets a stand-in (`would have: run skill ...`) and starts nothing. A `run_skill` node's tokens count toward the run's budget (#5029). Over budget, the node fails `SND-GRAPH-135` and starts no session, behind `Workflow.Patched("graph-run-skill-budget-1")`.

## The `proof_evaluate` and `board_card_merge` blocks

`ProofEvaluateBlock` and `BoardCardMergeBlock` (Core) call `IProofGatePort` and `IBoardMergePort`. The live ports are `CardProofGate` and `WorkflowBoardCardMerger` (`Features/Boards`), each in a scope of its own. Both ports are in `GraphTestBindings.Bound`. The pages are [`proof_evaluate`](../workflows/blocks/proof_evaluate.md) and [`board_card_merge`](../workflows/blocks/board_card_merge.md).

**Trust.** `WorkflowBoardCardMerger` trusts neither the node's config nor another node's output. `OwnerWorkflowAuthority` reads the run, the workflow and the newest `workflow.activated` event, and only a `human:` actor that isn't the Mate passes. `WorkflowMergeApproval` reads the answer from the `workflow.answered` event. The workflow takes an answer just before the ledger records it, so it waits up to 10 seconds for the event. The proof is checked on the card's row under the card's lock.

**Merge.** `MergeCardService.ForWorkflow` runs the same checks as the Merge button, but never merges past a missing review. The `board.card.merged` event says `workflowProven` or `workflowApproved`.

## The `board_settle` block (boards REQ-9, REQ-10)

One node run settles one card whose pull request merged; the page is [`board_settle`](../workflows/blocks/board_settle.md). `BoardSettleBlock` (Core) reads `cardId` and calls `IBoardSettlePort`. The live port is `BoardSettler` (`Features/Boards`), behind `ScopedBoardSettlePort`, which opens a scope per call.

**Order.** `BoardSettler` runs inside `ICardAutomationGate.Automated`, so the card's lock is held from the first check to the last write. `IBoardCards.Move` takes no card lock, so the call can't deadlock.

1. `BoardSettleAuthority` decides whether the run may settle this card (below).
2. Something must say the card's `primaryPr` merged: the stored record in `IOpenPrIndex`, or the `github.pr.merged` event that started the run (the record learns of a merge at the next sync, issue 5849). A record that says closed without a merge is a refusal, and so is a start by hand with no merged record.
3. `BoardSettleWorktrees` removes the trees whose tracked row names the card, or names its PR and no other card. It also removes the trees the card's workflow runs made (issue 5849). No registry holds those, so `CardRunWorktrees` finds them by the run id in the folder name and the branch. Both go through `TrackedWorktreeRemoval`, the one sequence `sindri worktree remove` uses too, and never by force. A tree with changes, unpushed commits, an agent in it, a lock or ignored files outside build folders (`IgnoredFiles`) stays. It also stays when the last look at the agents could not read a source that may hide one, such as tmux or Claude's session records. A listed agent whose folder could not be read keeps every tree, and the reason names the agent. With the session collector turned off, that is every tree. The ignored-file check is this block's own: `sindri worktree remove` and `sweep` are asked for by a caller and remove ignored files with a clean tree. `keptWorktrees` names it with the reason, the card gets an evidence link to it, and the card still moves. An error after the removal carries the removed names, so a second try of the step (`BlockContext.FailureOutput`) still reports them.
4. `IBoardCards.Move` puts the card in the board's last column, the column `BoardCardRules.ReopenColumn` reads as finished work.

**Trust.** `BoardSettleAuthority` reads the run row, the workflow row and the ledger, never the node's config. The run must be live, its revision the active one, and the workflow's newest `workflow.activated` event must name that revision with a `human:` actor. Sindri records no binding between a workflow and a board yet (issue 5248). Until it does, `BoardSettleTrigger` ties the run to the card by its stored trigger: the `github.pr.merged` event of the card's own PR, or a manual start by the owner that names the card. Every other run is `SND-AUTH-002`.

**Test runs.** `IBoardSettlePort` is in `GraphTestBindings.Bound`: `GraphFence.BoardSettle` records `would have: settle card '<id>'` and calls nothing.

## The `open_draft_pr` block (issue 6266)

One node run pushes an agent step's branch and opens the card's draft pull request; the page is [`open_draft_pr`](../workflows/blocks/open_draft_pr.md). `OpenDraftPrBlock` (Core) reads `from` from the config as written, passes the item of a `for_each` and calls `IDraftPullPort`. `DraftPullPublisher` (Features) is the port:

1. `StepBranches` names the step's branch (`NodeRunAddress.WorkBranch`): this run's first, then the runs that the trigger names (`of`, and `continue.origin` for a continued step). `IBranchTips` reads the commit in each checkout of the profile. Exactly one checkout must hold the first branch that exists.
2. It refuses when `sandbox.repos.<repo>.allowPush` is not `true`.
3. It looks for the card's pull request with `IPullRequests.Find`, by the head `sindri/<card id>` and the marker `sindri-card:<card id>`.
4. Without a pull request it refuses a step that made no commit: `IBranchTips.OnRemoteBranch` says that origin's default branch already holds the commit.
5. Before a push it runs `IPushScan` (Core; `PushedScan` in Features, the scan of `sindri scrub --pushed`). `GitPusher` runs no git hook, so the scan runs in process. It counts a commit as sent only when a branch of `origin` holds it, and it reads each commit's message (`IOutgoingCommits.Message`) besides the added lines.
6. It pushes with `IPullRequests.PushBranch` and a lease, then opens the draft with `IPullRequests.Open`. The title and the body pass `ITextScrubber` first; the title becomes one line and is cut after that.

`GraphValidator.StepRead` checks `from` like a reference: the step exists, is upstream on every path, is an agent step, and is not in a `for_each` that this node is outside of.

A test run goes through `GraphFence.DraftPull` and publishes nothing. `RunSkillStartGuard` lets only a person or an agent session start a workflow with this block. The block's effect is `checked` ([seam 5](../teams/linux/seams.md)): nothing acts on the word until the engine part of that seam is on main.

## The `board_card_wake` block (issue 5979)

One node run decides who works on one pull request that is red or conflicts with its base; the page is [`board_card_wake`](../workflows/blocks/board_card_wake.md). `BoardCardWakeBlock` (Core) reads `pr`, `headSha` and `event` (`checks`, the default, or `conflict`) and calls `IBoardWakePort`. The live port is `BoardCardWaker` (`Features/Boards`), behind `ScopedBoardWakePort`, which opens a scope per call.

**Order.** `BoardSettleLookup.FindByPr` finds the card. `IPullRequests.Get` then says whether the commit is still the head of an open pull request that is red, or for a conflict does not merge. A head whose checks were only cancelled is not red. A pull request it can't read counts as red; for a conflict the step asks again, because only the forge says the base. The rest runs inside `ICardAutomationGate.Automated`, so a hands-off card is refused before any read and a hands-off write waits. A card in its board's last column ends in `skip`.

1. `BoardWakeRuns` reads the run rows. An earlier run of the workflow that acted on the same commit, or a run of the card at a `pr-champion` node, ends in `skip`. A `pr_wait` node skips a red commit, and a conflict asks again. So does an open run of this workflow that woke an agent for the pull request. Of two runs of one workflow that both ask, the older one gives way. Of two workflows that use the block (red checks and a conflict), the older run goes first and the newer one asks again.
2. `BoardWakeMessenger` gives one line to `ICardLiveAgent.Tell`, the same path as a wake of the card. It does not call `WakeCardAgentService`, which takes the card's lock a second time. The message has source `pr-event`, the event key `checks:<head sha>` or `conflict:<head sha>:<base sha>` and a request id from the card and the key, so it is kept once. `service:workflow` may resume an ended agent and never starts a card's first one.
3. With no agent to go on and no open run of the card, the node leaves by `start`. An agent that is not proven gone ends in `skip` and the run asks again.

**A red base branch.** A red check wakes nobody while the base branch fails every failed check of the head, by each check's newest finished run there. Only the names are compared, so a failure of the head's own is held too while main fails the same check; the agent hears it when main is green again. The card says so in one line. The line goes when the checks of the pull request turn green (a `github.pr.checks` poll), and when a newer red commit does not wait.

**Asking again.** A commit fires one event, so `BoardWoken.AskAgain` marks a skip that is only for now: the card's run is at a `review` or `root-cause` node, is between two agents, its agent can't take the line yet, or another event run is open. `GraphWorkflow.CardWake` then parks the node on a Temporal timer, as for `pr_wait`, and runs the block again every 5 minutes for 12 hours. Nothing counts as told until an agent was told or started.

**Limit.** The lock ends with the node. The agent a `start` branch launches is a run of the event workflow, so a stage run that starts later does not see it. `event-pr-review-comment` does not use the block, so it can start an agent beside this one.

**Test runs.** `IBoardWakePort` is in `GraphTestBindings.Bound`: `GraphFence.BoardWake` records `would have: wake the agent` and calls nothing.

## The `linear_move_state` block (#4917)

The page is [`linear_move_state`](../workflows/blocks/linear_move_state.md). `LinearMoveStateBlock` (Core) asks `ILinearStatePort`. `ScopedLinearStatePort` opens a scope per move, and `LinearStateMover` (Features) makes it.

1. It reads the run and its card (`CardBoundRun.CardOf`). A run bound to no card is refused: with no card there is no hands-off flag to check.
2. It runs the rest inside `ICardAutomationGate.Automated`, so the [hands-off](sindri.md#hands-off) check and the write are one step under the card's lock. Hands-off waits for a move in flight. No step under the lock takes it again, and hands-off only requests a run's cancel, so the two can't wait on each other.
3. It reads Sindri's stored issue and the team's stored states. A Linear card's uuid must be the stored issue's.
4. It calls `ChangeLinearIssueService`, the handler of `POST /sindri/linear/issues/{key}/change`, as `service:workflow`. That handler checks the write grant, reads Linear live, refuses a changed `opened` value and records `linear.issue.changed`.

**Opened value.** A first attempt sends the state in Sindri's stored issue. A re-run sends the `seenStateId` that the newest earlier attempt stored (`LinearSeenStates` follows the trigger's `of`, at most 50 runs back). A failed step leaves the field through `BlockContext.LeaveFailureOutput`. An attempt that the process lost before it stored its row left nothing, so its re-run uses the stored issue again.

**No client id.** A `LinearClientId` makes a create or a comment safe to send twice. A state change takes none: the handler compares values, and an issue already in the state gets no write.

**Permissions.** The step writes as the workflow, so `RunSkillStartGuard` refuses a service that starts a revision that isn't active. `GraphFence.LinearState` is the test version.

## The `meta_gate_run` block (D12, Boards M3)

One node run hands a pull request's local gate to the aw-meta team that gates the repo; the page is [`meta_gate_run`](../workflows/blocks/meta_gate_run.md). `MetaGateRunBlock` (Core) reads `repo` (a profile repo's name), `pr`, `action` (`check`, `gate` or `merge`, literal only: `CheckConfig` refuses a reference, so a start sees a merge before it runs) and an optional `team`, then calls `IMetaGatePort`. It leaves by `passed`, `failed` or `no_team`; a red gate is a branch, not a failed node.

**Port.** `AwMetaGateRunner` (Infrastructure/Meta, registered with the meta.db reader in `AddHomeReaders`) reads the repo's folder from the live profile and runs `aw-meta team-list --json` to find the team whose config names that folder. No team, or no aw-meta on the PATH, is `no_team`. Several teams need the node's `team`. It then runs `merge-check`, `gate-run` or `merge-run` `<pr> --json --team <team>` (no `--team` for the legacy flat layout) through `IToolRunner`: an argument list, no shell, the repo's folder as working directory, `AW_META_TEAM` and `AW_META_LANE` removed. The program is `AW_SINDRI_AW_META` only when it is an absolute path, else `aw-meta` on the PATH. Exit 0 and 1 both parse the JSON; exit 2 names only the `AW-META-` code from stderr. Time limits: check 2 min, gate 55 min (under the block activity's hour, `GraphActivityOptions.Block`), merge 10 min.

**Trust.** `merge-run` merges, so `RunSkillStartGuard` refuses a service starting a revision that is not active when it holds a `meta_gate_run` node that may merge (`MetaGateRunBlock.MayMerge`: `merge`, or anything but a literal `check` or `gate`). The human may start any revision. An active revision was activated by a person or an agent session, so its triggers and sessions may run it. aw-meta's own merge checks still decide whether the merge happens.

**Test runs.** `IMetaGatePort` is in `GraphTestBindings.Bound`: `GraphFence.MetaGate` runs a `check` for real (it only reads) and records `gate` and `merge` as `would have: aw-meta gate-run <pr> for '<repo>'`, answering `passed`.

## Gate and timer blocks (issue 5514)

Three blocks with no model in them, registered by `GraphBlockRegistry.GateBlocks`; each has a page under `docs/workflows/blocks/`: [`invariant_gate`](../workflows/blocks/invariant_gate.md), [`command_gate`](../workflows/blocks/command_gate.md) and [`schedule_once`](../workflows/blocks/schedule_once.md).

**`invariant_gate`.** `InvariantGateBlock` reads `format` (`json` or `regex`), `input`, `assertions` (`<path> <op> <value>`, parsed by `InvariantAssertion`) and, for `regex`, a `pattern` with named groups. It leaves by `pass` or `fail` and fails closed: bad JSON, a missing path, no match, a match over 1000 ms, input over 1,000,000 characters or a non-number under an ordering operator are all `fail` with a reason. A malformed assertion fails the node. `CheckConfig` also checks that each assertion names a group the literal pattern has.

**`command_gate`.** `CommandGateBlock` runs one command through `ICommandGatePort` (live: `ProcessCommandGateRunner` over `IToolRunner`, an argument list and no shell). It runs in the block activity, which has one attempt (`GraphActivityOptions.Block`, `MaximumAttempts = 1`), so a worker crash never repeats it. `risk` is a literal word: `low` runs, anything else is high and needs `approvalNode`, an upstream `ask_owner` node whose `answeredBy` is a person (`human:…` at the keyboard, or `remote:dev_…` on a paired device) or an agent session (`session:…`) and whose `answer` is `approveChoice` (default `approve`); otherwise the node leaves by `refused` and nothing runs. A yes from a paired device is checked again right before the command: a device revoked since then is refused, and a device still paired is named in `reason` (`approved from <device name>`). `OwnerApproval` holds both rules. Output is cut to the last 40,000 characters of standard output (kept that way while it is read, so a command that never stops printing can't grow the host) and 8,000 of standard error so the stored node output stays under its 64 KB cap. The approval is read from the same run's outputs; a durable single-use token store and its ledger table are not built (follow-up issue).

**Trust and test runs.** A command runs any program on the box, so `RunSkillStartGuard` refuses a service starting any workflow that holds a `command_gate` node, active revision or not (a person, a session and the engine's own triggers may). `ICommandGatePort` is in `GraphTestBindings.Bound`: `GraphFence.CommandGate` records `would have run: <command> in <cwd>` and answers exit code 0. `ask_owner` answers `test` in a test run, which `command_gate` accepts as a yes only while a test recorder is open.

**`schedule_once`.** `ScheduleOnceBlock` reads `delay` (`+10m`, `+3h`) or `at` (a UTC time) through `WaitSchedule`, fails a past time, and hands on `timerId`, `fireAt` and `waitedSeconds`. `GraphWorkflow.Park` and `GraphIterationWorkflow.Park` sleep on a Temporal timer for those seconds exactly as for `wait`, behind `Workflow.Patched("graph-schedule-once-1")` and `("graph-iteration-schedule-once")` so a run that started on an older build replays the same. A test run records `would wait until <time>` and does not sleep (`GraphTestWalk`).

## Flow blocks (agent-first PR 9, part C)

Five more blocks, each with an example spec page under `docs/workflows/blocks/`: [`only_new`](../workflows/blocks/only_new.md), [`create_item`](../workflows/blocks/create_item.md), [`run_workflow`](../workflows/blocks/run_workflow.md), the [`workflow_call`](../workflows/blocks/workflow_call.md) trigger and [`http`](../workflows/blocks/http.md). Registered by `GraphBlockRegistry.FlowBlocks`.

**`workflow_result`** ([page](../workflows/blocks/workflow_result.md)) reads a finished run and starts nothing: config `workflow` and `run` (`latest-succeeded`, the default, or a run id of that workflow); outputs `runId`, `status`, `finishedAt`, `outputs` (the run's result, see "The run's result"). `WorkflowResultBlock` (Core) reads through `IGraphResultPort`; `GraphRunResults` (Workflows) answers it from the workflow and run stores, looking for the latest succeeded run among the workflow's 1,000 newest. A run id that isn't that workflow's, a run not finished, or a workflow with no succeeded run is `SND-GRAPH-124`. Registered by `GraphBlockRegistry.ResultBlocks`.

- **After-success hook.** `IGraphBlock.Commit` runs after a node's `Execute` succeeded (in `GraphBlockActivities`); a failure there fails the node. `only_new` records its keys there, so a node that fails leaves its items unseen. It runs at the node, not at the end of the run: a later node that fails does not give the items back.
- **`workflow.id`.** A node may read `{{workflow.id}}` (with `name`, `runId` and `revision`). `only_new` keys its memory by it.
- **Call guards** (`Core/Graph/Guards`). A run is depth 0, the run it calls is 1. `workflow.callDepth` (profile, default 3, 1 to 10): depth 3 is allowed, 4 is `SND-GRAPH-120`. A run may not start its own workflow, nor the workflow named by its trigger's `parentRun`: `SND-GRAPH-121`. The callee's trigger is `{"kind":"workflow_call","payload":...,"callDepth":N,"parentRun":"<run>","by":"workflow:<slug>"}`, plus `"cardId"` when the calling run is bound to a board card ([hands-off](sindri.md#hands-off)), and its run id's occurrence is a hash of caller run, node and item index (from 100,000,000 up), so a node that runs twice starts one callee run. Seam: `CallDepth.Next(..., launchLineage)` is where PR 7's launch-based self-start check plugs in.
- **Profile keys.** `workflow.http.hosts` (bare lower-case host names, at most 50; none listed refuses every request) and `workflow.callDepth`; both are approval-relevant (`ProfileDiff`).
- **Seen memory.** `workflow_seen(workflow_id, key, first_seen_at)` in ledger.db (migration 0014; renumbered at the final main merge). Read only by `only_new`.
- **Codes.** `SND-GRAPH-120` call too deep, `121` self-start, `122` an http request refused before it was sent, `123` an http request that got no acceptable answer.

## Code block (agent-first PR 9c)

The [`code`](../workflows/blocks/code.md) block runs a C# method body (`GraphBlockRegistry.CodeBlocks`). `Core/Graph/Blocks/CodeBlock` reads the config and calls `ICodeRunPort`; `Infrastructure/Workflow/Code` holds the adapter: `CodeCompiler` (Roslyn, fixed references), `CompiledCodeCache` (`<home>/code-cache/<sha256>.dll`; the validator's `CodeChecker` checks through it too, so a validated body is already compiled when it runs, and a failing body's errors stay in memory, up to 256 bodies; every compile takes the caller's token, #2727; a hit marks the file used, and each new assembly removes the ones unused for 30 days, the least recently used past 1000 files and `.tmp` leftovers older than an hour, never a file used in the last hour, #2747), `CodeRunSandbox` (the `ProcessSandboxRequest`: no host group, the repo in `ReadOnlyPaths`) and `CodeRunnerProcess`, which starts the `sindri-code-runner` binary that sits beside `sindri` (the framework-dependent `Aw.Sindri.CodeRunner` project, argv: assembly path and `--memory-mb`; stdin the input, stdout the result; exit 2 unusable, 3 memory, 4 the code threw). The assembly is copied into the run's private `/tmp`, so the sandbox needs no other path to it.

- **Validation.** `GraphValidationContext.CodeCheck` (set from `ICodeCheck` by `ProfileWorkflowChecker` and `sindri wf validate`) compiles every `code` node: `GRAPH-CODE-001` with line and column. The `code` field is not scanned for `{{ }}` references and is read from the raw config at run time.
- **Memory.** `memoryMb` is a .NET heap cap the runner sets on itself (`GCHeapHardLimit`), not a cgroup limit.
- **Smoke.** `src/Sindri/aot-smoke/run.sh` publishes `Aw.Sindri.CodeRunner` into the folder of the published host, makes and runs a one-node Code workflow (`return new JsonObject { ["sum"] = 1 + 2 };`) with `wf create`, `activate`, `run` and `run-show`, and pins the line `code-node: {"sum":3}` in `expected.txt`.
- **Codes.** `SND-CODE-001` does not compile, `002` timeout, `003` memory, `004` threw or not JSON, `005` runner could not start.

## Reading workflows and runs (PR 8a)

Four reads, each one slice (`Features/ListWorkflows`, `GetWorkflow`, `ListWorkflowRuns`, `GetWorkflowRun`) behind an HTTP route, an MCP tool and a `sindri wf` verb. They read the routes and never start the control plane; any caller may use them.

| Read | Route | MCP tool | CLI |
|---|---|---|---|
| The workflows that are not archived, each with its trigger in words and `nextRunAt` | `GET /sindri/workflows` | `workflow_list` | `sindri wf list [--json]` |
| One workflow: the revision it runs (the newest when off), the spec, the spec hash, who saved the newest revision, node positions, the next run time of an active schedule (`nextRunAt`) | `GET /sindri/workflows/{slug}[?revision=N\|latest]` | `workflow_get` (`slug`, `revision`) | `sindri wf show <slug> [--revision <n\|latest>] [--json]` |
| A workflow's runs, newest first, 50 a page (`offset`, `limit`; `more` true when older ones are left), filtered by status and start time, paged by `before` | `GET /sindri/workflows/{slug}/runs[?status=&since=&until=&before=&offset=N&limit=M]` | `workflow_runs` (`slug`, `status`, `since`, `until`, `before`, `offset`, `limit`) | `sindri wf runs <slug> [--status S] [--since T] [--until T] [--before R] [--json]` |
| One run with its trigger, outputs and node runs | `GET /sindri/workflow-runs/{run}` | `workflow_run_get` (`run`) | `sindri wf run-show <run> [--json]` |
| What an ended agent step said last (see "An agent step's last message") | `GET /sindri/workflow-runs/{run}/last-message[?node=<step>&item=<n>]` | none | none |

A running or waiting node run carries `startedAt` and `runningSeconds` (a `pending` one has neither), and a running `run_agent` step carries `activity` (never on a `for_each` item past the first) (`doing`, `since`, `agent`, `worktree`), read from what its session's hooks last wrote (issue 6293). `doing` is one of Sindri's own sentences. While a build or test run of the step waits for a build slot it is `waiting for a build slot`, with `since` the start of the wait: Sindri reads it from the launch's own wait file, and from the wait that `heavy` records for a job started inside the step's worktree (issue 6437). A session whose hooks say nothing has no `activity`.

A run whose workflow has a `run_outcome` step carries `outcome` (`kind`, `text`, `by`), and `sindri wf run-show` prints it as its second line: `outcome: stopped (said by person)  <the sentence>`. The status stays `succeeded`, so read this line to know whether the work was done (issue 6358). Through a pipe the sentence is fenced, because an agent may have written it.

### Waiting for a run (issue 6379)

| Read | Route | MCP tool | CLI |
|---|---|---|---|
| Returns when the run asks something or ends | `GET /sindri/workflow-runs/{run}/wait[?timeoutSeconds=N&after=V]` | `workflow_wait` (`run`, `timeoutSeconds`, `after`) | `sindri wf wait <run> [--timeout 5m] [--after V] [--json]` |

One call waits 1 to 600 seconds (default 300). The answer is `{run, status, questions, outputs, error, outcome, timedOut, reason, waitedSeconds}`. `outcome` (`kind`, `text`, `by`) is how an ended run says it ended, as the run read gives it: a run answered "stop" has the status `succeeded` and the outcome `stopped`, so read it before you take the work as done (issue 6358). A question is `{run, node, item, ask, question, choices, observed, recommended, freeText}`. `ask` is the question's version, its ledger sequence. Pass the highest one as `after`, so a question you saw does not end the next wait.

| `reason` | What happened |
|---|---|
| `question` | The run, or a run it called, has an open question newer than `after`. |
| `ended` | The run succeeded, failed or was cancelled. |
| `timeout` | Neither happened in time. Call again. |
| `stopping` | Sindri is stopping. Call again when it is back. |
| `unreachable` | CLI only: Sindri answered, then went away for the rest of the wait. Call again. |

The last three answer `timedOut: true`. The CLI waits out a restart inside its own limit. When it can't reach Sindri at the start, it exits 1 with `not running`, like the other reads. An MCP call that fails because the connection dropped is safe to repeat. The wait reads the run with the run read, so it shows the same questions. It reads the called runs too: the open runs whose trigger names this run, or one it called, as `parentRun`. A run that an agent's own tool call started names no parent, so its questions don't end the wait. A session caller gets the run's text fenced, over the route too. A paired device gets `SND-AUTH-002`, as for the run read. It writes nothing.

`revision` (#3303, #3693) reads a saved revision instead of the one the workflow runs: a whole number, or `latest` for the newest saved. The route, the MCP tool and the CLI build the same `GetWorkflowRequest`; the MCP tool takes the number as a JSON number or text. A number the workflow has no revision for is `SND-GRAPH-008` (404), any other value invalid input (`SND-CLI-003`, 400).

`payloadReads` (issue 6397) is on the one-workflow read: `names`, each field some step reads as `trigger.payload.<name>` (first level, each once, sorted), and `whole`, true when a step reads the whole payload. A step that reads the whole payload can use fields that `names` does not show.

`nextRunAt` is the soonest tick of the active revision's schedule trigger after now, computed by one Core helper (`Core/Graph/Schedule/WorkflowNextRun.cs`), so the list row and the single read always agree. It is null when the workflow is off, archived, run by hand or by an event, or when its schedule has no tick (#3756); `sindri wf show` prints a `next run` line only when it is set.

An unknown slug is `SND-GRAPH-008` (404), an unknown run `SND-GRAPH-101`, a slug or run id of the wrong shape invalid input. "Who changed it last" is the `createdBy` of the newest revision (`owner` or `session:<id>`). Node payloads the store cut at its size limit come back as a string. `truncated: true` on the node run means its output was cut; a cut input alone leaves it false. Over MCP, names, descriptions, node titles and every string of a node config (prompts), failure text, trigger payloads, outputs and node inputs and outputs are fenced as untrusted; a session's HTTP read of a run uses the same plan as `workflow_run_get`. `IWorkflowRunStore.Recent` is the new store read behind the run list. The route's `offset` skips that many of the newest runs and `limit` caps the page at 50; a value that is not a whole number (offset 0 or more, limit 1 or more) is invalid input, not the first page. The app's runs list pages with it: Show older runs reads the page past every run shown so far (#3305).

A failed node run of the run read carries `failure` (`code`, `step`, `sentence`, `fixLabel`, `fixCommand`, `secondaryLabel`, `detail`, `calledRun`). `calledRun` is the id of the run a `run_workflow` step called when the step failed because that run failed or was cancelled (`CalledRunFailures`), and null for any other failure. The app's "Open that run" button opens that id and reads no run id out of `detail` (#4672).

### Running a workflow as a tool (`workflow_call`, issue 6774)

MCP `workflow_call` (`workflow`, `inputs`, `requestId`, `waitSeconds`) is one call for `workflow_run` and `workflow_wait`. It starts the same run through the same service, with the same checks and the same card binding, so a caller can do nothing more with it. There is no HTTP route and no CLI form: a shell uses `sindri wf run` and `sindri wf wait`.

**Inputs.** A workflow declares them on its `manual` step: `"config": {"inputs": {"pr": "number", "note": "string?"}}`. The types are `string`, `number`, `boolean`, `object`, `array` and `any`, and `?` marks one that may be left out. The steps read them as `{{trigger.payload.pr}}`. A call with a wrong or missing name, or a wrong type, is `SND-GRAPH-148` before anything starts, and the message names the allowed inputs. A workflow that declares none takes none. `workflow_run` does not check the declaration. A Sindri from before this field reports a config finding on a `manual` step that has it.

**One run for each caller and `requestId`** (1 to 128 characters). The run's trigger keeps it as `call.requestId`, so it holds after a restart. The same id again waits for that run and starts nothing, also when the workflow changed or was turned off since. The same id with another workflow or other inputs is `SND-GRAPH-147`. A busy `one-per-workflow` workflow is `SND-GRAPH-149`: nothing started, and the same id may try again.

The caller is the run's `by` and the repo of the call (`call.repo`). Another caller's `requestId` starts its own run.

| Caller | What tells it apart |
|---|---|
| A session whose calls name its launch (one that Sindri started) | Its launch. A launch that resumes the same agent conversation finds the run of the earlier one: both name one session id in the ledger. |
| A session whose calls carry no launch: one that Sindri did not start, or a Cursor or unsandboxed Antigravity session | The repo only. All such sessions of one repo share the actor `session:mcp` or `session:http`, so their ids are shared. Make yours specific, for example `card-12-review-1`. |

**The answer** is `{run, status, result, error}`, with `asks` or `outcome` when they apply.

| `status` | Meaning |
|---|---|
| `succeeded` | The run ended well. `outcome` is set when its `run_outcome` step says the work was not done. |
| `failed` | The run failed or was cancelled. `error` says why. |
| `asks` | The run waits for a person. `asks.questions` holds the questions and `asks.answeredBy` says who answers. A person has to answer: stop calling, and call again with the same id after the answer. A repeated call while the question is open waits `waitSeconds` for the run to move before it answers `asks` again. |
| `running` | The wait is over and the run goes on, or it waits in the queue. Call again with the same id. |

**The result** is the output of the node the spec's `result` names. Without `result` it is the output of the one node no edge leaves. With several such nodes and no `result`, it is an object keyed by node id (the run's `outputs`). The output of a node is its outputs object. When the only output of that node is named `result`, as for a `code` node, the answer is that value itself. A node with several outputs, or one with another name, gives its outputs object. A result over 64 KB is `result: null` with `SND-GRAPH-108` in `error`.

A check is a `code` node at the end of the graph. This body answers `result.passed` and `result.reason`:

```csharp
var errors = input!["errors"]!.GetValue<int>();
return new JsonObject { ["passed"] = errors == 0, ["reason"] = $"{errors} errors" };
```

`waitSeconds` is 1 to 240 (default 45). The default stays under the limit a client has by default: 60 seconds in Codex ([`tool_timeout_sec`](https://developers.openai.com/codex/mcp)) and 60 seconds for each request to an HTTP server in Claude Code ([MCP time limits](https://code.claude.com/docs/en/mcp)). A longer wait needs the client's limit raised. A client that ends the call ends the wait, never the run, and the same `requestId` goes on.

**Who called** is the run's trigger `by` (`session:<label>`, `session:launch:<id>` or `human:...`), as for `workflow_run`. A run also has `launchCard` when the calling session was launched by a graph run of a card, or is a card's own agent: its first agent, or a resume of its agent by a wake. The `item.open-requested` of that launch names the card (`card`).

#### Ready-made tools (issue 6774)

A person makes one from its starter template (`sindri wf create <slug> --template <name>`) and turns it on. Nothing makes or starts one by itself.

| Template | Inputs | Result |
|---|---|---|
| `pr-failed-logs` | `pull` (`owner/name#42` or a link) | The [`pr_failed_checks`](../workflows/blocks/pr_failed_checks.md) report: `pull`, `head`, `moved`, `checks`, `pending`, `failed[{check, conclusion, lines, cut, note}]`, `more`. |
| `pr-review` | `pull` (`owner/name#42` or a link); a card's run may leave it out | A review of the newest head's diff by a model with no tools (Claude only): `pull`, `head`, `moved`, `newHead`, `verdict` (`pass`, `needsChanges`, `couldNotTell`), `findings[{path, line, severity, text, comment?}]` (`comment` is the text it suggests posting; it may be missing), `more`, `commentsLeftOut` (comments dropped so that the result fits), `unread`, `reason`. It posts nothing and changes nothing: [`pr_head`](../workflows/blocks/pr_head.md), [`prompt`](../workflows/block-prompt.md), [`pr_review_report`](../workflows/blocks/pr_review_report.md). |

### The recovery of a step (teams seam 4)

A node run of `GET /sindri/workflow-runs/{run}` and the run summary of a board card (`latestRun`) can carry `recovery`: how Sindri brings a step back after it lost the step's session (issue 6025). **Nothing recovers yet, so no answer holds the field today.** A step without a recovery has no `recovery` field, and a client reads a missing field as no recovery, also from a Sindri that is older than the field. The fields, their words and the text the screens show are in [seam 4](../teams/linux/seams.md#4-what-a-step-shows-after-a-restart). When `recovery` is there, every one of its fields is written; `conversation`, `nextAt` and `check` may be null. The type is `StepRecovery` (`Core/Graph/Runs`). The seat of a card gets the field with seam 2.

### Filtering and paging the runs read (#4334)

The runs read takes four optional values, the same on the route's query, the MCP arguments and the CLI flags. The store applies them in its SQL (`IWorkflowRunStore.Find`), before the page cap, so a filter reaches runs older than the newest 50.

- `status`: comma-separated words, or the parameter repeated (`?status=failed&status=cancelled` reads like `failed,cancelled`). `running` keeps queued, running and waiting runs; `ended` keeps succeeded, failed and cancelled runs; `succeeded` keeps succeeded runs; `failed`, `cancelled`, `queued` and `waiting` keep that status.
- `since` and `until`: ISO-8601 instants on the start time, `since` inclusive and `until` exclusive. A date alone is its midnight UTC. A `+` offset may be sent unencoded (`since=2026-11-25T10:00:00+01:00`): the query string turns it into a space, and a single space right before an `hh:mm` offset at the end is read as the `+`.
- `before`: a run id. The page holds the runs after it in the list order. The answer's `next` is the last run of the page while `more` is true, so `before=<next>` reads the older page.

A value the read can't parse is `SND-GRAPH-134` (400), and so is a `before` run of another workflow; an unknown `before` run is `SND-GRAPH-101`. `sindri wf runs` sends the flags unchecked and prints the next page's command under a page with `more`.

### The fields the list row and the runs table read (#3683, #3756)

The list row, the run list and the run read carry the fields below on top of the ones above. The MCP tools answer the same JSON as the routes. The MCP tools also fence `workflows[].trigger` and `runs[].result` as untrusted (`Host/Mcp/FencePlan.cs`): a cron with no words comes back as written, and a result line is error or output text an agent or a service wrote.

**`GET /sindri/workflows`, `workflow_list`: each row** (`Features/ListWorkflows/WorkflowSummary.cs`).

| Field | Type | What it holds | When it is empty |
|---|---|---|---|
| `trigger` | string | The trigger in words (`TriggerWords.Of`): `By hand`, `Every 20 min`, `Every day 7:00`, `Every weekday 7:00` (weekdays as `1-5` or `MON-FRI`), `N schedules` for a node with more than one cron, `On a schedule` for a schedule node with no cron. A cron it has no words for comes back as its text; any other trigger as its node type (`connection_event`, `workflow_call`). The trigger node is the first node no edge leads into, read from the active revision, else the newest | `""` when the graph has no trigger node |
| `paused` | bool | True when the workflow was on once and is off now (`workflow.was_activated` set by an activate, kept by a pause). A workflow never turned on is off, not paused | Always present. A workflow that was off before migration 0023 reads `false` |
| `nextRunAt` | timestamp or null | The soonest tick of the active schedule, the same value as `GET /sindri/workflows/{slug}` | Null when the workflow is off, archived, run by hand or by an event, or its schedule has no tick |
| `lastRun` | object or null | The newest run of any status: `run` (the run id), `status`, `at` (when the store recorded the run) | Null when the workflow never ran |
| `recent` | array | The newest 10 runs of any status, newest first: `run`, `status`, `startedAt`, `seconds` (null while the run has not ended), and `outcome` on a succeeded run that did not do the work: `stopped`, `nothing` or `other` (absent when it did the work or says nothing). `lastRun` holds the same `outcome` | `[]` when the workflow never ran |

```json
{
  "workflows": [
    {
      "slug": "morning-check",
      "trigger": "Every weekday 7:00",
      "paused": false,
      "nextRunAt": "2026-01-02T07:00:00.0000000Z",
      "lastRun": { "run": "morning-check@1:2", "status": "running", "at": "2026-01-01T07:00:00.0000000Z" },
      "recent": [
        { "run": "morning-check@1:2", "status": "running", "startedAt": "2026-01-01T07:00:00.0000000Z", "seconds": null },
        { "run": "morning-check@1:1", "status": "succeeded", "startedAt": "2025-12-31T07:00:00.0000000Z", "seconds": 42.5 }
      ]
    }
  ]
}
```

**`GET /sindri/workflows/{slug}`, `workflow_get`** (`Features/GetWorkflow/GetWorkflowResponse.cs`).

| Field | Type | What it holds | When it is empty |
|---|---|---|---|
| `nextRunAt` | timestamp or null | The soonest tick of the active revision's schedule, whichever revision the read shows (`?revision=latest` or a number) | Null in the same cases as the list row |

```json
{ "slug": "morning-check", "revision": 1, "activeRevision": 1, "nextRunAt": "2026-01-01T07:00:00.0000000Z" }
```

**`GET /sindri/workflows/{slug}/runs`, `workflow_runs`: each run** (`Features/ListWorkflowRuns/WorkflowRunSummary.cs`).

| Field | Type | What it holds | When it is empty |
|---|---|---|---|
| `trigger` | string | What started the run (`RunWords.TriggerWord`): `manual` (the app or HTTP), `cli` (`sindri wf run`, stored as `by: "human:cli"`), `agent` (a stored `manual` trigger by `session:<id>`) or `schedule`. Any other stored kind (`workflow_call`, `connection_event`) comes back as stored | `unknown` when the stored trigger has no `kind` |
| `seconds` | number or null | `endedAt` minus `startedAt`, in seconds | Null while the run has not ended |
| `result` | string or null | One line for the table (`RunWords.Result`): the first line of `error` for a failed or cancelled run, the outputs as compact JSON for a succeeded run, cut at 120 characters with a trailing `…` | Null for a queued, running or waiting run, a failed run with no error, or a succeeded run with no outputs |
| `outcome` | string | `stopped`, `nothing` or `other`: the run succeeded and its `run_outcome` step says the work was not done. Only the word, never the run's sentence | Absent when the run did the work, says nothing or did not succeed |

```json
{
  "slug": "morning-check",
  "runs": [
    { "id": "morning-check@1:3", "status": "running", "trigger": "agent", "seconds": null, "result": null },
    { "id": "morning-check@1:2", "status": "failed", "trigger": "schedule", "seconds": 12.0, "result": "node 'agent' failed" },
    { "id": "morning-check@1:1", "status": "succeeded", "trigger": "cli", "seconds": 42.5, "result": "{\"summary\":\"no drift\"}" }
  ],
  "more": false
}
```

**`GET /sindri/workflow-runs/{run}`, `workflow_run_get`** (`Features/GetWorkflowRun/GetWorkflowRunResponse.cs`, `NodeRunView.cs`). The `trigger` object stays as it was.

| Field | Type | What it holds | When it is empty |
|---|---|---|---|
| `triggerKind` | string | The same word as the run list's `trigger` | Always present |
| `nodes[].seconds` | number or null | How long the node row ran: `ended_at` minus `started_at` of `workflow_node_run` (migration 0023). The store stamps `started_at` when it writes a `running` row and `ended_at` on the final write, with its own clock; a later write keeps the first `started_at` (`Core/Graph/Runs/NodeRunTimes.cs`) | Null while the node runs, for a row written before migration 0023, and for a row written once at its end (`skipped` rows, `collect` rows) |

```json
{
  "id": "morning-check@1:1",
  "status": "succeeded",
  "trigger": { "kind": "manual", "by": "human:cli" },
  "triggerKind": "cli",
  "nodes": [
    { "node": "start", "itemIndex": 0, "status": "succeeded", "seconds": null },
    { "node": "agent", "itemIndex": 0, "status": "succeeded", "seconds": 41.8 }
  ]
}
```

A run that a card started also carries `subject`, the card's key and title. The run list and the run page of the app show it.

## Writing workflows (PR 8b)

Seven writes, each one slice (`Features/CreateWorkflow`, `ApplyWorkflowOps`, `ReplaceWorkflow`, `ValidateWorkflow`, `ActivateWorkflow`, `PauseWorkflow`, `DeleteWorkflow`) behind a route, an MCP tool and a `sindri wf` verb. `workflow_run` and `workflow_cancel` are the existing run and cancel slices (PR 6) as tools. An agent session can activate a new revision or resume a paused workflow through HTTP, MCP or the CLI. No profile setting is required. The owner and a session go through the same activation checks. A session may also pause. The CLI verbs start the control plane first, like `wf run`.

Create, edit by ops and replace are registered with `AddUngatedCommand` (#3571): the draft check, which compiles every code node (seconds on a cold start), runs before the command gate, and each service takes the gate (`ICommandGate`) only around the write. Inside the gate it reads the workflow again, so a revision that moved meanwhile is `SND-GRAPH-007` with the current revision, and a gate busy for 5 s is `SND-API-009`. The audit row is the same as for a gated command.

| Write | Route | MCP tool | CLI |
|---|---|---|---|
| Make a workflow (off, revision 1) from a spec or a starter template | `POST /sindri/workflows` | `workflow_create` | `sindri wf create <slug> (--template <name> \| --file <spec.json>)` |
| Edit by ops against `baseRevision` | `POST /sindri/workflows/{slug}/ops` | `workflow_apply_ops` | `sindri wf edit <slug> --base <n> (--ops <json> \| --ops-file <file>)` |
| Replace the whole graph against `baseRevision` | `PUT /sindri/workflows/{slug}` | `workflow_replace` | `sindri wf edit <slug> --base <n> --file <spec.json>` |
| Check as for activation (writes nothing) | `POST /sindri/workflows/validate` | `workflow_validate` | `sindri wf validate --slug <slug> [--revision <n>]` (a file still runs in process) |
| Turn triggers on at a revision (newest by default) | `POST /sindri/workflows/{slug}/activate` | `workflow_activate` | `sindri wf activate <slug> [--revision <n>]` |
| Turn triggers off; revisions stay | `POST /sindri/workflows/{slug}/pause` | `workflow_pause` | `sindri wf pause <slug>` |
| Delete: archive (hidden, off for good; revisions and runs stay) and purge the resources; an active workflow is `SND-GRAPH-114`, a run in flight `SND-GRAPH-115` | `DELETE /sindri/workflows/{slug}` | `workflow_delete` | `sindri wf delete <slug>` |
| The block types, grouped as the picker shows them (Triggers, Data, AI, Logic, Outputs), with titles, config fields, outputs, branches and examples | `GET /sindri/workflows/blocks` | `workflow_blocks` | `sindri wf blocks` |
| The workflow docs: rank a question, read a page (`--page block-schedule`) or list the pages | `GET /sindri/workflows/docs?question=&page=` | `workflow_docs` | `sindri wf docs [<words>] [--page <slug>]` |
| Start / stop a run (`revision` runs a saved revision once, the active one stays) | `POST /sindri/workflows/{slug}/runs`, `POST /sindri/workflow-runs/{run}/cancel` | `workflow_run` (`slug`, `payload`, `revision`), `workflow_cancel` | `sindri wf run <slug> [--revision <n>]`, `sindri wf cancel` |

**Delete (#3311).** `DeleteWorkflowService` refuses an active workflow (`SND-GRAPH-114`: pause it first) and one with a queued, running or waiting run, live or test (`SND-GRAPH-115`, from `IWorkflowRunStore.InFlight`; the message names the oldest such run, and the problem body's `runId` member carries its id, which the app's Open the run opens; #4545). It counts the runs next (so a count that fails archives nothing and a retry still deletes), then archives, records `workflow.archived`, and purges the resources of `workflow:<slug>` and every `node:<slug>/<id>` with the steps `PurgeResourcesService` uses: `IResourceFiles.Stage`, check the runs again, then `Delete` (or `Restore` when a run started meanwhile). A purge that fails does not undo the archive. The answer is `{slug, archivedAt, runsKept, bytesFreed, resourcesStayed}`: `runsKept` counts every run, test runs included (`IWorkflowRunStore.Count`), `bytesFreed` sums the purged resources' sizes (an unmeasured one adds 0), and `resourcesStayed` lists the owners whose resources are still on disk (an owner whose folder was moved aside and could not be put back carries a note in brackets with the error, which names where the folder is); `sindri resources purge <owner>` tries again, except for a moved-aside folder: a purge looks only at the owner's path, so that folder has to be moved back by hand first. `wf delete` and `workflow_delete` print `Deleted nightly-size. 12 runs kept, 1.2 MB freed` (1 MB = 1,000,000 bytes), then the owners that stayed with the purge command, then the moved-aside folders with "Move these folders back by hand". The app's notice names the workflow by its title and leaves out the parts that are zero: `Deleted Nightly size check.` alone, `Its 12 runs are kept.` when there are runs, `1.2 MB freed.` when bytes were freed (#4545). The same rules hold for the app, the CLI, the route and the MCP tool, since all four call the one service.

**Docs and blocks.** The pages in `docs/workflows/*.md` are embedded in the binary (`IWorkflowDocs`) and searched by `WorkflowDocSearch`; `blocks` and `docs` are reserved, since the literal routes win over `/workflows/{slug}`. Each block says its picker `Group` and `Title` (`IGraphBlockType`; a block that says nothing is Logic, shown by its type), and the block list is read from the block definitions only. A config field that names a connection carries `services` in the list: the services whose connections fit it (`connection_event`'s `connection`: every service with pollable events, `github`, `linear`, `slack`, `google`), or `[]` for any connection (`call_tool`'s); other fields leave it out. The step sheet's connection picker reads it, so no service is hard-wired in the app (#3704).

**Conflicts.** An edit or replace names the newest revision it read. If a newer one exists, nothing is written and the answer is `409 SND-GRAPH-007` with `currentRevision`; the caller reads the workflow again and retries. A batch of ops applies all or none (`SND-GRAPH-012` names the failing op). Create, edit and replace check the graph in draft mode and refuse blocking findings (`SND-GRAPH` findings); activate checks in activate mode. The checks use the running Sindri's block catalog and the repos of the approved profile (`IWorkflowChecker`, `Host/Commands/ProfileWorkflowChecker.cs`).

**Events.** `workflow.created`, `workflow.revised`, `workflow.activated`, `workflow.paused` and `workflow.archived` (payload `WorkflowChangedPayload`: workflow, slug, revision, spec hash, `By`). The write slices check the lease before they touch the store, then append the event through `WorkflowChangeLog` once the store accepts the change; `By` is `owner` or `session:<id>`. The app's "changed by session X" tag reads them.

**Loop guard.** `RunWorkflowService` refuses with `SND-GRAPH-109` (naming the run) on HTTP, CLI and MCP when the calling session was launched by a run of the same workflow (`WorkflowLoopRule`, `IGraphLaunchRuns`). `LedgerGraphLaunchRuns` reads the run from the launch's `launch.started` row. A session can ask before that row exists. The answer is then `SND-LAUNCH-404` and nothing starts, so ask again a few seconds later. The same lookup gives the new run its board card: see "Hands-off" in [sindri.md](sindri.md).

## Connection events

The built-in service `workflow-poll` (`Features/PollConnections`, every 30 seconds) starts runs for `connection_event` nodes. What the node takes, the intervals and what a catch-up does are in [workflows/blocks/poll.md](../workflows/blocks/poll.md).

## Schedules

The built-in service `workflow-schedule` (`Features/WorkflowSchedule`, every minute) starts runs for `schedule` nodes.

1. For each active workflow, take the `schedule` node of its active revision.
2. Compute the latest cron tick after the latest of the revision's save time, the last schedule run's tick and the last marked tick, up to now (`CronExpression.LastTick`, in the node's timezone).
3. Start one run through `IGraphRunStarter` with trigger `{"kind":"schedule","scheduledFor":"<tick>"}`. The starter decides start, queue or skip by the workflow's `concurrency`.

- Three missed days fire one run, for the latest tick only.
- **Occurrence** of a schedule run is the tick in whole minutes since the Unix epoch, so firing the same tick twice is SND-GRAPH-100 (one run row).
- **Marked ticks.** The store keeps the last marked tick per workflow (`IWorkflowRunStore.MarkTick` / `LastTick`, table `workflow_schedule_tick` in the run tables' migration; it only moves forward). The service marks a tick when the starter started it, queued it **or skipped it** (a run was in flight), and when the tick already has a run (SND-GRAPH-100). A skipped tick is therefore done: it is not retried each minute and does not fire late when the run in flight ends; the next cron tick fires on its own. The newest schedule run's occurrence (`IWorkflowRunStore.LatestOccurrence`) stays a second floor.
- **A failed launch does not use up its tick.** When the starter returns any other error (the engine is down, say), the tick is not marked, the pass logs a warning, and the next pass tries the same tick again (as long as it is still the latest). A pass keeps going over the other workflows after one fails and returns the first error at the end.
- **One schedule node.** A workflow has exactly one trigger (`GRAPH-TRIGGER-001`), so the service reads only the first `schedule` node (up to six crons inside it).
- **Known gap:** nothing stores when a revision was activated, so the floor is `WorkflowRevision.CreatedAt`. A tick between saving and activating a revision can fire once on activation.

## Memory blocks (agent-first PR 13 follow-up)

`memory_search` (picker label Recall, group Data), `memory_write` (Remember, Logic) and `memory_forget` (Forget, Logic) reach the Sindri memory stores through `IGraphMemoryPort` (Core), the way `create_item` reaches the item handler. `WorkflowMemoryPort` (Features root, beside the slices because it joins three of them) calls the `SearchMemory`, `WriteMemoryFact` and `ForgetMemoryFact` handlers directly as `service:workflow`; `ScopedMemoryPort` is the engine's singleton and opens a scope per call. Pages: `docs/workflows/blocks/memory_search.md`, `memory_write.md`, `memory_forget.md`. `memory_search` outputs `facts` (the fact texts, an array, so `{{recall.facts}}` renders compact JSON and `prompt` fences it as untrusted) and `mode` (`semantic` or `keyword`, the slice's own words). `memory_write` takes `tags` and `expires` (a length such as `30d`, counted from the write), writes the run's workflow, run and item as the fact's provenance, and outputs `id` and `action` (`added` or `refreshed`). `memory_forget` takes exactly one of `fact` (an id) and `tag` and outputs `count`. Not built yet: the validator does not check that the memory name exists (a missing memory fails the node at run time with the slice's error), and `prompt` / `run_agent` have no `memory` field.

## Parking blocks (PR 9)

`wait` and `ask_owner` park a run on a Temporal timer or wait; they never poll (pages: `docs/workflows/blocks/wait.md`, `docs/workflows/blocks/ask_owner.md`). The block runs as an activity first (`wait` works out its wake-up time, `ask_owner` writes its question), then `GraphWorkflow` parks in `GraphWorkflow.Wait.cs` while the node is still `running`, so a cancel ends the node `cancelled`. `ask_owner` takes its answer as a Temporal Update named `Answer`: its validator refuses an answer when the node is not waiting (`SND-GRAPH-130`) or the answer is not one of the node's choices (`SND-CLI-003`). `AnswerQuestionService` delivers it through `IGraphRunAnswerer` and then records `workflow.answered` with who gave it. An answer may carry a `note` (#6370). The note goes into the node's output and into that ledger row, and an agent's question takes none. The same answer with another note counts as another answer. When the delivery fails, `QuestionDelivery` first asks the workflow which answer it took (the `taken-answer` query, 5 s; #5659). The same answer by the same one is done and recorded, another one is refused as `already answered with ...` (`SND-GRAPH-130`), and when the workflow can't be asked `SND-ENGINE-001` says Sindri doesn't know whether the answer arrived. The question is a `workflow.question` event and a Needs-you row of kind `question`, cleared when it is answered, when its node ends or when its run ends. Both events are public on the event stream (`GET /sindri/events`) with the payload `{run, node, kind}` and no question, choices, default, answer or answerer (`WorkflowQuestionPublic`, `WorkflowAnsweredPublic`); `kind` is always `question`, the Needs-you row kind the app re-reads, so the row shows and clears live. The ledger keeps the whole payload. New code: `SND-GRAPH-130`.

## Loops (`for_each`, `collect`; PR 9)

Pages: `docs/workflows/block-for_each.md` and `block-collect.md` (top level, so they are embedded and searched like the other `block-*` pages). A `for_each` node and the one `collect` it reaches bound a loop; the loop is every node between them (`LoopBody.Find`).

How it runs, in order:

1. `GraphRunBlock` runs the `for_each` like any block: it checks that `items` is a list of at most `maxItems` and outputs `count` and `batchSize`. A spec whose loop can't be found fails the `for_each` here, before any item.
2. `GraphWorkflow` starts one child workflow, `GraphIteration`, per batch of `batchSize` items (`GraphWorkflow.Loop.cs`), one after the other, so items run in order. The parent holds one entry per batch, never one per item, and the items themselves are never in its history: each activity re-reads the list from the stored output the `for_each` read.
3. `GraphIteration` (`GraphIterationWorkflow.cs`) loads the spec and, for each item of its batch, walks the loop's nodes with the same two rules as the run's walk (`GraphWalkRules`): one `GraphRunBlock` activity per node, a `workflow_node_run` row per node and item. The row's item index is the item's position counted from 1; the `for_each` and `collect` rows of the loop as a whole are at index 0. A failing `stop` node ends the batch and the nodes left for that item are `skipped`. A failing `skip-item` node ends only its item: the nodes left for that item are `skipped`, the batch goes on with its next item, and the batch's result counts the item in `Skipped`.
4. After the last batch the `GraphCollect` activity reads the `collect` rows of items 1 to N, in item order, and writes the `collect` node's own row (`items`, `count`, `skipped`). `skipped` is the sum of the batches' `Skipped` counts, passed in `GraphCollect`; an item a `skip-item` dropped has a `skipped` collect row, so it is not in `items`. Values never pass through workflow history.

Limits: `forEach.maxItems` (profile `workflow.forEach.maxItems`, default 200, at most 10,000; this is the cap, not a default: a node's own `maxItems` can lower it and never raise it, so the effective limit is the smaller of the two, and a list over it fails the `for_each` naming the profile key) and `batchSize` (default 20, at most 100). Temporal stops a workflow at 51,200 events; the parent adds about 12 events per batch (child initiated, started, completed, and the parent's own workflow task events), so 10,000 items at the default batch size are 500 batches, about 6,000 events. A batch's own history grows with its items times the loop's nodes (about 9 events per node per item). `ForEachWorkflowTests.Five_hundred_items_stay_under_the_history_budget` asserts the parent stays under 500 events for 500 items; it measured 298 (25 batches, 2026-11-09).

`GraphRunBlock` reads `IWorkflowRunStore.NodeRunsForItem` (every index 0 row plus the current item's rows), not the whole run, so a loop of N items reads O(N) rows in all. It still re-interpolates the `for_each` config (the whole `items` list) once per call, which costs CPU, not row reads.

**Sizes.** A block's input and output are cut at 64 KB before they enter workflow history (`GraphBlockActivities.Fit`): an activity result over Temporal's 2 MB limit fails the workflow task, which Temporal retries without end. A cut output keeps one extra character so the store still flags it `truncated`; a cut input sets no flag. The `collect` node's own output (all the values together) must also fit in 64 KB: when it does not, `GraphCollect` fails the `collect` and the message names the collected size and the cap (for example 200 items of 400 bytes are about 80 KB).

**Failures in a body node.** A failing body node whose `onFailure` is not `skip-item` (item 25 of a batch of 20 is in the second batch) stops the loop and lands on the `collect` node: the `collect` row is `failed` and the run's error names the item. Only the `collect`'s `onFailure` decides what happens next (`continue` lets the walk go on to the nodes after the loop; anything else fails the run). `ForEachLaterBatchTests` covers item 25 of 30 with the default batch size, both ways.

**Dropping one item (`skip-item`, #3806).** A body node with `onFailure: skip-item` that fails ends only its item (`GraphIterationWorkflow.ItemFailure.cs` `Drops`). Its row is `failed` with its error, the item's later nodes are `skipped`, and no failure goes up: the run's `error` stays empty and the run's status does not change. Batches run one after the other, so a dropped item never cancels another. The `collect` gives the kept items in input order and `skipped: N`; when all N items are dropped, `items` is empty and the walk goes on after the `collect`. `SkipItemInLoopTests` covers one dropped item with one batch and with one batch per item, and every item dropped.

**What a failed node stores.** A failed node's stored output is for the run page, and most blocks store none. A failed `run_agent` stores `{lastRefusedReport, files}` when it has them. `lastRefusedReport` is the last report the engine refused. `files` holds the declared output files the agent left: a file that parses is stored as its JSON value, else as text. The engine reads them when the session exited, went idle or stopped heartbeating before its outputs were complete. A sandbox limit, a lost watch and a timeout store no output.

**Reading a node that failed and continued.** A later node can't read a node that failed with `onFailure: continue`, whatever it stored. When its config reads `{{a.x}}` from such a node, it fails with `SND-GRAPH-131` (`'a' failed and continued, so '{{a.x}}' has no value`), and a condition that reads it fails the same way. The run fails at that reader, not later on a null. A reference to a node that succeeded, or to one a branch skipped, reads as before. A block that takes such a failure as an answer reads with `BlockContext.Peek` instead: it gets no value and runs on (`pr_review_report` reads its reviewer this way). A cut or blocked output still stops that block.

### Rebuild jobs

The job runner shares one turn across code indexing, code embedding, map builds, map refreshes and concept scans, including manual jobs. A queued job keeps its normal job id and can be cancelled. Other job kinds bypass this turn. Before starting service work, the runner checks the last GC sample against the runtime's high memory load threshold. It waits 30 seconds between checks, up to five minutes because the sample can be stale. Job progress records the wait. This delays new work and leaves running work alone.

## The `triage_answer` block (inbox triage, #4918 M4 PR 7)

One node run answers one low-risk question in the owner's NeedsYou list. `TriageAnswerBlock` (Core) reads `key`, `choice` and `text` and calls `ITriageAnswerPort`. The live port is `TriageAnswerPort` (`Features/InboxTriage`), behind `ScopedTriageAnswerPort`. It refuses with `SND-AUTH-002` unless the run is live, belongs to the workflow slug `inbox-triage`, and that slug's active revision was activated by a person or an agent session (same rule as `board_settle`). A high-risk row is never answered, and reopening it does not change that: the node takes the `held` branch. A question that the `inbox-triage` workflow asked itself gets `SND-AUTH-002`. A settled row gets `SND-TRIAGE-002`.

Risk comes from two facts. First, the `action` the asking `ask_owner` node declares: the verb it takes once answered. Only `comment`, `label`, `note`, `record`, `report`, `read`, `review`, `answer`, `triage`, `retry`, `rerun`, `continue` and `skip` count as harmless, so any other verb is high-risk. Second, the question text: any text that names push, merge, deploy, delete, release, publish, force or extra usage (word stems) is high-risk. A node that declares no `action` is judged on its text alone.

Any caller may answer a low-risk question through `workflow_answer` or `sindri answer`. A service, or a caller with no device, that answers a high-risk question gets `SND-TRIAGE-001`, and so does one that answers before the views know the question's risk. A workflow can add its own rule in a step after the question. The built-in Board pipeline does: its step "Require a person's answer" fails the run when a session answers `build` or `revise` on the plan. A saved copy follows its own steps. A session may answer `stop`. The reserved memory names accept a person or an agent session.

`InboxTriageDispatcher` starts the `inbox-triage` run after `LedgerQuestionPort` appends `workflow.question`. `LedgerQuestionPort` only queues the question; `InboxTriageDispatchHost` runs the dispatch on its own loop, so no request waits. The dispatcher first waits for the question's `view_inbox_triage` row (`SND-TRIAGE-004` until the projector folds it). The run id comes from `GraphOccurrence.Of("triage:<key>:<attempt>")`, so a repeat of one attempt is `SND-GRAPH-100` and counts as deduplicated, and an owner reopen (the next attempt) starts a new run. A failed step retries after 1 s and 4 s, then gives up and the question stays with the owner. The queue lives in memory, so `InboxTriageDispatchHost` also queues every Open question again at start and every five minutes. A question that already has a run is a dedupe, so a sweep starts nothing twice, and a lost dispatch (a restart, no active workflow, three failed tries) is picked up later. The `inbox-triage` workflow's own questions are never dispatched.

The `view_inbox_triage` table (views.db migration 0021, view `inbox-triage`) holds one row per question key with state Open, Held or Settled and its risk. `triage.reopened` moves a low-risk Held row to Open and counts one more attempt (`ReopenTriageService`, a person or an agent session). It then queues a new triage run for that attempt. A high-risk row is refused with `SND-TRIAGE-001`: the triage workflow never answers it; a person or an agent session does. `POST /sindri/triage/{key}/reopen` and `sindri triage reopen <key>` call it. A Settled row is `SND-TRIAGE-002`; an Open row is `SND-TRIAGE-003`.

`standing-instructions` and `router-corrections` memories are writable only by a person or an agent session (`ReservedMemoryNames`, checked in the create, write and forget services).

`pr_wait` (#5511 PR 1, page `docs/workflows/blocks/pr_wait.md`) parks a run until a pull request's checks finish, it merges or closes, or it needs attention. The block activity reads the pull request through `IPullRequests` and answers `met`; while `met` is false, `GraphWorkflow.PrWait` sleeps on `Workflow.DelayAsync` for `intervalSeconds` (30 to 600) and runs the block activity again, until `timeoutSeconds` (at most 12 hours, which keeps the history small) passes and the node ends `met: false, timedOut: true`. The deadline reads `Workflow.UtcNow` only. A test run reads the pull request for real and does not park. The interactive twin is the `pr_wait` MCP tool (`WaitForPullRequestService`): the same `PrWaitCondition` decision, one call blocks at most 10 minutes and answers `timedOut: true` for the agent to call again.

PR event filtering (#5511 PR 1): `GitHubFeed` drops a bot's comment that is an ack or noise (`PrWatchEventFilter`: only a login ending in `[bot]` can be noise) but still moves the cursor. `GitHubEventPoller.Finish` holds a pull request's `updated`, review and comment events until it has been quiet for 90 seconds (`PrBurstDebounce`; merge and close are never held). A held event is not lost: each poll re-reads the 6 hour overlap, so the event goes out on the first poll after the quiet period. The window is the `burstWindow` constructor argument; there is no profile key yet.

## Command receipts and agent timers (issue 5555)

`command_gate` writes a row in `command_gate_receipts` (ledger.db, one per run, node and item) with status `started` before the process starts, then `succeeded`, `failed` or `timed_out`.
A row still `started` when serve starts, or when the node fails, becomes `unknown_interrupted` and the node's error says so: the command may or may not have run. A node run with a receipt never runs its command again. Test runs write none.

An agent arms a timer on its `run_agent` node with the MCP tool `workflow_schedule_once`, `POST /sindri/workflow-runs/{run}/timers` or `sindri wf timer`: `delay` or `at`, a `note` and an idempotency `key`.
The same node and key give the same timer. When it fires, a live session that can be typed into gets one line; a session that ended while the timer was pending left the node open, and Sindri resumes it once with its saved context, policy and model.
A run or step that ended only records it. With no saved context the timer is `failed` and posted as a notification. `run_skill` nodes take no timers, and there is no cancel yet.

A step's agent keeps its settings when it comes back (Resume on a card, `sindri open --resume`, a card wake or a timer): Sindri builds them again from the run's own revision and recorded outputs and the live profile. When you ask for it by hand (Resume, `sindri open --resume`) it has no time limit; a timer's resume, or a return to take a waiting message, has the step's. If Sindri can't build the settings, it says so, and you run the step again. A card that waits for a missing repo names the repo the run filled in, never the `{{…}}` reference. A step that takes its repo from an earlier step and gets none fails with that step's name. This holds for Claude Code, Codex and Antigravity alike: each has a resume command, and only a step whose agent has no resume command or no recorded conversation id has nothing to resume. A message never brings a Codex or Antigravity step back: it comes back when you ask for it or when its timer fires. Sindri types nothing into it, so write the message in its terminal. A `run_skill` step's agent can't come back: the card keeps your message and offers Start, which gives the work and the waiting messages to a new agent.

While a person holds a step (takeover), its fired timers are neither typed nor resumed; they are delivered after the handback. A resume runs under the card's lock, so a hands-off card starts no agent and the timer is recorded as failed.
