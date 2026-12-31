using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards.WipQueue;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The agents of board cards that take a slot: a card's own agent and the agent of a workflow step on it. An agent whose turn has ended, with no work of its own
/// left and no message on its way, is idle and takes none, and neither does an agent that was asked for before its card came into a finished column. An agent that never reports the end of a turn takes its slot until it ends.
/// </summary>
[AwService(AwServiceLifetime.Scoped, typeof(IRunningCardAgents))]
internal sealed class RunningCardAgents(IViewReader views, CardAgentIndex index, ILaunchFiles files, ICardWakes wakes, TimeProvider clock) : IRunningCardAgents
{
    public async ValueTask<Result<IReadOnlyList<RunningCardAgent>>> Read(DateTimeOffset since, CancellationToken cancellationToken)
    {
        var listed = await index.Launches(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var now = clock.GetUtcNow();
        var recent = listed.Value.Values.Where(l => Runs(l, now) || (l.Mode != LaunchMode.Attach && l.RequestedAt >= since)).ToList();
        if (recent.Count == 0)
        {
            return Results.Success<IReadOnlyList<RunningCardAgent>>([]);
        }

        var history = await index.History(views, cancellationToken).ConfigureAwait(false);
        var places = history.IsError ? history.Error : await index.Places(views, cancellationToken).ConfigureAwait(false);
        if (places.IsError)
        {
            return places.Error;
        }

        return await Of(recent, (listed.Value, history.Value, places.Value), now, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<IReadOnlyList<RunningCardAgent>>> Of(
        List<LaunchRow> recent, (FrozenDictionary<LaunchId, LaunchRow> Launches, CardAgentHistory History, FrozenDictionary<BoardCardId, CardAgentPlace> Places) from,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        List<RunningCardAgent> agents = [];
        foreach (var launch in recent)
        {
            var card = await CardOf(launch, from.Launches, from.History.Sessions, cancellationToken).ConfigureAwait(false);
            if (card.IsError)
            {
                return card.Error;
            }

            if (card.Value is not { } id || !from.Places.TryGetValue(id, out var place))
            {
                continue;
            }

            var works = Runs(launch, now) && !from.History.Freed(id, place, launch.RequestedAt) ? await Works(launch.Id, cancellationToken).ConfigureAwait(false) : false;
            if (works.IsError)
            {
                return works.Error;
            }

            agents.Add(new RunningCardAgent(id, place.Board, launch.RequestedAt, works.Value));
        }

        return agents;
    }

    private static bool Runs(LaunchRow launch, DateTimeOffset now) => launch.Live || (launch.Mode != LaunchMode.Attach && LaunchRules.InFlight(launch, now));

    // why: an agent that came back for a message shows an ended turn until the message is typed, and it works right after that
    private async ValueTask<Result<bool>> Works(LaunchId launch, CancellationToken cancellationToken)
    {
        if (CardAgentTurns.Over(files, launch) != true || files.OwnWorkSince(launch) is not null)
        {
            return true;
        }

        var coming = await wakes.OpenFor(launch.Value, cancellationToken).ConfigureAwait(false);
        return coming.IsError ? coming.Error : coming.Value.Any(w => w is { Failed: false, Payload.Length: > 0 } && string.Equals(w.Launch, launch.Value, StringComparison.Ordinal));
    }

    // a step's agent by its run; the card's own one by its link, or by the link of the launch it continues or takes over from
    private async ValueTask<Result<BoardCardId?>> CardOf(LaunchRow launch, FrozenDictionary<LaunchId, LaunchRow> launches, FrozenDictionary<string, BoardCardId> linked, CancellationToken cancellationToken)
    {
        if (launch.Step.Run is { Length: > 0 } run)
        {
            return await index.CardOfRun(views, run, cancellationToken).ConfigureAwait(false);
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

    private static LaunchRow? Before(LaunchRow launch, FrozenDictionary<LaunchId, LaunchRow> launches) =>
        (launch.Resumes ?? launch.TakesOverFrom) is { } id ? launches.GetValueOrDefault(id) : null;
}
