---- MODULE WorktreeRemove ----
\* 'sindri worktree remove' in three steps (PR 5587, issue 5497): mark the tree under the command gate, let git delete it
\* outside the gate, drop the record under the gate again. One tree, two remove requests, one create for the same folder,
\* a person who edits or hand-deletes the folder, and a serve that stops (or dies) and starts again while git goes on.
\* One action per real atomic step; above each, the code it models.
EXTENDS Naturals, FiniteSets

CONSTANTS Removers,        \* the remove requests (the CLI, a sweep, board_settle), e.g. {r1, r2}
          Creator,         \* one 'worktree create' for the same folder
          NoOne,           \* nobody holds the gate
          MaxTries,        \* how often one request is sent again
          MaxRestarts,     \* how often serve stops and starts again
          ComparesRecord   \* step 1 compares the whole record with the one the remove read; FALSE is the old design, the id only

Procs == Removers \cup {Creator}

VARIABLES pc,              \* where each request is
          gate,            \* who holds the process-wide command gate
          mark,            \* the in-memory "being removed" mark of the tree (WorktreeRemovals)
          record,          \* the registry has a record of the tree
          disk,            \* the folder: whole (clean), dirty, half (a remove was cut off: no '.git'), gone
          up,              \* serve runs
          tries, restarts,
          orphan,          \* serve is gone and the git it started still deletes the folder
          gen,             \* which tree is in the folder: one more each time a create makes it (the record's branch and time)
          saw              \* the tree each remove read before it waited for the gate
vars == <<pc, gate, mark, record, disk, up, tries, restarts, orphan, gen, saw>>

Removing == {"checks", "git", "deleting", "wait3", "drop"}   \* a remover between its mark and its end

TypeOK ==
    /\ pc \in [Procs -> {"idle", "read", "gated", "checks", "git", "deleting", "wait3", "drop", "done"}]
    /\ gate \in Procs \cup {NoOne}
    /\ mark \in BOOLEAN /\ record \in BOOLEAN /\ up \in BOOLEAN
    /\ disk \in {"whole", "dirty", "half", "gone"}
    /\ tries \in [Procs -> 0..MaxTries]
    /\ restarts \in 0..MaxRestarts
    /\ orphan \in BOOLEAN /\ gen \in Nat /\ saw \in [Removers -> Nat]

Init ==
    /\ pc = [p \in Procs |-> "idle"]
    /\ gate = NoOne /\ mark = FALSE /\ record = TRUE /\ disk = "whole" /\ up = TRUE
    /\ tries = [p \in Procs |-> 0] /\ restarts = 0
    /\ orphan = FALSE /\ gen = 0 /\ saw = [p \in Removers |-> 0]

\* RemoveWorktreeService, SweepWorktreesService, BoardSettleWorktrees: the record is read before anything waits for the gate
Read(p) ==
    /\ up /\ pc[p] = "idle" /\ p \in Removers
    /\ saw' = [saw EXCEPT ![p] = gen]
    /\ pc' = [pc EXCEPT ![p] = IF record THEN "read" ELSE "done"]
    /\ UNCHANGED <<gate, mark, record, disk, up, tries, restarts, orphan, gen>>

\* a remove asks for the gate with the record it read, a create with nothing
Asks(p) == pc[p] = IF p \in Removers THEN "read" ELSE "idle"

\* TrackedWorktreeRemoval.Remove step 1, CreateWorktreeService via the command chain: ICommandGate.Enter
Enter(p) ==
    /\ up /\ Asks(p) /\ gate = NoOne
    /\ gate' = p /\ pc' = [pc EXCEPT ![p] = "gated"]
    /\ UNCHANGED <<mark, record, disk, up, tries, restarts, orphan, gen, saw>>

\* SND-API-009: the gate stayed busy for 5 s; the request ends and nothing changed
Busy(p) ==
    /\ up /\ Asks(p) /\ gate # NoOne
    /\ pc' = [pc EXCEPT ![p] = "done"]
    /\ UNCHANGED <<gate, mark, record, disk, up, tries, restarts, orphan, gen, saw>>

\* TrackedWorktreeRemoval.Remove step 1, under the gate: the record is still the one it read and nobody removes the tree -> mark it
Mark(p) ==
    /\ pc[p] = "gated" /\ p \in Removers
    /\ gate' = NoOne
    /\ IF record /\ ~mark /\ (ComparesRecord => saw[p] = gen)
         THEN mark' = TRUE /\ pc' = [pc EXCEPT ![p] = "checks"]
         ELSE mark' = mark /\ pc' = [pc EXCEPT ![p] = "done"]      \* SND-WT-006 not tracked, or SND-WT-007 being removed or made again
    /\ UNCHANGED <<record, disk, up, tries, restarts, orphan, gen, saw>>

\* TrackedWorktreeRemoval.Remove step 2, outside the gate: HeldBy, Unpushed (read only). A folder with changes or without '.git' is refused.
Checks(p) ==
    /\ pc[p] = "checks"
    /\ IF disk \in {"dirty", "half"}
         THEN mark' = FALSE /\ pc' = [pc EXCEPT ![p] = "done"]      \* SND-WT-004; the finally clears the mark
         ELSE mark' = mark /\ pc' = [pc EXCEPT ![p] = IF disk = "gone" THEN "wait3" ELSE "git"]
    /\ UNCHANGED <<gate, record, disk, up, tries, restarts, orphan, gen, saw>>

\* GitWorktrees.RemoveWorktree: 'git worktree remove' starts. It refuses a tree that became dirty; else it deletes '.git' first.
GitStart(p) ==
    /\ pc[p] = "git"
    /\ IF disk = "dirty"
         THEN mark' = FALSE /\ disk' = disk /\ pc' = [pc EXCEPT ![p] = "done"]
         ELSE mark' = mark /\ disk' = "half" /\ pc' = [pc EXCEPT ![p] = "deleting"]
    /\ UNCHANGED <<gate, record, up, tries, restarts, orphan, gen, saw>>

\* git ends on its own. No fairness: it may never end, and nothing in serve ends it.
GitEnd(p) ==
    /\ pc[p] = "deleting"
    /\ disk' = "gone" /\ pc' = [pc EXCEPT ![p] = "wait3"]
    /\ UNCHANGED <<gate, mark, record, up, tries, restarts, orphan, gen, saw>>

\* TrackedWorktreeRemoval.Remove step 3: ICommandGate.Enter again
Enter3(p) ==
    /\ pc[p] = "wait3" /\ gate = NoOne
    /\ gate' = p /\ pc' = [pc EXCEPT ![p] = "drop"]
    /\ UNCHANGED <<mark, record, disk, up, tries, restarts, orphan, gen, saw>>

\* step 3 found the gate busy three times: SND-API-009, the record stays for the next remove or sweep, the mark is cleared
GiveUp3(p) ==
    /\ pc[p] = "wait3" /\ gate # NoOne
    /\ mark' = FALSE /\ pc' = [pc EXCEPT ![p] = "done"]
    /\ UNCHANGED <<gate, record, disk, up, tries, restarts, orphan, gen, saw>>

\* step 3 under the gate: registry.Remove, tracking.Release, then the finally clears the mark
Drop(p) ==
    /\ pc[p] = "drop"
    /\ record' = FALSE /\ mark' = FALSE /\ gate' = NoOne /\ pc' = [pc EXCEPT ![p] = "done"]
    /\ UNCHANGED <<disk, up, tries, restarts, orphan, gen, saw>>

\* CreateWorktreeService.Handle under the gate: refused while the tree is marked; makes the tree when the folder is gone
Create ==
    /\ pc[Creator] = "gated"
    /\ gate' = NoOne /\ pc' = [pc EXCEPT ![Creator] = "done"]
    /\ IF ~mark /\ disk = "gone"
         THEN disk' = "whole" /\ record' = TRUE /\ gen' = gen + 1
         ELSE disk' = disk /\ record' = record /\ gen' = gen
    /\ UNCHANGED <<mark, up, tries, restarts, orphan, saw>>

\* a request is sent again
Again(p) ==
    /\ up /\ pc[p] = "done" /\ tries[p] < MaxTries
    /\ pc' = [pc EXCEPT ![p] = "idle"] /\ tries' = [tries EXCEPT ![p] = @ + 1]
    /\ UNCHANGED <<gate, mark, record, disk, up, restarts, orphan, gen, saw>>

\* a person edits a file in the tree
Edit ==
    /\ disk = "whole"
    /\ disk' = "dirty"
    /\ UNCHANGED <<pc, gate, mark, record, up, tries, restarts, orphan, gen, saw>>

\* a person deletes what a cut-off remove left (the SND-WT-004 message asks for it); not while a remove still runs. A git that went
\* on after a stop has nothing left to delete then and ends.
HandDelete ==
    /\ disk = "half" /\ \A p \in Removers : pc[p] # "deleting"
    /\ disk' = "gone" /\ orphan' = FALSE
    /\ UNCHANGED <<pc, gate, mark, record, up, tries, restarts, gen, saw>>

\* 'sindri stop' or a crash, at any step: every request ends, and the gate and the in-memory mark are gone with the process.
\* git goes on by itself (WorktreeRemovals.UntilStop), unless it dies too (a reboot, a service manager that kills the whole group): then
\* the folder stays half removed.
Stop ==
    /\ up
    /\ up' = FALSE /\ gate' = NoOne /\ mark' = FALSE /\ pc' = [p \in Procs |-> "done"]
    /\ orphan' \in {FALSE, orphan \/ \E p \in Removers : pc[p] = "deleting"}
    /\ UNCHANGED <<record, disk, tries, restarts, gen, saw>>

\* the git that went on after a stop ends. No fairness, as for GitEnd.
OrphanEnd ==
    /\ orphan
    /\ orphan' = FALSE /\ disk' = "gone"
    /\ UNCHANGED <<pc, gate, mark, record, up, tries, restarts, gen, saw>>

Restart ==
    /\ ~up /\ restarts < MaxRestarts
    /\ up' = TRUE /\ restarts' = restarts + 1 /\ pc' = [p \in Procs |-> "idle"]
    /\ UNCHANGED <<gate, mark, record, disk, tries, orphan, gen, saw>>

\* nothing is left to do: stutter, so TLC reports no deadlock
Quiet == (\A p \in Procs : pc[p] = "done") /\ UNCHANGED vars

Step(p) == (p \in Removers /\ Read(p)) \/ Enter(p) \/ Busy(p) \/ Mark(p) \/ Checks(p) \/ GitStart(p) \/ Enter3(p) \/ GiveUp3(p) \/ Drop(p) \/ (p = Creator /\ Create)

Next == (\E p \in Procs : Step(p) \/ GitEnd(p) \/ Again(p)) \/ Edit \/ HandDelete \/ OrphanEnd \/ Stop \/ Restart \/ Quiet

\* Fairness: every step of Sindri's own code that stays possible happens (the thread pool runs it). Not git's end, not a
\* person's action, not a stop and not a resend: none of them has to happen.
Spec == Init /\ [][Next]_vars /\ \A p \in Procs : WF_vars(Step(p))

\* ---- Properties (plain words in README.md) ----

\* No request holds the gate while it reads the tree, while git runs or while it waits for step 3.
GateFreeWhileGitRuns == \A p \in Removers : pc[p] \in {"checks", "git", "deleting", "wait3"} => gate # p

\* Never two removes of the one tree between mark and end.
OneRemoveAtATime == Cardinality({p \in Removers : pc[p] \in Removing}) <= 1

\* The mark is set exactly while a remove of the tree runs: no remove without it, and never a mark nobody will clear.
MarkMeansARemoveRuns == mark <=> (\E p \in Removers : pc[p] \in Removing)

\* The record is dropped only when the folder is gone.
DropOnlyWhenGone == [][(record /\ ~record') => disk = "gone"]_vars

\* A create changes nothing while the tree is marked.
CreateLeavesAMarkedTree == [][(pc[Creator] = "gated" /\ pc'[Creator] = "done" /\ mark) => (disk' = disk /\ record' = record)]_vars

\* A remove deletes only the tree it read: never one that was made in the same folder since.
DeletesOnlyWhatItRead == \A p \in Removers : pc[p] = "deleting" => saw[p] = gen

\* A git that went on after a stop never meets a new tree in its folder.
OrphanMeetsNoNewTree == orphan => disk = "half"

\* The gate is always given back.
GateComesBack == (gate # NoOne) ~> (gate = NoOne)

\* The mark never blocks the tree for ever: again and again it is clear, or git is still deleting.
MarkClears == []<>(~mark \/ \E p \in Removers : pc[p] = "deleting")

\* ---- Witnesses: each must be VIOLATED ----
NeverDeleting == \A p \in Removers : pc[p] # "deleting"
NeverDropped == record
NeverCutOff == ~(disk = "half" /\ ~up)
NeverRefusedCreate == ~(pc[Creator] = "gated" /\ mark)
NeverGateTakenWhileGit == ~(gate # NoOne /\ \E p \in Removers : pc[p] = "deleting")
NeverOutlivesAStop == ~(orphan /\ up)
NeverStaleRemove == \A p \in Removers : ~(pc[p] = "gated" /\ record /\ ~mark /\ saw[p] # gen)
====
