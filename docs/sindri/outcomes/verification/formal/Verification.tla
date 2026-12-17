---- MODULE Verification ----
EXTENDS Integers, FiniteSets
VARIABLES runs,proof
Init == runs = {} /\ proof = FALSE
Next ==
\/ \E x \in 1..3 : LET r == runs \cup {x} IN runs' = r /\ proof' = (r = {1,2})
\/ UNCHANGED <<runs,proof>>
Safe == proof => (1 \in runs /\ 2 \in runs /\ 3 \notin runs)
====
