------------------------------ MODULE CardSeat ------------------------------
\* The seat of one board card (issue 6030; docs/teams/linux/seams.md sections 1 to 3). Every action is one atomic step of the
\* design: one ledger transaction under the card's lock, or one thing that happens outside serve (a process, typing).
EXTENDS Naturals, FiniteSets

CONSTANTS
    Msgs,           \* wake requests, one id each
    Keyed,          \* the requests that carry the same event key
    Owner,          \* the requests of the owner or the paired phone; only these may answer an open question
    Steps,          \* FALSE: no workflow step ever asks, so the card's Mate is the only agent
    MaxGen,         \* bound on agent starts
    MaxRestarts,    \* serve stops and starts again
    MaxLost,        \* heartbeats lost while the process lives
    \* each TRUE below plants one wrong design that a gaps/*.cfg must catch
    PausedIsFree,       \* a paused row does not stop a new start (the partial index alone)
    LostIsEnded,        \* a lost heartbeat counts as the end of the agent
    ProofIgnoresStart,  \* an exit counts as proven while the start is still on its way
    StepSkipsProof,     \* a step starts while the Mate's end is not proven
    TakeBackInFlight,   \* a message that is being typed can be taken back
    ResendAfterRestart, \* a restart puts a dispatched message back in the queue
    NoKeyCheck,         \* the event key is not looked at
    TypeByRole,         \* typing looks for a step or a Mate, not for the launch the message was marked for
    IgnoreQuestion      \* any text goes to an agent that waits on a question

Rows == {"step", "mate"}
Agents == Rows \X (1..MaxGen)                        \* one per start: the stage and the seat's number
Nobody == <<"none", 0>>
Indexed == {"starting", "live", "stopping"}          \* the states of the partial unique index
Held == Indexed \cup (IF PausedIsFree THEN {} ELSE {"paused"})

VARIABLES
    row,        \* row[r]: the state of the card_stage_session row of the stage
    own,        \* own[r]: the number of the start the row holds
    coming,     \* starts that were asked of the host and have no process yet
    procs,      \* the agent processes that really run
    asking,     \* the agents that wait on a question
    msg,        \* msg[m]: what the ledger says of the request
    typed,      \* typed[m]: how often its text really reached an agent
    inPane,     \* inPane[m]: this delivery attempt has typed it
    target,     \* target[m]: the start it was dispatched to
    into,       \* into[m]: the start whose pane got the text
    stray,      \* a question was answered by someone who may not
    keyUsed,    \* the event key was accepted
    keyWakes,   \* how many requests with that key were accepted
    stepWants,  \* a workflow step waits for the seat
    gen, restarts, lost

vars == <<row, own, coming, procs, asking, msg, typed, inPane, target, into, stray, keyUsed, keyWakes, stepWants, gen, restarts, lost>>

Me(r) == <<r, own[r]>>
Free == \A r \in Rows : row[r] \notin Held
Leased == \E m \in Msgs : msg[m] \in {"dispatched", "uncertain"}
Uncertain == \E m \in Msgs : msg[m] = "uncertain"
Waiting == {m \in Msgs : msg[m] = "pending"}

Init ==
    /\ row = [r \in Rows |-> "none"]
    /\ own = [r \in Rows |-> 0]
    /\ coming = {} /\ procs = {} /\ asking = {}
    /\ msg = [m \in Msgs |-> "new"]
    /\ typed = [m \in Msgs |-> 0]
    /\ inPane = [m \in Msgs |-> FALSE]
    /\ target = [m \in Msgs |-> Nobody]
    /\ into = [m \in Msgs |-> Nobody]
    /\ stray = FALSE
    /\ keyUsed = FALSE /\ keyWakes = 0
    /\ stepWants = FALSE
    /\ gen = 0 /\ restarts = 0 /\ lost = 0

\* The row is written and the host is asked, with a new number.
Reserve(r) ==
    /\ row' = [row EXCEPT ![r] = "starting"]
    /\ own' = [own EXCEPT ![r] = gen + 1]
    /\ coming' = coming \cup {<<r, gen + 1>>}
    /\ gen' = gen + 1

seatUnchanged == UNCHANGED <<row, own, coming, gen>>
msgsUnchanged == UNCHANGED <<msg, typed, inPane, target, into, stray, keyUsed, keyWakes>>

\* WakeCardAgent: refused while a delivery is uncertain (SND-WAKE-008). Else request id and event key looked at, message stored,
\* and the Mate's row reserved when nothing holds the card.
Wake(m) ==
    /\ msg[m] = "new"
    /\ IF Uncertain
       THEN /\ msg' = [msg EXCEPT ![m] = "refused"]
            /\ seatUnchanged /\ UNCHANGED <<keyUsed, keyWakes>>
       ELSE IF m \in Keyed /\ keyUsed /\ ~NoKeyCheck
       THEN /\ msg' = [msg EXCEPT ![m] = "repeat"]
            /\ seatUnchanged /\ UNCHANGED <<keyUsed, keyWakes>>
       ELSE /\ msg' = [msg EXCEPT ![m] = "pending"]
            /\ keyUsed' = (keyUsed \/ m \in Keyed)
            /\ keyWakes' = IF m \in Keyed THEN keyWakes + 1 ELSE keyWakes
            /\ IF Free /\ ~stepWants /\ gen < MaxGen THEN Reserve("mate") ELSE seatUnchanged
    /\ UNCHANGED <<procs, asking, typed, inPane, target, into, stray, stepWants, restarts, lost>>

\* A message waits and nothing holds the card (an exit, or a start that never happened): serve reserves the Mate's row again.
Revive ==
    /\ Waiting # {} /\ Free /\ ~stepWants /\ gen < MaxGen
    /\ Reserve("mate")
    /\ msgsUnchanged /\ UNCHANGED <<procs, asking, stepWants, restarts, lost>>

\* The start arrives: a process shows. It can do so long after serve gave up on it.
Spawn(a) ==
    /\ a \in coming
    /\ coming' = coming \ {a} /\ procs' = procs \cup {a}
    /\ msgsUnchanged /\ UNCHANGED <<row, own, asking, stepWants, gen, restarts, lost>>

\* The host says that the start did not happen and will not.
StartFails(a) ==
    /\ a \in coming
    /\ coming' = coming \ {a}
    /\ row' = IF own[a[1]] = a[2] /\ row[a[1]] \in {"starting", "paused"} THEN [row EXCEPT ![a[1]] = "ended"] ELSE row
    /\ msgsUnchanged /\ UNCHANGED <<own, procs, asking, stepWants, gen, restarts, lost>>

Started(r) ==
    /\ row[r] = "starting" /\ Me(r) \in procs
    /\ row' = [row EXCEPT ![r] = "live"]
    /\ msgsUnchanged /\ UNCHANGED <<own, coming, procs, asking, stepWants, gen, restarts, lost>>

\* A workflow step asks for the card.
StepAsks ==
    /\ Steps /\ ~stepWants /\ row["step"] = "none"
    /\ stepWants' = TRUE
    /\ seatUnchanged /\ msgsUnchanged /\ UNCHANGED <<procs, asking, restarts, lost>>

AskMateToLeave ==
    /\ stepWants /\ row["mate"] = "live"
    /\ row' = [row EXCEPT !["mate"] = "stopping"]
    /\ msgsUnchanged /\ UNCHANGED <<own, coming, procs, asking, stepWants, gen, restarts, lost>>

StepStarts ==
    /\ stepWants /\ gen < MaxGen
    /\ IF StepSkipsProof THEN row["step"] = "none" ELSE Free
    /\ Reserve("step") /\ stepWants' = FALSE
    /\ msgsUnchanged /\ UNCHANGED <<procs, asking, restarts, lost>>

\* The process ends (stopped, or by itself), and the host's report of the exit is the proof that frees the row. An end before the
\* start was reported is a failed start, which frees it at once.
Exit(a) ==
    /\ a \in procs
    /\ procs' = procs \ {a} /\ asking' = asking \ {a}
    /\ row' = IF own[a[1]] = a[2] /\ row[a[1]] = "starting" THEN [row EXCEPT ![a[1]] = "ended"] ELSE row
    /\ msgsUnchanged /\ UNCHANGED <<own, coming, stepWants, gen, restarts, lost>>

\* serve reads the host: the launch of the row has no process, and no start of it can still arrive.
ExitProven(r) ==
    /\ row[r] \in {"live", "stopping", "paused"} /\ Me(r) \notin procs
    /\ ProofIgnoresStart \/ Me(r) \notin coming
    /\ row' = [row EXCEPT ![r] = "ended"]
    /\ msgsUnchanged /\ UNCHANGED <<own, coming, procs, asking, stepWants, gen, restarts, lost>>

\* A lost heartbeat proves no exit.
Lost(r) ==
    /\ row[r] = "live" /\ lost < MaxLost
    /\ row' = [row EXCEPT ![r] = IF LostIsEnded THEN "ended" ELSE "paused"] /\ lost' = lost + 1
    /\ msgsUnchanged /\ UNCHANGED <<own, coming, procs, asking, stepWants, gen, restarts>>

\* The agent asks in the middle of a turn. A delivery is typed at the end of a turn, so none is on its way then.
Asks(a) ==
    /\ a \in procs /\ row[a[1]] = "live" /\ own[a[1]] = a[2] /\ a \notin asking
    /\ \A m \in Msgs : msg[m] = "dispatched" => target[m] # a
    /\ asking' = asking \cup {a}
    /\ seatUnchanged /\ msgsUnchanged /\ UNCHANGED <<procs, stepWants, restarts, lost>>

\* A person answers in the terminal or on the card.
Answers(a) ==
    /\ a \in asking
    /\ asking' = asking \ {a}
    /\ seatUnchanged /\ msgsUnchanged /\ UNCHANGED <<procs, stepWants, restarts, lost>>

\* Delivery, step 1: under the card's lock one waiting message is marked, and it holds the only lease of the card.
Dispatch(m, r) ==
    /\ msg[m] = "pending" /\ row[r] = "live" /\ ~Leased
    /\ Me(r) \notin asking \/ m \in Owner \/ IgnoreQuestion
    /\ msg' = [msg EXCEPT ![m] = "dispatched"]
    /\ target' = [target EXCEPT ![m] = Me(r)]
    /\ inPane' = [inPane EXCEPT ![m] = FALSE]
    /\ seatUnchanged /\ UNCHANGED <<procs, asking, typed, into, stray, keyUsed, keyWakes, stepWants, restarts, lost>>

\* Delivery, step 2: the text is typed, outside the lock.
Type(m) ==
    /\ msg[m] = "dispatched" /\ ~inPane[m]
    /\ \E a \in procs :
        /\ a = target[m] \/ (TypeByRole /\ a[1] = target[m][1])
        /\ into' = [into EXCEPT ![m] = a]
        /\ stray' = (stray \/ (a \in asking /\ m \notin Owner))
        /\ asking' = asking \ {a}
    /\ typed' = [typed EXCEPT ![m] = @ + 1]
    /\ inPane' = [inPane EXCEPT ![m] = TRUE]
    /\ seatUnchanged /\ UNCHANGED <<procs, msg, target, keyUsed, keyWakes, stepWants, restarts, lost>>

\* Delivery, step 3.
Confirm(m) ==
    /\ msg[m] = "dispatched" /\ inPane[m]
    /\ msg' = [msg EXCEPT ![m] = "confirmed"]
    /\ seatUnchanged /\ UNCHANGED <<procs, asking, typed, inPane, target, into, stray, keyUsed, keyWakes, stepWants, restarts, lost>>

\* The host refused before it typed anything, because the launch is gone: the message waits again.
NotTyped(m) ==
    /\ msg[m] = "dispatched" /\ ~inPane[m] /\ target[m] \notin procs
    /\ msg' = [msg EXCEPT ![m] = "pending"]
    /\ seatUnchanged /\ UNCHANGED <<procs, asking, typed, inPane, target, into, stray, keyUsed, keyWakes, stepWants, restarts, lost>>

\* The agent ended around the typing and serve can't tell whether the text arrived.
Unconfirmed(m) ==
    /\ msg[m] = "dispatched" /\ target[m] \notin procs
    /\ msg' = [msg EXCEPT ![m] = "uncertain"]
    /\ seatUnchanged /\ UNCHANGED <<procs, asking, typed, inPane, target, into, stray, keyUsed, keyWakes, stepWants, restarts, lost>>

\* POST /sindri/agents/wake/cancel, under the same lock.
TakeBack(m) ==
    /\ msg[m] \in (IF TakeBackInFlight THEN {"pending", "dispatched"} ELSE {"pending"})
    /\ msg' = [msg EXCEPT ![m] = "cancelled"]
    /\ seatUnchanged /\ UNCHANGED <<procs, asking, typed, inPane, target, into, stray, keyUsed, keyWakes, stepWants, restarts, lost>>

\* serve stops and starts again: what was in flight can't be proven either way, and a start that wasn't reported is unknown.
Restart ==
    /\ restarts < MaxRestarts /\ restarts' = restarts + 1
    /\ msg' = [m \in Msgs |-> IF msg[m] = "dispatched" THEN (IF ResendAfterRestart THEN "pending" ELSE "uncertain") ELSE msg[m]]
    /\ row' = [r \in Rows |-> IF row[r] = "starting" THEN "paused" ELSE row[r]]
    /\ UNCHANGED <<own, coming, procs, asking, typed, inPane, target, into, stray, keyUsed, keyWakes, stepWants, gen, lost>>

Next ==
    \/ \E m \in Msgs : Wake(m) \/ TakeBack(m) \/ Type(m) \/ Confirm(m) \/ NotTyped(m) \/ Unconfirmed(m)
    \/ \E m \in Msgs, r \in Rows : Dispatch(m, r)
    \/ \E r \in Rows : Started(r) \/ ExitProven(r) \/ Lost(r)
    \/ \E a \in Agents : Spawn(a) \/ StartFails(a) \/ Exit(a) \/ Asks(a) \/ Answers(a)
    \/ Revive \/ StepAsks \/ AskMateToLeave \/ StepStarts \/ Restart
    \/ UNCHANGED vars

\* The Mate that was asked to leave is stopped after 60 s.
StopsLeavingMate == \E a \in Agents : row["mate"] = "stopping" /\ a = Me("mate") /\ Exit(a)

\* Weak fairness on serve's own steps, the host's reports and the 60 s stop; none on another exit, a lost heartbeat, a restart or a person.
Fairness ==
    /\ \A m \in Msgs : WF_vars(Type(m)) /\ WF_vars(Confirm(m)) /\ WF_vars(NotTyped(m) \/ Unconfirmed(m))
    /\ \A m \in Msgs : SF_vars(\E r \in Rows : Dispatch(m, r))
    /\ \A a \in Agents : WF_vars(Spawn(a))
    /\ \A r \in Rows : WF_vars(Started(r)) /\ WF_vars(ExitProven(r))
    /\ WF_vars(Revive) /\ WF_vars(AskMateToLeave) /\ WF_vars(StepStarts) /\ WF_vars(StopsLeavingMate)

Spec == Init /\ [][Next]_vars /\ Fairness

TypeOK ==
    /\ row \in [Rows -> {"none", "starting", "live", "stopping", "paused", "ended"}]
    /\ own \in [Rows -> 0..MaxGen]
    /\ procs \subseteq Agents /\ coming \subseteq Agents /\ asking \subseteq Agents
    /\ msg \in [Msgs -> {"new", "pending", "repeat", "refused", "dispatched", "confirmed", "uncertain", "cancelled"}]

\* The database constraint.
IndexHolds == Cardinality({r \in Rows : row[r] \in Indexed}) <= 1
\* The promise it stands for: never two agents on the card, counted per start, also a start that is still on its way.
OneAgent == Cardinality(procs \cup coming) <= 1
NeverTypedTwice == \A m \in Msgs : typed[m] <= 1
NeverBoth == \A m \in Msgs : msg[m] = "cancelled" => typed[m] = 0
\* A message the ledger calls delivered did reach an agent: nothing is lost by saying it was sent.
ConfirmedWasTyped == \A m \in Msgs : msg[m] = "confirmed" => typed[m] = 1
RightAgent == \A m \in Msgs : into[m] \in {Nobody, target[m]}
NoStrayAnswer == ~stray
OneWakePerKey == keyWakes <= 1

\* A waiting message leaves the queue and a step gets the seat, unless something a person must look at holds them: an uncertain
\* delivery, a paused row or an open question. The last excuse is the model's bound on starts.
Stuck == Uncertain \/ (\E r \in Rows : row[r] = "paused") \/ asking # {} \/ gen = MaxGen
NothingWaitsForever == \A m \in Msgs : (msg[m] = "pending") ~> (msg[m] # "pending" \/ Stuck)
StepGetsSeat == stepWants ~> (~stepWants \/ Stuck)

\* Reachability: each of these says a state is never reached and must fail (gaps/Reach*.cfg).
NeverDelivered == \A m \in Msgs : msg[m] # "confirmed"
NeverCancelled == \A m \in Msgs : msg[m] # "cancelled"
NeverUncertain == \A m \in Msgs : msg[m] # "uncertain"
NeverStepAfterMate == ~(row["step"] = "live" /\ row["mate"] = "ended")
NeverAsking == asking = {}

=============================================================================
