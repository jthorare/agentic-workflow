---
aw-doc: 1
id: judge-gate-calibration-tdd
kind: tdd
title: "Judge Gate Calibration: Transcript Replay, Wake Batching, Ask-Check & Trait Dedup"
status: draft
generated: write_packet.py
source-sha256: 2508eb3a100b69320b141dd7eeb75730025d3ebed50955b0483cf714e23fa996
repos: [jthorare/agentic-workflow]
---

# Judge Gate Calibration: Transcript Replay, Wake Batching, Ask-Check & Trait Dedup

Generated from packet.json by write_packet.py; edit the packet, not this file.

## ROI and data-analysis plan

See [tdd.html#roi](tdd.html#roi).

## Deterministic fast paths front every Judge gate

See [tdd.html#architecture](tdd.html#architecture).

## Four calibrated gates locked by an offline replay loop

See [tdd.html#design](tdd.html#design).

## Acceptance criteria

See [tdd.html#requirements](tdd.html#requirements).

## PR order and closing sweeps

See [tdd.html#prs](tdd.html#prs).

## Questions

See [tdd.html#questions](tdd.html#questions).

## Decisions

See [tdd.html#decisions](tdd.html#decisions).

## Phases

### Ph1 Sanitized transcript replay fixtures & CI confusion-matrix harness

### Ph2 wake-gate BotNoise PreRule, narrowed Urgent criteria, Batch fallback & 90s debounce

### Ph3 ask-check brief forwarding + small-diff bypass & brief-scope opt-in + >=120ch PreRule

### Ph4 trait-check Bash write guard, oxlint dedup, Edit MinProb 0.8 & block-only exit 2

### Ph5 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph6 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** The replay harness shall score all 140 sanitized fixtures across wake-gate, ask-check, brief-scope, and trait-check offline in the unit test lane and fail CI if any gate violates its precision, recall, or PreRule latency budget.
- **REQ-2** The replay fixture suite shall pass AwInputRedactor unchanged on every line so zero secrets, tokens, or customer identifiers enter version control.
- **REQ-3** When a SendMessage body matches BotNoise patterns such as planning banners or bot preview comments, wake-gate shall return drop in its deterministic PreRule without invoking a model.
- **REQ-4** When wake-gate model confidence falls below its configured threshold of 0.70, wake-gate shall fall back to batch rather than send.
- **REQ-5** When send-gate receives a non-pre-rule send decision for a recipient messaged within the last 90 seconds, send-gate shall queue the message in the session outbox and attach it on the next wake or TeammateIdle flush.
- **REQ-6** When done-gate invokes ask-check on a non-done turn, done-gate shall forward the saved session brief and working-tree diff line count in the ask-check JSON input.
- **REQ-7** When an ask-check input has 25 or fewer changed diff lines and does not match the mutating-action DenyList, ask-check shall return continue deterministically without invoking a model.
- **REQ-8** When an ask-check transcript tail proposes a concrete mutating action such as force push, PR merge, or branch deletion, ask-check shall return ask regardless of diff size.
- **REQ-9** Where setup.sh runs without the --with-scope-gate flag, setup.sh shall omit installing scope-gate hooks by default.
- **REQ-10** When a brief-scope input has a non-blank goal and acceptance criteria totaling at least 120 characters with a concrete file path, ticket key, or symbol, brief-scope shall return ready in its deterministic PreRule without invoking a model.
- **REQ-11** When trait-check receives a read-only Bash command in PostToolUse, trait-check.sh shall exit 0 immediately without spawning git or judge.
- **REQ-12** Where a trait file declares covered_by_linter for a linter configured in the target repository, CheckTraitsService shall skip that trait and record a covered-by-linter skip event.
- **REQ-13** The CheckTraitsService Edit mode shall enforce a default minimum violation probability of 0.80, matching Stop and Scan modes.
- **REQ-14** When trait-check reports only warn-severity findings in Edit mode, TraitCheckCommand shall exit 0 instead of 2 while reserving exit code 2 strictly for block-severity findings.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | `ReplayFixtures_contain_no_secrets_or_unredacted_tokens`: runs `AwInputRedactor` across all 140 fixture lines and fails if any line changes after redaction. | Ph1 |
| TP-2 | `WakeGate_replay_matrix_reports_baseline_and_enforces_recall_floor`: scores all 40 `wake-gate` archetypes and asserts 100% recall on true blockers and deterministic PreRule timing under 5 ms p95. | Ph1 |
| TP-3 | `AskCheck_replay_matrix_reports_false_interrupt_rate`: scores all 40 `ask-check` archetypes and verifies deterministic `DenyList` recall on mutating commands. | Ph1 |
| TP-4 | `BriefScope_replay_matrix_scores_ready_and_missing_archetypes`: scores all 30 `brief-scope` archetypes against `BriefScopeQuestion.Definition`. | Ph1 |
| TP-5 | `TraitCheck_replay_matrix_scores_thresholds_and_severity_exit_codes`: scores all 30 `trait-check` archetypes across `p=0.6..0.9` and records precision/recall per severity. | Ph1 |
| TP-6 | `WakeGate_bot_noise_drops_without_calling_model`: verifies `"⏳ Planning..."`, Mintlify preview updates, and Linear sync acks return `drop` via `PreRule` with zero provider calls. | Ph2 |
| TP-7 | `WakeGate_incidental_error_words_do_not_force_urgent_send`: verifies `"fixed the error and 0 tests failed"` falls through to the model rather than triggering `Urgent` PreRule. | Ph2 |
| TP-8 | `WakeGate_unsure_model_falls_back_to_batch`: verifies below-threshold confidence (`0.69 < 0.70`) settles to `batch`. | Ph2 |
| TP-9 | `SendGate_coalesces_non_urgent_sends_within_90s_and_attaches_digest_after_window`: verifies a second model-classified `send` within 90 seconds queues to `$OUTBOX_FILE` and attaches as `[queued progress, now attached]` after the window elapses. | Ph2 |
| TP-10 | `SendGate_allows_pre_rule_urgent_send_inside_debounce_window`: verifies a genuine blocker (`reasonCode == "pre-rule"`) bypasses the 90s debounce and flushes queued progress immediately. | Ph2 |
| TP-11 | `AskCheck_forwards_saved_brief_into_model_prompt`: verifies `AskCheckInput.Brief` renders under a `Saved dispatch brief:` section in `AskCheckQuestion.Prompt`. | Ph3 |
| TP-12 | `AskCheck_bypasses_model_for_trivial_small_diff_without_mutating_action`: verifies `DiffLines = 18` returns `continue` via `PreRule` with zero provider calls. | Ph3 |
| TP-13 | `AskCheck_denylist_blocks_mutating_actions_even_on_small_diff`: verifies `git push -f`, `merge the PR`, and `delete the branch` still return `ask` even when `DiffLines = 3`, while `"Should we delete the old mock later?"` is not falsely pre-blocked. | Ph3 |
| TP-14 | `BriefScope_auto_passes_concrete_briefs_over_120_chars`: verifies prompts >= 120 chars containing a file path, `#4248` ticket key, or backticked symbol return `ready` via `PreRule` with zero provider calls. | Ph3 |
| TP-15 | `Setup_skips_scope_gate_by_default_and_installs_with_flag`: dry-run test verifying `./setup.sh` omits `install-scope-gate` unless `--with-scope-gate` is passed. | Ph3 |
| TP-16 | `DoneGate_sends_brief_and_diff_lines_to_ask_check`: bash hook test verifying `done-gate.sh` reads `judge brief get` and forwards both fields on stdin to `judge ask-check`. | Ph3 |
| TP-17 | `TraitCheckHook_skips_readonly_bash_commands_without_invoking_judge`: bash hook test verifying `git status`, `cat`, `rg`, and `dotnet test` exit `0` immediately with zero `judge` calls. | Ph4 |
| TP-18 | `TraitFileParser_parses_optional_covered_by_linter_field`: unit test verifying valid `covered_by_linter: oxlint` parses cleanly and non-string values fail validation. | Ph4 |
| TP-19 | `CheckTraits_skips_oxlint_duplicated_traits_when_repo_runs_oxlint`: unit test verifying a trait marked `covered_by_linter: oxlint` is skipped with `covered-by-linter` log event when `.oxlintrc.json` exists, and still runs when absent. | Ph4 |
| TP-20 | `CheckTraits_edit_uses_0_8_min_probability_threshold`: unit test verifying `p=0.75` is logged as `reported: false` in Edit mode and `p=0.82` is reported. | Ph4 |
| TP-21 | `TraitCheckCli_exits_0_for_warn_only_findings_and_2_for_block_findings`: integration test verifying warn-only Edit findings exit `0` and block findings exit `2`. | Ph4 |
| TP-22 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph5 |
| TP-23 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph6 |
