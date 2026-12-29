---------------------------- MODULE BoardAutoMove ----------------------------
(* Board Auto-move (issue 5567): what happens to a card when the workflow run that a column binding started for it succeeds.
   One card and two bindings that point at each other: "enter A, outcome B" and "enter B, outcome A" (a circle saved before the
   save-time check existed). With Leaves there is a third, "leaves A, outcome A", so one move out of A starts two runs. The person
   puts the card in A, which starts the first run; every automated move starts the next.

   LimitA and LimitB are the rules' maxAutoEntries: 1 and 1 is a circle that stops at the first repeat, 3 and 3 is the counted loop
   Review <-> Address review, which goes round three times.

   Code: src/Sindri/Aw.Sindri.Features/Boards/BoardRunOutcomes.cs (Settle: Move, then DispatchDetailed, then the record),
   BoardRunOutcomeRules.cs (Decide), BoardBindingDispatcher.cs (the start of a column's workflow, keyed by the card's version) and
   src/Sindri/Aw.Sindri.Core/Boards/BoardAutoChain.cs (Stops). The settle step is called by the run's finish activity, which Temporal may
   retry, and by the pass over ended runs at serve start and every minute. One process writes the ledger (the lease) and settles one
   run at a time, from the read to the record (BoardRunPass.Settling): `lock`. A settler can die between its steps, which frees the
   lock and leaves the rest to the next one. The person's writes are modelled without the card's lock, which is weaker than the code:
   the version check alone must stop a move on a stale read.

   The card's ledger is `hist`: one entry per card version. A card write is refused when the version it read is no longer the
   newest (BoardCards.Move, SND-CARD-409). *)
EXTENDS Naturals, Sequences, FiniteSets

CONSTANTS
    Settlers,       \* the callers of the settle step
    MaxPerson,      \* how many card writes the person makes after the first
    MaxCrashes,     \* how many times a settler dies mid-step
    LimitA,         \* how many times the card may enter A on its own in one chain (the rule's maxAutoEntries; 1 when it sets none)
    LimitB,         \* the same for B
    GapColumnOnly,  \* TRUE: the step only checks that the card is in the run's column, not what happened since (the old ApplyOutcome)
    GapNoVersionCheck, \* TRUE: the move does not check the version the settler read
    GapOwnMoveUnknown, \* TRUE: a retried step does not recognise the move an earlier try of the same run made
    GapNoChainStop, \* TRUE: a chain never stops
    GapNoLock,      \* TRUE: two settlers work on one run at the same time (no BoardRunPass.Settling)
    Leaves,         \* TRUE: the board also has the binding "leaves A, outcome A"
    GapEnterOnly,   \* TRUE: an automated move starts the workflow of the column it entered only, not the one of the column it left
    GapHandsOffFirst \* TRUE: a hands-off card is refused before the run's own move is looked for

VARIABLES
    hist,    \* the card's ledger: hist[v] = [col, ho, by, run] at version v; run is the run whose success made the move, 0 for none
    runs,    \* the runs in start order: [at, ev, col, to, rev, old, status, rec]; at = the card version it started for, col = the column the card was in then
    rev,     \* the bindings' revision
    pc,      \* per settler: "idle", "facts", "move", "left", "dispatch", "record"
    job,     \* per settler: the run it settles
    lock,    \* the settler that is settling a run, or "free"
    seen,    \* per settler: the card version it read
    sawRev,  \* per settler: the bindings' revision it read
    movedAt, \* per settler: the version of the run's move, 0 for none
    edited,  \* an automated move happened after the bindings changed
    person,
    crashes

vars == <<hist, runs, rev, pc, job, lock, seen, sawRev, movedAt, edited, person, crashes>>

Cols == {"A", "B", "Other"}
Next_(c) == IF c = "A" THEN "B" ELSE "A"
Len_ == Len(hist)
RunIds == 1..Len(runs)

Limit(c) == IF c = "A" THEN LimitA ELSE IF c = "B" THEN LimitB ELSE 1

\* The automated entries into c in this chain: those at or before v with no person's write after them, up to v.
Entries(c, v) == {i \in 1..v : /\ hist[i].by = "auto" /\ hist[i].col = c
                               /\ \A j \in (i + 1)..v : hist[j].by # "person"}
\* The card used up its entries into c (BoardAutoChain.Stops with the column's limit)
UsedUp(c, v) == Cardinality(Entries(c, v)) >= Limit(c)

TypeOK ==
    /\ \A v \in 1..Len_ : /\ hist[v].col \in Cols /\ hist[v].ho \in BOOLEAN /\ hist[v].by \in {"person", "auto"} /\ hist[v].run \in 0..Len(runs)
    /\ \A r \in RunIds : /\ runs[r].at \in 1..Len_ /\ runs[r].status \in {"running", "succeeded", "failed"}
                         /\ runs[r].rec \in {"none", "moved", "kept", "stopped"} /\ runs[r].old \in BOOLEAN
                         /\ runs[r].ev \in {"enter", "exit"} /\ runs[r].to \in {"A", "B"}
    /\ rev \in {1, 2}
    /\ pc \in [Settlers -> {"idle", "facts", "move", "left", "dispatch", "record"}]
    /\ lock \in Settlers \cup {"free"} /\ \A s \in Settlers : (lock = s) <=> (pc[s] # "idle")

\* The runs that a move into col makes the bindings start, as card version v: the column it left first, then the one it entered.
New(ev, v, col, to) == [at |-> v, ev |-> ev, col |-> col, to |-> to, rev |-> rev, old |-> FALSE, status |-> "running", rec |-> "none"]
ExitRuns(v, from, col) == IF Leaves /\ from = "A" /\ col # "A" THEN <<New("exit", v, col, "A")>> ELSE <<>>
EnterRuns(v, from, col) == IF col # "Other" /\ col # from THEN <<New("enter", v, col, Next_(col))>> ELSE <<>>

\* The person put the card in A; its run was started by this version, or (old) by one that did not write the card's version down.
Init ==
    /\ hist = <<[col |-> "A", ho |-> FALSE, by |-> "person", run |-> 0]>>
    /\ rev = 1
    /\ \E old \in BOOLEAN : runs = <<[at |-> 1, ev |-> "enter", col |-> "A", to |-> "B", rev |-> 1, old |-> old, status |-> "running", rec |-> "none"]>>
    /\ pc = [s \in Settlers |-> "idle"] /\ job = [s \in Settlers |-> 1]
    /\ seen = [s \in Settlers |-> 0] /\ sawRev = [s \in Settlers |-> 0] /\ movedAt = [s \in Settlers |-> 0]
    /\ edited = FALSE /\ person = 0 /\ crashes = 0 /\ lock = "free"

RunEnds(r, how) ==
    /\ runs[r].status = "running" /\ runs' = [runs EXCEPT ![r].status = how]
    /\ UNCHANGED <<hist, rev, pc, job, lock, seen, sawRev, movedAt, edited, person, crashes>>

\* The person moves the card or flips hands-off. A move with hands-off off starts the runs of the bindings it matches.
PersonWrites(col, ho) ==
    /\ person < MaxPerson
    /\ <<col, ho>> # <<hist[Len_].col, hist[Len_].ho>>
    /\ hist' = Append(hist, [col |-> col, ho |-> ho, by |-> "person", run |-> 0])
    /\ person' = person + 1
    /\ runs' = IF ho THEN runs ELSE runs \o ExitRuns(Len_ + 1, hist[Len_].col, col) \o EnterRuns(Len_ + 1, hist[Len_].col, col)
    /\ UNCHANGED <<rev, pc, job, lock, seen, sawRev, movedAt, edited, crashes>>

\* The person edits or pauses a binding: not under the card's lock.
PersonEditsBindings ==
    /\ rev = 1 /\ rev' = 2
    /\ UNCHANGED <<hist, runs, pc, job, lock, seen, sawRev, movedAt, edited, person, crashes>>

\* Settle: the run succeeded and has no recorded decision. A run an older version started is left alone.
Begin(s, r) ==
    /\ pc[s] = "idle" /\ runs[r].status = "succeeded" /\ runs[r].rec = "none" /\ ~runs[r].old
    /\ (GapNoLock \/ lock = "free") /\ lock' = s
    /\ pc' = [pc EXCEPT ![s] = "facts"] /\ job' = [job EXCEPT ![s] = r]
    /\ UNCHANGED <<hist, runs, rev, seen, sawRev, movedAt, edited, person, crashes>>

\* The settler is done or died: the lock is free, and what it had in memory is gone.
Forget(s) ==
    /\ lock' = "free" /\ pc' = [pc EXCEPT ![s] = "idle"] /\ job' = [job EXCEPT ![s] = 1]
    /\ seen' = [seen EXCEPT ![s] = 0] /\ sawRev' = [sawRev EXCEPT ![s] = 0] /\ movedAt' = [movedAt EXCEPT ![s] = 0]

\* MoveUnderLock, the reads: the card, the ledger since the run's version, the bindings.
ReadFacts(s) ==
    /\ pc[s] = "facts"
    /\ seen' = [seen EXCEPT ![s] = Len_] /\ sawRev' = [sawRev EXCEPT ![s] = rev]
    /\ pc' = [pc EXCEPT ![s] = "move"]
    /\ UNCHANGED <<hist, runs, rev, job, lock, movedAt, edited, person, crashes>>

\* MoveUnderLock, the decision on what was read, and the move.
Decide(s) ==
    /\ pc[s] = "move"
    /\ LET r == job[s]
           v == seen[s]
           own == {i \in (runs[r].at + 1)..v : hist[i].run = r}
           to == runs[r].to
           untouched == IF GapColumnOnly THEN hist[v].col = runs[r].col ELSE v = runs[r].at
           stays == ~untouched \/ hist[v].ho \/ sawRev[s] # runs[r].rev
           stops == ~GapNoChainStop /\ UsedUp(to, v)
       IN IF own # {} /\ ~GapOwnMoveUnknown /\ ~(GapHandsOffFirst /\ hist[v].ho)
             THEN /\ movedAt' = [movedAt EXCEPT ![s] = CHOOSE i \in own : TRUE]
                  /\ pc' = [pc EXCEPT ![s] = "left"] /\ UNCHANGED <<hist, edited, job, lock, seen, sawRev>>
          ELSE IF stays \/ stops
             THEN pc' = [pc EXCEPT ![s] = "record"] /\ UNCHANGED <<hist, edited, movedAt, job, lock, seen, sawRev>>
          ELSE IF v = Len_ \/ GapNoVersionCheck
             THEN /\ hist' = Append(hist, [col |-> to, ho |-> hist[Len_].ho, by |-> "auto", run |-> r])
                  /\ movedAt' = [movedAt EXCEPT ![s] = Len_ + 1]
                  /\ edited' = (edited \/ rev # runs[r].rev)
                  /\ pc' = [pc EXCEPT ![s] = "left"] /\ UNCHANGED <<job, lock, seen, sawRev>>
          ELSE Forget(s) /\ UNCHANGED <<hist, edited>>   \* SND-CARD-409: the next pass tries again
    /\ UNCHANGED <<runs, rev, person, crashes>>

\* DispatchDetailed for one event: each matching workflow starts once per card version, and not when the card moved on or is hands-off.
Start(s, ev, new) ==
    LET v == movedAt[s] IN
    runs' = IF v = Len_ /\ ~hist[v].ho /\ \A r \in RunIds : runs[r].at # v \/ runs[r].ev # ev THEN runs \o new ELSE runs

\* StartNext: first the column the card left, then the one it entered. The settler can die between the two.
DispatchLeft(s) ==
    /\ pc[s] = "left"
    /\ LET v == movedAt[s] IN Start(s, "exit", IF GapEnterOnly THEN <<>> ELSE ExitRuns(v, hist[v - 1].col, hist[v].col))
    /\ pc' = [pc EXCEPT ![s] = "dispatch"]
    /\ UNCHANGED <<hist, rev, job, lock, seen, sawRev, movedAt, edited, person, crashes>>

Dispatch(s) ==
    /\ pc[s] = "dispatch"
    /\ LET v == movedAt[s] IN Start(s, "enter", EnterRuns(v, hist[v - 1].col, hist[v].col))
    /\ pc' = [pc EXCEPT ![s] = "record"]
    /\ UNCHANGED <<hist, rev, job, lock, seen, sawRev, movedAt, edited, person, crashes>>

\* Append 'board.binding.settled:<run>': the ledger keeps the first one.
Record(s) ==
    /\ pc[s] = "record"
    /\ LET r == job[s]
           word == IF movedAt[s] # 0 THEN "moved" ELSE IF seen[s] = runs[r].at /\ UsedUp(runs[r].to, seen[s]) THEN "stopped" ELSE "kept"
       IN runs' = IF runs[r].rec = "none" THEN [runs EXCEPT ![r].rec = word] ELSE runs
    /\ Forget(s)
    /\ UNCHANGED <<hist, rev, edited, person, crashes>>

\* A settler dies mid-step: what it did to the ledger stays, what it was about to do is lost.
Crash(s) ==
    /\ pc[s] # "idle" /\ crashes < MaxCrashes
    /\ Forget(s) /\ crashes' = crashes + 1
    /\ UNCHANGED <<hist, runs, rev, edited, person>>

Quiet == /\ \A s \in Settlers : pc[s] = "idle"
         /\ \A r \in RunIds : runs[r].status # "running" /\ (runs[r].status = "succeeded" /\ ~runs[r].old => runs[r].rec # "none")
Finished == Quiet /\ UNCHANGED vars

Next ==
    \/ \E r \in RunIds : RunEnds(r, "succeeded") \/ RunEnds(r, "failed")
    \/ \E c \in Cols, h \in BOOLEAN : PersonWrites(c, h)
    \/ PersonEditsBindings
    \/ \E s \in Settlers : (\E r \in RunIds : Begin(s, r)) \/ ReadFacts(s) \/ Decide(s) \/ DispatchLeft(s) \/ Dispatch(s) \/ Record(s) \/ Crash(s)
    \/ Finished

\* Fairness: runs end, and the pass keeps calling the settle step. Crashes and the person's writes are bounded.
Spec == Init /\ [][Next]_vars
        /\ WF_vars(\E r \in RunIds : RunEnds(r, "succeeded") \/ RunEnds(r, "failed"))
        /\ \A s \in Settlers : WF_vars((\E r \in RunIds : Begin(s, r)) \/ ReadFacts(s) \/ Decide(s) \/ DispatchLeft(s) \/ Dispatch(s) \/ Record(s))

\* --- Safety ---
AutoMoves == {v \in 1..Len_ : hist[v].by = "auto"}
\* A run moves the card at most once.
AtMostOneMovePerRun == \A v, w \in AutoMoves : hist[v].run = hist[w].run => v = w
\* A run that failed, was cancelled or timed out moves nothing.
FailedRunMovesNothing == \A v \in AutoMoves : runs[hist[v].run].status = "succeeded"
\* A run an older version started moves nothing.
OldRunMovesNothing == \A v \in AutoMoves : ~runs[hist[v].run].old
\* The person's write wins: no automated move after one made since the run started, also when the card is back where it was, or while the card is hands-off.
PersonWins == \A v \in AutoMoves : /\ ~hist[v].ho
                                   /\ \A i \in (runs[hist[v].run].at + 1)..(v - 1) : hist[i].by # "person"
\* With a limit of 1 a card never enters the same column twice on its own between two writes of the person.
NoColumnTwiceInAChain == \A v, w \in AutoMoves : (v < w /\ hist[v].col = hist[w].col) => \E i \in (v + 1)..(w - 1) : hist[i].by = "person"
\* Between two writes of the person, a card enters a column on its own at most as often as the column's limit says.
NeverOverTheLimit == \A c \in Cols, v \in 1..Len_ : Cardinality(Entries(c, v)) <= Limit(c)
\* One card move starts each binding's workflow at most once.
OneRunPerEntry == \A q, r \in RunIds : runs[q].at = runs[r].at /\ runs[q].ev = runs[r].ev => q = r
\* Of the runs that one move started, at most one moves the card.
OneMovePerVersion == \A v, w \in AutoMoves : runs[hist[v].run].at = runs[hist[w].run].at => v = w
\* A recorded "moved" is a real move, and the workflows of the columns it left and entered started unless the card changed again since.
MovedMeansNextStarted ==
    \A r \in RunIds : runs[r].rec = "moved" =>
        \E v \in AutoMoves : hist[v].run = r /\ (v < Len_ \/
            /\ \E q \in RunIds : runs[q].at = v /\ runs[q].ev = "enter"
            /\ (Leaves /\ hist[v - 1].col = "A") => \E q \in RunIds : runs[q].at = v /\ runs[q].ev = "exit")
\* A move is never recorded as "kept".
KeptMeansNotMoved == \A r \in RunIds : runs[r].rec \in {"kept", "stopped"} => \A v \in AutoMoves : hist[v].run # r

\* --- Liveness ---
\* Every run that succeeded gets its decision.
EverySucceededRunIsSettled == [](\A r \in 1..1 : (runs[r].status = "succeeded" /\ ~runs[r].old) => <>(runs[r].rec # "none"))
\* The circle comes to rest: no run and no settle step goes on for ever.
TheChainEnds == <>[]Quiet
\* A person who does nothing, and runs that all succeed: the loop runs every round it may and then stops.
EveryRoundRuns == (<>[](Quiet /\ person = 0 /\ rev = 1 /\ \A r \in RunIds : runs[r].status = "succeeded" /\ ~runs[r].old))
                    => <>(Cardinality(Entries("B", Len_)) = LimitB /\ runs[Len(runs)].rec = "stopped")
\* A first run that succeeds, with nobody touching the card or the bindings, moves the card.
QuietSuccessMoves == (<>[](runs[1].status = "succeeded" /\ ~runs[1].old /\ person = 0 /\ rev = 1)) => <>(runs[1].rec = "moved")

\* --- Known gap, kept as a witness (gaps/EditInWindow.cfg) ---
\* Not held: a binding edit that lands between the settle step's read of the binding and its move does not stop that move.
NoMoveAfterAnyEdit == ~edited

\* --- Reachability witnesses (gaps/Reach*.cfg), each expected to fail ---
NeverAutoMoved == AutoMoves = {}
NeverThirdRound == Cardinality(Entries("A", Len_)) < 3
NeverStopped == \A r \in RunIds : runs[r].rec # "stopped"
NeverKeptForPerson == \A r \in RunIds : runs[r].rec # "kept"
NeverTwoRunsForAnAutoMove == ~\E q, r \in RunIds : q # r /\ runs[q].at = runs[r].at /\ runs[q].at \in AutoMoves
NeverRecoveredMove == ~(crashes > 0 /\ \E r \in RunIds : runs[r].rec = "moved")
=============================================================================
