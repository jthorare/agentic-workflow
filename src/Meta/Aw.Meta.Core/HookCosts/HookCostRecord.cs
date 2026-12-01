namespace Aw.Meta.Core.HookCosts;

/// <summary>One hook call, as its record line holds it (docs/hooks/hook-costs.md).</summary>
/// <param name="Provider">claude, codex or cursor.</param>
/// <param name="Hook">The hook.</param>
/// <param name="Ts">Unix seconds when the call ended; null when unknown.</param>
/// <param name="Rc">The hook's exit code; null when unknown.</param>
/// <param name="Us">The wall time in microseconds; null means unknown, never 0.</param>
/// <param name="Out">Bytes written to stdout (0 when not recorded).</param>
/// <param name="Err">Bytes written to stderr (0 when not recorded).</param>
public sealed record HookCostRecord(string Provider, string Hook, long? Ts, int? Rc, long? Us, long Out, long Err)
{
    /// <summary>Whether the hook did not run: the budget skip answered for it (the record's "skip":1). Such a call is counted apart and is in no time, byte or budget figure.</summary>
    public bool BudgetSkip { get; init; }

    /// <summary>Whether the hook's own watchdog ended the call (the record's "wd":1). Such a call is a call of the hook, counted apart, and its time is in no percentile.</summary>
    public bool WatchdogKill { get; init; }
}
