# Board Lifecycle Workflow Templates

Seven strictly valid single-trigger DAG workflow templates live under `templates/workflows/boards/`. Every file validates cleanly with `sindri wf validate <file> --skills skills` (zero `GRAPH-CYCLE-001` or `GRAPH-TRIGGER-001` errors).

## Templates

| Template | Trigger | Flow | Rollback |
|---|---|---|---|
| `idea-to-pr.yaml` | `manual` (board column entry binding) | `board_card` -> `hands_off` check -> `linear_move_state("In Progress")` -> `run_skill(office-hours)` -> `ask_owner` spec sign-off -> `run_skill(spec-to-proven-pr)` -> `linear_move_state("In Review")` | Pause or disable the board column binding; cards stay intact. |
| `bug-to-pr.yaml` | `manual` (board column entry binding) | Unrolled 3-round DAG (zero cycles): `board_card` -> `hands_off` check -> `linear_move_state("In Progress")` -> `run_skill(root-cause)` -> `run_skill(bug-fix-orchestrator)` -> `review_r1` / `address_r1` / `review_r2` / `address_r2` / `review_r3` -> `ask_owner` escalation if still blocking -> `linear_move_state("In Review")` | Pause or disable the binding; active sessions continue independently. |
| `pr-babysitter-core.yaml` | `workflow_call` | Shared callee for the 3 PR trigger graphs: `board_card` -> `hands_off` check -> `meta_gate_run(gate)` -> up to 2 unrolled `run_skill(address-review)` + `meta_gate_run` rounds -> `ask_owner` escalation after 2 failed rounds. | Pause `pr-babysitter-core` to halt all 3 PR babysitter triggers at once. |
| `pr-babysitter-checks.yaml` | `connection_event` (`github.pr.checks`, red) | Calls `run_workflow(pr-babysitter-core)` with `eventKind: ci_failed`. | Pause the workflow. |
| `pr-babysitter-reviews.yaml` | `connection_event` (`github.pr.comment`) | Calls `run_workflow(pr-babysitter-core)` with `eventKind: review_comment` for comments from GitHub logins pinned in `profile.yaml`'s `boards.babysitter.allowedReviewers`. | Pause the workflow or clear `boards.babysitter.allowedReviewers`. |
| `pr-babysitter-conflicts.yaml` | `connection_event` (`github.pr.conflict`) | Calls `run_workflow(pr-babysitter-core)` with `eventKind: merge_conflict`. | Pause the workflow. |
| `pr-auto-settle.yaml` | `connection_event` (`github.pr.merged`) | `meta_gate_run(check)` (passes through `no_team` when no `aw-meta` team gates the repo) -> `board_settle` by pull request (non-forced worktree cleanup + move to final column) -> `linear_move_state("Done")` when the settled card has a Linear issue. A merge with no card ends after `board_settle`. | Pause the workflow; cards remain settleable by hand. |

## Guardrails

- **Hands-off bypass (`SND-BOARD-003`)**: Every template reads `board_card` and halts before running skills or writing when `handsOff` is `true`. Server-side `ICardAutomationGate` and `PrBabysitterGuard` also refuse writes and dispatches on `hands_off` cards.
- **Reviewer allowlist (`boards.babysitter.allowedReviewers`)**: `pr-babysitter-reviews.yaml` only dispatches automated fixes for commenters pinned in `profile.yaml` under `boards.babysitter.allowedReviewers`. When the list is absent or empty, comment automation fails closed and ignores the comment (`SND-BOARD-007`).
- **Push approval gates**: `run_skill` nodes whose `block.yaml` declares `pushes: true` (`spec-to-proven-pr`, `bug-fix-orchestrator`, `address-review`) require an owner-activated revision (`RunSkillStartGuard`); draft edits can never inherit push or Linear write permissions.
- **`aw-meta` gate delegation**: `pr-babysitter-core.yaml` and `pr-auto-settle.yaml` call `meta_gate_run`. When no `aw-meta` team gates the repo, the node leaves on `no_team` so repos without `aw-meta` continue smoothly.

## Validating locally

```bash
for f in templates/workflows/boards/*.yaml; do
  sindri wf validate "$f" --skills skills --json
done
```
