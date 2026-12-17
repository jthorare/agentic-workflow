---- MODULE Observability ----
EXTENDS Integers, FiniteSets
VARIABLES epoch,readEpoch,visible
Init == epoch = 0 /\ readEpoch = -1 /\ visible = FALSE
Next ==
\/ readEpoch' = epoch /\ UNCHANGED <<epoch,visible>>
\/ epoch = 0 /\ epoch' = 1 /\ visible' = FALSE /\ UNCHANGED readEpoch
\/ readEpoch = epoch /\ epoch = 0 /\ visible' = TRUE /\ UNCHANGED <<epoch,readEpoch>>
\/ UNCHANGED <<epoch,readEpoch,visible>>
Safe == epoch = 1 => ~visible
====
