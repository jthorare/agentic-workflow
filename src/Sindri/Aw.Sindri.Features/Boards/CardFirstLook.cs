using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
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
    /// <param name="chosen">The agent a person chose now, or null.</param>
    internal async ValueTask<Result<FirstStart?>> Look(BoardCardDetail card, bool lost, CancellationToken cancellationToken, bool pressed = false, string? chosen = null)
    {
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (runs.IsError || listed.IsError)
        {
            return runs.IsError ? runs.Error : listed.Error;
        }

        var ofCard = runs.Value.Of(card.Card.Id.Value);
        if (ofCard.Any(static r => CardReplyTargets.IsOpen(r.Status)))
        {
            return Results.Success<FirstStart?>(value: null);
        }

        // why: a run_skill launch has no session link on the card, so its rows come from the card's runs for guards, idle cleanup, and carrying waiting messages (issue 5696)
        var runIds = ofCard.Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        var steps = listed.Value.Where(l => l.Step.Run is { } run && runIds.Contains(run)).ToList();
        return await Count(card, (listed.Value, steps), (lost, pressed, chosen), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<FirstStart?>> Count(BoardCardDetail card, (IReadOnlyList<LaunchRow> All, IReadOnlyList<LaunchRow> Steps) launches, (bool Lost, bool Pressed, string? Chosen) why, CancellationToken cancellationToken)
    {
        var lost = why.Lost;
        var tried = new List<ItemId>();
        LaunchRow? after = null;
        LaunchRow? previous = null;
        for (var attempt = 0; ; attempt++)
        {
            var launch = Id(card.Card.Id, attempt);
            var asked = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                return asked.Error;
            }

            var row = asked.Value is null ? null : launches.All.FirstOrDefault(l => l.Id == launch);
            if (row is null || !UsedUp(row, lost))
            {
                var requested = asked.Value is not null;
                return Free(card, launches, (row, previous, requested), attempt, why)
                    ? new FirstStart(launch, requested, tried, after?.Id)
                    {
                        Ids = [.. Enumerable.Range(0, attempt + 1).Select(i => Id(card.Card.Id, i)), .. launches.Steps.Select(static l => l.Id)],
                        Idle = IdleOf(card, launches.All, launches.Steps),
                    }
                    : Results.Success<FirstStart?>(value: null);
            }

            var item = ItemOf(asked.Value!);   // why: a row exists only for a request the ledger holds
            if (item.IsError)
            {
                return item.Error;
            }

            tried.Add(item.Value);
            previous = row;
            after = row.State == LaunchState.Failed ? after : row;
        }
    }

    // why: an agent of another kind never takes the place of an ended one by itself; a start that failed had no conversation to lose
    private static bool OfAnother(BoardCardDetail card, LaunchRow? previous, string? chosen) =>
        chosen is null && previous is { State: not LaunchState.Failed } && !string.Equals(previous.Target.Value, CardAgents.Of(card.Card), StringComparison.Ordinal);

    /// <summary>Refuses a chosen agent where an agent or conversation of another kind holds the card.</summary>
    internal async ValueTask<Result<Unit>> Choosable(BoardCardDetail card, string agent, CancellationToken cancellationToken, bool pressed = false)
    {
        var found = await Look(card, lost: pressed, cancellationToken, pressed, chosen: agent).ConfigureAwait(false);
        if (found.IsError || found.Value is { Asked: false })
        {
            return found.IsError ? found.Error : Unit.Value;
        }

        var holder = await Holder(card, found.Value, cancellationToken).ConfigureAwait(false);
        if (holder.IsError)
        {
            return holder.Error;
        }

        return string.Equals(holder.Value, agent, StringComparison.Ordinal)
            ? Unit.Value
            : SindriErrors.WakeNotBuilt.With($"The card already has an agent or a conversation of another kind than {CardAgents.Name(agent)}, and switching it is not built yet; nothing was sent or started (fix: put the work on a new card, or end this agent first, which is enough when its conversation can't be resumed)");
    }

    // the kind of the start that is asked for, else of the card's newest launch
    private async ValueTask<Result<string?>> Holder(BoardCardDetail card, FirstStart? asked, CancellationToken cancellationToken)
    {
        if (asked is null)
        {
            return await LatestHolder(card, cancellationToken).ConfigureAwait(false);
        }

        var found = await ledger.ByKey(Key(asked.Launch), cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value is null)
        {
            return found.IsError ? found.Error : Results.Success<string?>(value: null);
        }

        var payload = events.Payload<ItemOpenRequested>(found.Value);
        return payload.IsError ? payload.Error : payload.Value.Target.Value;
    }

    private async ValueTask<Result<string?>> LatestHolder(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        var runIds = runs.Value.Of(card.Card.Id.Value).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        return CardSessionLinks.Follow(listed.Value, CardSessionLinks.Of(card))
            .Concat(listed.Value.Where(l => l.Step.Run is { } run && runIds.Contains(run)))
            .MaxBy(static l => l.Sequence)?.Target.Value;
    }

    private static IReadOnlyList<LaunchRow> IdleOf(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, IReadOnlyList<LaunchRow> steps)
    {
        var links = CardSessionLinks.Of(card);
        return [.. CardSessionLinks.Follow(launches, links).Concat(steps).DistinctBy(static l => l.Id).Where(static l => !l.Live && l.Ended is { Reason: SessionEndReason.Idle })];
    }

    // why: a launch that started and is gone, but not used up, is the card's agent still; once a person's Start press already asked for this launch, follow-up messages beside it inherit that handoff over the ended step
    private bool Free(BoardCardDetail card, (IReadOnlyList<LaunchRow> All, IReadOnlyList<LaunchRow> Steps) launches, (LaunchRow? Row, LaunchRow? Previous, bool Asked) at, int attempt, (bool Lost, bool Pressed, string? Chosen) why) =>
        at.Row is not { State: LaunchState.Started, Live: false } && !OfAnother(card, at.Previous, why.Chosen) && OnlyOurs(card, launches, attempt, (why.Lost, why.Pressed || at.Asked));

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

    // why: a conversation is resumed by the id its agent reported; "can't be resumed" counts only for an agent that is proven over
    private bool UsedUp(LaunchRow row, bool lost) =>
        row.State == LaunchState.Failed || (proof.Revivable(row) && (lost || row.ResumableId is null));

    // why: a card that links any other session has an agent; one of its own that is proven over is no agent any more
    private bool OnlyOurs(BoardCardDetail card, (IReadOnlyList<LaunchRow> All, IReadOnlyList<LaunchRow> Steps) launches, int attempt, (bool Lost, bool Pressed) why)
    {
        var lost = why.Lost;
        var ours = Enumerable.Range(0, attempt + 1).Select(i => LaunchSessionName.For(Id(card.Card.Id, i))).ToHashSet(StringComparer.Ordinal);
        var links = CardSessionLinks.Of(card);
        var newest = CardSessionLinks.Follow(launches.All, links).Where(l => l.StartedProcess && !ResumeChain.OfAStep(l, launches.All)).MaxBy(static l => l.Sequence);
        var replaced = newest is not null && UsedUp(newest, lost) ? newest.Sequence : 0;
        return links.All(id => ours.Contains(id) || launches.All.Any(l => CardSessionLinks.Names(l, [id]) && Gone(l, launches.All, why, replaced)))
            && launches.Steps.All(s => Gone(s, launches.All, why, replaced));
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
