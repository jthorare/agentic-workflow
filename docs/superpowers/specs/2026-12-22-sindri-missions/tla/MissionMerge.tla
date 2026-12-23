---- MODULE MissionMerge ----
(* Who may merge: the card's flag, a person or an agent flipping it, cancel, a new head, a crash, a red main.
   "forge" is GitHub. The ledger writes (flip, cancel, intent) are serialized by one writer. *)
EXTENDS Naturals
CONSTANTS Cards, MaxHead, CheckAtIntent, PinHead
VARIABLES flag, head, green, intent, inflight, merged, cancelled, red, late
vars == <<flag, head, green, intent, inflight, merged, cancelled, red, late>>
None == 0
Init == /\ flag = [c \in Cards |-> "me"]   /\ head = [c \in Cards |-> 1]
        /\ green = [c \in Cards |-> None]  /\ intent = [c \in Cards |-> None]
        /\ inflight = [c \in Cards |-> None] /\ merged = [c \in Cards |-> None]
        /\ cancelled = FALSE /\ red = FALSE /\ late = FALSE
Flip(c) == /\ flag' = [flag EXCEPT ![c] = IF @ = "me" THEN "auto" ELSE "me"]
           /\ UNCHANGED <<head, green, intent, inflight, merged, cancelled, red, late>>
Push(c) == /\ head[c] < MaxHead /\ merged[c] = None
           /\ head' = [head EXCEPT ![c] = @ + 1]
           /\ UNCHANGED <<flag, green, intent, inflight, merged, cancelled, red, late>>
Gates(c) == /\ green' = [green EXCEPT ![c] = head[c]]
            /\ UNCHANGED <<flag, head, intent, inflight, merged, cancelled, red, late>>
Cancel == /\ cancelled' = TRUE /\ UNCHANGED <<flag, head, green, intent, inflight, merged, red, late>>
\* one open intent per card, and one in-flight merge per repo
Intend(c) == /\ intent[c] = None /\ \A d \in Cards : intent[d] = None
             /\ merged[c] = None /\ green[c] = head[c]
             /\ CheckAtIntent => (flag[c] = "auto" /\ ~cancelled /\ ~red)
             /\ intent' = [intent EXCEPT ![c] = head[c]]
             /\ late' = (late \/ flag[c] # "auto" \/ cancelled \/ red)
             /\ UNCHANGED <<flag, head, green, inflight, merged, cancelled, red>>
Send(c) == /\ intent[c] # None /\ inflight[c] = None /\ merged[c] = None
           /\ inflight' = [inflight EXCEPT ![c] = intent[c]]
           /\ UNCHANGED <<flag, head, green, intent, merged, cancelled, red, late>>
Forge(c) == /\ inflight[c] # None
            /\ IF merged[c] = None /\ (PinHead => inflight[c] = head[c])
               THEN merged' = [merged EXCEPT ![c] = head[c]] ELSE UNCHANGED merged
            /\ inflight' = [inflight EXCEPT ![c] = None]
            /\ UNCHANGED <<flag, head, green, intent, cancelled, red, late>>
\* restart or reply: read the pull request first, then close the intent
Reconcile(c) == /\ intent[c] # None /\ inflight[c] = None
                /\ intent' = [intent EXCEPT ![c] = None]
                /\ UNCHANGED <<flag, head, green, inflight, merged, cancelled, red, late>>
MainBreaks == /\ \E c \in Cards : merged[c] # None
              /\ red' = TRUE /\ UNCHANGED <<flag, head, green, intent, inflight, merged, cancelled, late>>
Next == \/ \E c \in Cards : Flip(c) \/ Push(c) \/ Gates(c) \/ Intend(c) \/ Send(c) \/ Forge(c) \/ Reconcile(c)
        \/ Cancel \/ MainBreaks \/ UNCHANGED vars
Spec == Init /\ [][Next]_vars
NoIntentAgainstSwitch == ~late
MergedOnlyGatedHead == \A c \in Cards : merged[c] # None => merged[c] <= green[c]
OneMergeAtATime == \A c, d \in Cards : (intent[c] # None /\ intent[d] # None) => c = d
NeverMergeTwice == [][\A c \in Cards : merged[c] # None => merged'[c] = merged[c]]_vars
====
