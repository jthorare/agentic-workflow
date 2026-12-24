using Aw.Kernel;

namespace Aw.Sindri.Core.Linear;

/// <summary>Persists local Linear triage decisions, <c language="text">LinearClientId</c> idempotency receipts, and on-call intake deduplication/baseline state (#5249).</summary>
public interface ILinearTriageStore
{
    /// <summary>Reads the current triage state snapshot.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The snapshot, or an error if the backing store is damaged or unreadable.</returns>
    public ValueTask<Result<LinearTriageStateSnapshot>> Read(CancellationToken cancellationToken);

    /// <summary>Records one triage action and its idempotency receipt atomically.</summary>
    /// <param name="record">The triage record for the issue.</param>
    /// <param name="receipt">The client-id idempotency receipt.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit on success, or an error without modifying a damaged store.</returns>
    public ValueTask<Result<Unit>> RecordAction(LinearTriageRecord record, LinearTriageReceipt receipt, CancellationToken cancellationToken);

    /// <summary>Records the on-call baseline timestamp so existing backlog issues are skipped on first enable.</summary>
    /// <param name="at">The baseline timestamp.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit on success.</returns>
    public ValueTask<Result<Unit>> MarkOnCallBaseline(DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Records an on-call polled delivery key so duplicate polls never trigger a second workflow run.</summary>
    /// <param name="deliveryKey">The stable delivery key.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit on success.</returns>
    public ValueTask<Result<Unit>> RecordOnCallDelivery(string deliveryKey, CancellationToken cancellationToken);
}
