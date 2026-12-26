using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>How a card's session link names a launched agent; reply and link use the same rule.</summary>
internal static class CardSessionLinks
{
    /// <summary>The id of a link written '&lt;agent&gt;/&lt;id&gt;', '&lt;agent&gt;:&lt;id&gt;' or as the id alone.</summary>
    internal static string Id(string reference) => reference[(reference.LastIndexOfAny(['/', ':']) + 1)..];

    /// <summary>Whether a history line links a session to its card.</summary>
    internal static bool IsLink(BoardCardHistoryRow line) =>
        line is { Change: BoardCardChange.Linked, Target: { } target } && string.Equals(BoardCardTarget.Kind(target), nameof(BoardCardLinkKind.Session), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether an actor is a person: at this computer, or on a paired device.</summary>
    internal static bool ByPerson(string actor) => actor.StartsWith("human:", StringComparison.Ordinal) || actor.StartsWith("remote:", StringComparison.Ordinal);

    /// <summary>Whether an actor is Sindri itself, such as a workflow.</summary>
    internal static bool ByService(string actor) => actor.StartsWith("service:", StringComparison.Ordinal);

    /// <summary>A launch's session as a card links it and the terminal route takes it.</summary>
    internal static string RefOf(LaunchId launch) => "claude-code/" + LaunchSessionName.For(launch);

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

    internal static bool Names(LaunchRow launch, HashSet<string> ids) =>
        ids.Contains(LaunchSessionName.For(launch.Id))
        || (launch.SessionId is { } known && ids.Contains(known.Value))
        || (launch.ReportedSessionId is { } reported && ids.Contains(reported.Value));
}
