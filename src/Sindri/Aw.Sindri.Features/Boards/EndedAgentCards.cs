using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The agents that ended at once (issue 7063), each with where it stands: the button brings it back, it was asked, or why it stays. A finished or merged card, a hands-off card,
/// an agent that comes back only by its own card's button and one that can't be resumed are left alone, and the person reads why.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class EndedAgentCards(
    IViewReader views,
    CardEndedAgents ended,
    BoardPullReads pulls,
    ICardWakes wakes,
    ISessionSnapshot sessions,
    TimeProvider clock)
{
    /// <summary>The groups a person has something to read about: first those the button is not done with, newest first.</summary>
    internal async ValueTask<Result<IReadOnlyList<EndedAgentGroup>>> Read(CancellationToken cancellationToken)
    {
        var launches = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (launches.IsError)
        {
            return launches.Error;
        }

        // why: a week, so an agent that did not come back is still named after a weekend
        var groups = AgentsEndedTogether.Of(launches.Value, clock.GetUtcNow());
        if (groups.Count == 0)
        {
            return Array.Empty<EndedAgentGroup>();
        }

        var known = await Known(groups, cancellationToken).ConfigureAwait(false);
        if (known.IsError)
        {
            return known.Error;
        }

        var found = new List<EndedAgentGroup>();
        foreach (var group in groups)
        {
            var agents = await AgentsOf(group, known.Value, cancellationToken).ConfigureAwait(false);
            if (agents.IsError)
            {
                return agents.Error;
            }

            found.Add(new EndedAgentGroup(group, agents.Value));
        }

        // why: the sort is stable, so the newest stays first
        return found.Where(g => g.IsShown(clock.GetUtcNow())).OrderByDescending(static g => g.IsOpen).ToList();
    }

    private async ValueTask<Result<List<EndedAgent>>> AgentsOf(AgentsEndedTogether group, Facts facts, CancellationToken cancellationToken)
    {
        var agents = new List<EndedAgent>();
        foreach (var launch in group.Launches)
        {
            var card = facts.Owners.GetValueOrDefault(launch.Id);
            var state = await State(launch, card, facts, cancellationToken).ConfigureAwait(false);
            if (state.IsError)
            {
                return state.Error;
            }

            agents.Add(new EndedAgent(launch, card, state.Value.State, state.Value.Why));
        }

        return agents;
    }

    /// <summary>The id of the one message that asks this launch's agent back, so a second press sends nothing.</summary>
    internal static string Request(LaunchId launch) =>
        new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("together:" + launch.Value)).AsSpan(0, 16)).ToString("D");

    private async ValueTask<Result<(EndedAgentState State, string? Why)>> State(
        LaunchRow launch,
        BoardCardRow? card,
        Facts known,
        CancellationToken cancellationToken)
    {
        var asked = await wakes.Find(Request(launch.Id), cancellationToken).ConfigureAwait(false);
        if (asked.IsError)
        {
            return asked.Error;
        }

        if (asked.Value is { } message)
        {
            // why: a person who brought it back on its card has seen it
            return message.Dropped is not null && card is not null && known.Stays(launch, card, ended) == EndedAgentState.Works
                ? (EndedAgentState.Works, null)
                : After(message, known.Launched.Launches);
        }

        if (card is null)
        {
            return (EndedAgentState.NoCard, null);
        }

        if (known.Stays(launch, card, ended) is { } stays)
        {
            return (stays, null);
        }

        // why: a card with a message that waits already gets its agent back for that one
        var waiting = await wakes.Open(card.Id, cancellationToken).ConfigureAwait(false);
        return waiting.IsError ? waiting.Error
            : (waiting.Value.Any(static w => w is { State: CardWakeState.Waiting, Payload.Length: > 0 }) ? EndedAgentState.Message : EndedAgentState.Can, null);
    }

    // where an agent stands that was asked back, and why it did not come
    private static (EndedAgentState State, string? Why) After(CardWake asked, IReadOnlyList<LaunchRow> launches)
    {
        var why = asked.Dropped ?? Stuck(asked, launches);
        var state = why is not null ? EndedAgentState.Failed
            : asked.State == CardWakeState.Delivered ? EndedAgentState.Back
            : Moves(asked) ? EndedAgentState.Coming
            : EndedAgentState.TakenBack;
        return (state, why);
    }

    private static string? Stuck(CardWake asked, IReadOnlyList<LaunchRow> launches)
    {
        if (asked.State == CardWakeState.Uncertain)
        {
            return "Nobody knows if its message arrived, so look at its terminal.";
        }

        if (asked.Failed)
        {
            return "Its terminal did not take the message.";
        }

        return Moves(asked)
            && launches.Any(l => l.State == LaunchState.Failed && string.Equals(l.Id.Value, asked.Launch, StringComparison.Ordinal))
            ? "Its start failed. Its card says why."
            : null;
    }

    private static bool Moves(CardWake asked) => asked.State is CardWakeState.Waiting or CardWakeState.Dispatched;

    private async ValueTask<Result<Facts>> Known(IReadOnlyList<AgentsEndedTogether> groups, CancellationToken cancellationToken)
    {
        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (boards.IsError)
        {
            return boards.Error;
        }

        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        var shown = boards.Value.Where(static b => !b.Archived).ToDictionary(static b => b.Id);
        var there = cards.Value.Where(c => !c.Archived && shown.ContainsKey(c.Board)).ToList();
        var launched = await CardLaunches.Read(views, there, sessions.Current, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (launched.IsError)
        {
            return launched.Error;
        }

        var owners = Owners(there, launched.Value, [.. groups.SelectMany(static g => g.Launches).Select(static l => l.Id)]);
        var open = await Open(
            [.. owners.Values.Distinct().Where(c => !BoardDoneColumn.Finished(c.Column, shown[c.Board].Columns))],
            cancellationToken).ConfigureAwait(false);
        var resumable = await ended.Of(views, open, launched.Value, cancellationToken).ConfigureAwait(false);
        return resumable.IsError ? resumable.Error : new Facts(owners, [.. open.Select(static c => c.Id)], launched.Value, resumable.Value, clock.GetUtcNow());
    }

    private static Dictionary<LaunchId, BoardCardRow> Owners(List<BoardCardRow> cards, CardLaunches launched, HashSet<LaunchId> wanted)
    {
        var owners = new Dictionary<LaunchId, BoardCardRow>();
        foreach (var card in cards.Where(c => launched.Links.ContainsKey(c.Id)))
        {
            foreach (var launch in CardSessionLinks.Follow(launched.Launches, launched.Links[card.Id]).Where(l => wanted.Contains(l.Id)))
            {
                _ = owners.TryAdd(launch.Id, card);
            }
        }

        return owners;
    }

    // why: a card moves to Done only some time after the merge, and never on a board with Auto-move off
    private async ValueTask<List<BoardCardRow>> Open(List<BoardCardRow> cards, CancellationToken cancellationToken)
    {
        var closed = await pulls.Closed(
            [.. cards.Select(static c => c.PrimaryPr).OfType<string>().Select(BoardSessionScope.NormalPr).Distinct(StringComparer.Ordinal)],
            cancellationToken).ConfigureAwait(false);
        return [.. cards.Where(c => c.PrimaryPr is not { } pr || !closed.TryGetValue(BoardSessionScope.NormalPr(pr), out var pull) || !pull.Merged)];
    }

    // what one read knows about the cards of all groups
    private sealed record Facts(
        IReadOnlyDictionary<LaunchId, BoardCardRow> Owners,
        HashSet<BoardCardId> Open,
        CardLaunches Launched,
        IReadOnlyDictionary<BoardCardId, CardSeatRefusal?> Resumable,
        DateTimeOffset Now)
    {
        /// <summary>Why the button leaves this agent alone, or null.</summary>
        internal EndedAgentState? Stays(LaunchRow launch, BoardCardRow card, CardEndedAgents ended)
        {
            if (!Open.Contains(card.Id))
            {
                return EndedAgentState.Done;
            }

            if (card.HandsOff)
            {
                return EndedAgentState.HandsOff;
            }

            if (CardSessionLinks.Follow(Launched.Launches, Launched.Links[card.Id]).Any(l => CardLaunches.Alive(l, Now)))
            {
                return EndedAgentState.Works;
            }

            if (!Resumable.TryGetValue(card.Id, out var refusal) || ended.Resumes(Launched, card.Id)?.Id != launch.Id)
            {
                return EndedAgentState.NoResume;
            }

            return refusal is not null ? EndedAgentState.Held : CardAgents.ComesBackUnasked(launch.Target.Value) ? null : EndedAgentState.OwnButton;
        }
    }
}
