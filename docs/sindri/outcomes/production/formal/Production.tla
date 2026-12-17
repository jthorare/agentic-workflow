---- MODULE Production ----
EXTENDS Integers, FiniteSets
VARIABLES rev,loss
Init == rev = [i \in 1..2 |-> 0] /\ loss = {}
Next ==
\/ \E i \in 1..2, v \in 1..2 : v > rev[i] /\ rev' = [rev EXCEPT ![i] = v] /\ loss' = IF v = 2 THEN loss \cup {i} ELSE loss
\/ UNCHANGED <<rev,loss>>
Safe == \A i \in 1..2 : (rev[i] = 2) <=> (i \in loss)
====
