using Aw.Kernel;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Testing;

/// <summary>Canonical in-memory <see cref="ILinearTriageStore"/>; passes <see cref="LinearTriageStoreContractTests"/>.</summary>
public sealed class FakeLinearTriageStore : ILinearTriageStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, LinearTriageRecord> _decisions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, LinearTriageReceipt> _receipts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private DateTimeOffset? _baseline;
    private int _recordActionCalls;

    /// <summary>Gets or sets an error returned by <see cref="Read"/> and all mutations (mirroring a damaged file).</summary>
    public Error? ReadError { get; set; }

    /// <summary>Gets or sets an error returned by write operations (<see cref="RecordAction"/>, <see cref="MarkOnCallBaseline"/>, <see cref="RecordOnCallDelivery"/>).</summary>
    public Error? WriteError { get; set; }

    /// <summary>Gets or sets a 1-based <see cref="RecordAction"/> call number that fails with <see cref="ScheduledWriteError"/>.</summary>
    public int? FailRecordActionOnCall { get; set; }

    /// <summary>Gets or sets the error returned when <see cref="FailRecordActionOnCall"/> triggers.</summary>
    public Error? ScheduledWriteError { get; set; }

    public ValueTask<Result<LinearTriageStateSnapshot>> Read(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (ReadError is { } error)
            {
                return ValueTask.FromResult<Result<LinearTriageStateSnapshot>>(error);
            }

            return ValueTask.FromResult<Result<LinearTriageStateSnapshot>>(new LinearTriageStateSnapshot(
                _baseline,
                new Dictionary<string, LinearTriageRecord>(_decisions, StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, LinearTriageReceipt>(_receipts, StringComparer.Ordinal),
                new HashSet<string>(_seen, StringComparer.Ordinal)));
        }
    }

    public ValueTask<Result<Unit>> RecordAction(LinearTriageRecord record, LinearTriageReceipt receipt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(receipt);
        lock (_gate)
        {
            _recordActionCalls++;
            if ((ReadError ?? WriteError) is { } error)
            {
                return ValueTask.FromResult<Result<Unit>>(error);
            }

            if (FailRecordActionOnCall == _recordActionCalls && ScheduledWriteError is { } scheduled)
            {
                return ValueTask.FromResult<Result<Unit>>(scheduled);
            }

            _decisions[record.IssueKey] = record;
            _receipts[receipt.ClientKey] = receipt;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }
    }

    public ValueTask<Result<Unit>> MarkOnCallBaseline(DateTimeOffset at, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if ((ReadError ?? WriteError) is { } error)
            {
                return ValueTask.FromResult<Result<Unit>>(error);
            }

            _baseline ??= at;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }
    }

    public ValueTask<Result<Unit>> RecordOnCallDelivery(string deliveryKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deliveryKey);
        lock (_gate)
        {
            if ((ReadError ?? WriteError) is { } error)
            {
                return ValueTask.FromResult<Result<Unit>>(error);
            }

            _ = _seen.Add(deliveryKey);
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }
    }
}
