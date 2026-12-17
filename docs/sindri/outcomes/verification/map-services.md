# Verify each requirement against the tested change

Source snapshot `46b9eed53d`. The anchors below exist today. Changes and test targets are proposed.

| Current entry | Proposed runtime responsibility |
|---|---|
| `src/Packets/Aw.Packets.Core/Kinds/Line/ProofLinks.cs:4` · `ProofLinks` | Consume linked baseline, before/after and holdout artifacts by digest. Keep older frozen packet hashes stable. |
| `src/Evidence/Aw.Evidence.Features/CheckProvenance/CheckProvenanceService.cs:18` · `Handle` | Reuse provenance checks before accepting a receipt. Verify expected fixture, producer, target revision and reviewer access independently. |
| `src/Sindri/Aw.Sindri.Features/GetWorkflowRun/GetWorkflowRunService.cs:55` · `View` | Expose the stored requirement result with its reason and evidence links. Keep execution out of the read path. |

## Callers and effects

Extend the verification step from #5222, plan positions 6–8. Freeze the approved brief, amendments, base, head, environment and check command. Run the same fixture through the canonical implementation and its callers. Compare normalized results with an approved expectation. A baseline disagreement alone cannot establish which behavior is correct.

For selected high-risk predicates, run a bounded mutation in a disposable sandbox. Confirm the unchanged target passes first. Require a meaningful assertion failure on the altered behavior. Record a survivor, invalid mutant, timeout or missing suite separately. Require a disposition on disputed equivalence. The repository supplies the test commands. The workflow stores references and counts only.

Use the records from PR 1. Recheck their version at commit and discard a superseded result. Return one result on the existing card. Use the #4912 inbox for a decision only when a person can act. PR 3 owns rendering. No second queue or automatic external writes.

## Disable

Stop new comparisons, retain proof receipts and mark incomplete requirements unverified.
