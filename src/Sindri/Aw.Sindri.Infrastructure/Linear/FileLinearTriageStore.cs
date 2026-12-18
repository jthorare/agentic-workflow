using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Infrastructure.Linear;

/// <summary>
/// File-backed <see cref="ILinearTriageStore"/> under <c language="text">&lt;home&gt;/linear/triage-state.json</c> (#5249).
/// Missing file reads as empty; damaged or unreadable file returns an error naming the file and never overwrites it.
/// </summary>
/// <param name="file">The JSON file path.</param>
internal sealed class FileLinearTriageStore(string file) : ILinearTriageStore, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async ValueTask<Result<LinearTriageStateSnapshot>> Read(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadLocked(cancellationToken).ConfigureAwait(false);
            return loaded.IsError ? loaded.Error : ToSnapshot(loaded.Value);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public ValueTask<Result<Unit>> RecordAction(LinearTriageRecord record, LinearTriageReceipt receipt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(receipt);
        return Mutate(state =>
        {
            var decisions = (state.Decisions ?? []).Where(d => !string.Equals(d.IssueKey, record.IssueKey, StringComparison.OrdinalIgnoreCase)).Append(record).ToList();
            var receipts = (state.Receipts ?? []).Where(r => !string.Equals(r.ClientKey, receipt.ClientKey, StringComparison.Ordinal)).Append(receipt).ToList();
            return state with { Decisions = decisions, Receipts = receipts };
        }, cancellationToken);
    }

    public ValueTask<Result<Unit>> MarkOnCallBaseline(DateTimeOffset at, CancellationToken cancellationToken) =>
        Mutate(state => state with { OnCallBaselineAt = state.OnCallBaselineAt ?? at }, cancellationToken);

    public ValueTask<Result<Unit>> RecordOnCallDelivery(string deliveryKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deliveryKey);
        return Mutate(state =>
        {
            var seen = new HashSet<string>(state.SeenDeliveries ?? [], StringComparer.Ordinal) { deliveryKey };
            return state with { SeenDeliveries = [.. seen.Order(StringComparer.Ordinal)] };
        }, cancellationToken);
    }

    public void Dispose() => _gate.Dispose();

    private async ValueTask<Result<Unit>> Mutate(Func<StoredLinearTriageState, StoredLinearTriageState> update, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadLocked(cancellationToken).ConfigureAwait(false);
            if (loaded.IsError)
            {
                return loaded.Error;
            }

            var updated = update(loaded.Value);
            return await WriteLocked(updated, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async ValueTask<Result<StoredLinearTriageState>> LoadLocked(CancellationToken cancellationToken)
    {
        if (!File.Exists(file))
        {
            return new StoredLinearTriageState();
        }

        try
        {
            var bytes = await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);
            var parsed = JsonSerializer.Deserialize(bytes, LinearTriageJsonContext.Default.StoredLinearTriageState);
            return parsed ?? new StoredLinearTriageState();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return SindriErrors.LedgerUnavailable.With($"Linear triage state at '{file}' could not be read: {e.Message}");
        }
    }

    private async ValueTask<Result<Unit>> WriteLocked(StoredLinearTriageState state, CancellationToken cancellationToken)
    {
        try
        {
            if (Path.GetDirectoryName(file) is { Length: > 0 } dir)
            {
                _ = Directory.CreateDirectory(dir);
            }

            var temp = file + ".tmp." + Guid.NewGuid().ToString("N");
            var bytes = JsonSerializer.SerializeToUtf8Bytes(state, LinearTriageJsonContext.Default.StoredLinearTriageState);
            await File.WriteAllBytesAsync(temp, bytes, cancellationToken).ConfigureAwait(false);
            File.Move(temp, file, overwrite: true);
            return Unit.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.LedgerUnavailable.With($"Linear triage state at '{file}' could not be written: {e.Message}");
        }
    }

    private static LinearTriageStateSnapshot ToSnapshot(StoredLinearTriageState state)
    {
        var decisions = new Dictionary<string, LinearTriageRecord>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in state.Decisions ?? [])
        {
            decisions[item.IssueKey] = item;
        }

        var receipts = new Dictionary<string, LinearTriageReceipt>(StringComparer.Ordinal);
        foreach (var item in state.Receipts ?? [])
        {
            receipts[item.ClientKey] = item;
        }

        var seen = new HashSet<string>(state.SeenDeliveries ?? [], StringComparer.Ordinal);
        return new LinearTriageStateSnapshot(state.OnCallBaselineAt, decisions, receipts, seen);
    }
}
