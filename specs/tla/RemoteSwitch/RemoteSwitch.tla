---- MODULE RemoteSwitch ----
\* Sindri remote access (issue 5561): serve's start, 'remote on' and 'remote off' each change two things, the record in the
\* ledger and the port. One action per real atomic step: a ledger write, or the moment Kestrel binds or unbinds.
EXTENDS Naturals, FiniteSets

CONSTANTS
    Offs,        \* the 'remote off' calls, e.g. {"off1", "off2"}
    Ons,         \* the 'remote on' calls, e.g. {"on1", "on2"}
    OneAtATime,  \* TRUE: each call holds the turn over both steps (the design). FALSE: the planted gap
    ClosesInTurn, \* TRUE: an off closes the port in its turn too (the design). FALSE: the planted gap, it counts on the close before its turn
    ChecksMark,  \* TRUE: a start or an on looks for an off that came in meanwhile, after it bound the port and before it takes requests again (the design). FALSE: the planted gap
    OffFinishes  \* TRUE: an off runs to its end when its caller hangs up (the design). FALSE: the planted gap

Start == "start"
Calls == {Start} \cup Offs \cup Ons

VARIABLES
    record,  \* what the ledger says: "on" | "off"
    port,    \* whether something listens on the remote port
    mark,    \* the in-memory off: while it is set the port refuses every request
    turn,    \* the call that holds the turn, or "nobody"
    pc       \* per call: "idle" | "shut" (an off closed the port while another call had the turn) | "ready" (it has the turn) | "bound" (it opened the port) | "half" (one of its two steps is done) | "done"

vars == <<record, port, turn, pc, mark>>

TypeOK ==
    /\ record \in {"on", "off"}
    /\ port \in BOOLEAN
    /\ turn \in Calls \cup {"nobody"}
    /\ pc \in [Calls -> {"idle", "shut", "ready", "bound", "half", "done"}]
    /\ mark \in BOOLEAN

Init ==
    /\ record \in {"on", "off"}   \* what an earlier run left
    /\ port = FALSE
    /\ mark = FALSE
    /\ turn = "nobody"
    /\ pc = [c \in Calls |-> "idle"]

Take(c) ==
    /\ pc[c] \in {"idle", "shut"}
    /\ OneAtATime => turn = "nobody"
    /\ turn' = IF OneAtATime THEN c ELSE turn
    /\ pc' = [pc EXCEPT ![c] = "ready"]
    /\ UNCHANGED <<record, port, mark>>

\* An off sets the mark and closes the port in one step here: the mark is set first, so in between the port is open and refuses.
Shut ==
    /\ port' = FALSE
    /\ mark' = TRUE

\* An off came in and waits for its turn.
Overtaken == ChecksMark /\ \E c \in Offs : pc[c] = "shut"

End(c) ==
    /\ pc' = [pc EXCEPT ![c] = "done"]
    /\ turn' = IF OneAtATime THEN "nobody" ELSE turn

\* ---- serve's start: read the record, then open ----
StartReads ==
    /\ pc[Start] = "ready"
    /\ IF record = "on" /\ ~mark THEN pc' = [pc EXCEPT ![Start] = "half"] /\ UNCHANGED turn ELSE End(Start)
    /\ UNCHANGED <<record, port, mark>>

StartOpens ==
    /\ pc[Start] = "half"
    /\ port' = TRUE
    /\ pc' = [pc EXCEPT ![Start] = "bound"]
    /\ UNCHANGED <<record, turn, mark>>

StartChecks ==
    /\ pc[Start] = "bound"
    /\ port' = IF Overtaken THEN FALSE ELSE port
    /\ End(Start)
    /\ UNCHANGED <<record, mark>>

\* ---- 'remote off': close, then record ----
OffShutsEarly(c) ==   \* another call has the turn and may hold it for long (a locked ledger), so the port closes now
    /\ pc[c] = "idle"
    /\ turn # "nobody"
    /\ Shut
    /\ pc' = [pc EXCEPT ![c] = "shut"]
    /\ UNCHANGED <<record, turn>>

OffCloses(c) ==
    /\ pc[c] = "ready"
    /\ IF ClosesInTurn THEN Shut ELSE UNCHANGED <<port, mark>>
    /\ pc' = [pc EXCEPT ![c] = "half"]
    /\ UNCHANGED <<record, turn>>

OffRecords(c) ==
    /\ pc[c] = "half"
    /\ record' = "off"
    /\ End(c)
    /\ UNCHANGED <<port, mark>>

OffAbandoned(c) ==   \* only the planted gap: the caller hangs up between the two steps
    /\ ~OffFinishes
    /\ pc[c] = "half"
    /\ End(c)
    /\ UNCHANGED <<record, port, mark>>

\* ---- 'remote on': open, look for an off that came in meanwhile, then record and take requests again ----
OnOpens(c) ==
    /\ pc[c] = "ready"
    /\ port' = TRUE
    /\ pc' = [pc EXCEPT ![c] = "bound"]
    /\ UNCHANGED <<record, turn, mark>>

OnChecks(c) ==
    /\ pc[c] = "bound"
    /\ IF Overtaken THEN port' = FALSE /\ End(c) ELSE pc' = [pc EXCEPT ![c] = "half"] /\ UNCHANGED <<port, turn>>
    /\ UNCHANGED <<record, mark>>

OnRecords(c) ==
    /\ pc[c] = "half"
    /\ record' = "on"
    /\ mark' = IF Overtaken THEN mark ELSE FALSE
    /\ End(c)
    /\ UNCHANGED port

\* Every call ended: stutter, so TLC reports no deadlock
AllDone == (\A c \in Calls : pc[c] = "done") /\ UNCHANGED vars

Next ==
    \/ \E c \in Calls : Take(c)
    \/ StartReads \/ StartOpens \/ StartChecks
    \/ \E c \in Offs : OffShutsEarly(c) \/ OffCloses(c) \/ OffRecords(c) \/ OffAbandoned(c)
    \/ \E c \in Ons : OnOpens(c) \/ OnChecks(c) \/ OnRecords(c)
    \/ AllDone

Spec == Init /\ [][Next]_vars

\* ---- Safety ----

\* No call is in the middle of its work.
Quiet == \A c \in Calls : pc[c] \in {"idle", "done"}

\* Off means that nothing listens.
OffMeansClosed == (Quiet /\ record = "off") => ~port

\* Once serve has started, on means that the port is open.
OnMeansOpen == (Quiet /\ pc[Start] = "done" /\ record = "on") => port /\ ~mark

\* From an off's first step to its end no request gets an answer, also while it waits for its turn.
OffRefusesAtOnce == (\E c \in Offs : pc[c] \in {"shut", "half"}) => mark

\* A port that a start or an on bound after the off came in doesn't wait for that off's turn: once the call went on, it is closed.
OvertakenCloses == \A c \in Ons : (pc[c] = "half" /\ \E o \in Offs : pc[o] = "shut") => ~port

\* ---- Reachability witnesses: each must be VIOLATED (gaps/Reach*.cfg) ----
NeverOffDuringOpen == ~(pc[Start] = "half" /\ \E c \in Offs : pc[c] = "idle" /\ turn = Start)
NeverOnAfterOff == ~(Quiet /\ port /\ (\E c \in Offs : pc[c] = "done") /\ (\E c \in Ons : pc[c] = "done"))
====
