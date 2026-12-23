using Aw.Kernel;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.CreateWorktree;

internal sealed partial class CreateWorktreeService
{
    /// <summary>
    /// The tree the caller holds at this path, after a person moved it to the request's branch ('git switch -c feat-x' in the 'feat/x' tree: both names share the folder 'feat-x' and so the id). The
    /// strategy is asked whether the folder is a checkout of that branch at the head it has now, so commits made since the switch don't matter. When it is, the record follows the tree
    /// (issue 5488): it gets the branch and a time of its own, like a tree made again, so the boards track the new branch and don't keep the old branch's PR. A folder on any other branch is the
    /// strategy's SND-WT-002. Null when nothing is held here, the record has this branch already, or the folder is gone or has no head to read: then <see cref="Make"/> answers.
    /// </summary>
    private async ValueTask<Result<WorktreeView>?> Switched(CreateWorktreeRequest request, Spot spot, ManagedWorktree? held, CancellationToken cancellationToken)
    {
        if (held is null || !SameSpot(held, spot) || string.Equals(held.Branch, request.Branch, StringComparison.Ordinal) || !inspector.HasGit(held.Path))   // why: read in a folder without its own '.git', HEAD is the HEAD of a checkout above it
        {
            return null;
        }

        var head = await worktrees.BaseOf(held.Path, "HEAD", cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return null;
        }

        var checkout = await worktrees.Ensure(new WorktreeRequest(spot.RepoRoot, head.Value, request.Branch, spot.Path), cancellationToken).ConfigureAwait(false);
        if (checkout.IsError)
        {
            return checkout.Error;
        }

        var moved = held with { Branch = request.Branch, CreatedAt = clock.GetUtcNow() };
        if (request.Base is { } named && await OtherBase(named, spot, moved, cancellationToken).ConfigureAwait(false) is { } other)
        {
            return other;
        }

        var added = await registry.Add(moved, cancellationToken).ConfigureAwait(false);
        if (added.IsError)
        {
            return added.Error;
        }

        await tracking.Track(moved, cancellationToken).ConfigureAwait(false);
        return WorktreeAccess.View(moved, await inspector.Inspect(moved, cancellationToken).ConfigureAwait(false));
    }
}
