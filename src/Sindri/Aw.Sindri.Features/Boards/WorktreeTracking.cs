using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Records a worktree command's change at once (issue 5328), so the boards show the tree without waiting for the 'board-pr-sweep' service. A repo whose checkout has no usable origin has
/// no 'owner/name', so no PR can belong to its trees and nothing is recorded; the service tries again once it has one. An event the ledger refuses is logged and left for the service.
/// </summary>
/// <param name="events">Writes the events.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="repos">The 'owner/name' of a checkout.</param>
/// <param name="views">The tracked rows: a release names the one it ends.</param>
/// <param name="logger">Where a missed event is logged.</param>
internal sealed partial class WorktreeTracking(WorktreeEvents events, HeldLease held, BoardRepos repos, IViewReader views, ILogger<WorktreeTracking> logger) : IWorktreeTracking
{
    public async ValueTask Track(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        if (await repos.Of(worktree.RepoRoot, cancellationToken).ConfigureAwait(false) is not { } repo)
        {
            return;
        }

        if (held.Current is not { } grant)
        {
            LogMissed(logger, worktree.Ref, SindriErrors.NotRunning.Code);
            return;
        }

        var recorded = await events.Tracked(worktree, repo, grant, cancellationToken).ConfigureAwait(false);
        if (recorded.IsError)
        {
            LogMissed(logger, worktree.Ref, recorded.Error.Code);
        }
    }

    public async ValueTask Release(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        var read = await views.Get<WorktreeRow>(ViewNames.Worktrees, worktree.Ref, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            LogMissed(logger, worktree.Ref, read.Error.Code);
            return;
        }

        if (read.Value is not { } row)
        {
            return;
        }

        if (held.Current is not { } grant)
        {
            LogMissed(logger, worktree.Ref, SindriErrors.NotRunning.Code);
            return;
        }

        var recorded = await events.Released(row, grant, cancellationToken).ConfigureAwait(false);
        if (recorded.IsError)
        {
            LogMissed(logger, worktree.Ref, recorded.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The boards don't know about the change to worktree {Worktree} yet ({Code}); the board-pr-sweep service records it on its next run")]
    private static partial void LogMissed(ILogger logger, string worktree, string code);
}
