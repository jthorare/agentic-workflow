using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Infrastructure.Linear;

/// <summary>
/// File-backed <see cref="ILinearTriageStore"/> under <c language="text">&lt;home&gt;/linear/triage-state.json</c> (#5249).
/// Missing file reads as empty; damaged, null, or unreadable file returns an error naming the file and never overwrites it.
/// </summary>
/// <param name="file">The JSON file path.</param>
internal sealed class FileLinearTriageStore(string file) : ILinearTriageStore
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(LinearTriageJsonContext.Default);
    private readonly Lock _gate = new();

    public ValueTask<Result<LinearTriageStateSnapshot>> Read(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var loaded = LoadLocked();
            return ValueTask.FromResult<Result<LinearTriageStateSnapshot>>(loaded.IsError ? loaded.Error : ToSnapshot(loaded.Value));
        }
    }

    public ValueTask<Result<Unit>> RecordAction(LinearTriageRecord record, LinearTriageReceipt receipt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(receipt);
        return ValueTask.FromResult(Mutate(state =>
        {
            var decisions = (state.Decisions ?? []).Where(d => !string.Equals(d.IssueKey, record.IssueKey, StringComparison.OrdinalIgnoreCase)).Append(record).ToList();
            var receipts = (state.Receipts ?? []).Where(r => !string.Equals(r.ClientKey, receipt.ClientKey, StringComparison.Ordinal)).Append(receipt).ToList();
            return state with { Decisions = decisions, Receipts = receipts };
        }));
    }

    public ValueTask<Result<Unit>> MarkOnCallBaseline(DateTimeOffset at, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Mutate(state => state with { OnCallBaselineAt = state.OnCallBaselineAt ?? at }));

    public ValueTask<Result<Unit>> RecordOnCallDelivery(string deliveryKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deliveryKey);
        return ValueTask.FromResult(Mutate(state =>
        {
            var seen = new HashSet<string>(state.SeenDeliveries ?? [], StringComparer.Ordinal) { deliveryKey };
            return state with { SeenDeliveries = [.. seen.Order(StringComparer.Ordinal)] };
        }));
    }

    private Result<Unit> Mutate(Func<StoredLinearTriageState, StoredLinearTriageState> update)
    {
        lock (_gate)
        {
            var loaded = LoadLocked();
            return loaded.IsError ? loaded.Error : WriteLocked(update(loaded.Value));
        }
    }

    private Result<StoredLinearTriageState> LoadLocked()
    {
        if (!File.Exists(file))
        {
            return new StoredLinearTriageState();
        }

        try
        {
            var parsed = AwJson.Deserialize<StoredLinearTriageState>(File.ReadAllBytes(file), _json);
            return parsed.IsError
                ? SindriErrors.LedgerUnavailable.With($"Linear triage state at '{file}' could not be read: {parsed.Error.Message}")
                : parsed.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.LedgerUnavailable.With($"Linear triage state at '{file}' could not be read: {e.Message}");
        }
    }

    private Result<Unit> WriteLocked(StoredLinearTriageState state)
    {
        try
        {
            if (Path.GetDirectoryName(file) is { Length: > 0 } dir)
            {
                OwnerOnly.EnsureDirectory(dir);
            }

            OwnerOnly.WriteAtomically(file, AwJson.Serialize(state, _json));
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
