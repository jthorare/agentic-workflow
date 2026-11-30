namespace Aw.Meta.Core.HookCosts;

/// <summary>One provider's calls of one hook. Time and bytes stay apart: nothing is converted to tokens or money.</summary>
/// <param name="Provider">claude, codex or cursor.</param>
/// <param name="Hook">The hook.</param>
/// <param name="Calls">Every call the hook ran, the ones its watchdog ended included.</param>
/// <param name="UnknownTime">The calls whose time is unknown; they are in no percentile and not in <paramref name="TotalMs"/>.</param>
/// <param name="P50Ms">The median wall time of the timed calls the watchdog did not end; null when there is none.</param>
/// <param name="P95Ms">The 95th percentile of the same calls; null when there is none.</param>
/// <param name="TotalMs">The summed wall time of the timed calls.</param>
/// <param name="OutBytes">Bytes written to stdout.</param>
/// <param name="ErrBytes">Bytes written to stderr.</param>
/// <param name="Rc">The calls by exit code, lowest first, unknown last.</param>
public sealed record HookCostRow(string Provider, string Hook, int Calls, int UnknownTime, double? P50Ms, double? P95Ms, double TotalMs, long OutBytes, long ErrBytes, IReadOnlyList<HookRcCount> Rc)
{
    /// <summary>The calls the budget skip answered instead of the hook. They are not in <see cref="Calls"/> or any other figure of the row.</summary>
    public int BudgetSkips { get; init; }

    /// <summary>The calls the hook's own watchdog ended. They are in <see cref="Calls"/>, the bytes and <see cref="TotalMs"/>, and in no percentile.</summary>
    public int WatchdogKills { get; init; }
}
