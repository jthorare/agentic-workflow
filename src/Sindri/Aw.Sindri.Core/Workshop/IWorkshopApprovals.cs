using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop;

/// <summary>Port: which steps a person approved, by repo, folder and hash. It lives under Sindri's home, never in a repo.</summary>
public interface IWorkshopApprovals
{
    /// <summary>The approval of these steps.</summary>
    /// <param name="target">The checkout.</param>
    /// <param name="hash">The hash of the steps.</param>
    /// <param name="origin">Where the checkout's commits come from.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The approval, null when there is none, or SND-WORKSHOP-004 when the store can't be read.</returns>
    public ValueTask<Result<WorkshopApproval?>> Find(WorkshopTarget target, string hash, WorkshopOrigin origin, CancellationToken cancellationToken);

    /// <summary>The steps of the newest approval of this repo in this folder, so a person can see what changed since.</summary>
    /// <param name="target">The checkout.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The steps, null when there is no approval or its steps weren't kept, or SND-WORKSHOP-004.</returns>
    public ValueTask<Result<IReadOnlyList<WorkshopStep>?>> Previous(WorkshopTarget target, CancellationToken cancellationToken);

    /// <summary>Keeps an approval. Steps that are approved already keep their first one.</summary>
    /// <param name="approval">The approval.</param>
    /// <param name="steps">The steps it is a yes to; kept so that <see cref="Previous"/> can show them.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The kept approval, or SND-WORKSHOP-004.</returns>
    public ValueTask<Result<WorkshopApproval>> Keep(WorkshopApproval approval, IReadOnlyList<WorkshopStep> steps, CancellationToken cancellationToken);
}
