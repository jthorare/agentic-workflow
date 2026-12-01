namespace Aw.Meta.Core.HookCosts;

/// <summary>The pure budget decisions: what a session's records show per hook and key, and what changed since the last check.</summary>
internal static class HookBudgetRules
{
    /// <summary>
    /// The timed calls a hook needs in a session before a budget breach may skip it. The p95 is the nearest-rank one
    /// (HookCostStats.PercentileUs: the call at ceil(0.95 * n)), so for every n under 20 it is the slowest call, and one slow
    /// call would switch the hook off for the whole session. 20 is the smallest n where it is the second slowest. The over
    /// notice and the flag don't wait for it.
    /// </summary>
    internal const int MinTimedCallsToSkip = 20;

    private const int DenyExitCode = 2;
    private const int Percentile = 95;
    private const double MicrosPerMilli = 1000d;

    /// <summary>One session's records measured against the budgets, per hook and key. A hook with no timed call has no durationMs measure.</summary>
    internal static IReadOnlyList<HookMeasure> Measures(IReadOnlyList<HookCostRecord> records, HookBudgetTable table)
    {
        var measures = new List<HookMeasure>();
        // A call the budget skip answered did not run the hook: it moves no figure, so a skipped hook stays over for its session.
        foreach (var group in records.Where(static r => !r.BudgetSkip).GroupBy(static r => r.Hook, StringComparer.Ordinal).OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            var (hook, calls) = (group.Key, group.ToList());
            // A hook that denied (exit 2) is one that can deny: it must always run, whatever the lists say.
            var mandatory = table.Mandatory(hook) || calls.Exists(static r => r.Rc == DenyExitCode);
            if (HookCostStats.PercentileUs(calls, Percentile) is { } us)
            {
                measures.Add(new HookMeasure(hook, HookBudgetKeys.DurationMs, (long)Math.Round(us / MicrosPerMilli, MidpointRounding.AwayFromZero), table.Limit(hook, HookBudgetKeys.DurationMs), mandatory));
            }

            measures.Add(new HookMeasure(hook, HookBudgetKeys.OutBytes, calls.Sum(static r => r.Out), table.Limit(hook, HookBudgetKeys.OutBytes), mandatory));
            measures.Add(new HookMeasure(hook, HookBudgetKeys.Calls, calls.Count, table.Limit(hook, HookBudgetKeys.Calls), mandatory));
            // The calls the hook's watchdog ended have their own budget: they are out of the p95 above (HookCostStats.PercentileUs).
            measures.Add(new HookMeasure(hook, HookBudgetKeys.WatchdogKills, calls.Count(static r => r.WatchdogKill), table.Limit(hook, HookBudgetKeys.WatchdogKills), mandatory));
        }

        return measures;
    }

    /// <summary>Whether the session holds enough timed calls of the hook to skip it: calls the hook ran to its end, with a known time (the calls behind the p95).</summary>
    internal static bool EnoughToSkip(IReadOnlyList<HookCostRecord> records, string hook) =>
        records.Where(r => !r.BudgetSkip && !r.WatchdogKill && r.Us is not null && string.Equals(r.Hook, hook, StringComparison.Ordinal)).Skip(MinTimedCallsToSkip - 1).Any();

    /// <summary>Whether being over this budget may skip the hook. The watchdog kill budget never does: it only tells the owner.</summary>
    internal static bool CanSkip(string key) => !string.Equals(key, HookBudgetKeys.WatchdogKills, StringComparison.Ordinal);

    /// <summary>The session's over entries now, and one notice per budget that went over or came back since <paramref name="before"/>.</summary>
    internal static (IReadOnlyList<HookOverEntry> Over, IReadOnlyList<HookBudgetNotice> Notices) Judge(HookSessionRead session, IReadOnlyList<HookOverEntry> before, HookBudgetTable table, DateTimeOffset at)
    {
        var measures = Measures(session.Records, table);
        var over = new List<HookOverEntry>();
        var notices = new List<HookBudgetNotice>();
        var overMeasures = measures.Where(static m => m.IsOver).ToList();
        // The wrapper skips a hook that may be skipped (its setting, not mandatory) when it is over a budget that may skip it and the session holds enough timed calls.
        HashSet<string> skipped = [.. overMeasures.Where(static m => !m.Mandatory && CanSkip(m.Key)).Select(static m => m.Hook).Distinct(StringComparer.Ordinal).Where(hook => table.Skips(hook) && EnoughToSkip(session.Records, hook))];
        foreach (var measure in overMeasures)
        {
            var known = before.FirstOrDefault(e => Same(e, measure));
            var entry = new HookOverEntry(session.Session, measure.Hook, measure.Key, measure.Value, measure.Limit ?? 0, !measure.Mandatory, known?.Since ?? at) { Skipped = !measure.Mandatory && skipped.Contains(measure.Hook) };
            over.Add(entry);
            if (Told(entry, known, table) is { } notice)
            {
                notices.Add(notice);
            }
        }

        notices.AddRange(before.Where(e => !over.Exists(o => SameBudget(o, e))).Select(gone => CameBack(gone, measures)));
        return (over, notices);
    }

    // A budget that is over now and was not before gets one notice; one that was over, and is skipped now when it was not, gets one as well
    // (the setting was turned on for a hook already over, or the twentieth timed call came).
    private static HookBudgetNotice? Told(HookOverEntry entry, HookOverEntry? known, HookBudgetTable table)
    {
        if (known is null)
        {
            return new HookBudgetNotice(entry.Session, entry.Hook, entry.Key, Over: true, entry.Value, entry.Limit, HookBudgetText.WentOver(entry, table.BoxPath, entry.Skipped && CanSkip(entry.Key)));
        }

        return entry.Skipped && !known.Skipped && CanSkip(entry.Key)
            ? new HookBudgetNotice(entry.Session, entry.Hook, entry.Key, Over: true, entry.Value, entry.Limit, HookBudgetText.NowSkipped(entry))
            : null;
    }

    // The notice for an entry that is no longer over: with what the hook shows now, or the kept value when it has no measure left.
    private static HookBudgetNotice CameBack(HookOverEntry gone, IReadOnlyList<HookMeasure> measures)
    {
        var measure = measures.FirstOrDefault(m => Same(gone, m));
        var (value, limit) = (measure?.Value ?? gone.Value, measure?.Limit ?? 0);
        return new HookBudgetNotice(gone.Session, gone.Hook, gone.Key, Over: false, value, limit, HookBudgetText.CameBack(gone, value, limit));
    }

    private static bool SameBudget(HookOverEntry left, HookOverEntry right) =>
        string.Equals(left.Hook, right.Hook, StringComparison.Ordinal) && string.Equals(left.Key, right.Key, StringComparison.Ordinal);

    private static bool Same(HookOverEntry entry, HookMeasure measure) =>
        string.Equals(entry.Hook, measure.Hook, StringComparison.Ordinal) && string.Equals(entry.Key, measure.Key, StringComparison.Ordinal);
}
