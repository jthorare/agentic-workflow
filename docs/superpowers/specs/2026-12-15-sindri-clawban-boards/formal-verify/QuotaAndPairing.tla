---- MODULE QuotaAndPairing ----
EXTENDS Naturals, FiniteSets

CONSTANTS Panes, DailyCap, WorstCase, MaxAttempts

VARIABLES
  spent,
  reserved,
  paneState,     \* "idle" | "streaming" | "aborted" | "crashed"
  leaseAlive,    \* BOOLEAN per pane (60s heartbeat)
  cacheKnown,
  codeState,     \* "active" | "consumed" | "burned"
  badAttempts,
  pairedDevices,
  revokedDevices,
  registeredWs,  \* registered device_id CancellationTokenSource BEFORE re-check
  activeSockets

vars == <<spent, reserved, paneState, leaseAlive, cacheKnown, codeState, badAttempts, pairedDevices, revokedDevices, registeredWs, activeSockets>>

RECURSIVE SumReserved(_)
SumReserved(S) ==
  IF S = {} THEN 0
  ELSE LET p == CHOOSE x \in S : TRUE
       IN reserved[p] + SumReserved(S \ {p})

TypeOK ==
  /\ spent \in 0..DailyCap
  /\ reserved \in [Panes -> 0..WorstCase]
  /\ paneState \in [Panes -> {"idle", "streaming", "aborted", "crashed"}]
  /\ leaseAlive \in [Panes -> BOOLEAN]
  /\ cacheKnown \in BOOLEAN
  /\ codeState \in {"active", "consumed", "burned"}
  /\ badAttempts \in 0..MaxAttempts
  /\ pairedDevices \subseteq {"dev1", "dev2"}
  /\ revokedDevices \subseteq {"dev1", "dev2"}
  /\ registeredWs \subseteq {"dev1", "dev2"}
  /\ activeSockets \subseteq {"dev1", "dev2"}

Init ==
  /\ spent = 0
  /\ reserved = [p \in Panes |-> 0]
  /\ paneState = [p \in Panes |-> "idle"]
  /\ leaseAlive = [p \in Panes |-> FALSE]
  /\ cacheKnown = TRUE
  /\ codeState = "active"
  /\ badAttempts = 0
  /\ pairedDevices = {}
  /\ revokedDevices = {}
  /\ registeredWs = {}
  /\ activeSockets = {}

\* Phase 1: Atomic ReserveQuotaSlot (fail-closed when cache corrupt)
Reserve(p) ==
  /\ cacheKnown = TRUE
  /\ paneState[p] = "idle"
  /\ spent + SumReserved(Panes) + WorstCase <= DailyCap
  /\ reserved' = [reserved EXCEPT ![p] = WorstCase]
  /\ paneState' = [paneState EXCEPT ![p] = "streaming"]
  /\ leaseAlive' = [leaseAlive EXCEPT ![p] = TRUE]
  /\ UNCHANGED <<spent, cacheKnown, codeState, badAttempts, pairedDevices, revokedDevices, registeredWs, activeSockets>>

\* Heartbeat refreshes lease for slow (>5 min) live streams
Heartbeat(p) ==
  /\ paneState[p] = "streaming"
  /\ leaseAlive' = [leaseAlive EXCEPT ![p] = TRUE]
  /\ UNCHANGED <<spent, reserved, paneState, cacheKnown, codeState, badAttempts, pairedDevices, revokedDevices, registeredWs, activeSockets>>

\* Lease expires (no heartbeat received for 5 min) -> must ABORT upstream stream BEFORE reclaiming
LeaseExpireAndAbort(p) ==
  /\ paneState[p] = "streaming"
  /\ leaseAlive[p] = TRUE
  /\ leaseAlive' = [leaseAlive EXCEPT ![p] = FALSE]
  /\ paneState' = [paneState EXCEPT ![p] = "aborted"]
  /\ UNCHANGED <<spent, reserved, cacheKnown, codeState, badAttempts, pairedDevices, revokedDevices, registeredWs, activeSockets>>

\* Phase 2: Reconcile actual spend (0..reserved[p]) in finally block (streaming OR aborted before reclaim)
Reconcile(p, actual) ==
  /\ paneState[p] \in {"streaming", "aborted"}
  /\ actual \in 0..reserved[p]
  /\ spent' = spent + actual
  /\ reserved' = [reserved EXCEPT ![p] = 0]
  /\ paneState' = [paneState EXCEPT ![p] = "idle"]
  /\ leaseAlive' = [leaseAlive EXCEPT ![p] = FALSE]
  /\ UNCHANGED <<cacheKnown, codeState, badAttempts, pairedDevices, revokedDevices, registeredWs, activeSockets>>

\* Pane crashes holding a reservation
PaneCrash(p) ==
  /\ paneState[p] = "streaming"
  /\ paneState' = [paneState EXCEPT ![p] = "crashed"]
  /\ leaseAlive' = [leaseAlive EXCEPT ![p] = FALSE]
  /\ UNCHANGED <<spent, reserved, cacheKnown, codeState, badAttempts, pairedDevices, revokedDevices, registeredWs, activeSockets>>

\* Reclaim ONLY after stream is crashed OR explicitly aborted (never while live streaming!)
ReclaimAbortedOrCrashed(p) ==
  /\ paneState[p] \in {"crashed", "aborted"}
  /\ leaseAlive[p] = FALSE
  /\ reserved' = [reserved EXCEPT ![p] = 0]
  /\ paneState' = [paneState EXCEPT ![p] = "idle"]
  /\ UNCHANGED <<spent, leaseAlive, cacheKnown, codeState, badAttempts, pairedDevices, revokedDevices, registeredWs, activeSockets>>

\* Corrupt UsageReadCache flips fail-closed; repair restores known state
CorruptCache ==
  /\ cacheKnown = TRUE
  /\ cacheKnown' = FALSE
  /\ UNCHANGED <<spent, reserved, paneState, leaseAlive, codeState, badAttempts, pairedDevices, revokedDevices, registeredWs, activeSockets>>

RepairCache ==
  /\ cacheKnown = FALSE
  /\ cacheKnown' = TRUE
  /\ UNCHANGED <<spent, reserved, paneState, leaseAlive, codeState, badAttempts, pairedDevices, revokedDevices, registeredWs, activeSockets>>

\* Atomic single-use QR pair-code consume
PairSuccess(d) ==
  /\ codeState = "active"
  /\ badAttempts < MaxAttempts
  /\ d \notin revokedDevices
  /\ codeState' = "consumed"
  /\ pairedDevices' = pairedDevices \cup {d}
  /\ UNCHANGED <<spent, reserved, paneState, leaseAlive, cacheKnown, badAttempts, revokedDevices, registeredWs, activeSockets>>

\* Failed pair attempt; burns code on 3rd failure
PairFail ==
  /\ codeState = "active"
  /\ badAttempts < MaxAttempts
  /\ badAttempts' = badAttempts + 1
  /\ codeState' = IF badAttempts + 1 = MaxAttempts THEN "burned" ELSE "active"
  /\ UNCHANGED <<spent, reserved, paneState, leaseAlive, cacheKnown, pairedDevices, revokedDevices, registeredWs, activeSockets>>

\* Step 1 of WS connect: register device_id CancellationTokenSource BEFORE re-checking revoked_at IS NULL
WsRegisterBeforeRecheck(d) ==
  /\ d \in pairedDevices
  /\ d \notin registeredWs
  /\ registeredWs' = registeredWs \cup {d}
  /\ UNCHANGED <<spent, reserved, paneState, leaseAlive, cacheKnown, codeState, badAttempts, pairedDevices, revokedDevices, activeSockets>>

\* Step 2 of WS connect: re-check revoked_at IS NULL; activate ONLY if still registered & not revoked
WsActivateAfterRecheck(d) ==
  /\ d \in registeredWs
  /\ d \in pairedDevices
  /\ d \notin revokedDevices
  /\ activeSockets' = activeSockets \cup {d}
  /\ UNCHANGED <<spent, reserved, paneState, leaseAlive, cacheKnown, codeState, badAttempts, pairedDevices, revokedDevices, registeredWs>>

\* Revoke device atomically marks revoked AND cancels both registeredWs AND activeSockets (zero race window!)
RevokeDevice(d) ==
  /\ d \in pairedDevices
  /\ pairedDevices' = pairedDevices \ {d}
  /\ revokedDevices' = revokedDevices \cup {d}
  /\ registeredWs' = registeredWs \ {d}
  /\ activeSockets' = activeSockets \ {d}
  /\ UNCHANGED <<spent, reserved, paneState, leaseAlive, cacheKnown, codeState, badAttempts>>

\* Stutter step so terminal states represent normal idle daemon operation (default TLC deadlock-free)
IdleTick == UNCHANGED vars

Next ==
  \/ \E p \in Panes : Reserve(p)
  \/ \E p \in Panes : Heartbeat(p)
  \/ \E p \in Panes : LeaseExpireAndAbort(p)
  \/ \E p \in Panes, a \in 0..WorstCase : Reconcile(p, a)
  \/ \E p \in Panes : PaneCrash(p)
  \/ \E p \in Panes : ReclaimAbortedOrCrashed(p)
  \/ CorruptCache
  \/ RepairCache
  \/ \E d \in {"dev1", "dev2"} : PairSuccess(d)
  \/ PairFail
  \/ \E d \in {"dev1", "dev2"} : WsRegisterBeforeRecheck(d)
  \/ \E d \in {"dev1", "dev2"} : WsActivateAfterRecheck(d)
  \/ \E d \in {"dev1", "dev2"} : RevokeDevice(d)
  \/ IdleTick

Spec == Init /\ [][Next]_vars

\* Safety Invariants
NeverExceedDailyCap == spent + SumReserved(Panes) <= DailyCap
LiveStreamAlwaysHoldsReservation == \A p \in Panes : (paneState[p] = "streaming") => (reserved[p] = WorstCase)
AtMostOnePairedPerCode == Cardinality(pairedDevices \cup revokedDevices) <= 1
BurnedCodeNeverPairs == (codeState = "burned") => (pairedDevices = {} /\ revokedDevices = {})
NoSocketWithoutPairedDevice == (activeSockets \subseteq pairedDevices) /\ (registeredWs \subseteq pairedDevices)
====
