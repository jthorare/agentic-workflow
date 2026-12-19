models: src/Sindri/Aw.Sindri.Core/Worktrees/TrackedWorktreeRemoval.cs
# WorktreeRemove

- **Models:** `sindri worktree remove` in three steps (PR 5587, issue 5497). Step 1 takes the command gate, checks that the record is still tracked and sets the in-memory mark of the tree (`WorktreeRemovals`). Step 2 runs outside the gate: the read-only checks, then `git worktree remove`. Step 3 takes the gate again, drops the record and clears the mark.
  - Actors: two remove requests for one tree (the CLI, a sweep, `board_settle`), one `worktree create` for the same folder, a person who edits or hand-deletes the folder, and a serve that stops or dies at any step and starts again.
  - git may never end. Nothing but a stop ends it, and a stop leaves the folder half removed (no `.git`).
  - A stop loses the gate and the mark with the process. The record and the folder stay as they are.
- **Invariants:**
  - `GateFreeWhileGitRuns`: no request holds the gate while it reads the tree, while git runs or while it waits for step 3.
  - `OneRemoveAtATime`: never two removes of the one tree between mark and end.
  - `MarkMeansARemoveRuns`: the mark is set exactly while a remove of the tree runs. No mark is left that nobody clears.
  - `TypeOK` is the shape.
- **Properties:**
  - `DropOnlyWhenGone`: the record is dropped only when the folder is gone.
  - `CreateLeavesAMarkedTree`: a create changes nothing while the tree is marked.
  - `GateComesBack`: the gate is always given back.
  - `MarkClears`: again and again the mark is clear, or git is still deleting.
- **Fairness:** weak fairness on every step of Sindri's own code. None on git's end, a person's action, a stop or a resend: none of them has to happen.
- **Bounds:** 2 remove requests and 1 create, each sent up to 3 times, 1 stop and restart.
- **Witnesses:** the five `gaps/*.cfg` are reachability checks. Each says a state is never reached (git deleting, a record dropped, a folder cut off by a stop, a create refused by the mark, the gate taken by another request while git deletes) and must fail.
- **Not modelled:** more than one tree (the mark is per tree, and the gate is the only state trees share). The 5 s wait for the gate: a busy gate is a refusal here. The process scan (`HeldBy`) and the unpushed-commit count: both are read-only and end in the same refusal as a dirty tree. A sweep's own loop over trees.
- **Run:** `scripts/tlc-check.sh --witnesses specs/tla/WorktreeRemove`
