namespace Aw.Meta.Core.HookCosts;

/// <summary>Sums hook cost records per provider and hook.</summary>
public static class HookCostStats
{
    /// <summary>One row per provider and hook, the most wall time first.</summary>
    /// <param name="records">The records.</param>
    /// <returns>The rows.</returns>
    public static IReadOnlyList<HookCostRow> Rows(IEnumerable<HookCostRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        throw new NotSupportedException("red: summing per provider and hook is not built yet");
    }

    /// <summary>The nearest-rank percentile of the timed calls, in microseconds.</summary>
    /// <param name="records">The records.</param>
    /// <param name="percent">1 to 100.</param>
    /// <returns>The percentile, or null when no call was timed.</returns>
    public static long? PercentileUs(IEnumerable<HookCostRecord> records, int percent)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentOutOfRangeException.ThrowIfNegative(percent);
        throw new NotSupportedException("red: the percentile is not built yet");
    }
}
