---- MODULE ProofDeliveryGate ----
\* The delivery gate of a board: a card's pull request merges on a proof of its newest commit, a failed proof wakes the card's
\* agent once per commit, and the owner closes the board when every card and main itself is proven.
\* One action per real atomic step; above each, the code it models. "Planned" marks a step whose code is not on main yet.
EXTENDS Naturals

CONSTANTS Cards,                 \* the board's cards, e.g. {"c1", "c2"}; strings, so a recorded trace can name them
          Shas,                  \* the commits a pull request can have, e.g. {"h1", "h2"}
          Actors,                \* who calls: "owner", or "session" for an agent
          CheckHeadMatch,        \* a merge needs a proof of the live head; FALSE takes a proof of any commit
          CheckAllCardsOnClose,  \* a close looks at every card; FALSE closes over an open one
          RequireWitnessOnClose, \* a close needs every planted gap caught on main; FALSE ignores a missed one
          DedupeWakeBySha,       \* one wake per card and commit; FALSE wakes again
          EnforceOwnerAuthority, \* only the owner exempts a card or overrides the formal check; FALSE lets a session do it
          BlockToolErrorWake     \* a tool error wakes nobody; FALSE wakes the agent for it

NoSha == "none"
Nobody == "none"

VARIABLES cardState,          \* "Open", "Merged" or "Removed"
          liveHead,           \* the newest commit of the card's pull request
          proofStatus,        \* the last run's result: "None", "Proven", "AssertionFailed" or "ToolError"
          proofHead,          \* the commit that run was about; another live head makes it stale
          proofFormalOk,      \* the run found no weakened property, or the owner's override covers it
          cardPolicy,         \* "Required" or "Exempt"
          policyActor,        \* who exempted the card
          policyPin,          \* the commit the exemption is for
          ownerApprovedMerge, \* the owner pressed Merge
          overridePin,        \* the commit the formal override is for
          overrideActor,      \* who set the override
          wakeCount,          \* wakes of the card's agent, per commit; 2 stands for "2 or more"
          needsYou,           \* the card asks the owner
          boardState,         \* "Open" or "ProvenClosed"
          mainFormalOk,       \* main's specs pass
          mainWitnessOk,      \* main's planted gaps are caught
          mainTraceOk         \* main's recorded traces fit the spec

proofVars == <<proofStatus, proofHead, proofFormalOk>>
ownerVars == <<cardPolicy, policyActor, policyPin, overridePin, overrideActor>>
mainVars == <<mainFormalOk, mainWitnessOk, mainTraceOk>>
vars == <<cardState, liveHead, proofVars, ownerVars, ownerApprovedMerge, wakeCount, needsYou, boardState, mainVars>>

TypeOK ==
    /\ cardState \in [Cards -> {"Open", "Merged", "Removed"}]
    /\ liveHead \in [Cards -> Shas]
    /\ proofStatus \in [Cards -> {"None", "Proven", "AssertionFailed", "ToolError"}]
    /\ proofHead \in [Cards -> Shas \cup {NoSha}] /\ proofFormalOk \in [Cards -> BOOLEAN]
    /\ cardPolicy \in [Cards -> {"Required", "Exempt"}]
    /\ policyActor \in [Cards -> Actors \cup {Nobody}] /\ policyPin \in [Cards -> Shas \cup {NoSha}]
    /\ ownerApprovedMerge \in [Cards -> BOOLEAN]
    /\ overridePin \in [Cards -> Shas \cup {NoSha}] /\ overrideActor \in [Cards -> Actors \cup {Nobody}]
    /\ wakeCount \in [Cards -> [Shas -> 0..2]] /\ needsYou \in [Cards -> BOOLEAN]
    /\ boardState \in {"Open", "ProvenClosed"}
    /\ mainFormalOk \in BOOLEAN /\ mainWitnessOk \in BOOLEAN /\ mainTraceOk \in BOOLEAN

Init ==
    /\ cardState = [c \in Cards |-> "Open"] /\ liveHead \in [Cards -> Shas]
    /\ proofStatus = [c \in Cards |-> "None"] /\ proofHead = [c \in Cards |-> NoSha] /\ proofFormalOk = [c \in Cards |-> FALSE]
    /\ cardPolicy = [c \in Cards |-> "Required"] /\ policyActor = [c \in Cards |-> Nobody] /\ policyPin = [c \in Cards |-> NoSha]
    /\ ownerApprovedMerge = [c \in Cards |-> FALSE]
    /\ overridePin = [c \in Cards |-> NoSha] /\ overrideActor = [c \in Cards |-> Nobody]
    /\ wakeCount = [c \in Cards |-> [s \in Shas |-> 0]] /\ needsYou = [c \in Cards |-> FALSE]
    /\ boardState = "Open" /\ mainFormalOk = FALSE /\ mainWitnessOk = FALSE /\ mainTraceOk = FALSE

\* what lets a card merge, and what the board asks again at its close
ProvenNow(c) == proofStatus[c] = "Proven" /\ proofHead[c] = liveHead[c] /\ proofFormalOk[c]
ExemptNow(c) == cardPolicy[c] = "Exempt" /\ policyActor[c] = "owner" /\ policyPin[c] = liveHead[c] /\ ownerApprovedMerge[c]
Delivered(c) == cardState[c] = "Removed" \/ (cardState[c] = "Merged" /\ (ProvenNow(c) \/ ExemptNow(c)))

\* the agent, or anybody else, pushes; a force push can bring an older commit back. The proof stays as it is and is stale now
\* (FixProof.AgeAt), and so is an exemption. A formal override ends with the push, and so does the card's question.
PushCommit(c, s) ==
    /\ cardState[c] = "Open" /\ s # liveHead[c]
    /\ liveHead' = [liveHead EXCEPT ![c] = s]
    /\ needsYou' = [needsYou EXCEPT ![c] = FALSE]
    /\ overridePin' = [overridePin EXCEPT ![c] = NoSha] /\ overrideActor' = [overrideActor EXCEPT ![c] = Nobody]
    /\ UNCHANGED <<cardState, proofVars, cardPolicy, policyActor, policyPin, ownerApprovedMerge, wakeCount, boardState, mainVars>>

\* DeterministicProofRunner: the board's command and the specs run on a checkout of the head, then ProofRecorder writes one result.
\* clean is the planned anti-weakening look: a weakened property fails the run, unless an override is pinned to this head.
\* An exemption of this head skips the run.
EvaluateProof(c) ==
    /\ cardState[c] = "Open" /\ ~(cardPolicy[c] = "Exempt" /\ policyPin[c] = liveHead[c])
    /\ \E result \in {"Proven", "AssertionFailed", "ToolError"}, clean \in BOOLEAN :
        LET formal == clean \/ overridePin[c] = liveHead[c]
            status == IF result = "Proven" /\ ~formal THEN "AssertionFailed" ELSE result
        IN /\ proofStatus' = [proofStatus EXCEPT ![c] = status]
           /\ proofHead' = [proofHead EXCEPT ![c] = liveHead[c]]
           /\ proofFormalOk' = [proofFormalOk EXCEPT ![c] = (status = "Proven")]
           /\ needsYou' = [needsYou EXCEPT ![c] = @ /\ status # "Proven"]
    /\ UNCHANGED <<cardState, liveHead, ownerVars, ownerApprovedMerge, wakeCount, boardState, mainVars>>

\* OwnerCaller.RefusalUnlessOwner
MayDecide(a) == EnforceOwnerAuthority => a = "owner"

\* planned: the card's proof policy, pinned to the head the owner saw. It skips the formal check too, so an override has no use next to it.
SetExempt(c, a) ==
    /\ cardState[c] = "Open" /\ MayDecide(a)
    /\ cardPolicy' = [cardPolicy EXCEPT ![c] = "Exempt"]
    /\ policyActor' = [policyActor EXCEPT ![c] = a]
    /\ policyPin' = [policyPin EXCEPT ![c] = liveHead[c]]
    /\ overridePin' = [overridePin EXCEPT ![c] = NoSha] /\ overrideActor' = [overrideActor EXCEPT ![c] = Nobody]
    /\ UNCHANGED <<cardState, liveHead, proofVars, ownerApprovedMerge, wakeCount, needsYou, boardState, mainVars>>

\* planned: 'sindri board card formal-override', pinned to the head; the next run reads it
SetFormalOverride(c, a) ==
    /\ cardState[c] = "Open" /\ cardPolicy[c] = "Required" /\ MayDecide(a)
    /\ overridePin' = [overridePin EXCEPT ![c] = liveHead[c]]
    /\ overrideActor' = [overrideActor EXCEPT ![c] = a]
    /\ UNCHANGED <<cardState, liveHead, proofVars, cardPolicy, policyActor, policyPin, ownerApprovedMerge, wakeCount, needsYou, boardState, mainVars>>

\* planned: the proof workflow's unproven branch wakes the card's agent with the failure of the live head. Today that branch ends the
\* run (DeterministicProofGate), and BoardCardWaker wakes an agent only for red checks, conflicts and comments.
WakeOnAssertion(c) ==
    /\ cardState[c] = "Open" /\ proofHead[c] = liveHead[c]
    /\ \/ proofStatus[c] = "AssertionFailed"
       \/ proofStatus[c] = "ToolError" /\ ~BlockToolErrorWake
    /\ wakeCount[c][liveHead[c]] < IF DedupeWakeBySha THEN 1 ELSE 2
    /\ wakeCount' = [wakeCount EXCEPT ![c][liveHead[c]] = @ + 1]
    /\ UNCHANGED <<cardState, liveHead, proofVars, ownerVars, ownerApprovedMerge, needsYou, boardState, mainVars>>

\* planned: the owner is asked, at once for a tool error, and for a failed check when the agent was already woken for that commit.
\* An exempt card asks for the owner's merge. Without that, a card that failed on an older commit and is exempt now runs nothing and
\* asks nobody: no run of this head follows, so no wake and no question does.
Park(c) ==
    /\ cardState[c] = "Open" /\ ~needsYou[c]
    /\ needsYou' = [needsYou EXCEPT ![c] = TRUE]
    /\ UNCHANGED <<cardState, liveHead, proofVars, ownerVars, ownerApprovedMerge, wakeCount, boardState, mainVars>>
ParkToolError(c) == proofStatus[c] = "ToolError" /\ Park(c)
ParkAssertion(c) == proofStatus[c] = "AssertionFailed" /\ wakeCount[c][proofHead[c]] > 0 /\ Park(c)
ParkExempt(c) == cardPolicy[c] = "Exempt" /\ policyPin[c] = liveHead[c] /\ Park(c)
ParkNeedsYou(c) == ParkToolError(c) \/ ParkAssertion(c) \/ ParkExempt(c)

\* MergeCardService: the forge merges only the head it was asked for. A workflow merges a proven card by itself; an exempt card,
\* or one with an override on this head, waits for the owner's press. What was known about main is about an older main now.
MergeCard(c, a) ==
    /\ cardState[c] = "Open"
    /\ \/ /\ proofStatus[c] = "Proven" /\ proofFormalOk[c]
          /\ CheckHeadMatch => proofHead[c] = liveHead[c]
          /\ overridePin[c] = liveHead[c] => a = "owner"
       \/ cardPolicy[c] = "Exempt" /\ policyPin[c] = liveHead[c] /\ a = "owner"
    /\ cardState' = [cardState EXCEPT ![c] = "Merged"]
    /\ ownerApprovedMerge' = [ownerApprovedMerge EXCEPT ![c] = (a = "owner")]
    /\ needsYou' = [needsYou EXCEPT ![c] = FALSE]
    /\ mainFormalOk' = FALSE /\ mainWitnessOk' = FALSE /\ mainTraceOk' = FALSE
    /\ UNCHANGED <<liveHead, proofVars, ownerVars, wakeCount, boardState>>

\* the card leaves the board. Its place is free: what comes back there (ReopenCard) has no proof and
\* no decision of the owner. The wakes stay counted: the ledger forgets nothing.
RemoveCard(c) ==
    /\ cardState[c] # "Removed"
    /\ cardState' = [cardState EXCEPT ![c] = "Removed"]
    /\ proofStatus' = [proofStatus EXCEPT ![c] = "None"] /\ proofHead' = [proofHead EXCEPT ![c] = NoSha]
    /\ proofFormalOk' = [proofFormalOk EXCEPT ![c] = FALSE]
    /\ cardPolicy' = [cardPolicy EXCEPT ![c] = "Required"] /\ policyActor' = [policyActor EXCEPT ![c] = Nobody]
    /\ policyPin' = [policyPin EXCEPT ![c] = NoSha]
    /\ overridePin' = [overridePin EXCEPT ![c] = NoSha] /\ overrideActor' = [overrideActor EXCEPT ![c] = Nobody]
    /\ ownerApprovedMerge' = [ownerApprovedMerge EXCEPT ![c] = FALSE]
    /\ needsYou' = [needsYou EXCEPT ![c] = FALSE]
    /\ UNCHANGED <<liveHead, wakeCount, boardState, mainVars>>

\* BoardCardReopened after a revert on main, a move out of Done, or a new card. Planned in BoardsProjection: the same transaction
\* takes the board's close back. What was known about main counts for the close that is gone.
ReopenCard(c) ==
    /\ cardState[c] # "Open"
    /\ cardState' = [cardState EXCEPT ![c] = "Open"]
    /\ ownerApprovedMerge' = [ownerApprovedMerge EXCEPT ![c] = FALSE]
    /\ boardState' = "Open"
    /\ mainFormalOk' = FALSE /\ mainWitnessOk' = FALSE /\ mainTraceOk' = FALSE
    /\ UNCHANGED <<liveHead, proofVars, ownerVars, wakeCount, needsYou>>

\* planned: the specs, the planted gaps and the traces run on main's head; at most one of them fails. The close runs them after
\* its look at the cards, so an open card stops it before.
CheckMain ==
    /\ boardState = "Open" /\ (CheckAllCardsOnClose => \A c \in Cards : cardState[c] # "Open")
    /\ \E failed \in {"nothing", "formal", "witness", "trace"} :
        mainFormalOk' = (failed # "formal") /\ mainWitnessOk' = (failed # "witness") /\ mainTraceOk' = (failed # "trace")
    /\ UNCHANGED <<cardState, liveHead, proofVars, ownerVars, ownerApprovedMerge, wakeCount, needsYou, boardState>>

\* planned: 'sindri board close'. It reads the cards again under the lease, so the look and the close are one step.
CloseBoard ==
    /\ boardState = "Open"
    /\ CheckAllCardsOnClose => \A c \in Cards : Delivered(c)
    /\ mainFormalOk /\ mainTraceOk /\ (RequireWitnessOnClose => mainWitnessOk)
    /\ boardState' = "ProvenClosed"
    /\ UNCHANGED <<cardState, liveHead, proofVars, ownerVars, ownerApprovedMerge, wakeCount, needsYou, mainVars>>

Next ==
    \/ \E c \in Cards :
        \/ \E s \in Shas : PushCommit(c, s)
        \/ \E a \in Actors : SetExempt(c, a) \/ SetFormalOverride(c, a) \/ MergeCard(c, a)
        \/ EvaluateProof(c) \/ WakeOnAssertion(c) \/ ParkNeedsYou(c) \/ RemoveCard(c) \/ ReopenCard(c)
    \/ CheckMain \/ CloseBoard

Spec == Init /\ [][Next]_vars
\* The proof workflow runs again and again. Waking and asking are strongly fair: a push between the failed run and the wake makes
\* the wake impossible for a moment, and with weak fairness somebody who pushes forever keeps the card from ever being woken or parked.
Fairness == \A c \in Cards : WF_vars(EvaluateProof(c)) /\ SF_vars(WakeOnAssertion(c)) /\ SF_vars(ParkNeedsYou(c))
LiveSpec == Spec /\ Fairness

\* --- safety ---
NoMergeWithoutCurrentProof == \A c \in Cards : cardState[c] = "Merged" => ProvenNow(c) \/ ExemptNow(c)
NoBoardCloseWithUnprovenCard == boardState = "ProvenClosed" => \A c \in Cards : Delivered(c)
NoBoardCloseWithFailingFormal == boardState = "ProvenClosed" => mainFormalOk /\ mainWitnessOk /\ mainTraceOk
AtMostOneWakePerSha == \A c \in Cards, s \in Shas : wakeCount[c][s] <= 1
OwnerOnlyExemptAndOverride ==
    \A c \in Cards : (cardPolicy[c] = "Exempt" => policyActor[c] = "owner") /\ (overridePin[c] # NoSha => overrideActor[c] = "owner")
\* per card: another card's tool error says nothing about this card's wakes
ToolErrorNeverWakesAgent ==
    [][\A c \in Cards, s \in Shas : (proofStatus[c] = "ToolError" \/ proofStatus'[c] = "ToolError") => wakeCount'[c][s] = wakeCount[c][s]]_vars
ClosedBoardReopensOnNewWork ==
    [][(boardState = "ProvenClosed" /\ \E c \in Cards : cardState[c] # "Open" /\ cardState'[c] = "Open") => boardState' = "Open"]_vars

\* --- liveness ---
FailedCardEventuallyParksOrResolves ==
    \A c \in Cards : (cardState[c] = "Open" /\ proofStatus[c] \in {"AssertionFailed", "ToolError"})
        ~> (cardState[c] # "Open" \/ proofStatus[c] = "Proven" \/ needsYou[c])

\* --- reachability: each must fail ---
NeverMerged == \A c \in Cards : cardState[c] # "Merged"
\* asks for merged cards: a board whose cards were all removed closes too, and that would show nothing
NeverBoardClosed == ~(boardState = "ProvenClosed" /\ \A c \in Cards : cardState[c] = "Merged")
NeverNeedsYou == \A c \in Cards : ~needsYou[c]
====
