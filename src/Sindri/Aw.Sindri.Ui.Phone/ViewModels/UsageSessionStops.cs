using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The sessions Sindri launched that stand on a usage limit, as the Usage tab says them (issue 5953).</summary>
internal static class UsageSessionStops
{
    internal static IReadOnlyList<UsageStop> From(SessionList list, UsageLimitsView limits, TimeProvider clock) =>
        [.. list.Sessions.Where(static s => s.LimitedSince is not null).Select(s => Stop(s, limits, clock))];

    private static UsageStop Stop(SessionRowView session, UsageLimitsView limits, TimeProvider clock)
    {
        var since = "Since " + UsageCards.When(session.LimitedSince.GetValueOrDefault(), clock.GetUtcNow(), clock.LocalTimeZone);
        // why: the figures are of the owner's own sign-in, and a session of another one must not be given them
        var left = session.LimitOnOwnAccount ? UsageCards.Holding(session.Provider, limits, clock, session.LimitedSince.GetValueOrDefault()) : null;
        return new(Place(session) + ": " + session.ProviderLabel + " stopped at its usage limit") { Detail = left is null ? since : since + ". " + left };
    }

    // why: a session with no title is found by where it works
    private static string Place(SessionRowView session)
    {
        if (!string.IsNullOrWhiteSpace(session.Title))
        {
            return session.Title;
        }

        var tree = session.Worktree?.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        var parts = new[] { session.Repo, tree }.Where(static p => p is not null).ToList();
        return parts.Count == 0 ? session.Id : string.Join(", ", parts);
    }
}
