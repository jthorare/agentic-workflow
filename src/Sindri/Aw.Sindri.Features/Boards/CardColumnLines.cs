using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>A column's waiting line belongs to one stay of its card in one column (issue 6782): it is dropped when that stay is over or the card is hands-off.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardColumnLines(ICardAutomationGate gate, ICardColumnEntry entries, CardWakePorts ports,
    IBoardViewReader views, CardColumnRule rule, IApprovedProfile profiles, CardColumnStarts? starts = null)
{
    /// <summary>The source of a column's message in the card's queue.</summary>
    internal const string Source = "column";

    private const string MovedOn = "The card left the column or is hands-off while it waited.";

    private const string OtherAgent = "The card has another kind of agent now. Move the card out of the column and back to send the skill to it.";

    private const string TerminalOnly = "This card's agent gets messages only in its terminal. Type the skill there.";

    internal static bool Is(CardWake wake) => string.Equals(wake.Source, Source, StringComparison.Ordinal);

    /// <summary>What a column's message keeps of the card's stay.</summary>
    internal async ValueTask<Result<string>> Stamp(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var entry = await entries.Current(card, cancellationToken).ConfigureAwait(false);
        return entry.IsError ? entry.Error : StampOf(entry.Value);
    }

    /// <summary>The stamp of a stay.</summary>
    internal static string StampOf(CardColumnEntry entry) => string.Create(CultureInfo.InvariantCulture, $"column:{entry.Entry}:{entry.Column}");

    /// <summary>Whether <paramref name="stamp"/> is of the stay <paramref name="stay"/>; any stay when none was planned.</summary>
    internal static bool SameStay(string stamp, long? stay) =>
        stay is null || stamp.StartsWith(string.Create(CultureInfo.InvariantCulture, $"column:{stay}:"), StringComparison.Ordinal);

    /// <summary>
    /// Asks for the card's agent when a message waits and none of the card's runs. One that no waiting can get in is taken back once, and the card's
    /// history says why and keeps the text.
    /// </summary>
    internal async ValueTask<Result<Unit>> Start(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var why = starts is null ? Results.Success(string.Empty) : await starts.Start(card, wake, cancellationToken).ConfigureAwait(false);
        if (why.IsError || why.Value.Length == 0)
        {
            return why.IsError ? why.Error : Unit.Value;
        }

        var dropped = await Drop(wake, why.Value, cancellationToken).ConfigureAwait(false);
        return dropped.IsError ? dropped.Error : Unit.Value;
    }

    /// <inheritdoc cref="CardAgentResume.Coming"/>
    internal ValueTask<Result<bool>> Coming(string launch, CancellationToken cancellationToken) =>
        starts is null ? ValueTask.FromResult(Results.Success(value: false)) : starts.Coming(launch, cancellationToken);

    /// <summary>Takes a waiting line back when the card moved on, or has an agent that can't take it; true when it did.</summary>
    internal async ValueTask<Result<bool>> Dropped(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken, bool carried = false)
    {
        var stamp = await Stamp(card, cancellationToken).ConfigureAwait(false);
        if (stamp.IsError)
        {
            return stamp.Error;
        }

        if (card.Card.HandsOff || card.Card.Archived || !string.Equals(stamp.Value, wake.Hash, StringComparison.Ordinal))
        {
            return await Drop(wake, MovedOn, cancellationToken).ConfigureAwait(false);
        }

        var why = await Unusable(card, wake, carried, cancellationToken).ConfigureAwait(false);
        return why.IsError ? why.Error
            : why.Value is null ? false
            : await Drop(wake, why.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<string?>> Unusable(BoardCardDetail card, CardWake wake, bool carried, CancellationToken cancellationToken)
    {
        var launches = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (launches.IsError)
        {
            return launches.Error;
        }

        var last = CardAgents.Last(launches.Value, card);
        var resolved = last is not null
            ? Results.Success(last.Target.Value)
            : await CardAgents.Of(card.Card, profiles, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        var agent = resolved.Value;
        if (!CardAgents.Runs(agent, wake.Payload))
        {
            return OtherAgent;
        }

        if (carried || last is null)
        {
            return Results.Success<string?>(value: null);
        }

        // why: a line that was not carried into the agent's opening message would wait for ever behind an agent that gets messages only in its terminal
        return CardAgents.WaitsInTerminal(last, agent, ports.Files) ? TerminalOnly : Results.Success<string?>(value: null);
    }

    /// <summary>The waiting line as it is to be typed now; null when the card moved on or the column sends nothing any more, and the line was taken back.</summary>
    internal async ValueTask<Result<CardWake?>> Still(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var dropped = await Dropped(card, wake, cancellationToken).ConfigureAwait(false);
        if (dropped.IsError || dropped.Value)
        {
            return dropped.IsError ? dropped.Error : Results.Success<CardWake?>(value: null);
        }

        return await Current(card, wake, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The waiting line as the column's rule reads now; null when it was taken back because the rule sends nothing.</summary>
    internal async ValueTask<Result<CardWake?>> Current(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var now = await rule.Now(card, wake, cancellationToken).ConfigureAwait(false);
        if (now.IsError)
        {
            // why: only a card without an agent has no repo, so nothing types the line. It waits as it is, for a mended profile or for the start, which takes it back
            return string.Equals(now.Error.Code, Core.SindriErrors.WakeNoRepo.Code, StringComparison.Ordinal) ? wake : now.Error;
        }

        if (now.Value.Line is not { } line)
        {
            var dropped = await Drop(wake, now.Value.Why, cancellationToken).ConfigureAwait(false);
            return dropped.IsError ? dropped.Error : Results.Success<CardWake?>(value: null);
        }

        if (string.Equals(line, wake.Payload, StringComparison.Ordinal))
        {
            return wake;
        }

        var reworded = await ports.Wakes.Reword(wake.Request, line, cancellationToken).ConfigureAwait(false);
        return reworded.IsError ? reworded.Error : wake with { Payload = line };
    }

    /// <summary>Runs <paramref name="type"/> under the card's lock, with the card as it is now, unless the line is dropped first. True when it typed.</summary>
    internal async ValueTask<Result<bool>> Locked(CardWake wake, Func<BoardCardDetail, ValueTask<Result<bool>>> type, CancellationToken cancellationToken)
    {
        var typed = await Under(wake, type, cancellationToken).ConfigureAwait(false);

        // why: the gate refuses a hands-off or removed card before it looks, and that drops the line
        if (typed.IsError && string.Equals(typed.Error.Code, Core.SindriErrors.CardHandsOff.Code, StringComparison.Ordinal))
        {
            var dropped = await Drop(wake, MovedOn, cancellationToken).ConfigureAwait(false);
            return dropped.IsError ? dropped.Error : false;
        }

        return typed;
    }

    // the card's lock, then the card as it is now; the gate answers 'hands-off' for one that automation must leave
    private ValueTask<Result<bool>> Under(CardWake wake, Func<BoardCardDetail, ValueTask<Result<bool>>> act, CancellationToken cancellationToken) =>
        gate.Automated(wake.Card, async (_, ct) =>
        {
            var read = await ports.Cards.Get(wake.Card, ct).ConfigureAwait(false);
            return read.IsError || read.Value is not { } now ? (read.IsError ? read.Error : Results.Success(value: false)) : await act(now).ConfigureAwait(false);
        }, cancellationToken);

    /// <inheritdoc cref="CardColumnStarts.Again"/>
    internal ValueTask<Result<Unit>> Again(BoardCardDetail card, CardWake wake, bool held, CancellationToken cancellationToken)
    {
        ValueTask<Result<Unit>> Ask(BoardCardDetail now) =>
            starts is null ? ValueTask.FromResult(Results.Success(Unit.Value)) : starts.Again(now, wake, cancellationToken);
        return held ? Ask(card) : Back(wake, Ask, cancellationToken);
    }

    /// <summary>
    /// <see cref="Start"/> under the card's lock, so no run opens between the look for an agent and the start. A message of a card that automation
    /// must leave alone stays in the queue.
    /// </summary>
    internal ValueTask<Result<Unit>> Back(CardWake wake, CancellationToken cancellationToken) =>
        Back(wake, now => Start(now, wake, cancellationToken), cancellationToken);

    private async ValueTask<Result<Unit>> Back(CardWake wake, Func<BoardCardDetail, ValueTask<Result<Unit>>> ask, CancellationToken cancellationToken)
    {
        var started = await Under(wake, async now =>
        {
            var back = now.Card.HandsOff || now.Card.Archived ? Results.Success(Unit.Value) : await ask(now).ConfigureAwait(false);
            return back.IsError ? back.Error : true;
        }, cancellationToken).ConfigureAwait(false);
        return !started.IsError || string.Equals(started.Error.Code, Core.SindriErrors.CardHandsOff.Code, StringComparison.Ordinal) ? Unit.Value : started.Error;
    }

    private async ValueTask<Result<bool>> Drop(CardWake wake, string why, CancellationToken cancellationToken)
    {
        var cancelled = await ports.Wakes.Cancel(wake.Request, cancellationToken).ConfigureAwait(false);
        if (cancelled.IsError)
        {
            return cancelled.Error;
        }

        // why: nothing calls back, so the card's history is where a dropped line shows
        var said = await ports.History.Record(wake with { Payload = $"Not sent: {wake.Payload}. {why}" }, cancellationToken).ConfigureAwait(false);
        return said.IsError ? said.Error : true;
    }
}
