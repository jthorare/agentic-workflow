namespace Aw.Meta.Core.HookCosts;

/// <summary>The budgets a hook can have, each per session.</summary>
public static class HookBudgetKeys
{
    /// <summary>The 95th percentile of the hook's wall time, in milliseconds, over the timed calls its watchdog did not end.</summary>
    public const string DurationMs = "durationMs";

    /// <summary>The bytes the hook wrote to stdout, summed.</summary>
    public const string OutBytes = "outBytes";

    /// <summary>How often the hook ran.</summary>
    public const string Calls = "calls";

    /// <summary>How often the hook's own watchdog ended a call. Such a call is in no percentile, and this budget never skips a hook.</summary>
    public const string WatchdogKills = "watchdogKills";

    private const string Prefix = "AW_HOOK_BUDGET_";

    /// <summary>Every key.</summary>
    public static IReadOnlyList<string> All { get; } = [DurationMs, OutBytes, Calls, WatchdogKills];

    /// <summary>The environment variable that sets one budget: AW_HOOK_BUDGET_&lt;HOOK&gt;_&lt;KEY&gt;, upper case, with every character of the hook that is no letter or digit as "_" (done-gate, durationMs: AW_HOOK_BUDGET_DONE_GATE_DURATIONMS).</summary>
    /// <param name="hook">The hook.</param>
    /// <param name="key">The budget key.</param>
    /// <returns>The variable's name.</returns>
    public static string Variable(string hook, string key)
    {
        ArgumentNullException.ThrowIfNull(hook);
        ArgumentNullException.ThrowIfNull(key);
        return string.Concat(Prefix, string.Concat(hook.Select(static c => char.IsAsciiLetterOrDigit(c) ? char.ToUpperInvariant(c) : '_')), "_", key.ToUpperInvariant());
    }
}
