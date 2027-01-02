using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The agents a card's own session links started. A wake links its launch on the card and nothing puts it in the session links view, so without this the board shows no
/// agent. An ended launch is left out of the sessions, so a resumed conversation shows once, as its new launch; <see cref="CardEndedAgents"/> reads the same links for it.
/// </summary>
internal sealed class CardLaunches
{
    private const int IndexedCardLimit = 32;
    private static readonly CardLaunches _none = new([], new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));

    private readonly Dictionary<BoardCardId, List<Agent>> _byCard;

    private CardLaunches(Dictionary<BoardCardId, List<Agent>> byCard, IReadOnlySet<string> claimed, IReadOnlySet<string> starting)
    {
        _byCard = byCard;
        Claimed = claimed;
        Starting = starting;
    }

    /// <summary>Every name these agents go by, so no other card takes one of them by its issue key.</summary>
    public IReadOnlySet<string> Claimed { get; }

    /// <summary>The agents that start and that no scan saw yet. The card's seat calls them starting or working, so they count as running.</summary>
    public IReadOnlySet<string> Starting { get; }

    /// <summary>Every launch read; empty when no card's link can name one that runs or ended.</summary>
    public IReadOnlyList<LaunchRow> Launches { get; private init; } = [];

    /// <summary>The ids of the sessions each card links.</summary>
    public IReadOnlyDictionary<BoardCardId, HashSet<string>> Links { get; private init; } = new Dictionary<BoardCardId, HashSet<string>>();

    /// <summary>When the newest start of the card failed, or null. A conversation that can't go on is no failed start: the card's own read says that.</summary>
    public DateTimeOffset? StartFailedAt(BoardCardId card) =>
        Links.TryGetValue(card, out var links)
        && CardSessionLinks.Follow(Launches, links)
            .Where(static l => l.Mode != LaunchMode.Attach)
            .OrderByDescending(static l => l.RequestedAt).ThenByDescending(static l => l.Sequence)
            .FirstOrDefault() is { State: LaunchState.Failed } last
        && string.IsNullOrEmpty(last.Step.Run)
        && !string.Equals(last.Code, SindriErrors.LaunchNoSession.Code, StringComparison.Ordinal)
            ? last.OutcomeAt ?? last.RequestedAt
            : null;

    /// <summary>Reads the launches and the card links once for all of <paramref name="cards"/>.</summary>
    public static async ValueTask<Result<CardLaunches>> Read(IBoardViewReader views, IReadOnlyList<BoardCardRow> cards,
        SessionSnapshot? scan, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (cards.Count == 0)
        {
            return _none;
        }

        var launches = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (launches.IsError
            || (!launches.Value.Any(l => l.StartedProcess || l.State == LaunchState.Failed || Alive(l, now)) && scan is not { Sessions.Count: > 0 }))
        {
            return launches.IsError ? launches.Error : _none;
        }

        var lines = await ReadHistory(views, cards, cancellationToken).ConfigureAwait(false);
        return lines.IsError ? lines.Error : Of(cards, lines.Value, launches.Value, scan, now);
    }

    // why: view_board_card_history indexes card, so single-card and normal board reads avoid scanning all historical rows
    private static async ValueTask<Result<IReadOnlyList<BoardCardHistoryRow>>> ReadHistory(IBoardViewReader views,
        IReadOnlyList<BoardCardRow> cards, CancellationToken cancellationToken)
    {
        if (cards.Count > IndexedCardLimit)
        {
            return await views.List<BoardCardHistoryRow>(ViewNames.BoardCardHistory, cancellationToken).ConfigureAwait(false);
        }

        var rows = new List<BoardCardHistoryRow>();
        foreach (var card in cards)
        {
            var part = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
            if (part.IsError)
            {
                return part.Error;
            }

            rows.AddRange(part.Value);
        }

        return rows;
    }

    /// <summary><paramref name="listed"/> and the card's launched agents that it does not hold under any of their names.</summary>
    public IReadOnlyList<string> Add(BoardCardId card, IReadOnlyList<string> listed)
    {
        if (!_byCard.TryGetValue(card, out var agents))
        {
            return listed;
        }

        var held = listed.Select(BoardLiveSessionMetadata.BareId).ToHashSet(StringComparer.Ordinal);
        return [.. listed, .. agents.Where(a => !a.Names.Any(held.Contains)).Select(static a => a.Ref)];
    }

    /// <summary>Whether an agent runs under this launch, or may any moment.</summary>
    internal static bool Alive(LaunchRow launch, DateTimeOffset now) => launch.Mode != LaunchMode.Attach && (launch.Live || LaunchRules.InFlight(launch, now));

    private static CardLaunches Of(IReadOnlyList<BoardCardRow> cards, IReadOnlyList<BoardCardHistoryRow> lines, IReadOnlyList<LaunchRow> launches, SessionSnapshot? scan, DateTimeOffset now)
    {
        var wanted = cards.Select(static c => c.Id).ToHashSet();
        var byCard = new Dictionary<BoardCardId, List<Agent>>();
        var linked = new Dictionary<BoardCardId, HashSet<string>>();
        var claimed = new HashSet<string>(StringComparer.Ordinal);
        var starting = new HashSet<string>(StringComparer.Ordinal);
        foreach (var links in lines.Where(l => wanted.Contains(l.Card) && CardSessionLinks.IsLink(l)).GroupBy(static l => l.Card))
        {
            // why: IsLink is true only for a line that names a target
            var ids = links.Select(static l => CardSessionLinks.Id(BoardCardTarget.Reference(l.Target!))).ToHashSet(StringComparer.Ordinal);
            var followed = CardSessionLinks.Follow(launches, ids);
            var agents = followed.Where(l => Alive(l, now)).Select(l => Of(l, scan, now, starting)).ToList();
            AddObservedLinks(agents, ids, followed, scan, now);
            (byCard[links.Key], linked[links.Key]) = (agents, ids);
            claimed.UnionWith(agents.SelectMany(static a => a.Names));
        }

        return new CardLaunches(byCard, claimed, starting) { Launches = launches, Links = linked };
    }

    // why: a live session linked by hand with no launch row (for example an external terminal session) still shows on the card while observed
    private static void AddObservedLinks(List<Agent> agents, HashSet<string> ids, IReadOnlyList<LaunchRow> followed, SessionSnapshot? scan, DateTimeOffset now)
    {
        if (scan is not { Sessions.Count: > 0 })
        {
            return;
        }

        var taken = agents.SelectMany(static a => a.Names).ToHashSet(StringComparer.Ordinal);
        var ended = followed.Where(l => !Alive(l, now)).ToList();
        var endedIds = ended.Select(static l => l.Id).ToHashSet();
        var endedNames = ended.SelectMany(static l => NamesOf(l, seen: null)).ToHashSet(StringComparer.Ordinal);
        foreach (var session in scan.Sessions)
        {
            var bare = session.Ref.Id.Value;
            if (!ids.Contains(bare) || taken.Contains(bare) || endedNames.Contains(bare) || (session.LaunchId is { } lid && endedIds.Contains(lid)))
            {
                continue;
            }

            _ = taken.Add(bare);
            agents.Add(new Agent(session.Ref.ToString(), [bare]));
        }
    }

    // why: the session a scan saw goes by the ref the session list has; before that, by the ref the card's link and seat have
    private static Agent Of(LaunchRow launch, SessionSnapshot? scan, DateTimeOffset now, HashSet<string> starting)
    {
        var seen = ObservedFor(launch, scan, now);
        if (seen is null && now - (launch.OutcomeAt ?? launch.RequestedAt) < LaunchRules.LostAfter)
        {
            _ = starting.Add(LaunchSessionName.For(launch.Id));
        }

        return new Agent(seen?.Ref.ToString() ?? $"{launch.Target.Value}/{LaunchSessionName.For(launch.Id)}", NamesOf(launch, seen));
    }

    private static ObservedSession? ObservedFor(LaunchRow launch, SessionSnapshot? scan, DateTimeOffset now) =>
        scan?.Sessions.FirstOrDefault(s => s.LaunchId == launch.Id)
        ?? (BoardWorkingSessions.Fresh(scan, now) is { } fresh && fresh.ObservedAt >= (launch.OutcomeAt ?? launch.RequestedAt)
            ? fresh.Sessions.FirstOrDefault(s => s.LaunchId is null && s.Ref.Provider == launch.Target && MatchesSessionId(launch, s.Ref.Id))
            : null);

    private static bool MatchesSessionId(LaunchRow launch, SessionId id) =>
        (launch.SessionId is { } known && known == id) || (launch.ReportedSessionId is { } reported && reported == id);

    /// <summary>Every name one launch's agent goes by, as a bare id.</summary>
    internal static IReadOnlyList<string> NamesOf(LaunchRow launch, ObservedSession? seen)
    {
        string?[] names = [LaunchSessionName.For(launch.Id), seen?.Ref.Id.Value, launch.SessionId?.Value, launch.ReportedSessionId?.Value];
        return [.. names.OfType<string>()];
    }

    private sealed record Agent(string Ref, IReadOnlyList<string> Names);
}
