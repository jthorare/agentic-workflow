using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop;

/// <summary>Port: stores per-repo 'workshop_agent_read' opt-in state (default false), scrubbed World Graph reads, capsules, and durable run operations.</summary>
public interface IWorkshopToolStore
{
    /// <summary>Returns whether 'workshop_agent_read' has been explicitly enabled for <paramref name="repoKey"/> (always defaults to false).</summary>
    /// <param name="repoKey">Repository key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True only when explicitly opted in; false by default.</returns>
    public ValueTask<bool> IsAgentReadEnabled(string repoKey, CancellationToken cancellationToken);

    /// <summary>Sets the explicit 'workshop_agent_read' opt-in flag for <paramref name="repoKey"/>.</summary>
    /// <param name="repoKey">Repository key.</param>
    /// <param name="enabled">True to opt in, false to disable.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit on success.</returns>
    public ValueTask<Result<Unit>> SetAgentReadEnabled(string repoKey, bool enabled, CancellationToken cancellationToken);

    /// <summary>Reads the scrubbed World Graph map for a board and repo.</summary>
    /// <param name="boardKey">Board key.</param>
    /// <param name="repoKey">Repository key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The map snapshot (empty if no facts have been recorded yet).</returns>
    public ValueTask<WorkshopMapSnapshot> GetMap(string boardKey, string repoKey, CancellationToken cancellationToken);

    /// <summary>Lists all scrubbed evidence items belonging to <paramref name="boardKey"/>.</summary>
    /// <param name="boardKey">Board key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Scrubbed evidence items.</returns>
    public ValueTask<IReadOnlyList<WorkshopEvidenceItem>> ListEvidence(string boardKey, CancellationToken cancellationToken);

    /// <summary>Looks up a single evidence item by key across all boards so cross-board attempts can be refused cleanly.</summary>
    /// <param name="evidenceKey">Evidence key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The evidence item or null.</returns>
    public ValueTask<WorkshopEvidenceItem?> FindEvidence(string evidenceKey, CancellationToken cancellationToken);

    /// <summary>Lists all frozen capsules belonging to <paramref name="boardKey"/>.</summary>
    /// <param name="boardKey">Board key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Frozen capsules.</returns>
    public ValueTask<IReadOnlyList<WorkshopCapsuleItem>> ListCapsules(string boardKey, CancellationToken cancellationToken);

    /// <summary>Looks up a single capsule by key across all boards so cross-board attempts can be refused cleanly.</summary>
    /// <param name="capsuleKey">Capsule key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The capsule or null.</returns>
    public ValueTask<WorkshopCapsuleItem?> FindCapsule(string capsuleKey, CancellationToken cancellationToken);

    /// <summary>Reads the latest Multiverse observation comparison for <paramref name="boardKey"/>.</summary>
    /// <param name="boardKey">Board key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The comparison snapshot or null.</returns>
    public ValueTask<WorkshopCompareSnapshot?> GetComparison(string boardKey, CancellationToken cancellationToken);

    /// <summary>Looks up a durable capsule run operation by its 'op_id'.</summary>
    /// <param name="operationKey">Durable operation key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The operation record or null.</returns>
    public ValueTask<WorkshopRunOperation?> FindOperation(string operationKey, CancellationToken cancellationToken);

    /// <summary>Persists a newly queued capsule run operation.</summary>
    /// <param name="operation">Operation to persist.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The stored operation.</returns>
    public ValueTask<Result<WorkshopRunOperation>> QueueOperation(WorkshopRunOperation operation, CancellationToken cancellationToken);
}
