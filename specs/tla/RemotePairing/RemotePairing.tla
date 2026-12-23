---- MODULE RemotePairing ----
\* Sindri remote access (boards PR 13, issue 5561): the pair code, the paired device and the revoke of a device that has
\* open connections. One action per real atomic step: a SQLite transaction, or one call on the in-memory registry.
EXTENDS Naturals, FiniteSets

CONSTANTS
    Devices,          \* the clients that try to pair, e.g. {"d1", "d2"}
    Conns,            \* the connections a paired device opens, e.g. {"c1", "c2"}
    RegisterFirst,    \* TRUE: register the connection, then re-check revoked_at (the design). FALSE: the planted gap
    AtomicConsume     \* TRUE: the code is consumed and the device inserted in one transaction. FALSE: the planted gap

NoDev == "none"

VARIABLES
    code,        \* the one pair code: "none" | "active" | "consumed" | "expired"
    pairPc,      \* per device, only for the non-atomic gap: "idle" | "read"
    paired,      \* devices with a paired_devices row
    revoked,     \* devices whose revoked_at is committed
    revokePc,    \* per device: "none" | "committed" | "done" (the revoke call has returned)
    pc,          \* per connection: "idle" | "looked" | "registered" | "checked" | "active" | "closed"
    dev,         \* per connection: the device its token named
    registered,  \* connections in the device registry (each holds a cancellation source)
    cancelled    \* connections whose source was cancelled

vars == <<code, pairPc, paired, revoked, revokePc, pc, dev, registered, cancelled>>

TypeOK ==
    /\ code \in {"none", "active", "consumed", "expired"}
    /\ pairPc \in [Devices -> {"idle", "read"}]
    /\ paired \subseteq Devices
    /\ revoked \subseteq paired
    /\ revokePc \in [Devices -> {"none", "committed", "done"}]
    /\ pc \in [Conns -> {"idle", "looked", "registered", "checked", "active", "closed"}]
    /\ dev \in [Conns -> Devices \cup {NoDev}]
    /\ registered \subseteq Conns
    /\ cancelled \subseteq Conns

Init ==
    /\ code = "none"
    /\ pairPc = [d \in Devices |-> "idle"]
    /\ paired = {}
    /\ revoked = {}
    /\ revokePc = [d \in Devices |-> "none"]
    /\ pc = [c \in Conns |-> "idle"]
    /\ dev = [c \in Conns |-> NoDev]
    /\ registered = {}
    /\ cancelled = {}

\* ---- the pair code ----

\* src/Sindri/Aw.Sindri.Infrastructure/Remote/SqlitePairedDeviceStore.cs Mint — the owner mints the code (one transaction)
Mint ==
    /\ code = "none"
    /\ code' = "active"
    /\ UNCHANGED <<pairPc, paired, revoked, revokePc, pc, dev, registered, cancelled>>

\* SqlitePairedDeviceStore.cs Pair — the right code: UPDATE pair_codes .. WHERE still active, and the device INSERT, one transaction
PairOk(d) ==
    /\ AtomicConsume
    /\ code = "active"
    /\ d \notin paired
    /\ code' = "consumed"
    /\ paired' = paired \cup {d}
    /\ UNCHANGED <<pairPc, revoked, revokePc, pc, dev, registered, cancelled>>

\* The gap: read "the code is active" in one statement ...
PairRead(d) ==
    /\ ~AtomicConsume
    /\ code = "active"
    /\ pairPc[d] = "idle"
    /\ d \notin paired
    /\ pairPc' = [pairPc EXCEPT ![d] = "read"]
    /\ UNCHANGED <<code, paired, revoked, revokePc, pc, dev, registered, cancelled>>

\* ... and consume it and insert the device in a later one
PairWrite(d) ==
    /\ ~AtomicConsume
    /\ pairPc[d] = "read"
    /\ pairPc' = [pairPc EXCEPT ![d] = "idle"]
    /\ code' = "consumed"
    /\ paired' = paired \cup {d}
    /\ UNCHANGED <<revoked, revokePc, pc, dev, registered, cancelled>>

\* SqlitePairedDeviceStore.cs Pair — a wrong code: the consuming UPDATE matches no row and nothing is written. There is no
\* failure count and no burn: a 128-bit code that lives 5 minutes needs none, and a burn would let any local process on the
\* host block the owner (issue 5561, a departure from pr-13.md).
PairWrong ==
    /\ code = "active"
    /\ UNCHANGED vars

\* The 5 minutes pass (expires_at is compared inside the consuming statement)
Expire ==
    /\ code = "active"
    /\ code' = "expired"
    /\ UNCHANGED <<pairPc, paired, revoked, revokePc, pc, dev, registered, cancelled>>

\* ---- a connection on RemotePort ----

\* src/Sindri/Aw.Sindri.Host/Remote/RemoteGate.cs — the token's hash names a device row (revoked or not)
Lookup(c, d) ==
    /\ pc[c] = "idle"
    /\ d \in paired
    /\ pc' = [pc EXCEPT ![c] = "looked"]
    /\ dev' = [dev EXCEPT ![c] = d]
    /\ UNCHANGED <<code, pairPc, paired, revoked, revokePc, registered, cancelled>>

\* RemoteGate.cs — register the connection's cancellation source under the device, BEFORE the re-check
Register(c) ==
    /\ RegisterFirst
    /\ pc[c] = "looked"
    /\ registered' = registered \cup {c}
    /\ pc' = [pc EXCEPT ![c] = "registered"]
    /\ UNCHANGED <<code, pairPc, paired, revoked, revokePc, dev, cancelled>>

\* RemoteGate.cs — re-read revoked_at IS NULL; only then run the request
Recheck(c) ==
    /\ RegisterFirst
    /\ pc[c] = "registered"
    /\ IF dev[c] \in revoked
         THEN /\ pc' = [pc EXCEPT ![c] = "closed"]
              /\ registered' = registered \ {c}
         ELSE /\ pc' = [pc EXCEPT ![c] = "active"]
              /\ UNCHANGED registered
    /\ UNCHANGED <<code, pairPc, paired, revoked, revokePc, dev, cancelled>>

\* The gap: check revoked_at first ...
CheckFirst(c) ==
    /\ ~RegisterFirst
    /\ pc[c] = "looked"
    /\ pc' = [pc EXCEPT ![c] = IF dev[c] \in revoked THEN "closed" ELSE "checked"]
    /\ UNCHANGED <<code, pairPc, paired, revoked, revokePc, dev, registered, cancelled>>

\* ... and register afterwards
RegisterLate(c) ==
    /\ ~RegisterFirst
    /\ pc[c] = "checked"
    /\ registered' = registered \cup {c}
    /\ pc' = [pc EXCEPT ![c] = "active"]
    /\ UNCHANGED <<code, pairPc, paired, revoked, revokePc, dev, cancelled>>

\* The request or socket ends: by itself, or because its source was cancelled
Close(c) ==
    /\ pc[c] = "active"
    /\ pc' = [pc EXCEPT ![c] = "closed"]
    /\ registered' = registered \ {c}
    /\ UNCHANGED <<code, pairPc, paired, revoked, revokePc, dev, cancelled>>

\* ---- revoke ----

\* src/Sindri/Aw.Sindri.Features/Remote/RevokeDeviceService.cs — UPDATE paired_devices SET revoked_at, committed
RevokeCommit(d) ==
    /\ d \in paired
    /\ d \notin revoked
    /\ revoked' = revoked \cup {d}
    /\ revokePc' = [revokePc EXCEPT ![d] = "committed"]
    /\ UNCHANGED <<code, pairPc, paired, pc, dev, registered, cancelled>>

\* RevokeDeviceService.cs — then cancel every source registered under the device (one call under the registry's lock)
RevokeCancel(d) ==
    /\ revokePc[d] = "committed"
    /\ cancelled' = cancelled \cup {c \in registered : dev[c] = d}
    /\ revokePc' = [revokePc EXCEPT ![d] = "done"]
    /\ UNCHANGED <<code, pairPc, paired, revoked, pc, dev, registered>>

\* Nothing left to do: stutter, so TLC reports no deadlock
Done == UNCHANGED vars

Next ==
    \/ Mint \/ PairWrong \/ Expire
    \/ \E d \in Devices : PairOk(d) \/ PairRead(d) \/ PairWrite(d) \/ RevokeCommit(d) \/ RevokeCancel(d)
    \/ \E c \in Conns : Register(c) \/ Recheck(c) \/ CheckFirst(c) \/ RegisterLate(c) \/ Close(c)
    \/ \E c \in Conns, d \in Devices : Lookup(c, d)
    \/ Done

Spec == Init /\ [][Next]_vars

\* ---- Safety ----

\* Once a revoke has returned, no connection of that device is running without a cancelled source.
NoLiveConnectionAfterRevoke ==
    \A c \in Conns : (dev[c] # NoDev /\ revokePc[dev[c]] = "done") => ~(pc[c] = "active" /\ c \notin cancelled)

\* One code pairs at most one device.
AtMostOneDevicePerCode == Cardinality(paired) <= 1

\* An expired code never pairs a device.
ExpiredCodeNeverPairs == (code = "expired") => (paired = {})

\* While the code is active the right code can pair, whatever wrong codes came before: nothing a stranger sends locks the owner out.
ActiveCodeCanPair == (AtomicConsume /\ code = "active") => (\E d \in Devices : ENABLED PairOk(d))

\* A running connection always has its source in the registry, so a revoke can find it.
ActiveIsRegistered == \A c \in Conns : pc[c] = "active" => c \in registered

\* ---- Reachability witnesses: each must be VIOLATED (gaps/Reach*.cfg) ----
NeverActive == \A c \in Conns : pc[c] # "active"
NeverCancels == cancelled = {}
NeverExpires == code # "expired"
NeverClosedByRecheck == \A c \in Conns : ~(pc[c] = "closed" /\ c \notin cancelled /\ dev[c] \in revoked /\ revokePc[dev[c]] = "committed")
====
