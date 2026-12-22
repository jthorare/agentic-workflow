using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.Boards;

/// <summary>A recorded reply and how it ended.</summary>
/// <param name="Request">The recorded intent.</param>
/// <param name="Outcome">The type of the event that ended it; null while delivery is unknown or running.</param>
/// <param name="Code">The refusal's reason when it was rejected.</param>
public sealed record SavedCardReply(BoardCardReplyRequested Request, string? Outcome, string? Code);

/// <summary>Durable card replies (port): each send is reserved before it leaves and recorded once it arrived.</summary>
public interface ICardReplyStore
{
    /// <summary>The reply recorded under this id.</summary>
    /// <param name="card">The card.</param>
    /// <param name="reply">The reply id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The saved reply, or null when the id is unused.</returns>
    public ValueTask<Result<SavedCardReply?>> Find(BoardCardId card, BoardReplyId reply, CancellationToken cancellationToken);

    /// <summary>The card's send that has not ended.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The recorded intent, or null when nothing is outstanding.</returns>
    public ValueTask<Result<BoardCardReplyRequested?>> Pending(BoardCardId card, CancellationToken cancellationToken);

    /// <summary>Takes the lock of one attempt.</summary>
    /// <param name="request">The intent.</param>
    /// <returns>The attempt, or target_busy while another sender holds it.</returns>
    public Result<ICardReplyAttempt> Open(BoardCardReplyRequested request);
}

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
    /// <param name="grant">The held lease.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The append.</returns>
    public ValueTask<Result<LedgerAppend>> Confirm(string text, LeaseGrant grant, CancellationToken cancellationToken);

    /// <summary>Records a proven refusal and frees the destination.</summary>
    /// <param name="code">The reason.</param>
    /// <param name="grant">The held lease.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The append.</returns>
    public ValueTask<Result<LedgerAppend>> Reject(string code, LeaseGrant grant, CancellationToken cancellationToken);

    /// <summary>Frees the destination of an uncertain send after someone checked the conversation. Nothing is sent.</summary>
    /// <param name="grant">The held lease.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The append.</returns>
    public ValueTask<Result<LedgerAppend>> Release(LeaseGrant grant, CancellationToken cancellationToken);
}
