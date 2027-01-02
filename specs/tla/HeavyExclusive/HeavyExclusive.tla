---- MODULE HeavyExclusive ----
\* The barrier that keeps heavy jobs away while a benchmark is measured.
\* A job takes its slot with mkdir, a benchmark takes the barrier with mkdir, and neither waits while it holds the other's.
EXTENDS Naturals, FiniteSets

CONSTANTS
    Jobs, Benchmarks,
    CheckAfterTake,     \* a job looks at the barrier again once it has its slot
    DrainSeesJobGroup,  \* the benchmark also waits for a job whose wrapper was killed
    ReclaimDead         \* anybody may take away the barrier of a benchmark that died

VARIABLES
    job,      \* "idle" | "looked" | "took" | "running" | "orphan" | "done"
    bench,    \* "idle" | "draining" | "measuring" | "dead" | "done"
    barrier   \* the benchmark that owns the barrier's folder, or "none"

vars == <<job, bench, barrier>>

Init == /\ job = [j \in Jobs |-> "idle"]
        /\ bench = [b \in Benchmarks |-> "idle"]
        /\ barrier = "none"

\* heavy.sh acquire(): the look at the barrier, and mkdir of the slot, are two steps.
Look(j) == /\ job[j] = "idle" /\ barrier = "none"
           /\ job' = [job EXCEPT ![j] = "looked"]
           /\ UNCHANGED <<bench, barrier>>

Take(j) == /\ job[j] = "looked"
           /\ job' = [job EXCEPT ![j] = "took"]
           /\ UNCHANGED <<bench, barrier>>

\* heavy.sh slot_still_allowed(): with the barrier up, the slot goes back.
Start(j) == /\ job[j] = "took"
            /\ job' = [job EXCEPT ![j] = IF CheckAfterTake /\ barrier # "none" THEN "idle" ELSE "running"]
            /\ UNCHANGED <<bench, barrier>>

Finish(j) == /\ job[j] \in {"running", "orphan"}
             /\ job' = [job EXCEPT ![j] = "done"]
             /\ UNCHANGED <<bench, barrier>>

\* The wrapper is killed and what it started goes on. Only <slot>.job still says so.
KillWrapper(j) == /\ job[j] = "running"
                  /\ job' = [job EXCEPT ![j] = "orphan"]
                  /\ UNCHANGED <<bench, barrier>>

Raise(b) == /\ bench[b] = "idle" /\ barrier = "none"
            /\ barrier' = b
            /\ bench' = [bench EXCEPT ![b] = "draining"]
            /\ UNCHANGED job

Holds(j) == job[j] \in {"took", "running"} \/ (DrainSeesJobGroup /\ job[j] = "orphan")

Measure(b) == /\ bench[b] = "draining" /\ \A j \in Jobs : ~Holds(j)
              /\ bench' = [bench EXCEPT ![b] = "measuring"]
              /\ UNCHANGED <<job, barrier>>

\* The measured runs end, or the wait for the jobs takes too long.
Release(b) == /\ bench[b] \in {"draining", "measuring"}
              /\ bench' = [bench EXCEPT ![b] = "done"]
              /\ barrier' = "none"
              /\ UNCHANGED job

Die(b) == /\ bench[b] \in {"draining", "measuring"}
          /\ bench' = [bench EXCEPT ![b] = "dead"]
          /\ UNCHANGED <<job, barrier>>

Reclaim == /\ ReclaimDead /\ barrier # "none" /\ bench[barrier] = "dead"
           /\ barrier' = "none"
           /\ UNCHANGED <<job, bench>>

Next == \/ \E j \in Jobs : Look(j) \/ Take(j) \/ Start(j) \/ Finish(j) \/ KillWrapper(j)
        \/ \E b \in Benchmarks : Raise(b) \/ Measure(b) \/ Release(b) \/ Die(b)
        \/ Reclaim

Fairness == /\ \A j \in Jobs : SF_vars(Look(j)) /\ WF_vars(Take(j)) /\ SF_vars(Start(j)) /\ WF_vars(Finish(j))
            /\ \A b \in Benchmarks : WF_vars(Release(b))
            /\ WF_vars(Reclaim)

Spec == Init /\ [][Next]_vars
LiveSpec == Spec /\ Fairness

TypeOK == /\ job \in [Jobs -> {"idle", "looked", "took", "running", "orphan", "done"}]
          /\ bench \in [Benchmarks -> {"idle", "draining", "measuring", "dead", "done"}]
          /\ barrier \in Benchmarks \cup {"none"}

NoJobWhileMeasuring ==
    \A b \in Benchmarks : bench[b] = "measuring" => \A j \in Jobs : job[j] \notin {"running", "orphan"}

OneBenchmarkAtATime == Cardinality({b \in Benchmarks : bench[b] = "measuring"}) <= 1

EveryJobEnds == \A j \in Jobs : <>(job[j] = "done")

NeverMeasures == \A b \in Benchmarks : bench[b] # "measuring"
====
