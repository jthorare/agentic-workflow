using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop;

/// <summary>Port: stores per-repo 'workshop_agent_read' opt-in state (default false), scrubbed World Graph reads, capsules, and durable run operations.</summary>
public interface IWorkshopToolStore
{
    /// <summary>Returns whether 'workshop_agent_read' has been explicitly enabled for <paramref name="repoKey"/> (always defaults to false).</summary>
    /// <param name="repoKey">Repository key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True only when explicitly opted in; false by default; SND-WORKSHOP-004 when state is unreadable.</returns>
    public ValueTask<Result<bool>> IsAgentReadEnabled(string repoKey, CancellationToken cancellationToken);

    /// <summary>Sets the explicit 'workshop_agent_read' opt-in flag for <paramref name="repoKey"/>.</summary>
    /// <param name="repoKey">Repository key.</param>
    /// <param name="enabled">True to opt in, false to disable.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit on success, or SND-WORKSHOP-004 when state is unreadable or unwritable.</returns>
    public ValueTask<Result<Unit>> SetAgentReadEnabled(string repoKey, bool enabled, CancellationToken cancellationToken);

    /// <summary>Resolves the repository key owning <paramref name="boardKey"/> if any state has been recorded for that board.</summary>
    /// <param name="boardKey">Board key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The owning repo key, null when no state exists for the board, or SND-WORKSHOP-004 when state is unreadable.</returns>
    public ValueTask<Result<string?>> FindBoardRepo(string boardKey, CancellationToken cancellationToken);

    /// <summary>Reads the scrubbed World Graph map for a board and repo.</summary>
    /// <param name="boardKey">Board key.</param>
    /// <param name="repoKey">Repository key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The map snapshot (empty if no facts have been recorded yet), or SND-WORKSHOP-004 when state is unreadable.</returns>
    public ValueTask<Result<WorkshopMapSnapshot>> GetMap(string boardKey, string repoKey, CancellationToken cancellationToken);

    /// <summary>Lists all scrubbed evidence items belonging to <paramref name="boardKey"/>.</summary>
    /// <param name="boardKey">Board key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Scrubbed evidence items, or SND-WORKSHOP-004 when state is unreadable.</returns>
    public ValueTask<Result<IReadOnlyList<WorkshopEvidenceItem>>> ListEvidence(string boardKey, CancellationToken cancellationToken);

    /// <summary>Looks up a single evidence item by key across all boards so cross-board attempts can be refused cleanly.</summary>
    /// <param name="evidenceKey">Evidence key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The evidence item, null when absent, or SND-WORKSHOP-004 when state is unreadable.</returns>
    public ValueTask<Result<WorkshopEvidenceItem?>> FindEvidence(string evidenceKey, CancellationToken cancellationToken);

    /// <summary>Lists all frozen capsules belonging to <paramref name="boardKey"/>.</summary>
    /// <param name="boardKey">Board key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Frozen capsules, or SND-WORKSHOP-004 when state is unreadable.</returns>
    public ValueTask<Result<IReadOnlyList<WorkshopCapsuleItem>>> ListCapsules(string boardKey, CancellationToken cancellationToken);

    /// <summary>Looks up a single capsule by key across all boards so cross-board attempts can be refused cleanly.</summary>
    /// <param name="capsuleKey">Capsule key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The capsule, null when absent, or SND-WORKSHOP-004 when state is unreadable.</returns>
    public ValueTask<Result<WorkshopCapsuleItem?>> FindCapsule(string capsuleKey, CancellationToken cancellationToken);

    /// <summary>Reads the latest Multiverse observation comparison for <paramref name="boardKey"/>.</summary>
    /// <param name="boardKey">Board key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The comparison snapshot, null when absent, or SND-WORKSHOP-004 when state is unreadable.</returns>
    public ValueTask<Result<WorkshopCompareSnapshot?>> GetComparison(string boardKey, CancellationToken cancellationToken);

    /// <summary>Looks up a durable capsule run operation by its 'op_id'.</summary>
    /// <param name="operationKey">Durable operation key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The operation record, null when absent, or SND-WORKSHOP-004 when state is unreadable.</returns>
    public ValueTask<Result<WorkshopRunOperation?>> FindOperation(string operationKey, CancellationToken cancellationToken);

    /// <summary>Atomically checks and inserts a capsule run operation by 'op_id' (reconciling matching board/repo or refusing cross-board collisions with SND-WORKSHOP-019).</summary>
    /// <param name="operation">Operation to persist.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The stored or reconciled operation, SND-WORKSHOP-019 on cross-board op_id collision, or SND-WORKSHOP-004 when state is unreadable.</returns>
    public ValueTask<Result<WorkshopRunOperation>> QueueOperation(WorkshopRunOperation operation, CancellationToken cancellationToken);
}
