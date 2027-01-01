# Sindri workflow patch audit

On 2026-12-31 the local Temporal namespace had no running executions.
The ledger had no queued, running or waiting rows in `workflow_run`.
Visibility returned 162 retained `GraphWorkflow` histories (oldest start 2026-12-30) and no `GraphIteration` histories.
These counts cover one installation. Other workers can still replay older histories.

After the audit, `multi-sub-turn-bounded-1` keeps the single continuation for existing histories. New runs can continue up to four times.
The marker `agent-quota-pause-1` gates the new owner question when a launch exhausts its quota.

## Decisions

The adapter had 25 literal patch IDs and three additional calls that build an ID per node and item.
The counts below come from decoding the `core_patch` markers in all 162 histories and counting each ID once per execution.

| Executions | Patch IDs | Decision |
| ---: | --- | --- |
| 162 | `graph-walk-1` | Use `Workflow.DeprecatePatch`. The workflow already ignored the return value, so no command depends on the old branch. |
| 162 | `graph-local-activities-1`, `graph-rerun-1`, `graph-walk-dead-first` | Keep the remote activity, restore and traversal choices until older starts have drained on every deployment. |
| 157 | `graph-commit-run-end` | Keep the successful run's final activity conditional. |
| 2 | `agent-launch-attempts-1`, `node-agent-ask-1`, `node-agent-events-1` | Keep the retry and event sequences. |
| 1 | `graph-run-skill-1` | Keep the skill launch choice. |
| 0 | `graph-iteration-wait`, `graph-iteration-schedule-once`, `graph-iteration-ask`, `graph-iteration-pr-wait`, `graph-continue-nowhere-loop-1` | No retained child executions to establish compatibility. |
| 0 | `graph-schedule-once-1`, `graph-pr-wait-1`, `graph-continue-nowhere-1`, `graph-agent-in-loop`, `graph-nochange-edge` | Unobserved timer, failure and edge choices still affect replay. |
| 0 | `multi-sub-turn-1`, `multi-sub-turn-skill-1`, `agent-launch-cap-1`, `graph-run-skill-budget-1`, `graph-slot-wait-1`, `graph-down-gap-1` | Unobserved agent paths. The archived timeout predates slot waits. |
| 0 | `graph-command-gate-cut-1`, `graph-run-workflow-passes-1`, `graph-run-workflow-passes-1-stopped` (each suffixed with `:<node>:<item>`) | Keep the per-item checks. Archived histories include command cuts and child waits, cuts and stops from before additional passes. |

## Next review

The `@removeAfter` dates are review dates. A date alone never authorizes removal.

1. Query Temporal visibility with `ExecutionStatus = 'Running'` in each deployment. Include child workflows. Compare with `SELECT status, count(*), min(started_at) FROM workflow_run WHERE status IN ('queued','running','waiting') GROUP BY status` on the ledger.
2. Check the oldest replayable starts against deployment dates. Read marker details from retained histories. An absent marker can mean the workflow never reached the call.
3. Once no execution needs the earlier branch, keep the current path and call `Workflow.DeprecatePatch` with the same ID. Remove that call in a later release only after histories with the original marker have drained.
4. Replay the seven graph JSON histories in `tests/Aw.Sindri.Engine.Tests/Workflows/Fixtures`. Three other JSON files target the retired `RecipeWorkflow` and have no registered graph replayer.
