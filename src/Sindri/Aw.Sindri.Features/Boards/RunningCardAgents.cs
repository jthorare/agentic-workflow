using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards.WipQueue;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The agents of board cards that take a slot: a card's own agent and the agent of a workflow step on it. An agent whose turn has ended, with no work of its own
/// left and no message on its way, is idle and takes none. Neither does one that only waits for its own background work, such as a watch on a pull request's checks (<see cref="_watches"/>), and neither does an agent that was asked for before its card came into a finished column. An agent that never reports the end of a turn takes its slot until it ends.
/// </summary>
[AwService(AwServiceLifetime.Scoped, typeof(IRunningCardAgents))]
internal sealed class RunningCardAgents(IBoardViewReader views, CardAgentIndex index,
    ILaunchSignals files, ICardWakes wakes, TimeProvider clock) : IRunningCardAgents
{
    // why: a build or a test that an agent left in the background is over by then, or waits for a slot of the 'heavy' lock. What runs longer is a watch: on 2026-12-31 seven of
    // thirty-one sessions held a slot for one (#7566). A tool call of a background subagent starts the time again
    private static readonly TimeSpan _watches = TimeSpan.FromMinutes(10);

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

            var runs = Runs(launch, now);
            var works = runs && !from.History.Freed(id, place, launch.RequestedAt)
                ? await Works(launch.Id, now, cancellationToken).ConfigureAwait(false)
                : false;
            if (works.IsError)
            {
                return works.Error;
            }

            agents.Add(new RunningCardAgent(id, place.Board, launch.RequestedAt, works.Value, runs));
        }

        return agents;
    }

    private static bool Runs(LaunchRow launch, DateTimeOffset now) => launch.Live || (launch.Mode != LaunchMode.Attach && LaunchRules.InFlight(launch, now));

    // why: an agent that came back for a message shows an ended turn until the message is typed, and it works right after that
    private async ValueTask<Result<bool>> Works(LaunchId launch, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (CardAgentTurns.Over(files, launch) != true || (files.OwnWorkSince(launch) is { } since && now - since < _watches))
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
