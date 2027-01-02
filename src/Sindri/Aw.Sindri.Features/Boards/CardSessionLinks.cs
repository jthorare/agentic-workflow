using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>How a card's session link names a launched agent; reply and link use the same rule.</summary>
internal static class CardSessionLinks
{
    /// <summary><see cref="LaunchReference.Session"/>.</summary>
    internal static string Id(string reference) => LaunchReference.Session(reference);

    /// <summary>Whether a history line links a session to its card.</summary>
    internal static bool IsLink(BoardCardHistoryRow line) =>
        line is { Change: BoardCardChange.Linked, Target: { } target } && string.Equals(BoardCardTarget.Kind(target), nameof(BoardCardLinkKind.Session), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether an actor is a person: at this computer, or on a paired device.</summary>
    internal static bool ByPerson(string actor) => actor.StartsWith("human:", StringComparison.Ordinal) || actor.StartsWith("remote:", StringComparison.Ordinal);

    /// <summary>Whether an actor is Sindri itself, such as a workflow.</summary>
    internal static bool ByService(string actor) => actor.StartsWith("service:", StringComparison.Ordinal);

    /// <summary>A launch's session as a card links it and the terminal route takes it.</summary>
    internal static string RefOf(string provider, LaunchId launch) => LaunchSessionName.Ref(provider, launch);

    /// <summary>A launch's session as a card links it and the terminal route takes it.</summary>
    internal static string RefOf(AgentId provider, LaunchId launch) => LaunchSessionName.Ref(provider, launch);

    /// <summary>The ids of the sessions the card links.</summary>
    internal static HashSet<string> Of(BoardCardDetail card) =>
        card.Links.Where(static l => string.Equals(l.Kind, nameof(BoardCardLinkKind.Session), StringComparison.OrdinalIgnoreCase))
            .Select(static l => Id(l.Reference)).ToHashSet(StringComparer.Ordinal);

    /// <summary>The launches the links name, and every launch that continues one of their conversations.</summary>
    internal static IReadOnlyList<LaunchRow> Follow(IReadOnlyList<LaunchRow> launches, HashSet<string> ids)
    {
        var conversations = launches.Where(l => Names(l, ids)).Select(static l => l.ResumableId?.Value).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return [.. launches.Where(l => Names(l, ids) || (l.ResumableId is { } session && conversations.Contains(session.Value)))];
    }

    /// <summary>The launches of the card's workflow runs, including unlinked run_skill steps.</summary>
    internal static IReadOnlyList<LaunchRow> StepLaunches(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, CardRunLookup runs)
    {
        var runIds = runs.Of(card.Card.Id.Value).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        return [.. launches.Where(l => l.Step.Run is { } run && runIds.Contains(run))];
    }

    /// <summary>Every launch tied to the card, across both linked sessions and its workflow runs, deduplicated by id.</summary>
    internal static IReadOnlyList<LaunchRow> OfCard(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, CardRunLookup runs) =>
        [.. Follow(launches, Of(card)).Concat(StepLaunches(card, launches, runs)).DistinctBy(static l => l.Id)];

    internal static bool Names(LaunchRow launch, HashSet<string> ids) => LaunchReference.Names(launch, ids);
}
