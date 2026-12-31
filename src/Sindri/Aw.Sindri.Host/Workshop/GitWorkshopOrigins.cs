using Aw.Sindri.Core.FixProofs;
using Aw.Workshop.Core;

namespace Aw.Sindri.Host.Workshop;

/// <summary>Uses the registered repository to check the origin of a Workshop checkout.</summary>
internal sealed class GitWorkshopOrigins(IProofGit git) : IWorkshopOrigins
{
    public async ValueTask<WorkshopOrigin> Of(WorkshopTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        var (commit, doubt) = await git.Origin(target.Root, target.Worktree, cancellationToken).ConfigureAwait(false);
        return new WorkshopOrigin(commit, doubt);
    }
}
