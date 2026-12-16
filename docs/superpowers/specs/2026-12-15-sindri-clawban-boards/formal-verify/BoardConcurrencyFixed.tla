---- MODULE BoardConcurrencyFixed ----
EXTENDS Naturals

VARIABLES
    handsOff,
    cardLock,
    linearState,
    movedWhileHandsOff,
    agentLaunchedWhileHandsOff,
    movePc,
    babysitPc,
    ownerFlagsPc,
    wfAskPc,
    triageState,
    triagePc,
    ownerReopenPc

vars == <<
    handsOff, cardLock, linearState, movedWhileHandsOff, agentLaunchedWhileHandsOff,
    movePc, babysitPc, ownerFlagsPc,
    wfAskPc, triageState, triagePc, ownerReopenPc
>>

TypeOK ==
    /\ handsOff \in BOOLEAN
    /\ cardLock \in {"free", "move", "babysit"}
    /\ linearState \in {"todo", "in_progress", "in_review"}
    /\ movedWhileHandsOff \in BOOLEAN
    /\ agentLaunchedWhileHandsOff \in BOOLEAN
    /\ movePc \in {"idle", "checked", "done"}
    /\ babysitPc \in {"idle", "checked", "done"}
    /\ ownerFlagsPc \in {"idle", "set"}
    /\ wfAskPc \in {"waiting", "completed"}
    /\ triageState \in {"open", "settled", "held"}
    /\ triagePc \in {"idle", "decided", "done"}
    /\ ownerReopenPc \in {"idle", "reopened"}

Init ==
    /\ handsOff = FALSE
    /\ cardLock = "free"
    /\ linearState = "todo"
    /\ movedWhileHandsOff = FALSE
    /\ agentLaunchedWhileHandsOff = FALSE
    /\ movePc = "idle"
    /\ babysitPc = "idle"
    /\ ownerFlagsPc = "idle"
    /\ wfAskPc = "waiting"
    /\ triageState = "open"
    /\ triagePc = "idle"
    /\ ownerReopenPc = "idle"

\* Fix 1: per-card lease/gate serializes SetCardFlags against in-flight MoveApply & BabysitLaunch
MoveCheck ==
    /\ movePc = "idle"
    /\ cardLock = "free"
    /\ handsOff = FALSE
    /\ cardLock' = "move"
    /\ movePc' = "checked"
    /\ UNCHANGED <<handsOff, linearState, movedWhileHandsOff, agentLaunchedWhileHandsOff,
                   babysitPc, ownerFlagsPc, wfAskPc, triageState, triagePc, ownerReopenPc>>

MoveApply ==
    /\ movePc = "checked"
    /\ cardLock = "move"
    /\ linearState' = "in_review"
    /\ movedWhileHandsOff' = (movedWhileHandsOff \/ handsOff)
    /\ cardLock' = "free"
    /\ movePc' = "done"
    /\ UNCHANGED <<handsOff, agentLaunchedWhileHandsOff, babysitPc, ownerFlagsPc,
                   wfAskPc, triageState, triagePc, ownerReopenPc>>

BabysitCheck ==
    /\ babysitPc = "idle"
    /\ cardLock = "free"
    /\ handsOff = FALSE
    /\ cardLock' = "babysit"
    /\ babysitPc' = "checked"
    /\ UNCHANGED <<handsOff, linearState, movedWhileHandsOff, agentLaunchedWhileHandsOff,
                   movePc, ownerFlagsPc, wfAskPc, triageState, triagePc, ownerReopenPc>>

BabysitLaunch ==
    /\ babysitPc = "checked"
    /\ cardLock = "babysit"
    /\ agentLaunchedWhileHandsOff' = (agentLaunchedWhileHandsOff \/ handsOff)
    /\ cardLock' = "free"
    /\ babysitPc' = "done"
    /\ UNCHANGED <<handsOff, linearState, movedWhileHandsOff, movePc, ownerFlagsPc,
                   wfAskPc, triageState, triagePc, ownerReopenPc>>

\* SetCardFlags acquires the same per-card gate (waits for in-flight mutation or cancels run before returning)
OwnerEnableHandsOff ==
    /\ ownerFlagsPc = "idle"
    /\ cardLock = "free"
    /\ handsOff' = TRUE
    /\ ownerFlagsPc' = "set"
    /\ UNCHANGED <<cardLock, linearState, movedWhileHandsOff, agentLaunchedWhileHandsOff,
                   movePc, babysitPc, wfAskPc, triageState, triagePc, ownerReopenPc>>

\* Fix 2: inbox-triage can hold (while wfAskPc remains waiting) OR settle (irreversible on ask_owner)
TriageDecide ==
    /\ triagePc = "idle"
    /\ triageState = "open"
    /\ triagePc' = "decided"
    /\ UNCHANGED <<handsOff, cardLock, linearState, movedWhileHandsOff, agentLaunchedWhileHandsOff,
                   movePc, babysitPc, ownerFlagsPc, wfAskPc, triageState, ownerReopenPc>>

TriageHold ==
    /\ triagePc = "decided"
    /\ wfAskPc = "waiting"
    /\ triageState' = "held"
    /\ triagePc' = "done"
    /\ UNCHANGED <<handsOff, cardLock, linearState, movedWhileHandsOff, agentLaunchedWhileHandsOff,
                   movePc, babysitPc, ownerFlagsPc, wfAskPc, ownerReopenPc>>

TriageSettle ==
    /\ triagePc = "decided"
    /\ wfAskPc = "waiting"
    /\ wfAskPc' = "completed"
    /\ triageState' = "settled"
    /\ triagePc' = "done"
    /\ UNCHANGED <<handsOff, cardLock, linearState, movedWhileHandsOff, agentLaunchedWhileHandsOff,
                   movePc, babysitPc, ownerFlagsPc, ownerReopenPc>>

\* Reopen only allowed when held (wfAskPc still waiting); settled rows must trigger a workflow rerun, not restore a closed ask_owner
OwnerReopenHeld ==
    /\ ownerReopenPc = "idle"
    /\ triageState = "held"
    /\ triageState' = "open"
    /\ ownerReopenPc' = "reopened"
    /\ UNCHANGED <<handsOff, cardLock, linearState, movedWhileHandsOff, agentLaunchedWhileHandsOff,
                   movePc, babysitPc, ownerFlagsPc, wfAskPc, triagePc>>

Done ==
    /\ movePc \in {"idle", "done"}
    /\ babysitPc \in {"idle", "done"}
    /\ ownerFlagsPc = "set"
    /\ triagePc \in {"idle", "done"}
    /\ (triageState /= "held" \/ ownerReopenPc = "reopened")
    /\ UNCHANGED vars

Next ==
    \/ MoveCheck
    \/ MoveApply
    \/ BabysitCheck
    \/ BabysitLaunch
    \/ OwnerEnableHandsOff
    \/ TriageDecide
    \/ TriageHold
    \/ TriageSettle
    \/ OwnerReopenHeld
    \/ Done

Spec == Init /\ [][Next]_vars

NoAutoMoveWhenHandsOff == ~movedWhileHandsOff
NoBabysitterLaunchWhenHandsOff == ~agentLaunchedWhileHandsOff
OpenQuestionIsAnswerable == (triageState = "open") => (wfAskPc = "waiting")

NeverCompletedMove == movePc /= "done"
NeverLaunchedBabysit == babysitPc /= "done"
NeverSettledTriage == triageState /= "settled"
NeverReopenedHeld == ownerReopenPc /= "reopened"
====
