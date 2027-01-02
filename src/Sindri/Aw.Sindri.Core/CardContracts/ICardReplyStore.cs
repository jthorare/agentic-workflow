using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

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
