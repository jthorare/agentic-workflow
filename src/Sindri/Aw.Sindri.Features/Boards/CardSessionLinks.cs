using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>How a card's session link names a launched agent; reply and link use the same rule.</summary>
internal static class CardSessionLinks
{
    /// <summary>The id of a link written '&lt;agent&gt;/&lt;id&gt;', '&lt;agent&gt;:&lt;id&gt;' or as the id alone.</summary>
    internal static string Id(string reference) => reference[(reference.LastIndexOfAny(['/', ':']) + 1)..];

    internal static bool Names(LaunchRow launch, HashSet<string> ids) =>
        ids.Contains(LaunchSessionName.For(launch.Id))
        || (launch.SessionId is { } known && ids.Contains(known.Value))
        || (launch.ReportedSessionId is { } reported && ids.Contains(reported.Value));
}
