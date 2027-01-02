models: src/Sindri/Aw.Sindri.Core/FixProofs/ src/Sindri/Aw.Sindri.Features/Boards/FixProofs/ src/Sindri/Aw.Sindri.Infrastructure/FixProofs/ src/Sindri/Aw.Sindri.Core/Graph/Blocks/ProofEvaluateBlock.cs src/Sindri/Aw.Sindri.Core/Graph/Templates/DeterministicProofGate.cs src/Sindri/Aw.Sindri.Features/Boards/MergeCardService.cs src/Sindri/Aw.Sindri.Features/Boards/WorkflowBoardCardMerger.cs src/Sindri/Aw.Sindri.Features/Boards/BoardCardWaker.cs src/Sindri/Aw.Sindri.Core/Boards/BoardsProjection.cs src/Sindri/Aw.Sindri.Core/Boards/BoardCardReopening.cs src/Sindri/Aw.Sindri.Core/Boards/Settings/BoardClosePolicy.cs
# ProofDeliveryGate

- **Models:** the delivery gate of a board. A card's pull request merges on a proof of its newest commit. A failed proof wakes the card's agent once per commit. Then the card asks the owner. The owner closes the board when every card and main are proven.
  - Actors: whoever pushes, the proof run, the owner, an agent's session, and the forge that merges.
- **Partly a design:** merges, proof runs and reopened cards are on main. The wake and the question after a failed proof, the exemption, the formal override, the check of main and the board's close are planned. The module marks them "planned", and the spec says what they must keep.
- **Invariants:**
  - `NoMergeWithoutCurrentProof`: a merged card has a proof of its newest commit, or the owner exempted that commit and pressed Merge.
  - `NoBoardCloseWithUnprovenCard`: a closed board has no open card and no card that merged without that.
  - `NoBoardCloseWithFailingFormal`: a board closes only when main's specs pass, its planted gaps are caught and its traces fit.
  - `AtMostOneWakePerSha`: the agent is woken once per card and commit.
  - `OwnerOnlyExemptAndOverride`: only the owner exempts a card or overrides the formal check.
  - `TypeOK` is the shape.
- **Properties:**
  - `ToolErrorNeverWakesAgent`: a card with a tool error wakes nobody. It is checked per card.
  - `ClosedBoardReopensOnNewWork`: a card that opens again opens the board in the same step.
  - `FailedCardEventuallyParksOrResolves` (`Liveness.cfg`): a failed card ends up proven, off the board, merged or with the owner.
- **Fairness:** weak fairness on the proof run, strong fairness on the wake and the question. With weak fairness alone, somebody who pushes again and again keeps the card from both forever. There is no fairness on a push, a merge or anything the owner does.
- **Bounds:** 2 cards, 2 commits per card, the owner and 1 session. Liveness runs on 1 card.
- **Witnesses:** six designs that must fail, each with one guard off, and three `Never*` reachability checks. `NeverBoardClosed` asks for merged cards, because a board without cards closes too.
- **Traces:** `TraceProofDeliveryGate.tla` compares a recorded run of the real code with this spec. A test writes the records with `TlaTraceWriter`. Their format is `schemas/sindri-trace.v1.schema.json`. A trace fits when the model can reach its last record. `scripts/tlc-check.sh` doesn't run this module.
- **Not modelled:** reviews and required checks before a merge, a merge whose answer got lost, and a proof that needs the owner's eyes for another reason than an override. A removed card loses its proof and exemption here. An archived one keeps them in the code.
- **Run:** `scripts/tlc-check.sh --witnesses specs/tla/ProofDeliveryGate`
