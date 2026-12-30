using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop.Tools;

/// <summary>File-backed <see cref="IWorkshopToolStore"/> keeping per-repo 'workshop_agent_read' flags (default false), scrubbed evidence, capsules, and durable ops.</summary>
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

    public async ValueTask<bool> IsAgentReadEnabled(string repoKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var doc = await LoadOrEmptyAsync(cancellationToken).ConfigureAwait(false);
            return doc.AgentReadEnabled.TryGetValue(repoKey, out var enabled) && enabled;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public ValueTask<Result<Unit>> SetAgentReadEnabled(string repoKey, bool enabled, CancellationToken cancellationToken) =>
        MutateAsync(doc => doc.AgentReadEnabled[repoKey] = enabled, cancellationToken);

    public async ValueTask<WorkshopMapSnapshot> GetMap(string boardKey, string repoKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var doc = await LoadOrEmptyAsync(cancellationToken).ConfigureAwait(false);
            return doc.Maps.TryGetValue(boardKey, out var found)
                ? found
                : new WorkshopMapSnapshot(boardKey, repoKey, 0, 0, [], []);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<IReadOnlyList<WorkshopEvidenceItem>> ListEvidence(string boardKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var doc = await LoadOrEmptyAsync(cancellationToken).ConfigureAwait(false);
            return [.. doc.Evidence.Where(e => string.Equals(e.BoardKey, boardKey, StringComparison.Ordinal))];
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<WorkshopEvidenceItem?> FindEvidence(string evidenceKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var doc = await LoadOrEmptyAsync(cancellationToken).ConfigureAwait(false);
            return doc.Evidence.FirstOrDefault(e => string.Equals(e.EvidenceKey, evidenceKey, StringComparison.Ordinal));
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<IReadOnlyList<WorkshopCapsuleItem>> ListCapsules(string boardKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var doc = await LoadOrEmptyAsync(cancellationToken).ConfigureAwait(false);
            return [.. doc.Capsules.Where(c => string.Equals(c.BoardKey, boardKey, StringComparison.Ordinal))];
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<WorkshopCapsuleItem?> FindCapsule(string capsuleKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var doc = await LoadOrEmptyAsync(cancellationToken).ConfigureAwait(false);
            return doc.Capsules.FirstOrDefault(c => string.Equals(c.CapsuleKey, capsuleKey, StringComparison.Ordinal));
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<WorkshopCompareSnapshot?> GetComparison(string boardKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var doc = await LoadOrEmptyAsync(cancellationToken).ConfigureAwait(false);
            return doc.Comparisons.TryGetValue(boardKey, out var found) ? found : null;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<WorkshopRunOperation?> FindOperation(string operationKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var doc = await LoadOrEmptyAsync(cancellationToken).ConfigureAwait(false);
            return doc.Operations.FirstOrDefault(o => string.Equals(o.OperationKey, operationKey, StringComparison.Ordinal));
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<Result<WorkshopRunOperation>> QueueOperation(WorkshopRunOperation operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var saved = await MutateAsync(doc => doc.Operations.Add(operation), cancellationToken).ConfigureAwait(false);
        return saved.IsError ? saved.Error : operation;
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

    private async ValueTask<Result<Unit>> MutateAsync(Action<WorkshopToolsStateDocument> mutate, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var doc = await LoadOrEmptyAsync(cancellationToken).ConfigureAwait(false);
            mutate(doc);
            return await SaveAsync(doc, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async ValueTask<WorkshopToolsStateDocument> LoadOrEmptyAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return Empty();
        }

        try
        {
            var bytes = await File.ReadAllBytesAsync(_filePath, cancellationToken).ConfigureAwait(false);
            var parsed = AwJson.Deserialize<WorkshopToolsStateDocument>(bytes, _jsonOptions);
            return parsed.IsSuccess ? parsed.Value : Empty();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return Empty();
        }
    }

    private async ValueTask<Result<Unit>> SaveAsync(WorkshopToolsStateDocument doc, CancellationToken cancellationToken)
    {
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                OwnerOnly.EnsureDirectory(dir);
            }

            var json = AwJson.Serialize(doc, _jsonOptions);
            var temp = string.Create(CultureInfo.InvariantCulture, $"{_filePath}.{Environment.ProcessId}.tmp");
            await File.WriteAllBytesAsync(temp, json, cancellationToken).ConfigureAwait(false);
            File.Move(temp, _filePath, overwrite: true);
            return Unit.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.WorkshopApprovalsUnusable.With($"workshop tool state could not be written: {e.Message}");
        }
    }

    private static WorkshopToolsStateDocument Empty() =>
        new(1, new Dictionary<string, bool>(StringComparer.Ordinal), new Dictionary<string, WorkshopMapSnapshot>(StringComparer.Ordinal), [], [], new Dictionary<string, WorkshopCompareSnapshot>(StringComparer.Ordinal), []);
}
