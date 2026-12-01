namespace Aw.Sindri.Core.Home;

/// <summary>
/// The tray count (Home spec §6.3): the open rows of the notifying kinds. It is the one count in the app; `thread-reply`, `keyword` and the other
/// non-notifying kinds never count, and neither does a snoozed, done or muted row.
/// </summary>
public static class HomeTray
{
    /// <summary>Whether a row of <paramref name="kind"/> notifies: a toast when it enters Needs you, and a place in the tray count.</summary>
    /// <param name="kind">The row's kind.</param>
    /// <returns>True for agent-asking, decision, question, review-requested, run-failed, mention and dm.</returns>
    public static bool Notifies(HomeKind kind) =>
        kind is HomeKind.AgentAsking or HomeKind.Decision or HomeKind.Question or HomeKind.ReviewRequested or HomeKind.RunFailed or HomeKind.Mention or HomeKind.Dm;

    /// <summary>The tray count over <paramref name="rows"/>.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>How many are open and of a notifying kind.</returns>
    public static int Count(IEnumerable<HomeRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return rows.Count(static r => r.State == HomeState.Open && Notifies(r.Kind));
    }
}
