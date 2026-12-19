---------------------------- MODULE BoardAutoMove ----------------------------
(* Board Auto-move (issue 5567): what happens to a card when the workflow run that a column binding started for it ends.
   One card, one binding "enter A, outcome B", one run started when the card entered A at version 1.

   Code: src/Sindri/Aw.Sindri.Features/Boards/BoardRunOutcomes.cs (Settle, MoveUnderLock, ChangedSince, Record) and
   BoardRunOutcomeRules.cs (Decide). The settle step is called by the run's finish activity (Temporal may retry it) and by
   the pass over ended runs at start and every minute, so several settlers can be at any step at once, and each can die
   between its steps.

   The card's ledger is `hist`: one entry per version, with who wrote it. The settlers read the card through the view
   (`viewVer`), which lags the ledger. A card write checks the version it read (BoardCards.Move, SND-CARD-409). *)
EXTENDS Naturals, Sequences, FiniteSets

CONSTANTS
    Settlers,        \* the callers of the settle step
    MaxPerson,       \* how many card writes the person makes
    MaxCrashes,      \* how many times a settler dies mid-step
    GapNoEventCheck, \* TRUE: the step only checks the column, not the ledger since the run's version (the old ApplyOutcome)
    GapNoVersionCheck \* TRUE: the move does not check the version the settler read

VARIABLES
    hist,       \* the card's ledger: hist[v] = [col, ho, by] at version v
    viewVer,    \* the version the view shows (<= Len(hist))
    run,        \* "running", "succeeded", "failed"
    rev,        \* the binding's revision (the run started at 1)
    record,     \* the recorded decision: "none", "moved", "kept"
    pc,         \* per settler: "idle", "facts", "move", "record"
    sawRev,     \* per settler: the binding revision it read
    decision,   \* per settler: what it will record
    autoMoves,  \* how many times the automation moved the card
    cleanMove,  \* TRUE while every automated move found no person write after version 1
    revAtMove,  \* the binding revision at the moment of the automated move (0: none)
    readAtMove, \* the binding revision the settler that moved had read (0: none)
    person,     \* card writes the person made
    interfered, \* the person wrote the card or the binding after the run started
    crashes

vars == <<hist, viewVer, run, rev, record, pc, sawRev, decision, autoMoves, cleanMove, revAtMove, readAtMove, person, interfered, crashes>>

Cols == {"A", "B", "Other"}
Entry == [col : Cols, ho : BOOLEAN, by : {"init", "person", "auto"}]
Now == hist[Len(hist)]
\* A person's move, hands-off change or reopen after version 1, among the versions up to v (ChangedSince; the automation's own move counts too)
ChangedUpTo(v) == \E i \in 2..v : hist[i].by \in {"person", "auto"}

TypeOK ==
    /\ hist \in Seq(Entry) /\ Len(hist) >= 1
    /\ viewVer \in 1..Len(hist)
    /\ run \in {"running", "succeeded", "failed"}
    /\ rev \in {1, 2}
    /\ record \in {"none", "moved", "kept"}
    /\ pc \in [Settlers -> {"idle", "facts", "move", "record"}]
    /\ sawRev \in [Settlers -> 0..2]
    /\ decision \in [Settlers -> {"none", "moved", "kept"}]
    /\ autoMoves \in Nat /\ cleanMove \in BOOLEAN /\ revAtMove \in 0..2 /\ readAtMove \in 0..2
    /\ person \in 0..MaxPerson /\ interfered \in BOOLEAN /\ crashes \in 0..MaxCrashes

Init ==
    /\ hist = <<[col |-> "A", ho |-> FALSE, by |-> "init"]>>
    /\ viewVer = 1
    /\ run = "running" /\ rev = 1 /\ record = "none"
    /\ pc = [s \in Settlers |-> "idle"]
    /\ sawRev = [s \in Settlers |-> 0]
    /\ decision = [s \in Settlers |-> "none"]
    /\ autoMoves = 0 /\ cleanMove = TRUE /\ revAtMove = 0 /\ readAtMove = 0
    /\ person = 0 /\ interfered = FALSE /\ crashes = 0

\* The run ends (GraphRunActivities.FinishAsync): succeeded, or failed / cancelled / timed out.
RunEnds(how) ==
    /\ run = "running" /\ run' = how
    /\ UNCHANGED <<hist, viewVer, rev, record, pc, sawRev, decision, autoMoves, cleanMove, revAtMove, readAtMove, person, interfered, crashes>>

\* The person moves the card or flips hands-off (MoveBoardCardService, SetBoardCardHandsOffService): one ledger append under the card's lock.
PersonWrites(col, ho) ==
    /\ person < MaxPerson
    /\ <<col, ho>> # <<Now.col, Now.ho>>
    /\ hist' = Append(hist, [col |-> col, ho |-> ho, by |-> "person"])
    /\ person' = person + 1 /\ interfered' = TRUE
    /\ UNCHANGED <<viewVer, run, rev, record, pc, sawRev, decision, autoMoves, cleanMove, revAtMove, readAtMove, crashes>>

\* The person edits, disables or deletes the binding (BoardBindings.Save): not under the card's lock.
PersonEditsBinding ==
    /\ rev = 1 /\ rev' = 2 /\ interfered' = TRUE
    /\ UNCHANGED <<hist, viewVer, run, record, pc, sawRev, decision, autoMoves, cleanMove, revAtMove, readAtMove, person, crashes>>

\* The projector catches the view up by one ledger event.
Project ==
    /\ viewVer < Len(hist) /\ viewVer' = viewVer + 1
    /\ UNCHANGED <<hist, run, rev, record, pc, sawRev, decision, autoMoves, cleanMove, revAtMove, readAtMove, person, interfered, crashes>>

\* BoardRunOutcomes.Settle, first half: the run ended, no decision is recorded yet. A run that did not succeed is recorded as kept.
Begin(s) ==
    /\ pc[s] = "idle" /\ run # "running" /\ record = "none"
    /\ IF run = "succeeded"
          THEN pc' = [pc EXCEPT ![s] = "facts"] /\ UNCHANGED decision
          ELSE pc' = [pc EXCEPT ![s] = "record"] /\ decision' = [decision EXCEPT ![s] = "kept"]
    /\ UNCHANGED <<hist, viewVer, run, rev, record, sawRev, autoMoves, cleanMove, revAtMove, readAtMove, person, interfered, crashes>>

\* MoveUnderLock, the reads of the board and the binding: a separate step from the move, and not under the binding's writer.
ReadFacts(s) ==
    /\ pc[s] = "facts"
    /\ sawRev' = [sawRev EXCEPT ![s] = rev]
    /\ pc' = [pc EXCEPT ![s] = "move"]
    /\ UNCHANGED <<hist, viewVer, run, rev, record, decision, autoMoves, cleanMove, revAtMove, readAtMove, person, interfered, crashes>>

\* MoveUnderLock, the decision and the move: under the card's lock, on the card the view shows, with the ledger read by version key.
\* The move is one ledger append that is refused when the card's version is no longer the one read (then the settler tries again later).
Decide(s) ==
    /\ pc[s] = "move"
    /\ LET seen == hist[viewVer]
           ok == /\ sawRev[s] = 1
                 /\ ~seen.ho
                 /\ seen.col = "A"
                 /\ (GapNoEventCheck \/ ~ChangedUpTo(viewVer))
       IN IF ~ok
             THEN /\ decision' = [decision EXCEPT ![s] = "kept"]
                  /\ pc' = [pc EXCEPT ![s] = "record"]
                  /\ UNCHANGED <<hist, autoMoves, cleanMove, revAtMove, readAtMove>>
             ELSE IF viewVer = Len(hist) \/ GapNoVersionCheck
                     THEN /\ hist' = Append(hist, [col |-> "B", ho |-> Now.ho, by |-> "auto"])
                          /\ autoMoves' = autoMoves + 1
                          /\ cleanMove' = (cleanMove /\ ~ChangedUpTo(Len(hist)) /\ ~Now.ho)
                          /\ revAtMove' = rev
                          /\ readAtMove' = sawRev[s]
                          /\ decision' = [decision EXCEPT ![s] = "moved"]
                          /\ pc' = [pc EXCEPT ![s] = "record"]
                     ELSE /\ pc' = [pc EXCEPT ![s] = "idle"]   \* SND-CARD-409: the next pass tries again
                          /\ UNCHANGED <<hist, autoMoves, cleanMove, revAtMove, readAtMove, decision>>
    /\ UNCHANGED <<viewVer, run, rev, record, sawRev, person, interfered, crashes>>

\* Record: append 'board.binding.settled:<run>'; the ledger keeps the first one.
Record(s) ==
    /\ pc[s] = "record"
    /\ record' = IF record = "none" THEN decision[s] ELSE record
    /\ pc' = [pc EXCEPT ![s] = "idle"]
    /\ UNCHANGED <<hist, viewVer, run, rev, sawRev, decision, autoMoves, cleanMove, revAtMove, readAtMove, person, interfered, crashes>>

\* The process dies with a settler mid-step: what it did to the ledger stays, what it was about to do is lost.
Crash(s) ==
    /\ pc[s] # "idle" /\ crashes < MaxCrashes
    /\ pc' = [pc EXCEPT ![s] = "idle"] /\ crashes' = crashes + 1
    /\ UNCHANGED <<hist, viewVer, run, rev, record, sawRev, decision, autoMoves, cleanMove, revAtMove, readAtMove, person, interfered>>

Settled == record # "none" /\ \A s \in Settlers : pc[s] = "idle"
Finished == Settled /\ UNCHANGED vars

Next ==
    \/ RunEnds("succeeded") \/ RunEnds("failed")
    \/ \E c \in Cols, h \in BOOLEAN : PersonWrites(c, h)
    \/ PersonEditsBinding
    \/ Project
    \/ \E s \in Settlers : Begin(s) \/ ReadFacts(s) \/ Decide(s) \/ Record(s) \/ Crash(s)
    \/ Finished

\* Fairness: the projector keeps catching up, and the pass over ended runs keeps calling the settle step (BoardRunOutcomeHost, every minute),
\* so a settler step that stays possible is taken. Crashes are bounded by MaxCrashes.
Spec == Init /\ [][Next]_vars /\ WF_vars(Project) /\ \A s \in Settlers : WF_vars(Begin(s) \/ ReadFacts(s) \/ Decide(s) \/ Record(s))

\* --- Safety ---
\* The automation moves the card at most once for the run.
AtMostOneAutoMove == autoMoves <= 1
\* A run that failed, was cancelled or timed out moves nothing.
FailedRunMovesNothing == autoMoves > 0 => run = "succeeded"
\* The person's change wins: the automation never moves a card the person moved or set hands-off since the run started.
PersonWins == cleanMove
\* A binding edit that the settle step read wins: the move is only made by a settler that read the binding at the run's revision.
ReadEditWins == autoMoves > 0 => readAtMove = 1
\* A recorded "moved" is a real move.
RecordedMoveIsReal == record = "moved" => autoMoves = 1

\* --- Liveness ---
\* A run that succeeded, with nobody touching the card or the binding, ends with the card moved.
QuietSuccessMoves == (<>[](run = "succeeded" /\ ~interfered)) => <>(autoMoves = 1)
\* Every ended run gets its recorded decision.
EveryEndedRunIsSettled == (run # "running") ~> (record # "none")

\* --- Known gap, kept as a witness (gaps/EditInWindow.cfg) ---
\* Not held: a binding edit that lands between the settle step's read of the binding and its move does not stop the move.
NoMoveAfterAnyEdit == revAtMove \in {0, 1}

\* --- Reachability witnesses (gaps/Reach*.cfg), each expected to fail ---
NeverAutoMoved == autoMoves = 0
NeverKeptForPerson == ~(record = "kept" /\ run = "succeeded" /\ person > 0)
NeverCrashedAfterMove == ~(autoMoves = 1 /\ record = "none" /\ crashes > 0 /\ \A s \in Settlers : pc[s] = "idle")
=============================================================================
