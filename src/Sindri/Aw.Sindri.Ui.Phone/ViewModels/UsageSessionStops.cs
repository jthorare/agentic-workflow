using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The sessions Sindri launched that stand on a usage limit, as the Usage tab says them (issue 5953).</summary>
internal static class UsageSessionStops
{
    internal static IReadOnlyList<UsageStopCard> From(SessionList list, UsageLimitsView limits, PhoneTime time) =>
        [.. list.Sessions.Where(static s => s.LimitedSince is not null).Select(s => Stop(s, limits, time))];

    private static UsageStopCard Stop(SessionRowView session, UsageLimitsView limits, PhoneTime time)
    {
        var since = "Since " + time.Past(session.LimitedSince.GetValueOrDefault());
        // why: the figures are of the owner's own sign-in, and a session of another one must not be given them
        var left = session.LimitOnOwnAccount ? UsageCards.Holding(session.Provider, limits, time, session.LimitedSince.GetValueOrDefault()) : null;
        var stop = new UsageStop(Place(session) + ": " + session.ProviderLabel + " stopped at its usage limit") { Detail = left is null ? since : since + ". " + left };
        return new(session.Ref, stop);
    }

    // why: a session with no title is found by where it works
    private static string Place(SessionRowView session)
    {
        if (!string.IsNullOrWhiteSpace(session.Title))
        {
            return session.Title;
        }

        var where = string.Join(", ", Parts(session));
        return where.Length == 0 ? session.Id : where;
    }

    /// <summary>The repo and then the folder a session works in, each once; none when it says neither.</summary>
    internal static IEnumerable<string> Parts(SessionRowView session)
    {
        var tree = session.Worktree?.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return new[] { session.Repo, tree }.OfType<string>().Where(static p => p.Length > 0).Distinct(StringComparer.Ordinal);
    }
}
