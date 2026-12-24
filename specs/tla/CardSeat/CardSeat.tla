------------------------------ MODULE CardSeat ------------------------------
\* The seat of one board card (issue 6030; docs/teams/linux/seams.md sections 1 to 3). Every action is one atomic step of the
\* design: one ledger transaction under the card's lock, or one thing that happens outside serve (a process, typing).
EXTENDS Naturals, FiniteSets

CONSTANTS
    Msgs,           \* wake requests, one id each
    Keyed,          \* the requests that carry the same event key
    MaxGen,         \* bound on agent starts
    MaxRestarts,    \* serve stops and starts again
    MaxLost,        \* heartbeats lost while the process lives
    \* each TRUE below plants one wrong design that a gaps/*.cfg must catch
    PausedIsFree,       \* a paused row does not stop a new start (the partial index alone)
    StepSkipsProof,     \* a step starts while the Mate's end is not proven
    TakeBackInFlight,   \* a message that is being typed can be taken back
    ResendAfterRestart, \* a restart puts a dispatched message back in the queue
    NoKeyCheck          \* the event key is not looked at

Rows == {"step", "mate"}
Indexed == {"starting", "live", "stopping"}          \* the states of the partial unique index
Held == Indexed \cup (IF PausedIsFree THEN {} ELSE {"paused"})

VARIABLES
    row,        \* row[r]: the card_stage_session row of the stage
    procs,      \* the agent processes that really run
    msg,        \* msg[m]: what the ledger says of the request
    typed,      \* typed[m]: how often its text really reached an agent
    inPane,     \* inPane[m]: this delivery attempt has typed it
    target,     \* target[m]: the row it was dispatched to
    keyUsed,    \* the event key was accepted
    keyWakes,   \* how many requests with that key were accepted
    stepWants,  \* a workflow step waits for the seat
    gen, restarts, lost

vars == <<row, procs, msg, typed, inPane, target, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

Free == \A r \in Rows : row[r] \notin Held
Active(r) == row[r] \in Held
Leased == \E m \in Msgs : msg[m] \in {"dispatched", "uncertain"}
Waiting == {m \in Msgs : msg[m] = "pending"}

Init ==
    /\ row = [r \in Rows |-> "none"]
    /\ procs = {}
    /\ msg = [m \in Msgs |-> "new"]
    /\ typed = [m \in Msgs |-> 0]
    /\ inPane = [m \in Msgs |-> FALSE]
    /\ target = [m \in Msgs |-> "none"]
    /\ keyUsed = FALSE /\ keyWakes = 0
    /\ stepWants = FALSE
    /\ gen = 0 /\ restarts = 0 /\ lost = 0

\* WakeCardAgent: request id and event key looked at, message stored, and the Mate's row reserved when nothing holds the card.
Wake(m) ==
    /\ msg[m] = "new"
    /\ IF m \in Keyed /\ keyUsed /\ ~NoKeyCheck
       THEN /\ msg' = [msg EXCEPT ![m] = "repeat"]
            /\ UNCHANGED <<row, keyUsed, keyWakes, gen>>
       ELSE /\ msg' = [msg EXCEPT ![m] = "pending"]
            /\ keyUsed' = (keyUsed \/ m \in Keyed)
            /\ keyWakes' = IF m \in Keyed THEN keyWakes + 1 ELSE keyWakes
            /\ IF Free /\ ~stepWants /\ gen < MaxGen
               THEN row' = [row EXCEPT !["mate"] = "starting"] /\ gen' = gen + 1
               ELSE UNCHANGED <<row, gen>>
    /\ UNCHANGED <<procs, typed, inPane, target, stepWants, restarts, lost>>

\* A message waits and nothing holds the card (an exit, or a start that never happened): serve reserves the Mate's row again.
Revive ==
    /\ Waiting # {} /\ Free /\ ~stepWants /\ gen < MaxGen
    /\ row' = [row EXCEPT !["mate"] = "starting"] /\ gen' = gen + 1
    /\ UNCHANGED <<procs, msg, typed, inPane, target, keyUsed, keyWakes, stepWants, restarts, lost>>

\* The host starts the process of a reserved row, then reports it.
Spawn(r) ==
    /\ row[r] = "starting" /\ r \notin procs
    /\ procs' = procs \cup {r}
    /\ UNCHANGED <<row, msg, typed, inPane, target, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

Started(r) ==
    /\ row[r] = "starting" /\ r \in procs
    /\ row' = [row EXCEPT ![r] = "live"]
    /\ UNCHANGED <<procs, msg, typed, inPane, target, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

\* A workflow step asks for the card.
StepAsks ==
    /\ ~stepWants /\ row["step"] = "none"
    /\ stepWants' = TRUE
    /\ UNCHANGED <<row, procs, msg, typed, inPane, target, keyUsed, keyWakes, gen, restarts, lost>>

AskMateToLeave ==
    /\ stepWants /\ row["mate"] = "live"
    /\ row' = [row EXCEPT !["mate"] = "stopping"]
    /\ UNCHANGED <<procs, msg, typed, inPane, target, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

StepStarts ==
    /\ stepWants /\ gen < MaxGen
    /\ IF StepSkipsProof THEN row["step"] = "none" ELSE Free
    /\ row' = [row EXCEPT !["step"] = "starting"]
    /\ gen' = gen + 1 /\ stepWants' = FALSE
    /\ UNCHANGED <<procs, msg, typed, inPane, target, keyUsed, keyWakes, restarts, lost>>

\* The process ends (stopped, or by itself), and the host's report of the exit is the proof that frees the row. An end before the
\* start was reported is a failed start, which frees it at once.
Exit(r) ==
    /\ r \in procs
    /\ procs' = procs \ {r}
    /\ row' = IF row[r] = "starting" THEN [row EXCEPT ![r] = "ended"] ELSE row
    /\ UNCHANGED <<msg, typed, inPane, target, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

ExitProven(r) ==
    /\ r \notin procs /\ row[r] \in {"live", "stopping", "paused"}
    /\ row' = [row EXCEPT ![r] = "ended"]
    /\ UNCHANGED <<procs, msg, typed, inPane, target, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

\* A lost heartbeat proves no exit.
Lost(r) ==
    /\ row[r] = "live" /\ lost < MaxLost
    /\ row' = [row EXCEPT ![r] = "paused"] /\ lost' = lost + 1
    /\ UNCHANGED <<procs, msg, typed, inPane, target, keyUsed, keyWakes, stepWants, gen, restarts>>

\* Delivery, step 1: under the card's lock one waiting message is marked, and it holds the only lease of the card.
Dispatch(m, r) ==
    /\ msg[m] = "pending" /\ row[r] = "live" /\ ~Leased
    /\ msg' = [msg EXCEPT ![m] = "dispatched"]
    /\ target' = [target EXCEPT ![m] = r]
    /\ inPane' = [inPane EXCEPT ![m] = FALSE]
    /\ UNCHANGED <<row, procs, typed, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

\* Delivery, step 2: the text is typed, outside the lock.
Type(m) ==
    /\ msg[m] = "dispatched" /\ ~inPane[m] /\ target[m] \in procs
    /\ typed' = [typed EXCEPT ![m] = @ + 1]
    /\ inPane' = [inPane EXCEPT ![m] = TRUE]
    /\ UNCHANGED <<row, procs, msg, target, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

\* Delivery, step 3.
Confirm(m) ==
    /\ msg[m] = "dispatched" /\ inPane[m]
    /\ msg' = [msg EXCEPT ![m] = "confirmed"]
    /\ UNCHANGED <<row, procs, typed, inPane, target, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

\* The agent ended before the text reached it: nothing was typed, and the message waits again.
NotTyped(m) ==
    /\ msg[m] = "dispatched" /\ ~inPane[m] /\ target[m] \notin procs
    /\ msg' = [msg EXCEPT ![m] = "pending"]
    /\ UNCHANGED <<row, procs, typed, inPane, target, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

\* POST /sindri/agents/wake/cancel, under the same lock.
TakeBack(m) ==
    /\ msg[m] \in (IF TakeBackInFlight THEN {"pending", "dispatched"} ELSE {"pending"})
    /\ msg' = [msg EXCEPT ![m] = "cancelled"]
    /\ UNCHANGED <<row, procs, typed, inPane, target, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

\* serve stops and starts again: what was in flight can't be proven either way, and a start that wasn't reported is unknown.
Restart ==
    /\ restarts < MaxRestarts /\ restarts' = restarts + 1
    /\ msg' = [m \in Msgs |-> IF msg[m] = "dispatched" THEN (IF ResendAfterRestart THEN "pending" ELSE "uncertain") ELSE msg[m]]
    /\ row' = [r \in Rows |-> IF row[r] = "starting" THEN "paused" ELSE row[r]]
    /\ UNCHANGED <<procs, typed, inPane, target, keyUsed, keyWakes, stepWants, gen, lost>>

Next ==
    \/ \E m \in Msgs : Wake(m) \/ TakeBack(m) \/ Type(m) \/ Confirm(m) \/ NotTyped(m)
    \/ \E m \in Msgs, r \in Rows : Dispatch(m, r)
    \/ \E r \in Rows : Spawn(r) \/ Started(r) \/ Exit(r) \/ ExitProven(r) \/ Lost(r)
    \/ Revive \/ StepAsks \/ AskMateToLeave \/ StepStarts \/ Restart
    \/ UNCHANGED vars

\* Weak fairness on serve's own steps and the host's reports; none on an exit, a lost heartbeat, a restart or a person.
Fairness ==
    /\ \A m \in Msgs : WF_vars(Type(m)) /\ WF_vars(Confirm(m)) /\ WF_vars(NotTyped(m))
    /\ \A m \in Msgs : SF_vars(\E r \in Rows : Dispatch(m, r))
    /\ \A r \in Rows : WF_vars(Spawn(r)) /\ WF_vars(Started(r)) /\ WF_vars(ExitProven(r))
    /\ WF_vars(Revive)

Spec == Init /\ [][Next]_vars /\ Fairness

TypeOK ==
    /\ row \in [Rows -> {"none", "starting", "live", "stopping", "paused", "ended"}]
    /\ procs \subseteq Rows
    /\ msg \in [Msgs -> {"new", "pending", "repeat", "dispatched", "confirmed", "uncertain", "cancelled"}]

\* The database constraint.
IndexHolds == Cardinality({r \in Rows : row[r] \in Indexed}) <= 1
\* The promise it stands for: never two agent processes on the card.
OneAgent == Cardinality(procs) <= 1
NeverTypedTwice == \A m \in Msgs : typed[m] <= 1
NeverBoth == \A m \in Msgs : msg[m] = "cancelled" => typed[m] = 0
\* A message the ledger calls delivered did reach an agent: nothing is lost by saying it was sent.
ConfirmedWasTyped == \A m \in Msgs : msg[m] = "confirmed" => typed[m] = 1
OneWakePerKey == keyWakes <= 1

\* A waiting message leaves the queue, unless something a person must look at holds it: an uncertain delivery or a paused row,
\* or the model's bound on starts.
Stuck == (\E m \in Msgs : msg[m] = "uncertain") \/ (\E r \in Rows : row[r] = "paused") \/ gen = MaxGen
NothingWaitsForever == \A m \in Msgs : (msg[m] = "pending") ~> (msg[m] # "pending" \/ Stuck \/ stepWants)

\* Reachability: each of these says a state is never reached and must fail (gaps/Reach*.cfg).
NeverDelivered == \A m \in Msgs : msg[m] # "confirmed"
NeverCancelled == \A m \in Msgs : msg[m] # "cancelled"
NeverUncertain == \A m \in Msgs : msg[m] # "uncertain"
NeverStepAfterMate == ~(row["step"] = "live" /\ row["mate"] = "ended")

=============================================================================
