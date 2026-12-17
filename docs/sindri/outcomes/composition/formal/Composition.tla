---- MODULE Composition ----
EXTENDS Integers, FiniteSets
VARIABLES reserved,starts
Init == reserved = {} /\ starts = {}
Next ==
\/ \E i \in 1..2 : 6 * Cardinality(reserved \cup {i}) <= 10 /\ reserved' = reserved \cup {i} /\ UNCHANGED starts
\/ \E i \in reserved : starts' = starts \cup {i} /\ UNCHANGED reserved
\/ UNCHANGED <<reserved,starts>>
Safe == 6 * Cardinality(reserved) <= 10 /\ starts \subseteq reserved
====
