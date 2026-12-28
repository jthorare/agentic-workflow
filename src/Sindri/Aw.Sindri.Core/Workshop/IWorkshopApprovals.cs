using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop;

/// <summary>Port: which steps a person approved, by repo, folder and hash. It lives under Sindri's home, never in a repo.</summary>
public interface IWorkshopApprovals
{
    /// <summary>The approval of these steps.</summary>
    /// <param name="repo">The repo's name.</param>
    /// <param name="root">The repo's folder (<see cref="WorkshopTarget.Root"/>).</param>
    /// <param name="hash">The hash of the steps.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The approval, null when there is none, or SND-WORKSHOP-004 when the store can't be read.</returns>
    public ValueTask<Result<WorkshopApproval?>> Find(string repo, string root, string hash, CancellationToken cancellationToken);

    /// <summary>Keeps an approval. Steps that are approved already keep their first one.</summary>
    /// <param name="approval">The approval.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The kept approval, or SND-WORKSHOP-004.</returns>
    public ValueTask<Result<WorkshopApproval>> Keep(WorkshopApproval approval, CancellationToken cancellationToken);
}
