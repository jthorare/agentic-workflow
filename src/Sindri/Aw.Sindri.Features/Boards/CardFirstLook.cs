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
internal sealed class CardFirstLook(IViewReader views, ILedgerStore ledger, EventFactory events)
{
    /// <summary>The agent the card gets now, or the one that starts; null when the card has one, or had one that another part of the wake brings back.</summary>
    /// <param name="card">The card.</param>
    /// <param name="lost">True when a resume found that the conversation of the card's ended agent can't go on.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal async ValueTask<Result<FirstStart?>> Look(BoardCardDetail card, bool lost, CancellationToken cancellationToken)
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

        return await Count(card, listed.Value, lost, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<FirstStart?>> Count(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, bool lost, CancellationToken cancellationToken)
    {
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
                return Free(card, launches, row, attempt, lost) ? new FirstStart(launch, asked.Value is not null, tried, after?.Id) : Results.Success<FirstStart?>(value: null);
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

    // why: a launch that started and is gone, but not used up, is the card's agent still
    private static bool Free(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, LaunchRow? row, int attempt, bool lost) =>
        row is not { State: LaunchState.Started, Live: false } && OnlyOurs(card, launches, attempt, lost);

    private Result<ItemId> ItemOf(LedgerEvent asked)
    {
        var payload = events.Payload<ItemOpenRequested>(asked);
        return payload.IsError ? payload.Error : payload.Value.Item;
    }

    /// <summary>What a kept message did to the card's agent: it started it, it resumed it, or neither.</summary>
    internal async ValueTask<Result<(bool Started, bool Resumed)>> Began(CardWake wake, CancellationToken cancellationToken)
    {
        if (wake.Launch is not { } launch)
        {
            return (false, false);
        }

        var asked = await ledger.ByKey($"{EventTypes.ItemOpenRequested}:{launch}", cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : (false, false);
        }

        var payload = events.Payload<ItemOpenRequested>(asked.Value);
        if (payload.IsError)
        {
            return payload.Error;
        }

        // why: a wake with no text is kept only to answer a repeat of it
        return (string.Equals(payload.Value.Say, wake.Payload, StringComparison.Ordinal), wake.Payload.Length == 0 && payload.Value.Resumes is not null);
    }

    private static bool UsedUp(LaunchRow row, bool lost) => row.State == LaunchState.Failed || (Over(row) && (lost || row.ResumableId is null));

    // why: only an exit and a limit prove that the process is gone
    private static bool Over(LaunchRow row) => row is { Live: false, Ended.Reason: SessionEndReason.Exit or SessionEndReason.Limit };

    // why: a card that links any other session has an agent; one of its own that is proven over is no agent any more
    private static bool OnlyOurs(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, int attempt, bool lost)
    {
        var ours = Enumerable.Range(0, attempt + 1).Select(i => LaunchSessionName.For(Id(card.Card.Id, i))).ToHashSet(StringComparer.Ordinal);
        return CardSessionLinks.Of(card).All(id => ours.Contains(id) || launches.Any(l => CardSessionLinks.Names(l, [id]) && Gone(l, lost)));
    }

    private static bool Gone(LaunchRow row, bool lost) => string.IsNullOrEmpty(row.Step.Run) && (UsedUp(row, lost) || (lost && Over(row)));

    internal static string Key(LaunchId launch) => $"{EventTypes.ItemOpenRequested}:{launch.Value}";

    private static LaunchId Id(BoardCardId card, int attempt) =>
        LaunchId.From("LCH-" + Hex(string.Create(CultureInfo.InvariantCulture, $"wake-first|{card.Value}|{attempt}")));

    internal static string Hex(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
}
