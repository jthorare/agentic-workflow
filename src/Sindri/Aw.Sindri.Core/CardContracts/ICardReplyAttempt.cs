using Aw.Kernel;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>One locked attempt; disposing releases the lock and keeps the reservation.</summary>
public interface ICardReplyAttempt : IDisposable
{
    /// <summary>Reserves the destination and records the intent.</summary>
    /// <param name="canonical">The destination resolved now.</param>
    /// <param name="fingerprint">The token of that destination.</param>
    /// <param name="resolvedThrough">The ledger head read before resolving.</param>
    /// <param name="grant">The held lease.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The append; AlreadyRecorded means this id was claimed before.</returns>
    public ValueTask<Result<LedgerAppend>> Claim(string canonical, string fingerprint, long resolvedThrough, LeaseGrant grant, CancellationToken cancellationToken);

    /// <summary>Records the delivered text and frees the destination.</summary>
    /// <param name="text">The text.</param>
    /// <param name="unconfirmed">True when nothing proves that the agent took it.</param>
    /// <param name="grant">The held lease.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The append.</returns>
    public ValueTask<Result<LedgerAppend>> Confirm(string text, bool unconfirmed, LeaseGrant grant, CancellationToken cancellationToken);

    /// <summary>Records a proven refusal and frees the destination.</summary>
    /// <param name="code">The reason.</param>
    /// <param name="grant">The held lease.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The append.</returns>
    public ValueTask<Result<LedgerAppend>> Reject(string code, LeaseGrant grant, CancellationToken cancellationToken);

    /// <summary>Frees the destination of an uncertain send after someone checked the conversation. Nothing is sent.</summary>
    /// <param name="by">The actor who releases it, recorded on the event.</param>
    /// <param name="grant">The held lease.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The append.</returns>
    public ValueTask<Result<LedgerAppend>> Release(string by, LeaseGrant grant, CancellationToken cancellationToken);
}
