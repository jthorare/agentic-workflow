--------------------------- MODULE QuotaAndPairing ---------------------------
(***************************************************************************)
(* The billing governor's quota reservations (Boards PR 10, R5-03).        *)
(*                                                                         *)
(* Models: src/Sindri/Aw.Sindri.Core/Billing/QuotaLedger.cs                *)
(*   Reserve    a stream holds its worst-case cost before it starts; it   *)
(*              fits only while spent + held + worst <= the daily cap      *)
(*   Heartbeat  a live stream renews its lease (every 60 s in the code)   *)
(*   Expire     a lease that runs out (5 min) moves the reservation to     *)
(*              "aborting": it still holds its slot                        *)
(*   AbortDone  the caller aborted the upstream HTTP stream; only now is   *)
(*              the slot released                                          *)
(*   Finish     the stream ended on its own and settles                    *)
(*                                                                         *)
(* A settled or aborted stream counts its worst case as spent: the code    *)
(* later records the real figure, which is never higher.                   *)
(* ReclaimAfterAbort = FALSE is the rule the spec rejects: the lease runs  *)
(* out and the slot is reclaimed while the stream is still running.        *)
(***************************************************************************)
EXTENDS Naturals, FiniteSets

CONSTANTS Streams, Cap, Worst, Ttl, MaxTime, ReclaimAfterAbort

VARIABLES st, live, lease, spent, now

vars == <<st, live, lease, spent, now>>

Held(s) == st[s] \in {"held", "aborting"}
HeldCount == Cardinality({s \in Streams : Held(s)})
LiveCount == Cardinality({s \in Streams : live[s]})

TypeOK ==
    /\ st \in [Streams -> {"idle", "held", "aborting", "done"}]
    /\ live \in [Streams -> BOOLEAN]
    /\ lease \in [Streams -> 0..(MaxTime + Ttl)]
    /\ spent \in 0..(Cap + Worst * Cardinality(Streams))
    /\ now \in 0..MaxTime

Init ==
    /\ st = [s \in Streams |-> "idle"]
    /\ live = [s \in Streams |-> FALSE]
    /\ lease = [s \in Streams |-> 0]
    /\ spent = 0
    /\ now = 0

Reserve(s) ==
    /\ st[s] = "idle"
    /\ spent + Worst * HeldCount + Worst <= Cap
    /\ st' = [st EXCEPT ![s] = "held"]
    /\ live' = [live EXCEPT ![s] = TRUE]
    /\ lease' = [lease EXCEPT ![s] = now + Ttl]
    /\ UNCHANGED <<spent, now>>

Heartbeat(s) ==
    /\ st[s] = "held"
    /\ now < lease[s]
    /\ lease' = [lease EXCEPT ![s] = now + Ttl]
    /\ UNCHANGED <<st, live, spent, now>>

Finish(s) ==
    /\ st[s] = "held"
    /\ st' = [st EXCEPT ![s] = "done"]
    /\ live' = [live EXCEPT ![s] = FALSE]
    /\ spent' = spent + Worst
    /\ UNCHANGED <<lease, now>>

Expire(s) ==
    /\ st[s] = "held"
    /\ lease[s] <= now
    /\ IF ReclaimAfterAbort
          THEN /\ st' = [st EXCEPT ![s] = "aborting"]
               /\ UNCHANGED <<live, spent>>
          ELSE /\ st' = [st EXCEPT ![s] = "done"]   \* the slot is freed with the stream still running and no cost booked
               /\ UNCHANGED <<live, spent>>
    /\ UNCHANGED <<lease, now>>

AbortDone(s) ==
    /\ st[s] = "aborting"
    /\ st' = [st EXCEPT ![s] = "done"]
    /\ live' = [live EXCEPT ![s] = FALSE]
    /\ spent' = spent + Worst
    /\ UNCHANGED <<lease, now>>

Tick ==
    /\ now < MaxTime
    /\ now' = now + 1
    /\ UNCHANGED <<st, live, lease, spent>>

Next ==
    \/ \E s \in Streams : Reserve(s) \/ Heartbeat(s) \/ Finish(s) \/ Expire(s) \/ AbortDone(s)
    \/ Tick
    \/ (now = MaxTime /\ UNCHANGED vars)   \* the bounded clock ended: stay put, not a deadlock

Spec == Init /\ [][Next]_vars

\* A running stream always holds a reservation: nothing reclaims a slot under a live stream.
LiveStreamAlwaysHoldsReservation == \A s \in Streams : live[s] => Held(s)

\* What was spent plus every stream still running never passes the daily cap.
CapCoversLive == spent + Worst * LiveCount <= Cap

=============================================================================
