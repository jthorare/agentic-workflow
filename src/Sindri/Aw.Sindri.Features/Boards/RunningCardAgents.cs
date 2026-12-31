using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards.WipQueue;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The agents of board cards that take a slot: a card's own agent and the agent of a workflow step on it. An agent whose turn has ended with no work of its own
/// left is idle and takes none, and neither does the agent of a card in a finished column. An agent that never reports the end of a turn takes its slot until it ends.
/// </summary>
internal sealed class RunningCardAgents(IViewReader views, CardAgentIndex sessions, ILaunchFiles files, TimeProvider clock) : IRunningCardAgents
{
    public async ValueTask<Result<IReadOnlyList<RunningCardAgent>>> Read(DateTimeOffset since, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var now = clock.GetUtcNow();
        var recent = listed.Value.Where(l => Runs(l, now) || (l.Mode != LaunchMode.Attach && l.RequestedAt >= since)).ToList();
        if (recent.Count == 0)
        {
            return Results.Success<IReadOnlyList<RunningCardAgent>>([]);
        }

        var linked = await sessions.Read(views, cancellationToken).ConfigureAwait(false);
        var places = linked.IsError ? linked.Error : await Places(cancellationToken).ConfigureAwait(false);
        if (places.IsError)
        {
            return places.Error;
        }

        return await Of(recent, (listed.Value.ToDictionary(static l => l.Id), linked.Value, places.Value), now, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<IReadOnlyList<RunningCardAgent>>> Of(
        List<LaunchRow> recent, (Dictionary<LaunchId, LaunchRow> Launches, FrozenDictionary<string, BoardCardId> Linked, Dictionary<BoardCardId, (BoardId Board, bool Finished)> Places) from,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        List<RunningCardAgent> agents = [];
        foreach (var launch in recent)
        {
            var card = await CardOf(launch, from.Launches, from.Linked, cancellationToken).ConfigureAwait(false);
            if (card.IsError)
            {
                return card.Error;
            }

            if (card.Value is { } id && from.Places.TryGetValue(id, out var place))
            {
                agents.Add(new RunningCardAgent(id, place.Board, launch.RequestedAt, Runs(launch, now) && !place.Finished && !Idle(launch.Id)));
            }
        }

        return agents;
    }

    private static bool Runs(LaunchRow launch, DateTimeOffset now) => launch.Live || (launch.Mode != LaunchMode.Attach && LaunchRules.InFlight(launch, now));

    private bool Idle(LaunchId launch) =>
        files.ReportsTurnEnds(launch) && (files.TurnEndedAt(launch) ?? files.TurnFailedAt(launch)) is not null && files.OwnWorkSince(launch) is null;

    private async ValueTask<Result<Dictionary<BoardCardId, (BoardId Board, bool Finished)>>> Places(CancellationToken cancellationToken)
    {
        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        var cards = boards.IsError ? boards.Error : await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        var columns = boards.Value.ToDictionary(static b => b.Id, static b => b.Columns);
        return cards.Value.ToDictionary(static c => c.Id, c => (c.Board, c.Archived || BoardDoneColumn.Finished(c.Column, columns.GetValueOrDefault(c.Board) ?? [])));
    }

    // a step's agent by its run; the card's own one by its link, or by the link of the launch it continues or takes over from
    private async ValueTask<Result<BoardCardId?>> CardOf(LaunchRow launch, Dictionary<LaunchId, LaunchRow> launches, FrozenDictionary<string, BoardCardId> linked, CancellationToken cancellationToken)
    {
        if (launch.Step.Run is { Length: > 0 } run)
        {
            var row = await views.Get<WorkflowRunRow>(ViewNames.WorkflowRuns, run, cancellationToken).ConfigureAwait(false);
            return row.IsError ? row.Error : Results.Success(CardBoundRun.CardOf(row.Value?.Trigger));
        }

        var seen = new HashSet<LaunchId>();
        for (var at = launch; at is not null && seen.Add(at.Id); at = Before(at, launches))
        {
            foreach (var name in new[] { LaunchSessionName.For(at.Id), at.SessionId?.Value, at.ReportedSessionId?.Value }.OfType<string>())
            {
                if (linked.TryGetValue(name, out var card))
                {
                    return Results.Success<BoardCardId?>(card);
                }
            }
        }

        return Results.Success<BoardCardId?>(value: null);
    }

    private static LaunchRow? Before(LaunchRow launch, Dictionary<LaunchId, LaunchRow> launches) =>
        (launch.Resumes ?? launch.TakesOverFrom) is { } id ? launches.GetValueOrDefault(id) : null;
}
