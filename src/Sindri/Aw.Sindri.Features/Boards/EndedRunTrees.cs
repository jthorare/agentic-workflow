using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Removes the worktrees of ended workflow runs (issue 6199). A settled card takes its runs' trees with it, but a run of a card with no PR is never settled. The branch stays. Every check
/// (<see cref="EndedRunChecks"/>) is made for one tree right before its remove, never from the list the pass started with. The remove is never forced.
/// </summary>
/// <param name="list">The trees the runs made.</param>
/// <param name="checks">Why a tree stays.</param>
/// <param name="removal">Removes one tree, after its own checks: a process in it, unpushed commits, changes.</param>
/// <param name="worktrees">The profile's wait.</param>
/// <param name="kept">Where the reasons of this pass go.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class EndedRunTrees(EndedRunList list, EndedRunChecks checks, TrackedWorktreeRemoval removal, ILaunchWorktrees worktrees, EndedRunKept kept)
{
    /// <summary>One pass over every checkout of the profile.</summary>
    /// <param name="cancellationToken">Cancels the reads and the checks.</param>
    /// <returns>How many trees went; the error of a read without which no tree can be named.</returns>
    public async ValueTask<Result<int>> Run(CancellationToken cancellationToken)
    {
        var listed = await list.Read(cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var keep = await worktrees.KeepAfterRun(cancellationToken).ConfigureAwait(false);
        var reasons = new Dictionary<string, string>(StringComparer.Ordinal);
        var removed = 0;
        foreach (var found in listed.Value)
        {
            var reason = await checks.Stays(found, keep, cancellationToken).ConfigureAwait(false);
            if (reason is null)
            {
                var gone = await removal.RemoveUntracked(found.Tree, mergedHead: null, cancellationToken).ConfigureAwait(false);
                reason = gone.IsError ? gone.Error.Message : null;
                removed += gone.IsError ? 0 : 1;
            }

            if (reason is not null)
            {
                reasons[found.Tree.Path] = reason;
            }
        }

        kept.Replace(reasons);
        return removed;
    }
}
