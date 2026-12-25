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

    internal static bool Names(LaunchRow launch, HashSet<string> ids) =>
        ids.Contains(LaunchSessionName.For(launch.Id))
        || (launch.SessionId is { } known && ids.Contains(known.Value))
        || (launch.ReportedSessionId is { } reported && ids.Contains(reported.Value));
}
