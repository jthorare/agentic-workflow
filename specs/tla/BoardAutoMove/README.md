models: src/Sindri/Aw.Sindri.Features/Boards/BoardRunOutcomes.cs src/Sindri/Aw.Sindri.Features/Boards/BoardRunOutcomeRules.cs src/Sindri/Aw.Sindri.Features/Boards/BoardBindingDispatcher.cs src/Sindri/Aw.Sindri.Core/Boards/BoardAutoChain.cs src/Sindri/Aw.Sindri.Features/Boards/BoardCards.Gate.cs
# BoardAutoMove
Board Auto-move (issue 5567): what happens to a card when the workflow run that a column binding started for it succeeds.
Bounds: 1 card, 2 bindings in a circle (enter A, outcome B; enter B, outcome A), as many runs as the card's entries start, 1 settler, 1 binding edit, 1 crash of the settler mid-step. `Leaves.cfg` adds a third binding ("leaves A", outcome A), so one move can start two runs, with 1 write by the person. `BoardAutoMove.cfg` checks the invariants with up to 2 card writes by the person, `Liveness.cfg` the last three properties with 1. `ReviewLoop.cfg` and `ReviewLoopLiveness.cfg` give both columns a limit of 3 (`maxAutoEntries`), the loop Review <-> Address review: the invariants with 1 write by the person, the liveness properties with none. Every other cfg has the limit 1. The finish step and the pass settle one run at a time, from the read to the record, as in the code (`BoardRunPass.Settling`), and a settler that ends keeps nothing. So a second settler adds no new behavior. The person's writes take no lock, which is weaker than the code. The first run may be one an older version started. Weak fairness on the end of the runs and on the settler's steps.
- TypeOK: every variable keeps its type and range.
- AtMostOneMovePerRun: a run moves the card at most once, also when its settle step runs twice or dies between the move and the record.
- FailedRunMovesNothing: a run that failed, was cancelled or timed out moves nothing.
- OldRunMovesNothing: a run started before this fix moves nothing.
- PersonWins: no automated move follows a person's write made since the run started, also when the card is back in its column. None lands on a hands-off card.
- NoColumnTwiceInAChain: with a limit of 1, a card enters a column on its own at most once between two writes of the person.
- NeverOverTheLimit: between two writes of the person, a card enters a column on its own at most as often as the column's limit. A write of the person starts the count again.
- OneRunPerEntry: one move of the card starts each binding's workflow at most once.
- OneMovePerVersion: of the runs that one move started, at most one moves the card.
- MovedMeansNextStarted: when a run is recorded as "moved", the workflows of the columns it left and entered started, or the card changed again since.
- KeptMeansNotMoved: a run recorded as "kept" or "stopped" moved nothing.
- EverySucceededRunIsSettled: the first run, when it succeeded, gets its recorded decision.
- TheChainEnds: the circle comes to rest, also the counted one.
- EveryRoundRuns: when every run succeeds and nobody touches the card, the counted loop runs all its rounds and is then recorded as "stopped".
- QuietSuccessMoves: a run that succeeded, with nobody touching the card or the bindings, moves the card.

Gaps (`gaps/*.cfg`, each expected to fail):
- ColumnCheckOnly: with only a check of the card's column (the old `ApplyOutcome`), PersonWins breaks: the person moves the card out and back.
- NoVersionCheck: without the version check on the move, PersonWins breaks.
- OwnMoveUnknown: when a retry doesn't recognise the move of an earlier try, KeptMeansNotMoved breaks, and the next column's workflow never starts.
- NoLock: when two settlers work on one run at the same time (no `BoardRunPass.Settling`), KeptMeansNotMoved breaks: one of them moves the card, and the other records that it stayed.
- HandsOffFirst: when a hands-off card is refused before the run's own move is looked for, KeptMeansNotMoved breaks: the settler dies after the move, the person sets hands-off, and the next pass records that the card stayed.
- EnterOnly: when an automated move starts only the entered column's workflow, MovedMeansNextStarted breaks: the "leaves A" workflow never starts.
- NoChainStop: without the chain's stop, the circle goes round.
- NoCountedStop: without the chain's stop, a loop with a limit of 3 goes round a fourth time.
- EditInWindow: NOT held by the code. A binding edit that lands between the settle step's read of the binding and its move does not stop that move: the binding is not written under the card's lock.
- ReachAutoMove, ReachChainStopped, ReachKept, ReachRecoveredMove, ReachThirdRound, ReachTwoRuns: reachability, so a pass is not empty.

Left out: a change of a limit while the loop runs, two rules on one column with different limits, a move by a session or by Linear (it counts as a change of the card and as an automated entry), a lost lease, more than one card.
