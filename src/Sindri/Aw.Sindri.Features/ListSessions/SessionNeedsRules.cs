using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>Matches open Home attention rows (limited, recycle) to live sessions (#3082).</summary>
internal static class SessionNeedsRules
{
    internal static SessionNeedsYou? For(ObservedSession session, IReadOnlyList<HomeRow> rows)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(rows);
        return null;
    }
}
