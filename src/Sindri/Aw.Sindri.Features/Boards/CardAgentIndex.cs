using System.Collections.Concurrent;
using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// What the limit on agents at a time reads from the views, each part read again only when its view changed: every waiting card asks at every delivery
/// pass, and forty of them must not list all launches and cards forty times.
/// </summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class CardAgentIndex
{
    private const string SessionTarget = nameof(BoardCardLinkKind.Session) + ":";

    private readonly KeptViewRead<FrozenDictionary<LaunchId, LaunchRow>> _launches = new(ViewNames.Launches, FreshLaunches);
    private readonly KeptViewRead<CardAgentHistory> _history = new(ViewNames.BoardCardHistory, FreshHistory);
    private readonly KeptViewRead<FrozenDictionary<BoardCardId, CardAgentPlace>> _places = new(ViewNames.BoardCards, FreshPlaces);

    // why: a run's trigger is written once, so its card never changes; a run the view does not show yet is asked for again
    private readonly ConcurrentDictionary<string, BoardCardId?> _runs = new(StringComparer.Ordinal);

    /// <summary>The card a workflow run was started for, or null.</summary>
    internal async ValueTask<Result<BoardCardId?>> CardOfRun(IBoardViewReader views, string run, CancellationToken cancellationToken)
    {
        if (_runs.TryGetValue(run, out var known))
        {
            return Results.Success(known);
        }

        var row = await views.Get<WorkflowRunRow>(ViewNames.WorkflowRuns, run, cancellationToken).ConfigureAwait(false);
        if (row.IsError || row.Value is not { } found)
        {
            return row.IsError ? row.Error : Results.Success<BoardCardId?>(value: null);
        }

        var card = CardBoundRun.CardOf(found.Trigger);
        _runs[run] = card;
        return Results.Success(card);
    }

    /// <summary>The launches by id.</summary>
    internal ValueTask<Result<FrozenDictionary<LaunchId, LaunchRow>>> Launches(IBoardViewReader views, CancellationToken cancellationToken) =>
        _launches.Read(views, cancellationToken);

    /// <summary>The card of each linked session's id, and when each card came into its column.</summary>
    internal ValueTask<Result<CardAgentHistory>> History(IBoardViewReader views, CancellationToken cancellationToken) =>
        _history.Read(views, cancellationToken);

    /// <summary>Where each card is.</summary>
    internal ValueTask<Result<FrozenDictionary<BoardCardId, CardAgentPlace>>> Places(IBoardViewReader views, CancellationToken cancellationToken) =>
        _places.Read(views, cancellationToken);

    private static async ValueTask<Result<FrozenDictionary<LaunchId, LaunchRow>>> FreshLaunches(IBoardViewReader views, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        return listed.IsError ? listed.Error : listed.Value.ToFrozenDictionary(static l => l.Id);
    }

    // why: by the column's name alone. The last column of a board without 'Done', such as 'Review', can have a skill of its own, and its agents work
    private static async ValueTask<Result<FrozenDictionary<BoardCardId, CardAgentPlace>>> FreshPlaces(IBoardViewReader views,
        CancellationToken cancellationToken)
    {
        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        return cards.IsError ? cards.Error : cards.Value.ToFrozenDictionary(static c => c.Id, static c => new CardAgentPlace(c.Board, c.Archived, BoardDoneColumn.Is(c.Column)));
    }

    private static async ValueTask<Result<CardAgentHistory>> FreshHistory(IBoardViewReader views, CancellationToken cancellationToken)
    {
        var history = await views.List<BoardCardHistoryRow>(ViewNames.BoardCardHistory, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        var cards = new Dictionary<string, BoardCardId>(StringComparer.Ordinal);
        var entered = new Dictionary<BoardCardId, DateTimeOffset>();
        foreach (var line in history.Value.OrderBy(static l => l.Sequence))
        {
            if (line.Column is not null)
            {
                entered[line.Card] = line.At;
            }

            if (line.IsHold() && line.Target is { } target && target.StartsWith(SessionTarget, StringComparison.OrdinalIgnoreCase))
            {
                cards[LaunchReference.Session(target)] = line.Card;
            }
        }

        return new CardAgentHistory(cards.ToFrozenDictionary(StringComparer.Ordinal), entered.ToFrozenDictionary());
    }
}
