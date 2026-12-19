---- MODULE RemoteSwitch ----
\* Sindri remote access (issue 5561): serve's start, 'remote on' and 'remote off' each change two things, the record in the
\* ledger and the port. One action per real atomic step: a ledger write, or the moment Kestrel binds or unbinds.
EXTENDS Naturals, FiniteSets

CONSTANTS
    Offs,        \* the 'remote off' calls, e.g. {"off1", "off2"}
    Ons,         \* the 'remote on' calls, e.g. {"on1", "on2"}
    OneAtATime,  \* TRUE: each call holds the turn over both steps (the design). FALSE: the planted gap
    OffFinishes  \* TRUE: an off runs to its end when its caller hangs up (the design). FALSE: the planted gap

Start == "start"
Calls == {Start} \cup Offs \cup Ons

VARIABLES
    record,  \* what the ledger says: "on" | "off"
    port,    \* whether something listens on the remote port
    turn,    \* the call that holds the turn, or "nobody"
    pc       \* per call: "idle" | "ready" (it has the turn) | "half" (one of its two steps is done) | "done"

vars == <<record, port, turn, pc>>

TypeOK ==
    /\ record \in {"on", "off"}
    /\ port \in BOOLEAN
    /\ turn \in Calls \cup {"nobody"}
    /\ pc \in [Calls -> {"idle", "ready", "half", "done"}]

Init ==
    /\ record \in {"on", "off"}   \* what an earlier run left
    /\ port = FALSE
    /\ turn = "nobody"
    /\ pc = [c \in Calls |-> "idle"]

Take(c) ==
    /\ pc[c] = "idle"
    /\ OneAtATime => turn = "nobody"
    /\ turn' = IF OneAtATime THEN c ELSE turn
    /\ pc' = [pc EXCEPT ![c] = "ready"]
    /\ UNCHANGED <<record, port>>

End(c) ==
    /\ pc' = [pc EXCEPT ![c] = "done"]
    /\ turn' = IF OneAtATime THEN "nobody" ELSE turn

\* ---- serve's start: read the record, then open ----
StartReads ==
    /\ pc[Start] = "ready"
    /\ IF record = "on" THEN pc' = [pc EXCEPT ![Start] = "half"] /\ UNCHANGED turn ELSE End(Start)
    /\ UNCHANGED <<record, port>>

StartOpens ==
    /\ pc[Start] = "half"
    /\ port' = TRUE
    /\ End(Start)
    /\ UNCHANGED record

\* ---- 'remote off': record, then close ----
OffRecords(c) ==
    /\ pc[c] = "ready"
    /\ record' = "off"
    /\ pc' = [pc EXCEPT ![c] = "half"]
    /\ UNCHANGED <<port, turn>>

OffCloses(c) ==
    /\ pc[c] = "half"
    /\ port' = FALSE
    /\ End(c)
    /\ UNCHANGED record

OffAbandoned(c) ==   \* only the planted gap: the caller hangs up between the two steps
    /\ ~OffFinishes
    /\ pc[c] = "half"
    /\ End(c)
    /\ UNCHANGED <<record, port>>

\* ---- 'remote on': open, then record ----
OnOpens(c) ==
    /\ pc[c] = "ready"
    /\ port' = TRUE
    /\ pc' = [pc EXCEPT ![c] = "half"]
    /\ UNCHANGED <<record, turn>>

OnRecords(c) ==
    /\ pc[c] = "half"
    /\ record' = "on"
    /\ End(c)
    /\ UNCHANGED port

\* Every call ended: stutter, so TLC reports no deadlock
AllDone == (\A c \in Calls : pc[c] = "done") /\ UNCHANGED vars

Next ==
    \/ \E c \in Calls : Take(c)
    \/ StartReads \/ StartOpens
    \/ \E c \in Offs : OffRecords(c) \/ OffCloses(c) \/ OffAbandoned(c)
    \/ \E c \in Ons : OnOpens(c) \/ OnRecords(c)
    \/ AllDone

Spec == Init /\ [][Next]_vars

\* ---- Safety ----

\* No call is in the middle of its work.
Quiet == \A c \in Calls : pc[c] \in {"idle", "done"}

\* Off means that nothing listens.
OffMeansClosed == (Quiet /\ record = "off") => ~port

\* Once serve has started, on means that the port is open.
OnMeansOpen == (Quiet /\ pc[Start] = "done" /\ record = "on") => port

\* ---- Reachability witnesses: each must be VIOLATED (gaps/Reach*.cfg) ----
NeverOffDuringOpen == ~(pc[Start] = "half" /\ \E c \in Offs : pc[c] = "idle" /\ turn = Start)
NeverOnAfterOff == ~(Quiet /\ port /\ (\E c \in Offs : pc[c] = "done") /\ (\E c \in Ons : pc[c] = "done"))
====
