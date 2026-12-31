using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Whether a card gets an agent of its own now (issue 6086). The launch's id comes from the card and a count, so a second press finds the first one.
/// A start that failed, and an agent of the card's own that ended and whose conversation can't go on, make the next count.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class CardFirstLook(IViewReader views, ILedgerStore ledger, EventFactory events, CardAgentProof proof, IApprovedProfile profiles)
{
    /// <summary>The agent the card gets now, or the one that starts; null when the card has one, or had one that another part of the wake brings back.</summary>
    /// <param name="card">The card.</param>
    /// <param name="lost">True when a resume found that the conversation of the card's ended agent can't go on.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <param name="pressed">True for a person's own press of Start, which may give a card an agent where a step's can't come back.</param>
    /// <param name="chosen">The agent a person chose now, or null.</param>
    internal ValueTask<Result<FirstStart?>> Look(BoardCardDetail card, bool lost, CancellationToken cancellationToken, bool pressed = false, string? chosen = null) =>
        Look(card, (lost, pressed, chosen, ForRead: false), stopped: null, cancellationToken);

    /// <summary>The agent the card gets once <paramref name="old"/> is stopped, or null when something else holds the card (issue 5696).</summary>
    internal ValueTask<Result<FirstStart?>> After(BoardCardDetail card, LaunchRow old, string chosen, CancellationToken cancellationToken) =>
        Look(card, (Lost: true, Pressed: true, chosen, ForRead: false), old, cancellationToken);

    /// <summary>The new agent of a switch while it is asked for and not up yet (issue 5696), or null.</summary>
    internal async ValueTask<Result<(LaunchId Launch, string Provider)?>> Arriving(BoardCardId card, CancellationToken cancellationToken)
    {
        LedgerEvent? newest = null;
        for (var attempt = 0; ; attempt++)
        {
            var asked = await ledger.ByKey(Key(Id(card, attempt)), cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                return asked.Error;
            }

            if (asked.Value is null)
            {
                break;
            }

            newest = asked.Value;
        }

        if (newest is null || events.Payload<ItemOpenRequested>(newest) is not { IsSuccess: true, Value: { TakesOverFrom: not null } request })
        {
            return Results.Success<(LaunchId Launch, string Provider)?>(value: null);
        }

        var row = await views.Get<LaunchRow>(ViewNames.Launches, request.Launch.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : Results.Success<(LaunchId Launch, string Provider)?>(row.Value is null || LaunchRules.InFlight(row.Value, proof.Now) ? (request.Launch, request.Target.Value) : null);
    }

    private async ValueTask<Result<FirstStart?>> Look(BoardCardDetail card, (bool Lost, bool Pressed, string? Chosen, bool ForRead) why, LaunchRow? stopped, CancellationToken cancellationToken)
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
        var all = Stopped(listed.Value, stopped);
        var steps = CardSessionLinks.StepLaunches(card, all, runs.Value);
        return await Count(card, (all, steps), why, cancellationToken).ConfigureAwait(false);
    }

    // why: the row of an agent that is stopped for a switch may still read as running, and it is no agent of the card any more
    private IReadOnlyList<LaunchRow> Stopped(IReadOnlyList<LaunchRow> launches, LaunchRow? stopped) =>
        stopped is null ? launches : [.. launches.Select(l => l.Id == stopped.Id ? l with { Ended = new LaunchEnd(SessionEndReason.Interrupted, ExitCode: null, proof.Now) } : l)];

    private async ValueTask<Result<FirstStart?>> Count(BoardCardDetail card, (IReadOnlyList<LaunchRow> All, IReadOnlyList<LaunchRow> Steps) launches, (bool Lost, bool Pressed, string? Chosen, bool ForRead) why, CancellationToken cancellationToken)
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
                return await Open(card, launches, (launch, asked.Value, row, previous, after, tried, attempt), why, cancellationToken).ConfigureAwait(false);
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

    private async ValueTask<Result<FirstStart?>> Open(
        BoardCardDetail card,
        (IReadOnlyList<LaunchRow> All, IReadOnlyList<LaunchRow> Steps) launches,
        (LaunchId Launch, LedgerEvent? Asked, LaunchRow? Row, LaunchRow? Previous, LaunchRow? After, List<ItemId> Tried, int Attempt) at,
        (bool Lost, bool Pressed, string? Chosen, bool ForRead) why,
        CancellationToken cancellationToken)
    {
        var other = await OfAnother(card, at.Previous, why, cancellationToken).ConfigureAwait(false);
        if (other.IsError)
        {
            return other.Error;
        }

        return !other.Value && Free(card, launches, (at.Row, at.Asked is not null), at.Attempt, why)
            ? FoundStart(card, at.Launch, at.Asked, (at.Row, at.After, at.Tried, at.Attempt), launches)
            : Results.Success<FirstStart?>(value: null);
    }

    private FirstStart FoundStart(BoardCardDetail card, LaunchId launch, LedgerEvent? asked, (LaunchRow? Row, LaunchRow? After, List<ItemId> Tried, int Attempt) at, (IReadOnlyList<LaunchRow> All, IReadOnlyList<LaunchRow> Steps) launches) =>
        new(launch, asked is not null, at.Tried, at.After?.Id)
        {
            Ids = [.. Enumerable.Range(0, at.Attempt + 1).Select(i => Id(card.Card.Id, i)), .. launches.Steps.Select(static l => l.Id)],
            Idle = IdleOf(card, launches.All, launches.Steps),
            Worked = OpenedIn(at.After),
            Provider = ProviderOf(at.Row, asked),
            AfterProvider = at.After?.Target.Value,
        };

    private string? ProviderOf(LaunchRow? row, LedgerEvent? asked) =>
        row?.Target.Value ?? (asked is not null && events.Payload<ItemOpenRequested>(asked) is { IsSuccess: true } req ? req.Value.Target.Value : null);

    // why: an agent of another kind never takes the place of an ended one by itself; a start that failed had no conversation to lose.
    // A person's press of Start follows a pinned card override or a changed profile default when the ended launch used the default.
    private async ValueTask<Result<bool>> OfAnother(BoardCardDetail card, LaunchRow? previous, (bool Lost, bool Pressed, string? Chosen, bool ForRead) why, CancellationToken cancellationToken)
    {
        if (why.Chosen is not null || previous is not { State: not LaunchState.Failed }
            || (why.Pressed && (card.Card.Agent is not null || string.Equals(previous.ChosenBy, "default", StringComparison.Ordinal))))
        {
            return false;
        }

        var expected = await DefaultOf(card.Card, cancellationToken, why.ForRead).ConfigureAwait(false);
        return expected.IsError ? expected.Error : !string.Equals(previous.Target.Value, expected.Value, StringComparison.Ordinal);
    }

    // the launch that a worktree 'sindri-open-<launch>' was made for
    private static LaunchId? OpenedIn(LaunchRow? row)
    {
        const string Opened = "/sindri-open-";
        var folder = row?.Folder?.TrimEnd('/') ?? string.Empty;
        var at = folder.LastIndexOf(Opened, StringComparison.Ordinal);
        return at >= 0 && LaunchId.TryFrom(folder[(at + Opened.Length)..], out var opened) ? opened : row?.Id;
    }

    private static IReadOnlyList<LaunchRow> IdleOf(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, IReadOnlyList<LaunchRow> steps)
    {
        var links = CardSessionLinks.Of(card);
        return [.. CardSessionLinks.Follow(launches, links).Concat(steps).DistinctBy(static l => l.Id).Where(static l => !l.Live && l.Ended is { Reason: SessionEndReason.Idle })];
    }

    // why: a launch that started and is gone, but not used up, is the card's agent still; once a person's Start press already asked for this launch, follow-up messages beside it inherit that handoff over the ended step
    private bool Free(BoardCardDetail card, (IReadOnlyList<LaunchRow> All, IReadOnlyList<LaunchRow> Steps) launches, (LaunchRow? Row, bool Asked) at, int attempt, (bool Lost, bool Pressed, string? Chosen, bool ForRead) why) =>
        at.Row is not { State: LaunchState.Started, Live: false } && OnlyOurs(card, launches, attempt, (why.Lost, why.Pressed || at.Asked));

    private Result<ItemId> ItemOf(LedgerEvent asked)
    {
        var payload = events.Payload<ItemOpenRequested>(asked);
        return payload.IsError ? payload.Error : payload.Value.Item;
    }

    /// <summary>How a kept message hangs on the card's own agent, or null when it does not.</summary>
    internal async ValueTask<Result<FirstTie?>> Tie(CardWake wake, CancellationToken cancellationToken)
    {
        (LaunchId Launch, bool Carried, bool Asked, string? Provider)? found = null;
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
                found = (launch, asked.Value.Carries, asked.Value.Exists, asked.Value.Provider);
            }

            if (!asked.Value.Exists)
            {
                return found is { } tied ? await Tied(tied, cancellationToken).ConfigureAwait(false) : Results.Success<FirstTie?>(value: null);
            }
        }
    }

    // whether the launch was asked for, and whether its first message holds the request
    private async ValueTask<Result<(bool Exists, bool Carries, string? Provider)>> Asked(LaunchId launch, string request, CancellationToken cancellationToken)
    {
        var asked = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : (false, false, null);
        }

        var payload = events.Payload<ItemOpenRequested>(asked.Value);
        return payload.IsError ? payload.Error : (true, payload.Value.Carries?.Contains(request, StringComparer.Ordinal) == true, payload.Value.Target.Value);
    }

    private async ValueTask<Result<FirstTie?>> Tied((LaunchId Launch, bool Carried, bool Asked, string? Provider) found, CancellationToken cancellationToken)
    {
        var row = await views.Get<LaunchRow>(ViewNames.Launches, found.Launch.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : await MakeTie(found, row.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<FirstTie> MakeTie((LaunchId Launch, bool Carried, bool Asked, string? Provider) found, LaunchRow? row, CancellationToken cancellationToken)
    {
        // why: a started launch may sit at Claude Code's trust question; the agent has the first message only once it wrote its conversation
        var started = row is { StartedProcess: true };
        var silent = started && proof.Unwritten(row!);   // why: started implies row is non-null
        var gone = started && await proof.NoConversation(row!, cancellationToken).ConfigureAwait(false);   // why: started implies row is non-null
        var nobody = !found.Asked || row?.State == LaunchState.Failed || gone;
        return new FirstTie(found.Launch, found.Carried, nobody, started && !silent, row?.Target.Value ?? found.Provider);
    }

    /// <summary>Whether the launch a kept message asked for continues an ended conversation, and its provider.</summary>
    internal async ValueTask<Result<(bool Resumed, string? Provider)>> Continues(string launch, CancellationToken cancellationToken)
    {
        var asked = await ledger.ByKey($"{EventTypes.ItemOpenRequested}:{launch}", cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : (false, null);
        }

        var payload = events.Payload<ItemOpenRequested>(asked.Value);
        return payload.IsError ? payload.Error : (payload.Value.Resumes is not null, payload.Value.Target.Value);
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
