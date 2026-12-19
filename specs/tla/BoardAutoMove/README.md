models: src/Sindri/Aw.Sindri.Features/Boards/BoardRunOutcomes.cs src/Sindri/Aw.Sindri.Features/Boards/BoardRunOutcomeRules.cs src/Sindri/Aw.Sindri.Features/Boards/BoardCards.Gate.cs
# BoardAutoMove
Board Auto-move (issue 5567): what happens to a card when the workflow run that a column binding started for it ends.
Bounds: 1 card, 1 binding (enter A, outcome B), 1 run, 2 settlers (the finish step and the pass over ended runs), up to 3 card writes by the person, 1 binding edit, up to 2 crashes of a settler mid-step, a view that lags the ledger. Weak fairness on the projector and on each settler's steps.
- TypeOK: every variable keeps its type and range.
- AtMostOneAutoMove: the automation moves the card at most once for a run, also when the settle step runs twice or dies between its move and its record.
- FailedRunMovesNothing: a run that failed, was cancelled or timed out moves nothing.
- PersonWins: the automation never moves a card the person moved or set hands-off after the run started.
- ReadEditWins: the move is made only by a settle step that read the binding at the revision the run started with.
- RecordedMoveIsReal: a recorded "moved" decision is a real move.
- QuietSuccessMoves: a run that succeeded, with nobody touching the card or the binding, ends with the card moved.
- EveryEndedRunIsSettled: every ended run gets its recorded decision.

Gaps (`gaps/*.cfg`, each expected to fail):
- ColumnCheckOnly, ColumnCheckOnlyTwice: with only a column check (the old `ApplyOutcome`), PersonWins and AtMostOneAutoMove break.
- NoVersionCheck: without the version check on the move, a lagging view breaks PersonWins.
- EditInWindow: NOT held by the code. A binding edit that lands between the settle step's read of the binding and its move does not stop the move. The binding is not written under the card's lock.
- ReachAutoMove, ReachKeptForPerson, ReachCrashAfterMove: reachability, so a pass is not empty.

Left out: a second run for the same card (a card moved back into the column starts one), the start of the next column's workflow after the move, a lost lease, more than one card.
