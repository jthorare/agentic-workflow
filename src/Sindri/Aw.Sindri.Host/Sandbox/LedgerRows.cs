using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Host.Sandbox;

/// <summary>Reads every ledger row of one type, page by page (the sandbox reads that go to the ledger itself and never to views.db, whose projector may lag).</summary>
internal static class LedgerRows
{
    private const int Page = 500;

    // Never return a partial history. A skipped row could reopen learn mode or attribute a denial to the wrong repo.
    internal static async ValueTask<Result<List<T>>> Read<T>(ILedgerReader ledger, EventFactory events, string type, CancellationToken ct)
    {
        var rows = await Of(ledger, type, ct).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var values = new List<T>(rows.Value.Count);
        foreach (var row in rows.Value)
        {
            var payload = events.Payload<T>(row);
            if (payload.IsError)
            {
                return payload.Error;
            }

            values.Add(payload.Value);
        }

        return values;
    }

    /// <summary>Every row of <paramref name="type"/>, oldest first.</summary>
    /// <param name="ledger">The ledger, read-only.</param>
    /// <param name="type">The event type.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rows, or the ledger's error.</returns>
    internal static async ValueTask<Result<List<LedgerEvent>>> Of(ILedgerReader ledger, string type, CancellationToken cancellationToken)
    {
        var filter = new LedgerFilter(TypeFilter.Parse(type).Value, Item: null, ScanLimit: int.MaxValue);   // why: 'events_type_seq' finds the type's rows; a row window would walk the log in 5,000-row steps (#5996)
        var rows = new List<LedgerEvent>();
        var cursor = 0L;
        while (true)
        {
            var scan = await ledger.Scan(cursor, Page, filter, cancellationToken).ConfigureAwait(false);
            if (scan.IsError)
            {
                return scan.Error;
            }

            rows.AddRange(scan.Value.Events);
            if (scan.Value.ScannedTo <= cursor)
            {
                return rows;
            }

            cursor = scan.Value.ScannedTo;
        }
    }
}
