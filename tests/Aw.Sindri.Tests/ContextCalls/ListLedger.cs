using Aw.Kernel;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Tests.ContextCalls;

/// <summary>A read-only ledger over a fixed list of events that counts its reads and the events it handed out.</summary>
internal sealed class ListLedger(LedgerEvent[] events) : ILedgerStore, ILedgerReader
{
    private readonly long _headSequence = events.Length == 0 ? 0 : events.Max(static e => e.Sequence);

    /// <summary>How many ReadAfter and Scan calls it answered.</summary>
    public int Reads { get; private set; }

    /// <summary>How many events those calls returned.</summary>
    public int Returned { get; private set; }

    public ValueTask<Result<LedgerAppend>> Append(LedgerEntry entry, LeaseGrant grant, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<LedgerEvent>>> ReadAfter(long sequence, int max, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(Count([.. events.Where(e => e.Sequence > sequence).Take(max)])));

    public ValueTask<Result<LedgerEvent?>> Latest(string type, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<LedgerEvent?>> ByKey(string idempotencyKey, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<LedgerEvent?>> LatestByKeyPrefix(string keyPrefix, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<long>> Head(CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(_headSequence));

    public ValueTask<Result<SchemaStatus>> Schema(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<LedgerScan>> Scan(long sequence, int max, LedgerFilter filter, CancellationToken cancellationToken)
    {
        var upper = filter.UpperFrom(sequence);
        var kept = Count([.. events.Where(e => e.Sequence > sequence && e.Sequence <= upper && filter.Keeps(e)).Take(max)]);
        return ValueTask.FromResult(Results.Success(filter.Scanned(sequence, _headSequence, max, kept)));
    }

    private IReadOnlyList<LedgerEvent> Count(IReadOnlyList<LedgerEvent> page)
    {
        Reads++;
        Returned += page.Count;
        return page;
    }
}
