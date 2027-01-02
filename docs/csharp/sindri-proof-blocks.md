# The `proof_evaluate` and `board_card_merge` blocks

Part of the [workflow graphs](sindri-graph.md) docs.

`ProofEvaluateBlock` and `BoardCardMergeBlock` (Core) call `IProofGatePort` and `IBoardMergePort`. The live ports are `CardProofGate` and `WorkflowBoardCardMerger` (`Features/Boards`), each in a scope of its own. Both ports are in `GraphTestBindings.Bound`. The pages are [`proof_evaluate`](../workflows/blocks/proof_evaluate.md) and [`board_card_merge`](../workflows/blocks/board_card_merge.md).

**Trust.** `WorkflowBoardCardMerger` trusts neither the node's config nor another node's output. `OwnerWorkflowAuthority` reads the run, the workflow and the newest `workflow.activated` event, and only a `human:` actor that isn't the Mate passes. `OwnerWorkflowAuthority.Asks` checks that `approvalNode` is an `ask_owner` step, so an agent's own question approves nothing. `WorkflowMergeApproval` reads the answer from the `workflow.answered` event. The workflow takes an answer just before the ledger records it, so it waits up to 10 seconds for the event. The proof is checked on the card's row under the card's lock.

**Merge.** `MergeCardService.ForWorkflow` runs the same checks as the Merge button, but never merges past a missing review. It merges only into the repository's default branch. The `board.card.merged` event says `workflowProven` or `workflowApproved`.

**Who has to act.** `ProofFailures.Of` sorts a proof's error codes into `ProofFailureKind`. Only `AssertionFailed` (`SND-PROOF-009` and `SND-PROOF-012`) wakes the card's agent. `ToolError` (`SND-PROOF-010` and `SND-PROOF-011`) asks the owner. `BoardCardWakeBlock` has no event for a broken command.

**Policy.** `BoardCardRow.ProofPolicy` is folded from `board.card.proof-policy.set`. `BoardCardProofSummary.MergeProblem` reads it before the proof, because an exempt card has none. `BoardCardExemptions.Holds` is the one rule for an exemption: the owner set it, and it names the commit. `RemoteScope` doesn't list `SetCardProofPolicy`.

**A benchmark.** `PairedBenchmarkCommand` checks out both sides, and `PairedBenchmarkEvaluator` (Core) judges the samples. `IHeavySlots.TakeExclusive` raises the barrier `heavy-exclusive.lock`. `scripts/heavy.sh` and `DirectoryHeavySlots.Take` look at it before and after they take a slot. The second look closes a race that the model in `specs/tla/HeavyExclusive` finds.

**Pictures.** `ProofPackRecorder` puts each new picture's SHA-256 in the ledger with the proof. `AcceptProofBaselineService` accepts only that picture. `FileProofBaselines` keeps it, and a run gets a copy that it can't write.
