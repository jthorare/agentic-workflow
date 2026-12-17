---- MODULE Coordination ----
EXTENDS Integers, FiniteSets
VARIABLES claims,seen,admitted
Init == claims = {} /\ seen = [i \in 1..2 |-> -1] /\ admitted = {}
Next ==
\/ \E i \in 1..2 : seen' = [seen EXCEPT ![i] = Cardinality(claims)] /\ UNCHANGED <<claims, admitted>>
\/ \E i \in 1..2 : seen[i] = Cardinality(claims) /\ i \notin claims /\ claims' = claims \cup {i} /\ admitted' = (IF seen[i] = 0 THEN admitted \cup {i} ELSE admitted) /\ UNCHANGED seen
\/ UNCHANGED <<claims,seen,admitted>>
Safe == Cardinality(admitted) <= 1
====
