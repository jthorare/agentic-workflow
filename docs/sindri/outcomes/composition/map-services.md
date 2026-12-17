# Check contracts when workflows call each other

Source snapshot `46b9eed53d`. The anchors below exist today. Changes and test targets are proposed.

| Current entry | Proposed runtime responsibility |
|---|---|
| `src/Sindri/Aw.Sindri.Core/Graph/Validation/GraphValidator.cs:17` · `Validate` | Validate versioned inputs, required fields, unknown keys, result types and call cycles at save and activation. Recheck dynamically supplied values at execution. |
| `src/Sindri/Aw.Sindri.Core/Graph/Blocks/RunWorkflowBlock.cs:55` · `Execute` | Only dispatch compatible payloads. Preserve existing depth, cancellation and wait rules. Never inherit a parent permission. |
| `src/Sindri/Aw.Sindri.Workflows/GraphWorkflowCaller.cs:37` · `Start` | Resolve the pinned child revision and digest. Include them in the durable parent run, node and item identity check before starting a child. |
| `src/Sindri/Aw.Sindri.Core/Graph/Blocks/WorkflowResultBlock.cs:50` · `Execute` | Validate returned data before exposing it. Reject missing fields, incompatible versions and cut outputs. |

## Callers and effects

The parent passes the original card and immutable scope references into the called workflow. The child loads its own approved policy. Join the existing child by recorded run ID after a timeout. Never substitute the latest successful run. A changed contract stops dispatch and surfaces the mismatched field on the parent card.

Use the board templates from #5222 positions 13–15 as the first consumers. Return a typed result or an explicit failure. A child waiting for an owner leaves a single answerable question linked to its parent. Cancel only children owned by that call. Keep replay deterministic by using the recorded revision.

Use the records from PR 1. Recheck their version at commit and discard a superseded result. Return one result on the existing card. Use the #4912 inbox for a decision only when a person can act. PR 3 owns rendering. No second queue or automatic external writes.

## Disable

Disable typed calls, let pinned children finish and leave existing untyped graphs unchanged.
