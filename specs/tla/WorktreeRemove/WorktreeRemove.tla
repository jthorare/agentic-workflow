---- MODULE WorktreeRemove ----
\* 'sindri worktree remove' in three steps (PR 5587, issue 5497): mark the tree under the command gate, let git delete it
\* outside the gate, drop the record under the gate again. One tree, two remove requests, one create for the same folder,
\* a person who edits or hand-deletes the folder, and a serve that stops (or dies) and starts again.
\* One action per real atomic step; above each, the code it models.
EXTENDS Naturals, FiniteSets

CONSTANTS Removers,        \* the remove requests (the CLI, a sweep, board_settle), e.g. {r1, r2}
          Creator,         \* one 'worktree create' for the same folder
          NoOne,           \* nobody holds the gate
          MaxTries,        \* how often one request is sent again
          MaxRestarts      \* how often serve stops and starts again

Procs == Removers \cup {Creator}

VARIABLES pc,              \* where each request is
          gate,            \* who holds the process-wide command gate
          mark,            \* the in-memory "being removed" mark of the tree (WorktreeRemovals)
          record,          \* the registry has a record of the tree
          disk,            \* the folder: whole (clean), dirty, half (a remove was cut off: no '.git'), gone
          up,              \* serve runs
          tries, restarts
vars == <<pc, gate, mark, record, disk, up, tries, restarts>>

Removing == {"checks", "git", "deleting", "wait3", "drop"}   \* a remover between its mark and its end

TypeOK ==
    /\ pc \in [Procs -> {"idle", "gated", "checks", "git", "deleting", "wait3", "drop", "done"}]
    /\ gate \in Procs \cup {NoOne}
    /\ mark \in BOOLEAN /\ record \in BOOLEAN /\ up \in BOOLEAN
    /\ disk \in {"whole", "dirty", "half", "gone"}
    /\ tries \in [Procs -> 0..MaxTries]
    /\ restarts \in 0..MaxRestarts

Init ==
    /\ pc = [p \in Procs |-> "idle"]
    /\ gate = NoOne /\ mark = FALSE /\ record = TRUE /\ disk = "whole" /\ up = TRUE
    /\ tries = [p \in Procs |-> 0] /\ restarts = 0

\* TrackedWorktreeRemoval.Remove step 1, CreateWorktreeService via the command chain: ICommandGate.Enter
Enter(p) ==
    /\ up /\ pc[p] = "idle" /\ gate = NoOne
    /\ gate' = p /\ pc' = [pc EXCEPT ![p] = "gated"]
    /\ UNCHANGED <<mark, record, disk, up, tries, restarts>>

\* SND-API-009: the gate stayed busy for 5 s; the request ends and nothing changed
Busy(p) ==
    /\ up /\ pc[p] = "idle" /\ gate # NoOne
    /\ pc' = [pc EXCEPT ![p] = "done"]
    /\ UNCHANGED <<gate, mark, record, disk, up, tries, restarts>>

\* TrackedWorktreeRemoval.Remove step 1, under the gate: the record is still tracked and nobody removes the tree -> mark it
Mark(p) ==
    /\ pc[p] = "gated" /\ p \in Removers
    /\ gate' = NoOne
    /\ IF record /\ ~mark
         THEN mark' = TRUE /\ pc' = [pc EXCEPT ![p] = "checks"]
         ELSE mark' = mark /\ pc' = [pc EXCEPT ![p] = "done"]      \* SND-WT-006 not tracked, or SND-WT-007 being removed
    /\ UNCHANGED <<record, disk, up, tries, restarts>>

\* TrackedWorktreeRemoval.Remove step 2, outside the gate: HeldBy, Unpushed (read only). A folder with changes or without '.git' is refused.
Checks(p) ==
    /\ pc[p] = "checks"
    /\ IF disk \in {"dirty", "half"}
         THEN mark' = FALSE /\ pc' = [pc EXCEPT ![p] = "done"]      \* SND-WT-004; the finally clears the mark
         ELSE mark' = mark /\ pc' = [pc EXCEPT ![p] = IF disk = "gone" THEN "wait3" ELSE "git"]
    /\ UNCHANGED <<gate, record, disk, up, tries, restarts>>

\* GitWorktrees.RemoveWorktree: 'git worktree remove' starts. It refuses a tree that became dirty; else it deletes '.git' first.
GitStart(p) ==
    /\ pc[p] = "git"
    /\ IF disk = "dirty"
         THEN mark' = FALSE /\ disk' = disk /\ pc' = [pc EXCEPT ![p] = "done"]
         ELSE mark' = mark /\ disk' = "half" /\ pc' = [pc EXCEPT ![p] = "deleting"]
    /\ UNCHANGED <<gate, record, up, tries, restarts>>

\* git ends on its own. No fairness: it may never end, and nothing but Stop ends it.
GitEnd(p) ==
    /\ pc[p] = "deleting"
    /\ disk' = "gone" /\ pc' = [pc EXCEPT ![p] = "wait3"]
    /\ UNCHANGED <<gate, mark, record, up, tries, restarts>>

\* TrackedWorktreeRemoval.Remove step 3: ICommandGate.Enter again
Enter3(p) ==
    /\ pc[p] = "wait3" /\ gate = NoOne
    /\ gate' = p /\ pc' = [pc EXCEPT ![p] = "drop"]
    /\ UNCHANGED <<mark, record, disk, up, tries, restarts>>

\* step 3 found the gate busy three times: SND-API-009, the record stays for the next remove or sweep, the mark is cleared
GiveUp3(p) ==
    /\ pc[p] = "wait3" /\ gate # NoOne
    /\ mark' = FALSE /\ pc' = [pc EXCEPT ![p] = "done"]
    /\ UNCHANGED <<gate, record, disk, up, tries, restarts>>

\* step 3 under the gate: registry.Remove, tracking.Release, then the finally clears the mark
Drop(p) ==
    /\ pc[p] = "drop"
    /\ record' = FALSE /\ mark' = FALSE /\ gate' = NoOne /\ pc' = [pc EXCEPT ![p] = "done"]
    /\ UNCHANGED <<disk, up, tries, restarts>>

\* CreateWorktreeService.Handle under the gate: refused while the tree is marked; makes the tree when the folder is gone
Create ==
    /\ pc[Creator] = "gated"
    /\ gate' = NoOne /\ pc' = [pc EXCEPT ![Creator] = "done"]
    /\ IF ~mark /\ disk = "gone"
         THEN disk' = "whole" /\ record' = TRUE
         ELSE disk' = disk /\ record' = record
    /\ UNCHANGED <<mark, up, tries, restarts>>

\* a request is sent again
Again(p) ==
    /\ up /\ pc[p] = "done" /\ tries[p] < MaxTries
    /\ pc' = [pc EXCEPT ![p] = "idle"] /\ tries' = [tries EXCEPT ![p] = @ + 1]
    /\ UNCHANGED <<gate, mark, record, disk, up, restarts>>

\* a person edits a file in the tree
Edit ==
    /\ disk = "whole"
    /\ disk' = "dirty"
    /\ UNCHANGED <<pc, gate, mark, record, up, tries, restarts>>

\* a person deletes what a cut-off remove left (the SND-WT-004 message asks for it); not while git still deletes
HandDelete ==
    /\ disk = "half" /\ \A p \in Removers : pc[p] # "deleting"
    /\ disk' = "gone"
    /\ UNCHANGED <<pc, gate, mark, record, up, tries, restarts>>

\* 'sindri stop' or a crash, at any step: every request ends, the git child is ended (the folder stays as it is), the gate
\* and the in-memory mark are gone with the process
Stop ==
    /\ up
    /\ up' = FALSE /\ gate' = NoOne /\ mark' = FALSE /\ pc' = [p \in Procs |-> "done"]
    /\ UNCHANGED <<record, disk, tries, restarts>>

Restart ==
    /\ ~up /\ restarts < MaxRestarts
    /\ up' = TRUE /\ restarts' = restarts + 1 /\ pc' = [p \in Procs |-> "idle"]
    /\ UNCHANGED <<gate, mark, record, disk, tries>>

\* nothing is left to do: stutter, so TLC reports no deadlock
Quiet == (\A p \in Procs : pc[p] = "done") /\ UNCHANGED vars

Step(p) == Enter(p) \/ Busy(p) \/ Mark(p) \/ Checks(p) \/ GitStart(p) \/ Enter3(p) \/ GiveUp3(p) \/ Drop(p) \/ (p = Creator /\ Create)

Next == (\E p \in Procs : Step(p) \/ GitEnd(p) \/ Again(p)) \/ Edit \/ HandDelete \/ Stop \/ Restart \/ Quiet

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

\* The gate is always given back.
GateComesBack == (gate # NoOne) ~> (gate = NoOne)

\* The mark never blocks the tree for ever: again and again it is clear, or git is still deleting (which only a stop ends).
MarkClears == []<>(~mark \/ \E p \in Removers : pc[p] = "deleting")

\* ---- Witnesses: each must be VIOLATED ----
NeverDeleting == \A p \in Removers : pc[p] # "deleting"
NeverDropped == record
NeverCutOff == ~(disk = "half" /\ ~up)
NeverRefusedCreate == ~(pc[Creator] = "gated" /\ mark)
NeverGateTakenWhileGit == ~(gate # NoOne /\ \E p \in Removers : pc[p] = "deleting")
====
