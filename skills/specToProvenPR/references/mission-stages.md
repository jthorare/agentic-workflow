# Mission Stage Plans & Proof of Completion Hooks

When `plan/tasks.json` sits beside the input spec (a `/system-design` packet or mission plan folder), `/specToProvenPR` reads the stage graph and deterministic completion gates from it instead of inventing phases by hand.

## Step 0.5 — Lint & Stage Map

1. Lint the stage graph before starting Stage 1:
   ```bash
   python3 -I "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/system-design/scripts/lint_mission.py" "<packet-dir>" --print-stages
   ```
   If lint fails (cycle, unknown dependency, concurrent write-scope overlap, or a stage missing deterministic `proofOfCompletion.objective`), stop and report the failure (under `AW_RESULT_SKILL=specToProvenPR`, return `waiting` / `blocked`).
2. Derive `stages.md` phases, dependencies (`deps`), `writeScope`, sizes, and each stage's `proofOfCompletion` (`objective` required, `subjective` optional) directly from `plan/tasks.json` (and card paths from `plan/mission.json`).

## Step 2 — Verification Plan

Copy every `proofOfCompletion.objective` criterion from `plan/tasks.json` (or the PR card's `## Proof of Completion`) into `$STAGE_DIR/verification-plan.md` as a mandatory deterministic exit gate. List any `proofOfCompletion.subjective` items separately as human-judgment checks.

## Step 9 — Local Gates (Deterministic Finishable Proof)

Before marking the PR ready, execute every `proofOfCompletion.objective` criterion at HEAD and record its command/output (or `verification/<run-id>/pack.json` at HEAD) in `$STAGE_DIR/evidence.md`. When `proofOfCompletion.subjective` is non-empty, list those human-judgment checks explicitly in the PR body for Step 9's STOP gate; when empty, passing all objective criteria, review, and CI deterministically finishes the stage's technical proof.
