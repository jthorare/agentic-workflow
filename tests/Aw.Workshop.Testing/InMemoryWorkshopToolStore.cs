using Aw.Kernel;
using Aw.Workshop.Core;

namespace Aw.Workshop.Testing;

public sealed class InMemoryWorkshopToolStore : IWorkshopToolStore
{
    public IDictionary<string, bool> Enabled { get; } = new Dictionary<string, bool>(StringComparer.Ordinal);

    public IDictionary<string, WorkshopMapSnapshot> Maps { get; } = new Dictionary<string, WorkshopMapSnapshot>(StringComparer.Ordinal);

    public IList<WorkshopEvidenceItem> Evidence { get; } = [];

    public IList<WorkshopCapsuleItem> Capsules { get; } = [];

    public IDictionary<string, WorkshopCompareSnapshot> Comparisons { get; } = new Dictionary<string, WorkshopCompareSnapshot>(StringComparer.Ordinal);

    public IList<WorkshopRunOperation> Operations { get; } = [];

    public ValueTask<Result<bool>> IsAgentReadEnabled(string repoKey, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(Enabled.TryGetValue(repoKey, out var v) && v));

    public ValueTask<Result<Unit>> SetAgentReadEnabled(string repoKey, bool enabled, CancellationToken cancellationToken)
    {
        Enabled[repoKey] = enabled;
        return ValueTask.FromResult(Results.Success(Unit.Value));
    }

    public ValueTask<Result<string?>> FindBoardRepo(string boardKey, CancellationToken cancellationToken)
    {
        var repo = Maps.TryGetValue(boardKey, out var map) ? map.RepoKey
            : Comparisons.TryGetValue(boardKey, out var cmp) ? cmp.RepoKey
            : Evidence.FirstOrDefault(e => string.Equals(e.BoardKey, boardKey, StringComparison.Ordinal))?.RepoKey
            ?? Capsules.FirstOrDefault(c => string.Equals(c.BoardKey, boardKey, StringComparison.Ordinal))?.RepoKey
            ?? Operations.FirstOrDefault(o => string.Equals(o.BoardKey, boardKey, StringComparison.Ordinal))?.RepoKey;
        return ValueTask.FromResult(Results.Success(repo));
    }

    public ValueTask<Result<WorkshopMapSnapshot>> GetMap(string boardKey, string repoKey, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(Maps.TryGetValue(boardKey, out var map) ? map : new WorkshopMapSnapshot(boardKey, repoKey, 0, 0, [], [])));

    public ValueTask<Result<IReadOnlyList<WorkshopEvidenceItem>>> ListEvidence(string boardKey, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<IReadOnlyList<WorkshopEvidenceItem>>([.. Evidence.Where(e => string.Equals(e.BoardKey, boardKey, StringComparison.Ordinal))]));

    public ValueTask<Result<WorkshopEvidenceItem?>> FindEvidence(string evidenceKey, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(Evidence.FirstOrDefault(e => string.Equals(e.EvidenceKey, evidenceKey, StringComparison.Ordinal))));

    public ValueTask<Result<IReadOnlyList<WorkshopCapsuleItem>>> ListCapsules(string boardKey, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<IReadOnlyList<WorkshopCapsuleItem>>([.. Capsules.Where(c => string.Equals(c.BoardKey, boardKey, StringComparison.Ordinal))]));

    public ValueTask<Result<WorkshopCapsuleItem?>> FindCapsule(string capsuleKey, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(Capsules.FirstOrDefault(c => string.Equals(c.CapsuleKey, capsuleKey, StringComparison.Ordinal))));

    public ValueTask<Result<WorkshopCompareSnapshot?>> GetComparison(string boardKey, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(Comparisons.TryGetValue(boardKey, out var c) ? c : null));

    public ValueTask<Result<WorkshopRunOperation?>> FindOperation(string operationKey, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(Operations.FirstOrDefault(o => string.Equals(o.OperationKey, operationKey, StringComparison.Ordinal))));

    public ValueTask<Result<WorkshopRunOperation>> QueueOperation(WorkshopRunOperation operation, CancellationToken cancellationToken)
    {
        var existing = Operations.FirstOrDefault(o => string.Equals(o.OperationKey, operation.OperationKey, StringComparison.Ordinal));
        if (existing is not null)
        {
            return ValueTask.FromResult<Result<WorkshopRunOperation>>(
                string.Equals(existing.BoardKey, operation.BoardKey, StringComparison.Ordinal)
                && string.Equals(existing.RepoKey, operation.RepoKey, StringComparison.Ordinal)
                    ? existing
                    : WorkshopErrors.WorkshopScopeRefused.With($"operation '{operation.OperationKey}' belongs to another board or repo"));
        }

        Operations.Add(operation);
        return ValueTask.FromResult(Results.Success(operation));
    }
}
