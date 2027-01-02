using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Removes the worktrees of ended workflow runs (issue 6199) and of ended agents opened on cards (issue 7651), and the .NET build output of finished trees that stay. A settled card takes its runs'
/// trees with it, but a run of a card with no PR is never settled. The branch stays. Every check (<see cref="EndedRunChecks"/>) is made for one tree right before its remove, never from the list the
/// pass started with. The remove is never forced.
/// </summary>
/// <param name="list">The trees the launches made.</param>
/// <param name="reads">The cards and pull requests, read once a pass.</param>
/// <param name="checks">Why a tree stays.</param>
/// <param name="removal">Removes one tree, after its own checks: a process in it, unpushed commits, changes.</param>
/// <param name="output">Deletes build output.</param>
/// <param name="kept">Where the reasons of the service's pass go.</param>
[AwService(AwServiceLifetime.Scoped)]
[AwService(AwServiceLifetime.Scoped, typeof(ILocalWorktrees))]
internal sealed class EndedRunTrees(
    EndedRunList list, LocalTreeReads reads, EndedRunChecks checks, TrackedWorktreeRemoval removal, IBuildOutput output, EndedRunKept kept)
    : ILocalWorktrees
{
    // why: git deletes some 40,000 files a tree, and the service's other work waits for this pass; the next one is five minutes away
    internal const int PerPass = 20;

    /// <summary>One pass of the service over every checkout of the profile. It changes at most <see cref="PerPass"/> trees.</summary>
    /// <param name="cancellationToken">Cancels the reads and the checks.</param>
    /// <returns>How many trees went; the error of a read without which no tree can be named.</returns>
    public async ValueTask<Result<int>> Run(CancellationToken cancellationToken)
    {
        var swept = await Pass(repo: null, apply: true, PerPass, cancellationToken).ConfigureAwait(false);
        if (swept.IsError)
        {
            return swept.Error;
        }

        kept.Replace(swept.Value.Kept);
        return swept.Value.Removed.Count;
    }

    /// <inheritdoc/>
    public ValueTask<Result<LocalWorktreeSweep>> Sweep(string? repo, bool apply, CancellationToken cancellationToken) =>
        Pass(repo, apply, int.MaxValue, cancellationToken);

    private async ValueTask<Result<LocalWorktreeSweep>> Pass(string? repo, bool apply, int most, CancellationToken cancellationToken)
    {
        var listed = await list.Read(repo, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var facts = await reads.Read(listed.Value, cancellationToken).ConfigureAwait(false);
        if (facts.IsError)
        {
            return facts.Error;
        }

        var removed = new List<WorktreeView>();
        var cleared = new List<string>();
        var reasons = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var found in listed.Value)
        {
            var path = found.Tree.Path;
            if (removed.Count + cleared.Count >= most)
            {
                reasons[path] = "not looked at yet: the next pass goes on";
                continue;
            }

            var (reason, clears) = await One(found, facts.Value, apply, cancellationToken).ConfigureAwait(false);
            if (reason is null)
            {
                removed.Add(View(found.Tree));
                continue;
            }

            reasons[path] = reason;
            if (clears)
            {
                cleared.Add(path);
            }
        }

        return new LocalWorktreeSweep(removed, reasons, cleared);
    }

    // why one tree stays, or null when it went; and whether its build output went instead
    private async ValueTask<(string? Reason, bool Cleared)> One(CardWorktree found, LocalTreeFacts facts, bool apply, CancellationToken cancellationToken)
    {
        var verdict = await checks.Judge(found, facts, cancellationToken).ConfigureAwait(false);
        if (verdict.Reason is not { } reason)
        {
            return (await Remove(found.Tree, verdict, apply, cancellationToken).ConfigureAwait(false), false);
        }

        var path = found.Tree.Path;
        return (reason, verdict.Finished && output.Has(path) && (!apply || await output.Delete(path, cancellationToken).ConfigureAwait(false)));
    }

    private async ValueTask<string?> Remove(ManagedWorktree tree, TreeVerdict verdict, bool apply, CancellationToken cancellationToken)
    {
        if (!apply)
        {
            return null;
        }

        var gone = await removal.RemoveUntracked(tree, verdict.MergedHead, cancellationToken).ConfigureAwait(false);
        return gone.IsError ? gone.Error.Message : null;
    }

    private static WorktreeView View(ManagedWorktree tree) =>
        new(
            WorktreeId: null, tree.Path, tree.Repo, tree.Branch, tree.Strategy,
            Reclaimable: true, Tracked: false, Dirty: false, Merged: false, Missing: false, tree.Owner);
}
