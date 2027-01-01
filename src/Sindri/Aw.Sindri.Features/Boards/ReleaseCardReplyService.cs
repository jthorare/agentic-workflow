using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Frees the destination of an uncertain send. The caller says it checked the conversation; nothing is sent and no reply is recorded.</summary>
[AwUngatedCommand]
internal sealed class ReleaseCardReplyService(CardReplyRecords records, ICardWakes wakes, ICallerContextAccessor callers) : IService<ReleaseCardReplyRequest, ReplyToCardResponse>
{
    public async ValueTask<Result<ReplyToCardResponse>> Handle(ReleaseCardReplyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("a release needs a caller");
        }

        var card = BoardCardCalls.Card(request.Card);
        if (card.IsError)
        {
            return card.Error;
        }

        if (!BoardReplyId.TryFrom(request.Reply, out var reply))
        {
            return SindriErrors.InvalidInput.With("name the outstanding reply id");
        }

        var saved = await records.Store.Find(card.Value, reply, cancellationToken).ConfigureAwait(false);
        if (saved.IsError)
        {
            return saved.Error;
        }

        if (saved.Value is not { } found)
        {
            return await ReleaseWake(card.Value, reply, request.Reply, caller, cancellationToken).ConfigureAwait(false);
        }

        var released = new ReplyToCardResponse(reply, "released");
        if (found.Outcome is { } ended)
        {
            return string.Equals(ended, EventTypes.BoardCardReplyReconciled, StringComparison.Ordinal)
                ? released
                : SindriErrors.InvalidInput.With("reply_not_active: that send already ended");
        }

        return await Release(found, released, caller.Actor, cancellationToken).ConfigureAwait(false);
    }

    // An uncertain message of the card's queue (issue 6030) goes by the same route. Only a person says that they looked.
    private async ValueTask<Result<ReplyToCardResponse>> ReleaseWake(BoardCardId card, BoardReplyId reply, string request, CallerContext caller, CancellationToken cancellationToken)
    {
        var none = SindriErrors.InvalidInput.With("reply_not_active: no send with that id");
        if (!OwnerCaller.IsPerson(caller))
        {
            var wake = await wakes.Find(request, cancellationToken).ConfigureAwait(false);
            if (wake.IsError)
            {
                return wake.Error;
            }

            return wake.Value?.Card == card
                ? SindriErrors.WakeOwnerOnly.With("Only the owner or the paired phone releases this message, and has to look at the conversation first; nothing changed")
                : none;
        }

        var released = await wakes.Release(card, request, cancellationToken).ConfigureAwait(false);
        return released.IsError ? released.Error : released.Value ? new ReplyToCardResponse(reply, "released") : none;
    }

    private async ValueTask<Result<ReplyToCardResponse>> Release(SavedCardReply found, ReplyToCardResponse released, string by, CancellationToken cancellationToken)
    {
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
        var appended = await attempt.Release(by, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : released;
    }
}
