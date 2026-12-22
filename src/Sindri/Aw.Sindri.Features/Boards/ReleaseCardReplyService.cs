using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Frees the destination of an uncertain send. The caller says it checked the conversation; nothing is sent and no reply is recorded.</summary>
internal sealed class ReleaseCardReplyService(CardReplyRecords records, ICallerContextAccessor callers) : IService<ReleaseCardReplyRequest, ReplyToCardResponse>
{
    public async ValueTask<Result<ReplyToCardResponse>> Handle(ReleaseCardReplyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("a release needs a caller");
        }

        var card = BoardCardCalls.Card(request.Card);
        if (card.IsError)
        {
            return card.Error;
        }

        if (request.ReplyId is not { } reply)
        {
            return SindriErrors.InvalidInput.With("name the outstanding reply id");
        }

        var saved = await records.Store.Find(card.Value, reply, cancellationToken).ConfigureAwait(false);
        if (saved.IsError)
        {
            return saved.Error;
        }

        return saved.Value is { } found
            ? await Release(found, reply, cancellationToken).ConfigureAwait(false)
            : SindriErrors.InvalidInput.With("reply_not_active: no send with that id");
    }

    private async ValueTask<Result<ReplyToCardResponse>> Release(SavedCardReply found, BoardReplyId reply, CancellationToken cancellationToken)
    {
        var released = new ReplyToCardResponse(reply, "released");
        if (string.Equals(found.Outcome, EventTypes.BoardCardReplyReconciled, StringComparison.Ordinal))
        {
            return released;
        }

        if (found.Outcome is not null)
        {
            return SindriErrors.InvalidInput.With("reply_not_active: that send already ended");
        }

        if (records.Held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var opened = records.Store.Open(found.Request);
        if (opened.IsError)
        {
            return opened.Error;
        }

        using var attempt = opened.Value;
        var appended = await attempt.Release(grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : released;
    }
}
