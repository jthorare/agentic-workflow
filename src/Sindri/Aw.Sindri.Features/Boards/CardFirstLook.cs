using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Whether a card gets an agent of its own now (issue 6086). The launch's id comes from the card and a count, so a second press finds the first one.
/// A start that failed, and an agent of the card's own that ended and whose conversation can't go on, make the next count.
/// </summary>
internal sealed class CardFirstLook(IViewReader views, ILedgerStore ledger, EventFactory events, CardAgentProof proof)
{
    /// <summary>The agent the card gets now, or the one that starts; null when the card has one, or had one that another part of the wake brings back.</summary>
    /// <param name="card">The card.</param>
    /// <param name="lost">True when a resume found that the conversation of the card's ended agent can't go on.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <param name="pressed">True for a person's own press of Start, which may give a card an agent where a step's can't come back.</param>
    internal async ValueTask<Result<FirstStart?>> Look(BoardCardDetail card, bool lost, CancellationToken cancellationToken, bool pressed = false)
    {
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (runs.IsError || listed.IsError)
        {
            return runs.IsError ? runs.Error : listed.Error;
        }

        if (runs.Value.Of(card.Card.Id.Value).Any(static r => CardReplyTargets.IsOpen(r.Status)))
        {
            return Results.Success<FirstStart?>(value: null);
        }

        return await Count(card, listed.Value, (lost, pressed), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<FirstStart?>> Count(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, (bool Lost, bool Pressed) why, CancellationToken cancellationToken)
    {
        var lost = why.Lost;
        var tried = new List<ItemId>();
        LaunchRow? after = null;
        for (var attempt = 0; ; attempt++)
        {
            var launch = Id(card.Card.Id, attempt);
            var asked = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                return asked.Error;
            }

            var row = asked.Value is null ? null : launches.FirstOrDefault(l => l.Id == launch);
            if (row is null || !UsedUp(row, lost))
            {
                return Free(card, launches, row, attempt, why)
                    ? new FirstStart(launch, asked.Value is not null, tried, after?.Id) { Ids = [.. Enumerable.Range(0, attempt + 1).Select(i => Id(card.Card.Id, i))], Idle = IdleOf(card, launches) }
                    : Results.Success<FirstStart?>(value: null);
            }

            var item = ItemOf(asked.Value!);   // why: a row exists only for a request the ledger holds
            if (item.IsError)
            {
                return item.Error;
            }

            tried.Add(item.Value);
            after = row.State == LaunchState.Failed ? after : row;
        }
    }

    private static IReadOnlyList<LaunchRow> IdleOf(BoardCardDetail card, IReadOnlyList<LaunchRow> launches)
    {
        var links = CardSessionLinks.Of(card);
        return [.. CardSessionLinks.Follow(launches, links).Where(static l => !l.Live && l.Ended is { Reason: SessionEndReason.Idle })];
    }

    // why: a launch that started and is gone, but not used up, is the card's agent still
    private bool Free(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, LaunchRow? row, int attempt, (bool Lost, bool Pressed) why) =>
        row is not { State: LaunchState.Started, Live: false } && OnlyOurs(card, launches, attempt, why);

    private Result<ItemId> ItemOf(LedgerEvent asked)
    {
        var payload = events.Payload<ItemOpenRequested>(asked);
        return payload.IsError ? payload.Error : payload.Value.Item;
    }

    /// <summary>How a kept message hangs on the card's own agent, or null when it does not.</summary>
    /// <param name="wake">The message.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal async ValueTask<Result<FirstTie?>> Tie(CardWake wake, CancellationToken cancellationToken)
    {
        (LaunchId Launch, bool Carried, bool Asked)? found = null;
        for (var attempt = 0; ; attempt++)
        {
            var launch = Id(wake.Card, attempt);
            var asked = await Asked(launch, wake.Request, cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                return asked.Error;
            }

            // why: a later launch that carries the message replaces the one it was written for
            if (asked.Value.Carries || (found is not { Carried: true } && string.Equals(wake.Launch, launch.Value, StringComparison.Ordinal)))
            {
                found = (launch, asked.Value.Carries, asked.Value.Exists);
            }

            if (!asked.Value.Exists)
            {
                return found is { } tied ? await Tied(tied, cancellationToken).ConfigureAwait(false) : Results.Success<FirstTie?>(value: null);
            }
        }
    }

    // whether the launch was asked for, and whether its first message holds the request
    private async ValueTask<Result<(bool Exists, bool Carries)>> Asked(LaunchId launch, string request, CancellationToken cancellationToken)
    {
        var asked = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : (false, false);
        }

        var payload = events.Payload<ItemOpenRequested>(asked.Value);
        return payload.IsError ? payload.Error : (true, payload.Value.Carries?.Contains(request, StringComparer.Ordinal) == true);
    }

    private async ValueTask<Result<FirstTie?>> Tied((LaunchId Launch, bool Carried, bool Asked) found, CancellationToken cancellationToken)
    {
        var row = await views.Get<LaunchRow>(ViewNames.Launches, found.Launch.Value, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        // why: a started launch may sit at Claude Code's trust question; the agent has the first message only once it wrote its conversation
        var silent = row.Value is { StartedProcess: true } started && proof.Unwritten(started);
        var gone = row.Value is { StartedProcess: true } ended && await proof.NoConversation(ended, cancellationToken).ConfigureAwait(false);
        var nobody = !found.Asked || row.Value?.State == LaunchState.Failed || gone;
        return new FirstTie(found.Launch, found.Carried, nobody, row.Value?.StartedProcess == true && !silent);
    }

    /// <summary>Whether the launch a kept message asked for continues an ended conversation.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal async ValueTask<Result<bool>> Continues(string launch, CancellationToken cancellationToken)
    {
        var asked = await ledger.ByKey($"{EventTypes.ItemOpenRequested}:{launch}", cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : false;
        }

        var payload = events.Payload<ItemOpenRequested>(asked.Value);
        return payload.IsError ? payload.Error : payload.Value.Resumes is not null;
    }

    // why: only Claude Code's conversations can be resumed today; "can't be resumed" counts only for an agent that is proven over
    private bool UsedUp(LaunchRow row, bool lost) =>
        row.State == LaunchState.Failed || (proof.Revivable(row) && (lost || row.ResumableId is null || !string.Equals(row.Target.Value, "claude-code", StringComparison.Ordinal)));

    // why: a card that links any other session has an agent; one of its own that is proven over is no agent any more
    private bool OnlyOurs(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, int attempt, (bool Lost, bool Pressed) why)
    {
        var lost = why.Lost;
        var ours = Enumerable.Range(0, attempt + 1).Select(i => LaunchSessionName.For(Id(card.Card.Id, i))).ToHashSet(StringComparer.Ordinal);
        var links = CardSessionLinks.Of(card);
        var newest = CardSessionLinks.Follow(launches, links).Where(l => l.StartedProcess && !ResumeChain.OfAStep(l, launches)).MaxBy(static l => l.Sequence);
        var replaced = newest is not null && UsedUp(newest, lost) ? newest.Sequence : 0;
        return links.All(id => ours.Contains(id) || launches.Any(l => CardSessionLinks.Names(l, [id]) && Gone(l, launches, why, replaced)));
    }

    // why: nothing starts in a step's agent's place by itself; only a person's own press of Start gives the card an agent of its own. An open run is
    // refused before this
    private bool Gone(LaunchRow row, IReadOnlyList<LaunchRow> launches, (bool Lost, bool Pressed) why, long replaced) =>
        ResumeChain.OfAStep(row, launches)
            ? row.State == LaunchState.Failed || (proof.Revivable(row) && (why.Pressed || row.Sequence < replaced))
            : UsedUp(row, why.Lost) || (why.Lost && proof.Revivable(row));

    internal static string Key(LaunchId launch) => $"{EventTypes.ItemOpenRequested}:{launch.Value}";

    /// <summary>The id of the card's first launch number <paramref name="attempt"/>.</summary>
    internal static LaunchId Id(BoardCardId card, int attempt) =>
        LaunchId.From("LCH-" + Hex(string.Create(CultureInfo.InvariantCulture, $"wake-first|{card.Value}|{attempt}")));

    internal static string Hex(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
}
