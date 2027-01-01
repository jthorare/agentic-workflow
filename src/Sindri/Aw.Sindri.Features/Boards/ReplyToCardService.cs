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
internal sealed class ReplyToCardService(IBoardCards cards, CardReplyTargets targets, CardReplySender sender, CardReplyRecords records, ICallerContextAccessor callers, ICardWakes wakes, CardReplyQueue queue)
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

        if (!BoardReplyId.TryFrom(request.Reply, out var reply) || !Sendable(request))
        {
            return SindriErrors.InvalidInput.With($"a reply needs a new lower-case UUID, 1 to {TextMax} characters, the card version and the target");
        }

        var fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(request.Text)));
        var saved = await records.Store.Find(card.Value, reply, cancellationToken).ConfigureAwait(false);
        if (saved.IsError)
        {
            return saved.Error;
        }

        return saved.Value is { } earlier
            ? Replay(earlier, fingerprint, caller.Actor)
            : await QueuedOrSend(request, new NewReply(card.Value, reply, caller.Actor, fingerprint), cancellationToken).ConfigureAwait(false);
    }

    // The same id sent again while its message is in the card's queue (#6386): the answer of the first time, and nothing twice.
    private async ValueTask<Result<ReplyToCardResponse>> QueuedOrSend(ReplyToCardRequest request, NewReply reply, CancellationToken cancellationToken)
    {
        var found = await wakes.Find(request.Reply, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        return found.Value is { } wake ? Queued(wake, reply) : await Send(request, reply, cancellationToken).ConfigureAwait(false);
    }

    private static Result<ReplyToCardResponse> Queued(CardWake wake, NewReply reply)
    {
        if (wake.Card != reply.Card || !string.Equals(wake.Hash, reply.Fingerprint, StringComparison.Ordinal))
        {
            return SindriErrors.WakeRequestIdReused.With("That reply id was used for another message (fix: send it under a new id)");
        }

        return wake.State switch
        {
            CardWakeState.Delivered => new ReplyToCardResponse(reply.Reply, "delivered"),
            CardWakeState.Uncertain => new ReplyToCardResponse(reply.Reply, "uncertain"),
            CardWakeState.Released => SindriErrors.ReplyNeedsNewId.With("This reply was released without proof of delivery; send it again with a new id."),
            CardWakeState.Cancelled when wake.NotEntered => SindriErrors.WakeNotEntered.With(CardReplyRefusals.NotEntered),
            CardWakeState.Cancelled => new ReplyToCardResponse(reply.Reply, "cancelled"),
            // Without 'accepts' too: the message stays queued, and a refusal would read as "never left" (#6386).
            CardWakeState.Waiting or CardWakeState.Dispatched => new ReplyToCardResponse(reply.Reply, "queued", CardWakeSentences.Waiting),
            _ => throw new System.Diagnostics.UnreachableException(),
        };
    }

    private static bool Sendable(ReplyToCardRequest request) =>
        !string.IsNullOrWhiteSpace(request.Text) && request.Text.Length <= TextMax && request.ExpectedVersion >= 1 && !string.IsNullOrWhiteSpace(request.ExpectedTarget);

    private async ValueTask<Result<ReplyToCardResponse>> Send(ReplyToCardRequest request, NewReply fresh, CancellationToken cancellationToken)
    {
        var head = await records.Ledger.Head(cancellationToken).ConfigureAwait(false);
        var read = await cards.Get(fresh.Card, cancellationToken).ConfigureAwait(false);
        if (head.IsError || read.IsError)
        {
            return head.IsError ? head.Error : read.Error;
        }

        if (read.Value is not { } detail)
        {
            return SindriErrors.CardNotFound.With($"No card {fresh.Card.Value}");
        }

        var target = await Target(detail, request, CardSessionLinks.ByService(fresh.Caller), cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return await Stopped(detail, request, fresh, target.Error, cancellationToken).ConfigureAwait(false);
        }

        return await QueueOrDeliver(detail, target.Value, request, (fresh, head.Value), cancellationToken).ConfigureAwait(false);
    }

    // nothing runs: the reply waits when the sender saw that it can, and else the refusal stands
    private async ValueTask<Result<ReplyToCardResponse>> Stopped(BoardCardDetail detail, ReplyToCardRequest request, NewReply fresh, Error refusal, CancellationToken cancellationToken)
    {
        var stopped = await targets.Waitable(detail, cancellationToken).ConfigureAwait(false);
        if (stopped.IsError || stopped.Value is not { } at)
        {
            return stopped.IsError ? stopped.Error : refusal;
        }

        var waits = await queue.ForStopped(detail, new CardReplyAsk(at.Launch, request, fresh.Caller, fresh.Fingerprint), at.Token, cancellationToken).ConfigureAwait(false);
        return waits.IsError ? waits.Error : waits.Value is { } answer ? answer : refusal;
    }

    // a reply to a terminal may wait for the end of the agent's turn; else it goes now
    private async ValueTask<Result<ReplyToCardResponse>> QueueOrDeliver(BoardCardDetail detail, CardReplyTarget target, ReplyToCardRequest request, (NewReply Reply, long Head) at,
        CancellationToken cancellationToken)
    {
        var (fresh, head) = at;
        var later = target.Terminal is { } launch
            ? await queue.Keep(detail, new CardReplyAsk(launch, request, fresh.Caller, fresh.Fingerprint, target.Provider), cancellationToken)
                .ConfigureAwait(false)
            : Results.Success(new CardReplyQueued(Answer: null, Note: null));
        if (later.IsError || later.Value.Answer is not null)
        {
            return later.IsError ? later.Error : later.Value.Answer!;   // why: the branch is taken only with an error or an answer
        }

        var intent = new BoardCardReplyRequested(fresh.Card, fresh.Reply, fresh.Caller, target.Launch, target.Route, target.Canonical,
            fresh.Fingerprint, request.ExpectedVersion, request.ExpectedTarget);
        var sent = await Deliver(intent, (detail, target), request.Text, head, cancellationToken).ConfigureAwait(false);
        return later.Value.Note is not { } note || sent.IsError ? sent : sent.Value with { Note = note };
    }

    // where the reply goes now, when it is still where the sender saw and takes this text
    private async ValueTask<Result<CardReplyTarget>> Target(BoardCardDetail detail, ReplyToCardRequest request, bool automatic, CancellationToken cancellationToken)
    {
        var target = await targets.Resolve(detail, automatic, cancellationToken).ConfigureAwait(false);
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
            EventTypes.BoardCardReplied => new ReplyToCardResponse(saved.Request.ReplyId, saved.Unconfirmed ? "sent" : "delivered"),
            EventTypes.BoardCardReplyRejected when string.Equals(saved.Code, SindriErrors.WakeNotEntered.Code, StringComparison.Ordinal) => SindriErrors.WakeNotEntered.With(CardReplyRefusals.NotEntered),
            EventTypes.BoardCardReplyRejected => SindriErrors.ReplyNeedsNewId.With($"{saved.Code}: this reply was refused; send it again with a new id"),
            EventTypes.BoardCardReplyReconciled => SindriErrors.ReplyNeedsNewId.With("This reply was released without proof of delivery; send it again with a new id."),
            _ => new ReplyToCardResponse(saved.Request.ReplyId, "uncertain"),
        };
    }

    private async ValueTask<Result<ReplyToCardResponse>> Deliver(BoardCardReplyRequested intent, (BoardCardDetail Card, CardReplyTarget Target) to, string text, long head, CancellationToken cancellationToken)
    {
        if (records.Held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var (card, target) = to;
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

        var uncertain = new ReplyToCardResponse(intent.ReplyId, "uncertain");
        if (claimed.Value.AlreadyRecorded)
        {
            return uncertain;
        }

        var (sent, why) = await sender.Send(card, target, text, intent.Caller).ConfigureAwait(false);
        var recorded = await Record(attempt, intent.ReplyId, text, (sent, why), grant).ConfigureAwait(false);
        // why: only a send typed now names its agent; "uncertain" may have reached nobody
        return recorded.IsError || string.Equals(recorded.Value.Outcome, "uncertain", StringComparison.Ordinal) ? recorded : recorded.Value with { To = target.Agent };
    }

    private static async ValueTask<Result<ReplyToCardResponse>> Record(ICardReplyAttempt attempt, BoardReplyId reply, string text, (CardReplySend Sent, Error? Why) send, LeaseGrant grant)
    {
        var uncertain = new ReplyToCardResponse(reply, "uncertain");
        var (sent, why) = send;
        if (sent is CardReplySend.Sent or CardReplySend.Unchecked)
        {
            // why: a screen with no box to read can't be checked by a person's release either, so it doesn't hold the destination
            var unread = sent == CardReplySend.Unchecked;
            var confirmed = await attempt.Confirm(text, unread, grant, CancellationToken.None).ConfigureAwait(false);
            return confirmed.IsError ? uncertain : new ReplyToCardResponse(reply, unread ? "sent" : "delivered");
        }

        // why: a text without Enter arrived nowhere, so it holds nothing back; the next one is refused while it stands in the box
        return sent is CardReplySend.Refused or CardReplySend.NotEntered || CardReplyRefusals.Reason(sent) is not null
            ? await Rejected(attempt, why ?? SindriErrors.InvalidInput.With("nothing was sent"), uncertain, grant).ConfigureAwait(false)
            : uncertain;
    }

    // a refusal that can't be recorded leaves the send uncertain
    private static async ValueTask<Result<ReplyToCardResponse>> Rejected(ICardReplyAttempt attempt, Error why, ReplyToCardResponse uncertain, LeaseGrant grant)
    {
        var rejected = await attempt.Reject(why.Code, grant, CancellationToken.None).ConfigureAwait(false);
        return rejected.IsError ? uncertain : why;
    }

    private sealed record NewReply(BoardCardId Card, BoardReplyId Reply, string Caller, string Fingerprint);
}
