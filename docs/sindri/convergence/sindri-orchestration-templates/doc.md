---
aw-doc: 1
id: sindri-orchestration-templates-tdd
kind: tdd
title: "Sindri End-to-End Orchestration Primitives & 6 Stock Workflow Templates"
status: draft
generated: write_packet.py
source-sha256: e552f7f3ce577340aeef7bb9280c09844af2d7f6c37039c27664bb324c7ada6b
repos: [jthorare/agentic-workflow]
---

# Sindri End-to-End Orchestration Primitives & 6 Stock Workflow Templates

Generated from packet.json by write_packet.py; edit the packet, not this file.

## Productizing proven manual loops cuts human interruptions by 6x

See [tdd.html#roi](tdd.html#roi).

## Three deterministic primitives close the safety gap in Temporal

See [tdd.html#architecture](tdd.html#architecture).

## Six stock templates cover the full engineering lifecycle

See [tdd.html#design](tdd.html#design).

## Deterministic safety and catalog requirements

See [tdd.html#requirements](tdd.html#requirements).

## PR order: primitives first, three template streams in parallel, catalog last

See [tdd.html#prs](tdd.html#prs).

## Open questions for owner sign-off

See [tdd.html#questions](tdd.html#questions).

## Locked decisions

See [tdd.html#decisions](tdd.html#decisions).

## Phases

### Ph1 Deterministic gate & timer blocks (invariant_gate, command_gate, schedule_once)

### Ph2 Stock Templates Batch 1: linear-triage-to-spec-v1 & pr-babysitter-filtered-v1

### Ph3 Stock Template: campaign-coordinator-v1 (WIP-capped multi-PR loop)

### Ph4 Stock Templates Batch 2: infra-gated-apply-v1 & post-deploy-verify-v1

### Ph5 weekly-prompt-convergence-v1 + StockTemplates/CLI/UI catalog smoke checks

### Ph6 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph7 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When an invariant_gate receives malformed JSON, truncated command stdout, or an unmatched regex pattern, the engine shall route the run to the fail branch without invoking an LLM.
- **REQ-2** When a command_gate node executes with risk: "high", the engine shall require an unconsumed, non-expired apr_<ulid> approval token bound to the exact run, node, and command scope hash.
- **REQ-3** While a high-risk command_gate activity executes in Temporal, the worker shall enforce MaximumAttempts = 1 so no mutating command is ever automatically retried.
- **REQ-4** When an ask_owner node resolves with mintApprovalToken: true, the engine shall mint an approval token only if answeredBy starts with human: and shall refuse agent-session callers with SND-AUTH-002.
- **REQ-5** When a command_gate node runs in workflow test mode, GraphFence shall record a would-have-run receipt and shall execute zero child processes.
- **REQ-6** When a workflow or MCP caller invokes schedule_once, Temporal shall park on a durable timer, persist a row in scheduled_timers, and cancel cleanly if the parent run is cancelled.
- **REQ-7** When campaign-coordinator-v1 prepares a dispatch wave, the template shall cap active agents at 5, open pull requests at 7, and defer slices whose declared paths overlap active Layer-0 files.
- **REQ-8** When post-deploy-verify-v1 detects a failed metric assertion at either the +10m or +3h checkpoint, the workflow shall halt further soak timers and open a rollback ask_owner prompt.
- **REQ-9** The Sindri template catalog shall expose all six orchestration templates across GraphTemplates.All, StockTemplates.All, sindri wf create --template, MCP workflow_create, and the Avalonia UI picker with zero blocking validation findings.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | `InvariantGate_parses_terraform_plan_zero_diff_and_fails_closed_on_malformed_input`: asserts regex extraction of `0 to add, 0 to change, 0 to destroy` takes `pass`, any non-zero count takes `fail`, and truncated stdout fails closed without throwing. | Ph1 |
| TP-2 | `CommandGate_executes_at_most_once_and_rejects_reused_or_expired_approval_token`: proves a valid `apr_<ulid>` runs the command once, writes an immutable receipt to `command_gate_receipts`, and a second call with the same token returns `refused`. | Ph1 |
| TP-3 | `AskOwner_mints_approval_token_only_for_human_actor`: proves `human:cli` mints `apr_<ulid>` while `session:launch:abc` is refused with `SND-AUTH-002`. | Ph1 |
| TP-4 | `CommandGate_activity_options_enforce_MaximumAttempts_1`: asserts Temporal `GraphActivityOptions.CommandGate.RetryPolicy.MaximumAttempts == 1` and fails closed on non-zero exit with zero retries. | Ph1 |
| TP-5 | `GraphFence_records_command_gate_without_executing_process_in_test_mode`: proves `sindri wf test` records a "would have run" command receipt and executes no child process. | Ph1 |
| TP-6 | `ScheduleOnce_parks_on_Temporal_timer_and_survives_cancellation`: integration test verifying `+10m` and ISO-8601 `at` schedules park via `Workflow.DelayAsync`, record `scheduled_timers`, and mark `cancelled_at` on run cancel. | Ph1 |
| TP-7 | `Mcp_workflow_schedule_once_binds_timer_to_calling_run_and_rejects_past_timestamp`: verifies MCP tool schema validation, happy path, and `SND-GRAPH-*` error on negative duration or past timestamp. | Ph1 |
| TP-8 | `LinearTriageToSpec_validates_clean_in_draft_and_activate_modes`: validates `GraphSpec` v1 schema, single `connection_event` trigger, and all edge bindings via `GraphValidator`. | Ph2 |
| TP-9 | `LinearTriageToSpec_timeout_branch_notifies_without_publishing_spec`: proves an unanswered `ask_owner` timeout routes to `notify` and skips the Linear write `call_tool` node. | Ph2 |
| TP-10 | `PrBabysitterFiltered_invariant_gate_blocks_ready_notify_when_threads_or_ci_red`: asserts `invariant_gate` routes `{conflicts:0, unresolvedThreads:1, checksGreen:true}` to `fail`, preventing false merge-ready notifications. | Ph2 |
| TP-11 | `PrBabysitterFiltered_filter_expression_parses_with_ConditionExpression`: verifies the default author/draft filter parses cleanly through `ConnectionEventBlock.CheckConfig`. | Ph2 |
| TP-12 | `CampaignCoordinator_validates_clean_in_draft_and_activate_modes`: validates `GraphSpec` v1 structure, `for_each` / `collect` pairing, and `schedule_once` node config through `GraphValidator`. | Ph3 |
| TP-13 | `CampaignCoordinator_slot_calculator_enforces_5_agent_and_7_pr_wip_caps`: asserts 6 open PRs + 3 active agents dispatches exactly 1 slice, and 7 open PRs dispatches 0 slices. | Ph3 |
| TP-14 | `CampaignCoordinator_collision_radar_holds_overlapping_layer0_paths`: feeds two queued items touching the same path and verifies only the first enters the dispatch batch while the second stays queued with reason `layer0_collision`. | Ph3 |
| TP-15 | `CampaignCoordinator_suppresses_notify_until_50_pr_digest_or_completion`: verifies `condition` stays false at 49 merged PRs with remaining backlog and fires at 50 merged PRs or when backlog hits 0. | Ph3 |
| TP-16 | `InfraGatedApply_validates_and_requires_approval_token_on_high_risk_command_gate`: verifies `GraphValidator` rejects a mutated copy that omits `approvalToken` on the `risk: "high"` apply node. | Ph4 |
| TP-17 | `InfraGatedApply_invariant_gate_halts_on_nonzero_destroy_or_unparseable_plan`: proves `1 to destroy` or truncated plan stdout routes to `fail` and never reaches `ask_owner` or `command_gate`. | Ph4 |
| TP-18 | `InfraGatedApply_timeout_defaults_to_abort_and_preserves_label`: proves `ask_owner` timeout defaults to `abort`, skips apply, and leaves `apply-manually` intact. | Ph4 |
| TP-19 | `PostDeployVerify_runs_10m_then_3h_schedule_once_and_escalates_on_regression`: proves both durable timers exist in topological order, a `+10m` failure skips `+3h` and opens rollback `ask_owner`, and two `pass` gates emit the green receipt notification. | Ph4 |
| TP-20 | `WeeklyPromptConvergence_validates_with_local_iana_timezone_and_zero_external_connections`: asserts `schedule` uses `MachineTimezone()`, no GitHub/Linear connection is required to run local miners, and `GraphValidator` passes in `Activate` mode. | Ph5 |
| TP-21 | `WeeklyPromptConvergence_holds_skills_with_unknown_usage_or_recent_calls`: proves only skills with confirmed 0 calls over >30d and deterministic check coverage pass `invariant_gate`. | Ph5 |
| TP-22 | `StockTemplates_catalog_lists_all_nine_templates_and_passes_draft_validation`: verifies `ListWorkflowTemplatesService` returns `A`, `B`, `C` plus all 6 orchestration templates with accurate step counts and `Needs`. | Ph5 |
| TP-23 | `Cli_and_Mcp_workflow_create_instantiate_every_orchestration_template_zero_config`: integration test running `CreateWorkflowService` for all 6 template slugs and asserting `GET /sindri/workflows/{slug}` returns revision 1 with zero unexpected blocking findings. | Ph5 |
| TP-24 | `Ui_WorkflowsPageViewModel_loads_and_selects_every_orchestration_template`: unit test on `WorkflowsPageViewModel.Create` proving every template populates `SelectedChoice`, `SelectedDescription`, and auto-derives a valid `NewSlug`. | Ph5 |
| TP-25 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph6 |
| TP-26 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph7 |
