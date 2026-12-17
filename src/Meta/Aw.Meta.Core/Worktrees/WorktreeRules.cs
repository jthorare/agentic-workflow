using System.Globalization;
using Aw.Meta.Core.Watch;

namespace Aw.Meta.Core.Worktrees;

/// <summary>
/// The rules that decide whether a worktree may be removed. All must hold, so every failing one is reported. The work must be
/// proven finished: an ended pull request (merged or closed) with nothing unpushed, or, with no pull request, its head in origin/main (a live tree on a fresh branch is protected by rules 4 and 7),
/// or a bugfix run naming it at its HEAD whose GitHub issue a merged pull request closed (#2753).
/// Nothing about age is among them (a worktree untouched for weeks may still be work in progress); the one time rule is a change
/// trigger, "changed since the last full sweep (when it started)".
/// </summary>
internal static class WorktreeRules
{
    private const int ListedPaths = 3;

    /// <summary>Judges one worktree.</summary>
    /// <param name="facts">What the inspector found.</param>
    /// <returns>Removable when no rule fails; otherwise kept, with every failing rule's reason.</returns>
    internal static WorktreeVerdict Judge(WorktreeFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        List<string> reasons = [];
        Protected(facts, reasons);
        if (facts.NotDiscarded is { } notDiscarded)
        {
            reasons.Add("--discarded: " + notDiscarded);
        }

        if (facts.GatePr is { } gate)
        {
            GateTree(facts, gate, reasons);
        }
        else
        {
            Merged(facts, reasons);
            KeptForLane(facts, reasons);
            if (facts.Discarded is null && facts.FinishedBugfix is null && facts.UnpushedCommits > 0 && !(facts.PrState is null && facts.HeadMerged))
            {
                reasons.Add(string.Create(CultureInfo.InvariantCulture, $"{facts.UnpushedCommits} commit(s) are on no remote branch"));
            }
        }

        Untouched(facts, reasons);
        return new WorktreeVerdict(reasons.Count == 0 ? WorktreeDecision.Removable : WorktreeDecision.Kept, reasons);
    }

    // Rules 5 and 6: never the main worktree, the shared checkout, a locked one, one whose directory is gone, one outside the roots.
    private static void Protected(WorktreeFacts facts, List<string> reasons)
    {
        if (facts.IsMainWorktree)
        {
            reasons.Add("this is the main worktree");
        }

        if (facts.IsSharedCheckout)
        {
            reasons.Add("this is the team's shared checkout");
        }

        if (facts.Locked)
        {
            reasons.Add(LockedReason(facts));
        }

        DoneOnBranch(facts, reasons);

        if (facts.DirectoryMissing)
        {
            reasons.Add("its directory is missing (git worktree prune clears the entry)");
        }

        if (!facts.UnderAllowedRoot)
        {
            reasons.Add("it is outside the allowed worktree roots");
        }
    }

    // Rule 5's text: "locked for 3 h (git worktree lock): shots queued". The age is a note for whoever reads the line (issue 4604):
    // no lock expires, and a lock of any age keeps the tree.
    private static string LockedReason(WorktreeFacts facts)
    {
        var locked = "locked" + LockAge(facts.LockedFor) + " (git worktree lock)";
        return string.IsNullOrWhiteSpace(facts.LockReason) ? locked : locked + ": " + LockReasonText.OneLine(facts.LockReason);
    }

    // Whole minutes under an hour, whole hours under two days, whole days after. Nothing under a minute (a lock just set), for an
    // unknown time, or for a lock file dated after now (a clock that moved back).
    private static string LockAge(TimeSpan? lockedFor) => lockedFor switch
    {
        null => string.Empty,
        { } age when age < TimeSpan.FromMinutes(1) => string.Empty,
        { } age when age < TimeSpan.FromHours(1) => string.Create(CultureInfo.InvariantCulture, $" for {(int)age.TotalMinutes} min"),
        { } age when age < TimeSpan.FromHours(48) => string.Create(CultureInfo.InvariantCulture, $" for {(int)age.TotalHours} h"),
        { } age => string.Create(CultureInfo.InvariantCulture, $" for {(int)age.TotalDays} d"),
    };

    // --done frees a detached tree; with keepBranchTrees on it also frees a branch tree (#4552), so only the off switch refuses it.
    private static void DoneOnBranch(WorktreeFacts facts, List<string> reasons)
    {
        if (facts.Done && facts.Branch is not null && facts.GatePr is null && !facts.KeepBranchTrees)
        {
            reasons.Add("--done: the tree is on a branch, not detached");
        }
    }

    // The main checkout is not a pull request branch; calling it "no pull request" reads like unfinished work.
    private static string NoPullRequest(WorktreeFacts facts) => facts.IsMainWorktree ? "main checkout" : "no pull request";

    // A branch with no pull request is finished only when its head is in origin/main (pushed is not enough, #2703); idle and unchanged-since-the-last-sweep still guard a live tree.
    private static void NoPullRequestReasons(WorktreeFacts facts, List<string> reasons)
    {
        if (facts.IsMainWorktree)
        {
            reasons.Add("main checkout (never swept)");
        }
        else
        {
            // A fresh branch cut from main looks finished (head in origin/main, nothing inside at this instant); only an explicit --include-no-pr sweep may remove one.
            if (facts.KeepNoPr && facts.Discarded is null && facts.FinishedBugfix is null)
            {
                reasons.Add("kept: no PR (pass --include-no-pr to remove)");
            }

            // Pushed is not finished: a lane pushes its fix branch before the PR opens, and its gates run in the tree (#2703). Only --discarded or a finished bugfix run (its issue closed by a merged PR, #2753) removes an unmerged one.
            if (facts.Discarded is null && facts.FinishedBugfix is null && !facts.HeadMerged)
            {
                reasons.Add("unmerged branch, no PR (in-progress work)");
            }

            // Rule 7 needs a recorded sweep; without one a live tree on a fresh branch would look unchanged.
            if (facts.NoPreviousSweep && facts.Discarded is null)
            {
                reasons.Add("no previous sweep to compare with");
            }
        }
    }

    // With worktrees.keepBranchTrees on, a non-gate tree on a branch whose pull request ended is a lane's reusable tree: only the lane's --done frees it (#4552).
    private static void KeptForLane(WorktreeFacts facts, List<string> reasons)
    {
        if (facts.KeepBranchTrees && !facts.Done && facts.Branch is not null && facts.PrState is PrState.Merged or PrState.Closed)
        {
            reasons.Add("kept until the lane's --done names it (worktrees.keepBranchTrees)");
        }
    }

    // Rule 1: a detached worktree that is not a gate tree is removed only by --done (see DetachedReasons); a branch with a pull request only when it ended (merged or closed) with nothing unpushed (a squash-merged head is never in origin/main, #2659); a branch with none when its head is in origin/main.
    private static void Merged(WorktreeFacts facts, List<string> reasons)
    {
        if (facts.Branch is null)
        {
            DetachedReasons(facts, reasons);
            return;
        }

        var pr = facts.PrNumber is { } number ? string.Create(CultureInfo.InvariantCulture, $"PR #{number}") : NoPullRequest(facts);
        if (facts.PrState == PrState.Open)
        {
            reasons.Add(pr + " is still open");
        }

        if (facts.PrState is null)
        {
            NoPullRequestReasons(facts, reasons);
        }

        if (facts.HeadMerged || facts.PrState is null)
        {
            return;
        }

        if (facts.PrState is PrState.Closed or PrState.Merged)
        {
            EndedReasons(facts, pr, facts.PrState.Value.ToString().ToLowerInvariant(), reasons);
        }
        else
        {
            reasons.Add($"not merged into origin/main ({pr}{(facts.PrState is { } state ? " is " + state.ToString().ToLowerInvariant() : string.Empty)})");
        }
    }

    // Only the owning lane's --done (or a finished bugfix run naming it, #2753) frees a detached tree, so the keep reason names that command with the tree's path (#5031) (the unpushed-commits reason in Judge checks its HEAD). --done also waives rule 7, like --discarded (#2544, #2560); a finished bugfix run does not, so rule 7 still guards its tree.
    private static void DetachedReasons(WorktreeFacts facts, List<string> reasons)
    {
        if (!facts.Done && facts.FinishedBugfix is null)
        {
            reasons.Add($"detached, not a gate tree: the owning lane runs worktree-sweep --path {facts.Path} --done");
        }
    }

    // A gate tree is aw-meta's own throwaway checkout: removable once its pull request ended, no gate run is using it, and its head holds nothing but the gate's merge.
    private static void GateTree(WorktreeFacts facts, int gate, List<string> reasons)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"gate tree of #{gate}");
        if (facts.PrState is null)
        {
            reasons.Add($"{name}: the pull request's state is unknown");
        }
        else if (facts.PrState == PrState.Open)
        {
            reasons.Add($"{name}: its pull request is still open");
        }

        if (facts.GateRunning)
        {
            reasons.Add(string.Create(CultureInfo.InvariantCulture, $"a gate run for #{gate} is running"));
        }

        if (!facts.HeadMerged && !facts.HeadIsGateMerge)
        {
            reasons.Add("gate tree: HEAD is neither merged into origin/main nor the gate's own merge commit");
        }
    }

    // Rules 2 and 4 and the change trigger: nothing uncommitted or untracked beyond build output, no process in it, and (for a worktree that is not a gate tree) nothing changed since the last sweep started.
    private static void Untouched(WorktreeFacts facts, List<string> reasons)
    {
        Changed(facts, reasons);

        if (facts.DirtyEntries.Count > 0)
        {
            var more = facts.DirtyEntries.Count > ListedPaths ? string.Create(CultureInfo.InvariantCulture, $" (+{facts.DirtyEntries.Count - ListedPaths} more)") : string.Empty;
            reasons.Add("uncommitted or untracked files: " + string.Join(", ", facts.DirtyEntries.Take(ListedPaths)) + more);
        }

        foreach (var process in facts.Occupants.Take(ListedPaths))
        {
            reasons.Add(string.Create(CultureInfo.InvariantCulture, $"in use by pid {process.Pid} ({Short(process.Command)})"));
        }

        if (facts.Occupants.Count > ListedPaths)
        {
            reasons.Add(string.Create(CultureInfo.InvariantCulture, $"in use by {facts.Occupants.Count - ListedPaths} more process(es)"));
        }
    }

    // Rule 7's reason (waived for a gate tree, --discarded and --done: the owning lane said it is finished): a tree whose pull request ended is compared with that time, any other with the last sweep's start.
    private static void Changed(WorktreeFacts facts, List<string> reasons)
    {
        if (facts.GatePr is not null || facts.Discarded is not null || facts.Done)
        {
            return;
        }

        if (facts.EndedAtUnknown)
        {
            reasons.Add(string.Create(CultureInfo.InvariantCulture, $"PR #{facts.PrNumber} ended, but when could not be read (kept)"));
        }
        else if (facts.ChangedSinceSweep)
        {
            reasons.Add(facts.ChangedSinceEnd
                ? string.Create(CultureInfo.InvariantCulture, $"changed since PR #{facts.PrNumber} {(facts.PrState == PrState.Merged ? "merged" : "closed")}")
                : SinceFullSweep(facts.SweepStartedAt));
        }
    }

    // A --path or --pr pass never moves the marker, so the reason says it is the last full sweep, and when that started.
    private static string SinceFullSweep(DateTimeOffset? started) =>
        started is { } at
            ? "changed since the last full sweep (" + at.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "Z)"
            : "changed since the last full sweep";

    // An ended (merged or closed) pull request's branch whose head is not in origin/main. A squash or rebase merge never leaves the
    // branch head in origin/main, so GitHub's state decides, not ancestry (#2659); unpushed commits, or pushed ones made after the
    // pull request ended (HEAD has commits the head GitHub recorded lacks), are new work. A tree behind that head (it never pulled
    // the last push) has none and may go; when git can't tell, the tree is kept.
    private static void EndedReasons(WorktreeFacts facts, string pr, string ended, List<string> reasons)
    {
        if (facts.UnpushedCommits > 0)
        {
            reasons.Add($"{pr} is {ended} but its head is not merged into origin/main and not on any remote");
        }

        if (facts.PrHead.Length > 0 && !string.Equals(facts.Head, facts.PrHead, StringComparison.Ordinal) && facts.CommitsAfterPrHead is not 0)
        {
            reasons.Add($"HEAD {Sha7(facts.Head)} is not {pr}'s head {Sha7(facts.PrHead)} (commits after it {ended})");
        }
    }

    private static string Sha7(string sha) => sha.Length > 7 ? sha[..7] : sha;

    private static string Short(string command) => command.Length > 60 ? command[..60] + "..." : command;
}
