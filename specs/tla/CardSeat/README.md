models: src/Sindri/Aw.Sindri.Infrastructure/Launch/CardStageLaunches.cs docs/teams/linux/seams.md
# CardSeat

- **Models:** the seat of one board card (issue 6030): wake, delivery, take back, the card's Mate giving way to a step, restart. The model was written before the engine; the engine is built to it.
- **Invariants:**
  - `OneAgent`: never two agent processes on the card. `IndexHolds` is the database constraint that stands for it.
  - `NeverTypedTwice`, `NeverBoth` (a message taken back is never typed), `ConfirmedWasTyped`.
  - `OneWakePerKey`: one event key is accepted once.
- **Property:** `NothingWaitsForever`: a waiting message leaves the queue, unless an uncertain delivery or a paused row holds it until a person looks.
- **What the model asks of the engine:**
  - The partial unique index covers `starting`, `live` and `stopping` only. The reservation also has to refuse while a row is `paused` (`gaps/PausedNotCounted.cfg`).
  - Delivery marks the message in one transaction under the card's lock before it types, and take back changes a `pending` message only.
  - A dispatched message found at a restart is `uncertain`, never queued again.
  - The queue belongs to the card: a message that waits when the seat changes from the Mate to a step goes to the step.
- **Fairness:** strong fairness on dispatch, weak fairness on serve's other steps and the host's reports. None on an exit, a lost heartbeat, a restart or a person.
- **Bounds:** 2 wake requests, 3 agent starts, 1 restart, 1 lost heartbeat, 1 step that asks for the seat.
- **Witnesses:** five `gaps/*.cfg` plant one wrong design each and must fail; four `gaps/Reach*.cfg` say a state is never reached and must fail.
- **Not modelled:** more than one card (the lock and the rows are per card). A repeat of one request id (the stored answer is returned and nothing changes). `now`, `interrupt` and an open question.
- **Run:** `scripts/tlc-check.sh --witnesses specs/tla/CardSeat`
