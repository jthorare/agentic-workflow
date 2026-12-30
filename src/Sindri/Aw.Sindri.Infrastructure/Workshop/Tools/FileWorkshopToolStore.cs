using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop.Tools;

/// <summary>
/// File-backed <see cref="IWorkshopToolStore"/> keeping per-repo 'workshop_agent_read' flags (default false),
/// scrubbed evidence, capsules, and atomically reconciled durable ops under 0600 permissions (failing closed on corruption).
/// </summary>
internal sealed class FileWorkshopToolStore : IWorkshopToolStore, IDisposable
{
    private static readonly JsonSerializerOptions _jsonOptions = AwJson.CreateOptions(WorkshopToolsJsonContext.Default, indented: true);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _filePath;

    internal FileWorkshopToolStore(string sindriHome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sindriHome);
        _filePath = Path.Combine(sindriHome, "workshop", "tools-state.json");
    }

    public ValueTask<Result<bool>> IsAgentReadEnabled(string repoKey, CancellationToken cancellationToken) =>
        ReadAsync(doc => doc.AgentReadEnabled.TryGetValue(repoKey, out var enabled) && enabled, cancellationToken);

    public ValueTask<Result<Unit>> SetAgentReadEnabled(string repoKey, bool enabled, CancellationToken cancellationToken) =>
        MutateAsync(doc => doc.AgentReadEnabled[repoKey] = enabled, cancellationToken);

    public ValueTask<Result<string?>> FindBoardRepo(string boardKey, CancellationToken cancellationToken) =>
        ReadAsync(doc => FindRepoForBoard(doc, boardKey), cancellationToken);

    public ValueTask<Result<WorkshopMapSnapshot>> GetMap(string boardKey, string repoKey, CancellationToken cancellationToken) =>
        ReadAsync(
            doc => doc.Maps.TryGetValue(boardKey, out var found) ? found : new WorkshopMapSnapshot(boardKey, repoKey, 0, 0, [], []),
            cancellationToken);

    public ValueTask<Result<IReadOnlyList<WorkshopEvidenceItem>>> ListEvidence(string boardKey, CancellationToken cancellationToken) =>
        ReadAsync<IReadOnlyList<WorkshopEvidenceItem>>(
            doc => [.. doc.Evidence.Where(e => string.Equals(e.BoardKey, boardKey, StringComparison.Ordinal))],
            cancellationToken);

    public ValueTask<Result<WorkshopEvidenceItem?>> FindEvidence(string evidenceKey, CancellationToken cancellationToken) =>
        ReadAsync(doc => doc.Evidence.FirstOrDefault(e => string.Equals(e.EvidenceKey, evidenceKey, StringComparison.Ordinal)), cancellationToken);

    public ValueTask<Result<IReadOnlyList<WorkshopCapsuleItem>>> ListCapsules(string boardKey, CancellationToken cancellationToken) =>
        ReadAsync<IReadOnlyList<WorkshopCapsuleItem>>(
            doc => [.. doc.Capsules.Where(c => string.Equals(c.BoardKey, boardKey, StringComparison.Ordinal))],
            cancellationToken);

    public ValueTask<Result<WorkshopCapsuleItem?>> FindCapsule(string capsuleKey, CancellationToken cancellationToken) =>
        ReadAsync(doc => doc.Capsules.FirstOrDefault(c => string.Equals(c.CapsuleKey, capsuleKey, StringComparison.Ordinal)), cancellationToken);

    public ValueTask<Result<WorkshopCompareSnapshot?>> GetComparison(string boardKey, CancellationToken cancellationToken) =>
        ReadAsync(doc => doc.Comparisons.TryGetValue(boardKey, out var found) ? found : null, cancellationToken);

    public ValueTask<Result<WorkshopRunOperation?>> FindOperation(string operationKey, CancellationToken cancellationToken) =>
        ReadAsync(doc => doc.Operations.FirstOrDefault(o => string.Equals(o.OperationKey, operationKey, StringComparison.Ordinal)), cancellationToken);

    public async ValueTask<Result<WorkshopRunOperation>> QueueOperation(WorkshopRunOperation operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsError)
            {
                return loaded.Error;
            }

            var doc = loaded.Value;
            var existing = doc.Operations.FirstOrDefault(o => string.Equals(o.OperationKey, operation.OperationKey, StringComparison.Ordinal));
            if (existing is not null)
            {
                return string.Equals(existing.BoardKey, operation.BoardKey, StringComparison.Ordinal)
                    && string.Equals(existing.RepoKey, operation.RepoKey, StringComparison.Ordinal)
                    ? existing
                    : SindriErrors.WorkshopScopeRefused.With($"operation '{operation.OperationKey}' belongs to another board or repo");
            }

            doc.Operations.Add(operation);
            var saved = Save(doc);
            return saved.IsError ? saved.Error : operation;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    internal ValueTask<Result<Unit>> RecordMap(WorkshopMapSnapshot map, CancellationToken cancellationToken) =>
        MutateAsync(doc => doc.Maps[map.BoardKey] = map, cancellationToken);

    internal ValueTask<Result<Unit>> AddEvidence(WorkshopEvidenceItem item, CancellationToken cancellationToken) =>
        MutateAsync(doc => doc.Evidence.Add(item), cancellationToken);

    internal ValueTask<Result<Unit>> AddCapsule(WorkshopCapsuleItem item, CancellationToken cancellationToken) =>
        MutateAsync(doc => doc.Capsules.Add(item), cancellationToken);

    internal ValueTask<Result<Unit>> SetComparison(WorkshopCompareSnapshot snapshot, CancellationToken cancellationToken) =>
        MutateAsync(doc => doc.Comparisons[snapshot.BoardKey] = snapshot, cancellationToken);

    public void Dispose() => _gate.Dispose();

    private async ValueTask<Result<T>> ReadAsync<T>(Func<WorkshopToolsStateDocument, T> selector, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
            return loaded.IsError ? loaded.Error : selector(loaded.Value);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async ValueTask<Result<Unit>> MutateAsync(Action<WorkshopToolsStateDocument> mutate, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsError)
            {
                return loaded.Error;
            }

            mutate(loaded.Value);
            return Save(loaded.Value);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async ValueTask<Result<WorkshopToolsStateDocument>> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return Empty();
        }

        try
        {
            var bytes = await File.ReadAllBytesAsync(_filePath, cancellationToken).ConfigureAwait(false);
            var parsed = AwJson.Deserialize<WorkshopToolsStateDocument>(bytes, _jsonOptions);
            return parsed.IsError || parsed.Value.Version != 1
                ? SindriErrors.WorkshopApprovalsUnusable.With("workshop tool state file is corrupt or has an unsupported format")
                : parsed.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return SindriErrors.WorkshopApprovalsUnusable.With($"workshop tool state file could not be read: {e.Message}");
        }
    }

    private Result<Unit> Save(WorkshopToolsStateDocument doc)
    {
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                OwnerOnly.EnsureDirectory(dir);
            }

            var json = AwJson.Serialize(doc, _jsonOptions);
            OwnerOnly.WriteAtomically(_filePath, json);
            return Unit.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.WorkshopApprovalsUnusable.With($"workshop tool state could not be written: {e.Message}");
        }
    }

    private static string? FindRepoForBoard(WorkshopToolsStateDocument doc, string boardKey)
    {
        if (doc.Maps.TryGetValue(boardKey, out var map))
        {
            return map.RepoKey;
        }

        if (doc.Comparisons.TryGetValue(boardKey, out var cmp))
        {
            return cmp.RepoKey;
        }

        return FindRepoInLists(doc, boardKey);
    }

    private static string? FindRepoInLists(WorkshopToolsStateDocument doc, string boardKey) =>
        doc.Evidence.FirstOrDefault(e => string.Equals(e.BoardKey, boardKey, StringComparison.Ordinal))?.RepoKey
        ?? doc.Capsules.FirstOrDefault(c => string.Equals(c.BoardKey, boardKey, StringComparison.Ordinal))?.RepoKey
        ?? doc.Operations.FirstOrDefault(o => string.Equals(o.BoardKey, boardKey, StringComparison.Ordinal))?.RepoKey;

    private static WorkshopToolsStateDocument Empty() =>
        new(1, new Dictionary<string, bool>(StringComparer.Ordinal), new Dictionary<string, WorkshopMapSnapshot>(StringComparer.Ordinal), [], [], new Dictionary<string, WorkshopCompareSnapshot>(StringComparer.Ordinal), []);
}
