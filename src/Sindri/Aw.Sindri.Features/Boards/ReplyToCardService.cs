using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// One reply from a card, sent at most once: the id and destination are reserved in the ledger, the reply goes out, and only then is it recorded as replied.
/// A send that cannot be proven keeps its reservation and shows as uncertain; a repeat of the id never sends again.
/// </summary>
internal sealed class ReplyToCardService(IBoardCards cards, CardReplyTargets targets, CardReplySender sender, CardReplyRecords records, ICallerContextAccessor callers)
    : IService<ReplyToCardRequest, ReplyToCardResponse>
{
    private const int TextMax = 4000;

    public async ValueTask<Result<ReplyToCardResponse>> Handle(ReplyToCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("a reply needs a caller");
        }

        var card = BoardCardCalls.Card(request.Card);
        if (card.IsError)
        {
            return card.Error;
        }

        if (request.ReplyId is not { } reply || !Sendable(request))
        {
            return SindriErrors.InvalidInput.With($"a reply needs a new lower-case UUID, 1 to {TextMax} characters, the card version and the target");
        }

        var fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(request.Text)));
        var saved = await records.Store.Find(card.Value, reply, cancellationToken).ConfigureAwait(false);
        if (saved.IsError)
        {
            return saved.Error;
        }

        if (saved.Value is { } earlier)
        {
            return Replay(earlier, fingerprint, caller.Actor);
        }

        return await Send(request, new Draft(card.Value, reply, caller.Actor, fingerprint), cancellationToken).ConfigureAwait(false);
    }

    // the first send under this id: resolve where it goes, then deliver it
    private async ValueTask<Result<ReplyToCardResponse>> Send(ReplyToCardRequest request, Draft draft, CancellationToken cancellationToken)
    {
        var head = await records.Ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var target = await Target(draft.Card, request, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return target.Error;
        }

        var intent = new BoardCardReplyRequested(draft.Card, draft.Reply, draft.Caller, target.Value.Launch, target.Value.Route, target.Value.Canonical,
            draft.Fingerprint, request.ExpectedVersion, request.ExpectedTarget);
        return await Deliver(intent, target.Value, request.Text, head.Value, cancellationToken).ConfigureAwait(false);
    }

    private static bool Sendable(ReplyToCardRequest request) =>
        !string.IsNullOrWhiteSpace(request.Text) && request.Text.Length <= TextMax && request.ExpectedVersion >= 1 && !string.IsNullOrWhiteSpace(request.ExpectedTarget);

    // where this reply goes now, refused unless it is still where the sender saw it and can take the text
    private async ValueTask<Result<CardReplyTarget>> Target(BoardCardId card, ReplyToCardRequest request, CancellationToken cancellationToken)
    {
        var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (read.Value is not { } detail)
        {
            return SindriErrors.CardNotFound.With($"No card {card.Value}");
        }

        var target = await targets.Resolve(detail, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return target.Error;
        }

        if (!string.Equals(target.Value.Token, request.ExpectedTarget, StringComparison.Ordinal))
        {
            return SindriErrors.InvalidInput.With("stale_target: where this reply goes has changed; nothing was sent (fix: read the card again)");
        }

        return target.Value.Terminal is not null && request.Text.Any(static c => char.IsControl(c) || c is '\u2028' or '\u2029')
            ? SindriErrors.InvalidInput.With("a terminal takes one line without control characters; nothing was sent")
            : target.Value;
    }

    private static Result<ReplyToCardResponse> Replay(SavedCardReply saved, string fingerprint, string actor)
    {
        if (!string.Equals(saved.Request.Fingerprint, fingerprint, StringComparison.Ordinal) || !string.Equals(saved.Request.Caller, actor, StringComparison.Ordinal))
        {
            return SindriErrors.InvalidInput.With("reply_conflict: this reply id was used for another reply; nothing was sent");
        }

        return saved.Outcome switch
        {
            EventTypes.BoardCardReplied => new ReplyToCardResponse(saved.Request.ReplyId, "delivered"),
            EventTypes.BoardCardReplyRejected => SindriErrors.InvalidInput.With($"{saved.Code}: this reply was refused; send it again with a new id"),
            EventTypes.BoardCardReplyReconciled => SindriErrors.InvalidInput.With("This reply was released without proof of delivery; send it again with a new id."),
            _ => new ReplyToCardResponse(saved.Request.ReplyId, "uncertain"),
        };
    }

    private async ValueTask<Result<ReplyToCardResponse>> Deliver(BoardCardReplyRequested intent, CardReplyTarget target, string text, long head, CancellationToken cancellationToken)
    {
        if (records.Held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var opened = records.Store.Open(intent);
        if (opened.IsError)
        {
            return opened.Error;
        }

        using var attempt = opened.Value;
        var claimed = await attempt.Claim(target.Canonical, target.Token, head, grant, cancellationToken).ConfigureAwait(false);
        if (claimed.IsError)
        {
            return claimed.Error;
        }

        if (claimed.Value.AlreadyRecorded)
        {
            return new ReplyToCardResponse(intent.ReplyId, "uncertain");
        }

        var send = await sender.Send(target, text, intent.Caller).ConfigureAwait(false);
        return await Record(attempt, intent.ReplyId, text, send, grant).ConfigureAwait(false);
    }

    // only a proven send or a proven refusal ends the reservation
    private static async ValueTask<Result<ReplyToCardResponse>> Record(ICardReplyAttempt attempt, BoardReplyId reply, string text, (CardReplySend Sent, Error? Why) send, LeaseGrant grant)
    {
        var uncertain = new ReplyToCardResponse(reply, "uncertain");
        switch (send.Sent)
        {
            case CardReplySend.Sent:
                var confirmed = await attempt.Confirm(text, grant, CancellationToken.None).ConfigureAwait(false);
                return confirmed.IsError ? uncertain : new ReplyToCardResponse(reply, "delivered");
            case CardReplySend.Refused:
                var rejected = await attempt.Reject(send.Why?.Code ?? SindriErrors.InvalidInput.Code, grant, CancellationToken.None).ConfigureAwait(false);
                return rejected.IsError ? uncertain : send.Why ?? SindriErrors.InvalidInput.With("nothing was sent");
            case CardReplySend.Unknown:
            default:
                return uncertain;
        }
    }

    private sealed record Draft(BoardCardId Card, BoardReplyId Reply, string Caller, string Fingerprint);
}
