using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Keeps a reply for the end of the agent's turn (issue 6030). The order of a card's replies is the order they arrive in: while one waits, a later
/// one waits too or is refused, and an uncertain one blocks all until a person releases it, so that none overtakes it unseen.
/// </summary>
internal sealed class CardReplyQueue(ICardWakes wakes, ILaunchFiles files, ICallerContextAccessor callers, CardReplyTargets targets, ITextScrubber scrubber)
{
    private const string NoHook = "Sent now: this agent does not report the end of its turn, so a message can't wait for it.";

    internal async ValueTask<Result<CardReplyQueued>> Keep(BoardCardDetail detail, CardReplyAsk ask, CancellationToken cancellationToken)
    {
        var open = await wakes.Open(detail.Card.Id, cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        if (open.Value.Any(static w => w.State == CardWakeState.Uncertain))
        {
            return Uncertain();
        }

        var accepts = ask.Request.Accepts?.Contains("queued", StringComparer.Ordinal) == true;
        return targets.Started(ask.Launch)
            ? await ForTurn(detail, ask, (open.Value, accepts), cancellationToken).ConfigureAwait(false)
            : await Unheard(detail, ask, accepts, cancellationToken).ConfigureAwait(false);
    }

    // why: the message waits for the agent's first report; a sender that can't keep it is told why
    private async ValueTask<Result<CardReplyQueued>> Unheard(BoardCardDetail detail, CardReplyAsk ask, bool accepts, CancellationToken cancellationToken) =>
        accepts ? await Add(detail, ask, cancellationToken).ConfigureAwait(false) : SindriErrors.InvalidInput.With(CardWakeSentences.NotHeard);

    // a started agent: the message waits for the end of its turn, or goes now
    private async ValueTask<Result<CardReplyQueued>> ForTurn(BoardCardDetail detail, CardReplyAsk ask, (IReadOnlyList<CardWake> Open, bool Accepts) sender,
        CancellationToken cancellationToken)
    {
        var (open, accepts) = sender;
        var reports = CardAgents.ReportsTurns(files, ask.Launch, ask.Provider);
        var now = Now(accepts, reports);
        var ahead = await Ahead(open, ask.Launch, cancellationToken).ConfigureAwait(false);
        if (ahead.IsError)
        {
            return ahead.Error;
        }

        var waiting = ahead.Value;
        if (!waiting && (!reports || ReportedEnd(ask.Launch)))
        {
            return now;
        }

        if (reports && accepts)
        {
            return await Add(detail, ask, cancellationToken).ConfigureAwait(false);
        }

        return waiting ? Behind() : now;
    }

    // A user-installed Codex hook can leave a stale stop. Queue the reply for the checked prompt.
    private bool ReportedEnd(LaunchId launch) =>
        files.ReportsTurnEnds(launch) && (files.TurnEndedAt(launch) ?? files.TurnFailedAt(launch)) is not null;

    // why: a message kept for another agent does not hold back a reply to this one
    private async ValueTask<Result<bool>> Ahead(IReadOnlyList<CardWake> open, LaunchId launch, CancellationToken cancellationToken)
    {
        foreach (var wake in open)
        {
            if (wake.State != CardWakeState.Waiting || !CardWakeSentences.IsPerson(wake.Source) || wake.Launch is not { } aimed)
            {
                return true;
            }

            var reaches = await targets.Reaches(aimed, launch.Value, cancellationToken).ConfigureAwait(false);
            if (reaches.IsError || reaches.Value)
            {
                return reaches.IsError ? reaches.Error : true;
            }
        }

        return false;
    }

    private static CardReplyQueued Now(bool accepts, bool reports) => new(Answer: null, accepts && !reports ? NoHook : null);

    private static Error Behind() => SindriErrors.InvalidInput.With("queue_first: an earlier message still waits for this agent; nothing was sent (fix: take it back, or send again later)");

    private async ValueTask<Result<CardReplyQueued>> Add(BoardCardDetail detail, CardReplyAsk ask, CancellationToken cancellationToken)
    {
        var request = ask.Request;
        if (detail.Card.Version != request.ExpectedVersion)
        {
            return SindriErrors.InvalidInput.With("stale_card: the card changed; nothing was sent (fix: read the card again)");
        }

        var wake = new NewCardWake(detail.Card.Id, request.Reply, ask.Fingerprint, scrubber.Scrub(request.Text), Source(ask.Caller)) { Actor = ask.Caller, Launch = ask.Launch.Value };
        var added = await wakes.Add(wake, cancellationToken).ConfigureAwait(false);
        return added.IsError
            ? added.Error
            : new CardReplyQueued(new ReplyToCardResponse(BoardReplyId.From(request.Reply), "queued", CardWakeSentences.Waiting), Note: null);
    }

    private string Source(string actor) => callers.Current switch
    {
        { Class: CallerClass.RemoteHuman, RemoteDevice: not null } => "phone",   // why: a paired phone is its own caller class, never Human
        { Class: CallerClass.Human, IsMate: false } => "owner",
        _ => actor,
    };

    /// <summary>A reply for a stopped agent that can come back waits; null when this is not one.</summary>
    internal async ValueTask<Result<ReplyToCardResponse?>> ForStopped(BoardCardDetail detail, CardReplyAsk ask, string token, CancellationToken cancellationToken)
    {
        var none = Results.Success<ReplyToCardResponse?>(value: null);
        var accepts = ask.Request.Accepts?.Contains("queued", StringComparer.Ordinal) == true;
        if (!accepts || !string.Equals(token, ask.Request.ExpectedTarget, StringComparison.Ordinal))
        {
            return none;
        }

        if (ask.Request.Text.Any(static c => char.IsControl(c) || c is '\u2028' or '\u2029'))
        {
            return SindriErrors.InvalidInput.With("a terminal takes one line without control characters; nothing was sent");
        }

        var open = await wakes.Open(detail.Card.Id, cancellationToken).ConfigureAwait(false);
        if (open.IsError || open.Value.Any(static w => w.State == CardWakeState.Uncertain))
        {
            return open.IsError ? open.Error : Uncertain();
        }

        var added = await Add(detail, ask, cancellationToken).ConfigureAwait(false);
        return added.IsError ? added.Error : added.Value.Answer;
    }

    private static Error Uncertain() => SindriErrors.WakeUncertainEarlier.With("An earlier message to this card is uncertain (fix: look at the terminal, then release it)");
}
