using Aw.Sindri.Core.Views;
namespace Aw.Sindri.Core.NeedsYou;

/// <summary>
/// The order of the human's list: urgency (pulse, colour, calm), then since, then id. Among the colour rows the questions and the asking agents come first, newest first,
/// and the failed runs last, grouped by workflow.
/// </summary>
public static class NeedsYouOrder
{
    /// <summary>Compares two rows.</summary>
    /// <param name="left">A row.</param>
    /// <param name="right">Another row.</param>
    /// <returns>Negative when <paramref name="left"/> comes first.</returns>
    public static int Compare(NeedsYouRow left, NeedsYouRow right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        var byUrgency = Rank(left.Urgency).CompareTo(Rank(right.Urgency));
        if (byUrgency != 0)
        {
            return byUrgency;
        }

        var bySince = left.Since.CompareTo(right.Since);
        return bySince != 0 ? bySince : string.CompareOrdinal(left.Id.Value, right.Id.Value);
    }

    /// <summary>The rows in order.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The sorted rows.</returns>
    public static IReadOnlyList<NeedsYouRow> Sort(IEnumerable<NeedsYouRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var sorted = rows.ToList();
        sorted.Sort(Compare);
        var colour = sorted.Where(static r => r.Urgency == Urgency.Colour).ToList();
        return
        [
            .. sorted.Where(static r => r.Urgency == Urgency.Pulse),
            .. colour.Where(static r => Waits(r.Kind)).Reverse(),   // why: a question waits for an answer, so the newest one is on top
            .. colour.Where(static r => !Waits(r.Kind) && r.Kind != NeedsYouKind.RunFailed),
            .. FailedRuns(colour),
            .. sorted.Where(static r => r.Urgency == Urgency.Calm),
        ];
    }

    private static bool Waits(NeedsYouKind kind) => kind is NeedsYouKind.Question or NeedsYouKind.AgentAsks;

    // why: one broken schedule fails many times, so a workflow's failed runs sit together: the workflow that failed last first, newest run first.
    // A run's subject is '<slug>.<revision>:<occurrence>' (NeedsYouRows.RunSubject), and a slug holds no '.'.
    private static IEnumerable<NeedsYouRow> FailedRuns(IEnumerable<NeedsYouRow> rows) =>
        rows.Where(static r => r.Kind == NeedsYouKind.RunFailed)
            .Reverse()
            .GroupBy(static r => r.Subject.Id.Value.Split('.')[0], StringComparer.Ordinal)
            .SelectMany(static workflow => workflow);

    private static int Rank(Urgency urgency) => urgency switch
    {
        Urgency.Pulse => 0,
        Urgency.Colour => 1,
        Urgency.Calm => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(urgency), urgency, "not an urgency"),
    };
}
