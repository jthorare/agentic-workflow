using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Starts or resumes the card's own agent for a waiting message that has none (issues 6782 and 6752): it was kept while a run had the seat, or the
/// agent it was queued for has ended. A column's line may start a card's first agent; any other message only resumes one. A refused start is tried
/// again after a pause, an asked one is not: when a column's start fails the card says why, and a press or a move back sends the line.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardColumnStarts(CardReplyTargets targets, CardAgentStarts starts, CardWakeTurns turns)
{
    /// <summary>How many sessions one message may ask for.</summary>
    private const int MostStarts = 3;

    /// <summary>Asks for the agent. The answer is why the message is to be taken back, when no waiting can get it in; else empty.</summary>
    internal async ValueTask<Result<string>> Start(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var waits = await Waits(card, wake, cancellationToken).ConfigureAwait(false);
        if (waits.IsError || waits.Value is not { } spent)
        {
            return waits.IsError ? waits.Error : string.Empty;
        }

        var over = await GivenUp(wake, spent, cancellationToken).ConfigureAwait(false);
        if (over.IsError || over.Value.Length > 0)
        {
            return over;
        }

        // why: two agents in a row that never had a turn sit at a question only the person can answer, so no pass starts a third
        var trust = await starts.AtTrust(card, cancellationToken).ConfigureAwait(false);
        if (trust.IsError || trust.Value > 1)
        {
            return trust.IsError ? trust.Error : string.Empty;
        }

        return Noted(wake, await starts.TellWaiting(card, wake, Message(card, wake), cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Asks for the card's first agent again when the start that held the message ran out of time. After <see cref="MostStarts"/> such starts the card says why, and
    /// the message waits for a person's press.
    /// </summary>
    internal async ValueTask<Result<Unit>> Again(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var late = turns.MayAsk(wake.Request)
            ? await starts.Late(wake, MostStarts, cancellationToken).ConfigureAwait(false)
            : Results.Success<ItemOpenRequested?>(value: null);
        if (late.IsError || late.Value is not { } failed)
        {
            return late.IsError ? late.Error : Unit.Value;
        }

        // why: the card keeps a chosen agent, and only the failed request knows the chosen model and effort
        var told = await starts.Start(card, Message(card, wake) with { MayStart = true, Model = failed.Model, Effort = failed.Effort }, lost: false,
            SindriErrors.WakeAgentUnreachable.With("The card has another agent now, so nothing was started again"), cancellationToken).ConfigureAwait(false);
        if (told.IsError)
        {
            turns.Failed(wake.Request);
            return told.Error;
        }

        return Unit.Value;
    }

    private Result<string> Noted(CardWake wake, Result<CardAgentTold?> told)
    {
        if (told.IsError)
        {
            turns.Failed(wake.Request);
            return Incurable(told.Error);
        }

        // why: a column's line whose launch was asked for is not asked again, the column repeats its key. Any other message is looked at again after a
        // pause, so a launch that is refused later does not leave it waiting for ever; the ledger keeps a second look from asking twice
        // why: a card without a free slot asks again at the next pass, so it is not noted as asked
        if (told.Value is { } asked)
        {
            turns.Asked(wake.Request, refused: asked.Held || !CardColumnLines.Is(wake));
        }

        return string.Empty;
    }

    // why no other start is asked for this message, or empty
    private async ValueTask<Result<string>> GivenUp(CardWake wake, int spent, CancellationToken cancellationToken)
    {
        if (spent >= MostStarts)
        {
            return "The agent ended three times before it took the message.";
        }

        var stays = await StaysEnded(wake, cancellationToken).ConfigureAwait(false);
        return stays.IsError ? stays.Error : stays.Value ? "The agent ended before it took the message, so it stays ended." : string.Empty;
    }

    // why: one press brings an agent back once. One that then exits may have been ended by a person, and nothing tells that apart from a crash, so it
    // stays ended. The launch the press was for did exit when its terminal closed, and one that Sindri lost was ended by nobody
    private async ValueTask<Result<bool>> StaysEnded(CardWake wake, CancellationToken cancellationToken)
    {
        if (!TogetherPace.Holds(wake.Source)
            || wake.Launch is not { } launch
            || string.Equals(EndedAgentCards.Request(LaunchId.From(launch)), wake.Request, StringComparison.Ordinal))
        {
            return false;
        }

        var row = await starts.Row(launch, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : row.Value is { StartedProcess: true, Ended.Reason: SessionEndReason.Exit };
    }

    private static Result<string> Incurable(Error error)
    {
        if (string.Equals(error.Code, SindriErrors.WakeNoRepo.Code, StringComparison.Ordinal))
        {
            return "This card names no repo and neither does its board, so no agent can start for it.";
        }

        return CardAgentStarts.Lost(error) ? "The earlier conversation of the card's agent can't go on, so no agent can take it." : error;
    }

    // when nothing runs that could take the message and it is time to ask for an agent: how many sessions were asked for it; else null
    private async ValueTask<Result<int?>> Waits(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var own = await targets.Own(card, cancellationToken).ConfigureAwait(false);
        if (own.IsError || own.Value.RunOpen || own.Value.Launch is not null || !turns.MayAsk(wake.Request))
        {
            return own.IsError ? own.Error : Results.Success<int?>(value: null);
        }

        return await Due(wake, cancellationToken).ConfigureAwait(false);
    }

    private static NewCardWake Message(BoardCardDetail card, CardWake wake) =>
        new(card.Card.Id, wake.Request, wake.Hash, wake.Payload, wake.Source) { Actor = wake.Actor, MayStart = CardColumnLines.Is(wake) || CardWakeSentences.IsPerson(wake.Source) };

    // a message aimed at an agent is due once that agent ran and ended, was refused or never came; a column's line only once it ran and ended, so a
    // failed start is not asked again. One aimed at none is due when no start was ever asked for it
    private async ValueTask<Result<int?>> Due(CardWake wake, CancellationToken cancellationToken)
    {
        if (wake.Launch is not { } meant)
        {
            var requested = await starts.Requested(wake, cancellationToken).ConfigureAwait(false);
            return requested.IsError ? requested.Error : Results.Success<int?>(requested.Value ? null : 0);
        }

        var over = await Over(wake, meant, cancellationToken).ConfigureAwait(false);
        var spent = over.IsError ? over.Error : await starts.Spent(meant, wake.At ?? DateTimeOffset.MinValue, cancellationToken).ConfigureAwait(false);
        return spent.IsError ? spent.Error : Results.Success<int?>(over.Value || (spent.Value.Stalled && !CardColumnLines.Is(wake)) ? spent.Value.Starts : null);
    }

    // why: a column's line is not asked again after a failed start, so a launch that was refused is not over for it
    private async ValueTask<Result<bool>> Over(CardWake wake, string launch, CancellationToken cancellationToken)
    {
        if (!CardColumnLines.Is(wake))
        {
            return await targets.Over(launch, cancellationToken).ConfigureAwait(false);
        }

        var row = await starts.Row(launch, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : row.Value is { StartedProcess: true, Live: false };
    }

    /// <inheritdoc cref="CardAgentResume.Coming"/>
    internal ValueTask<Result<bool>> Coming(string launch, CancellationToken cancellationToken) => starts.Coming(launch, cancellationToken);
}
