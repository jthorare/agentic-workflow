namespace Aw.Meta.Core.HookCosts;

/// <summary>Sums hook cost records per provider and hook.</summary>
public static class HookCostStats
{
    private const double MicrosPerMilli = 1000d;

    /// <summary>One row per provider and hook, the most wall time first.</summary>
    /// <param name="records">The records.</param>
    /// <returns>The rows.</returns>
    public static IReadOnlyList<HookCostRow> Rows(IEnumerable<HookCostRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return
        [
            .. records
                .GroupBy(static r => (r.Provider, r.Hook))
                .Select(static g => Row(g.Key.Provider, g.Key.Hook, [.. g]))
                .OrderByDescending(static r => r.TotalMs)
                .ThenBy(static r => r.Provider, StringComparer.Ordinal)
                .ThenBy(static r => r.Hook, StringComparer.Ordinal),
        ];
    }

    /// <summary>The nearest-rank percentile of the timed calls, in microseconds. A call the hook's watchdog ended is left out: it lasted as long as the watchdog allows, whatever the hook did.</summary>
    /// <param name="records">The records.</param>
    /// <param name="percent">1 to 100.</param>
    /// <returns>The percentile, or null when no such call was timed.</returns>
    public static long? PercentileUs(IEnumerable<HookCostRecord> records, int percent)
    {
        ArgumentNullException.ThrowIfNull(records);
        long[] timed = [.. records.Where(static r => r.Us is not null && !r.WatchdogKill).Select(static r => r.Us ?? 0).Order()];
        return timed.Length == 0 ? null : timed[Math.Clamp((int)Math.Ceiling(percent / 100d * timed.Length) - 1, 0, timed.Length - 1)];
    }

    // The figures are over the calls the hook ran; a call the budget skip answered is only counted. A call the watchdog ended is
    // a call (its time and bytes are in the sums) and is in no percentile.
    private static HookCostRow Row(string provider, string hook, List<HookCostRecord> all)
    {
        List<HookCostRecord> calls = [.. all.Where(static r => !r.BudgetSkip)];
        var codes = calls
            .GroupBy(static r => r.Rc)
            .OrderBy(static g => g.Key is null)
            .ThenBy(static g => g.Key)
            .Select(static g => new HookRcCount(g.Key, g.Count()));
        return new HookCostRow(
            provider,
            hook,
            calls.Count,
            calls.Count(static r => r.Us is null),
            PercentileUs(calls, 50) / MicrosPerMilli,
            PercentileUs(calls, 95) / MicrosPerMilli,
            calls.Sum(static r => r.Us ?? 0) / MicrosPerMilli,
            calls.Sum(static r => r.Out),
            calls.Sum(static r => r.Err),
            [.. codes])
        {
            BudgetSkips = all.Count - calls.Count,
            WatchdogKills = calls.Count(static r => r.WatchdogKill),
        };
    }
}
