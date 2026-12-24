models: src/Sindri/Aw.Sindri.Infrastructure/Launch/CardStageLaunches.cs docs/teams/linux/seams.md
# CardSeat

- **Models:** the seat of one board card (issue 6030): wake, delivery, take back, the card's Mate giving way to a step, restart. The model was written before the engine; the engine is built to it.
- **One agent** is one start: a stage (`step` or `mate`) and the seat's number. So two Mates are two agents.
- **Invariants:**
  - `OneAgent`: never two agents on the card, counting a start that is still on its way. `IndexHolds` is the database constraint that stands for it.
  - `NeverTypedTwice`, `NeverBoth` (a message taken back is never typed), `ConfirmedWasTyped`.
  - `RightAgent`: the text reaches the start it was marked for, never a later one of the same stage.
  - `NoStrayAnswer`: only the owner's or the phone's text answers an open question.
  - `OneWakePerKey`: one event key is accepted once.
- **Properties:** `NothingWaitsForever` (a waiting message leaves the queue) and `StepGetsSeat` (a step that asks gets the seat). Each excuses what a person must look at: an uncertain delivery, a paused row, an open question.
- **What the model asks of the engine:**
  - The partial unique index covers `starting`, `live` and `stopping` only. The reservation also has to refuse while a row is `paused` (`gaps/PausedNotCounted.cfg`).
  - A lost heartbeat pauses the row. It never ends it (`gaps/LostEndsRowMate.cfg`).
  - An exit is proven when the launch has no process and no start of it can still arrive (`gaps/ProofBeforeStart.cfg`).
  - Delivery marks the message in one transaction under the card's lock before it types, and take back changes a `pending` message only.
  - Typing names the launch the message was marked for (`gaps/TypedIntoNextAgent.cfg`).
  - While a question is open, only `owner` or `phone` text is marked. Every other source waits (`gaps/QuestionAnsweredByEvent.cfg`).
  - A dispatched message is `uncertain`, never queued again, when serve restarts or the agent ends and nothing proves whether the text arrived. It goes back to `pending` only when the host refused before typing.
  - A wake is refused while a delivery is `uncertain` (`SND-WAKE-008`).
  - The queue belongs to the card: a message that waits when the seat changes from the Mate to a step goes to the step.
- **Assumption:** text is typed at the end of a turn, so a question can't open between the mark and the typing.
- **Fairness:** strong fairness on dispatch, weak fairness on serve's other steps, the host's reports and the 60 s stop of a leaving Mate. None on another exit, a lost heartbeat, a restart or a person.
- **Bounds:** 2 wake requests, 3 agent starts, 1 restart, 1 lost heartbeat, 1 step that asks for the seat.
- **Witnesses:** ten `gaps/*.cfg` plant one wrong design each and must fail; five `gaps/Reach*.cfg` say a state is never reached and must fail.
- **Not modelled:** more than one card (the lock and the rows are per card). A repeat of one request id (the stored answer is returned and nothing changes). `now` and `interrupt`. When `interrupt` is built, the proof that a turn ended must not count as the exit that frees the seat.
- **Run:** `scripts/tlc-check.sh --witnesses specs/tla/CardSeat`
