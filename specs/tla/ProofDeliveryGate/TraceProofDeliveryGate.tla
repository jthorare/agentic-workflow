---- MODULE TraceProofDeliveryGate ----
\* The bridge from a recorded run of the real code (schemas/sindri-trace.v1.schema.json) to ProofDeliveryGate. A generated module
\* extends this one, holds the records as Trace == <<[action |-> ..., state |-> [...]], ...>> and steps an index l through them:
\*   TraceInit    == l = 1 /\ Init /\ TraceMatch(Trace[1])
\*   TraceAdvance == l < Len(Trace) /\ Next /\ l' = l + 1 /\ TraceAction(Trace[l + 1]) /\ TraceMatch(Trace[l])'
\* A record's state is the state after its action, so the match is primed. Without the prime it would compare the state before the
\* step, and every trace that changes something would fail.
\* A trace fits when the invariant l < Len(Trace) FAILS: some behavior reaches the last record. The property <>(l = Len(Trace)) asks
\* more, that every behavior does. A record that leaves a part out allows several steps, and one that stops early fails a good trace.
EXTENDS ProofDeliveryGate

\* A record names only what the test could see. Each part that it names must be equal in the model; an unknown name fails the match.
Same(seen, actual) == \A k \in DOMAIN seen : k \in DOMAIN actual /\ seen[k] = actual[k]
SameCounts(seen, actual) == \A k \in DOMAIN seen : k \in DOMAIN actual /\ Same(seen[k], actual[k])
Seen == {"cardState", "liveHead", "proofStatus", "proofHead", "proofFormalOk", "cardPolicy", "policyActor", "policyPin", "ownerApprovedMerge",
         "overridePin", "overrideActor", "wakeCount", "needsYou", "boardState", "mainFormalOk", "mainWitnessOk", "mainTraceOk"}

TraceMatch(rec) ==
    LET s == rec.state
        has(name) == name \in DOMAIN s
    IN /\ DOMAIN s \subseteq Seen
       /\ has("cardState") => Same(s.cardState, cardState)
       /\ has("liveHead") => Same(s.liveHead, liveHead)
       /\ has("proofStatus") => Same(s.proofStatus, proofStatus)
       /\ has("proofHead") => Same(s.proofHead, proofHead)
       /\ has("proofFormalOk") => Same(s.proofFormalOk, proofFormalOk)
       /\ has("cardPolicy") => Same(s.cardPolicy, cardPolicy)
       /\ has("policyActor") => Same(s.policyActor, policyActor)
       /\ has("policyPin") => Same(s.policyPin, policyPin)
       /\ has("ownerApprovedMerge") => Same(s.ownerApprovedMerge, ownerApprovedMerge)
       /\ has("overridePin") => Same(s.overridePin, overridePin)
       /\ has("overrideActor") => Same(s.overrideActor, overrideActor)
       /\ has("wakeCount") => SameCounts(s.wakeCount, wakeCount)
       /\ has("needsYou") => Same(s.needsYou, needsYou)
       /\ has("boardState") => s.boardState = boardState
       /\ has("mainFormalOk") => s.mainFormalOk = mainFormalOk
       /\ has("mainWitnessOk") => s.mainWitnessOk = mainWitnessOk
       /\ has("mainTraceOk") => s.mainTraceOk = mainTraceOk

\* The action a record names is the step the model takes. Record 1 is "Init"; no later record may be.
TraceAction(rec) ==
    CASE rec.action = "PushCommit" -> \E c \in Cards, s \in Shas : PushCommit(c, s)
      [] rec.action = "RecordProof" -> \E c \in Cards : EvaluateProof(c)
      [] rec.action = "OwnerExempt" -> \E c \in Cards : SetExempt(c, "owner")
      [] rec.action = "OwnerOverride" -> \E c \in Cards : SetFormalOverride(c, "owner")
      [] rec.action = "WakeOnAssertion" -> \E c \in Cards : WakeOnAssertion(c)
      [] rec.action = "ParkAssertion" -> \E c \in Cards : ParkAssertion(c)
      [] rec.action = "ParkToolError" -> \E c \in Cards : ParkToolError(c)
      [] rec.action = "ParkExempt" -> \E c \in Cards : ParkExempt(c)
      [] rec.action = "MergeCard" -> \E c \in Cards, a \in Actors : MergeCard(c, a)
      [] rec.action = "RemoveCard" -> \E c \in Cards : RemoveCard(c)
      [] rec.action = "ReopenCard" -> boardState = "Open" /\ \E c \in Cards : ReopenCard(c)
      [] rec.action = "ReopenBoard" -> boardState = "ProvenClosed" /\ \E c \in Cards : ReopenCard(c)
      [] rec.action = "CheckMain" -> CheckMain
      [] rec.action = "CloseBoard" -> CloseBoard
      [] OTHER -> FALSE
====
