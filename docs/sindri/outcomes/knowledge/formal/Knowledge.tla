---- MODULE Knowledge ----
EXTENDS Integers, FiniteSets
VARIABLES approved,retired
Init == approved = FALSE /\ retired = FALSE
Next ==
\/ ~retired /\ approved' = TRUE /\ UNCHANGED retired
\/ retired' = TRUE /\ approved' = FALSE
\/ UNCHANGED <<approved,retired>>
Safe == retired => ~approved
====
