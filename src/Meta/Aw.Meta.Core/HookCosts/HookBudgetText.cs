using System.Globalization;

namespace Aw.Meta.Core.HookCosts;

/// <summary>The words of the budget notices.</summary>
internal static class HookBudgetText
{
    private const long MillisPerSecond = 1000;

    /// <summary>The observed value against the budget: "p95 12.1 s > 10 s", "out 70000 B > 65536 B", "calls 6000 > 5000", "watchdog kills 4 > 3".</summary>
    internal static string Observed(string key, long value, long limit) => Compared(key, value, limit, ">");

    /// <summary>The hook went over a budget; <paramref name="skipped"/> when the wrapper skips it from now on.</summary>
    internal static string WentOver(HookOverEntry entry, string boxPath, bool skipped) =>
        $"hook {entry.Hook} is over budget in session {entry.Session}: {Observed(entry.Key, entry.Value, entry.Limit)}. To change the budget, set {HookBudgetKeys.Variable(entry.Hook, entry.Key)}, or hooks.{entry.Hook}.{entry.Key} in {boxPath}"
        + (skipped ? $". The hook is skipped for the rest of this session (hooks.{entry.Hook}.enforce is skip); to run it again, set {HookBudgetTable.EnforceVariable(entry.Hook)}=notice or hooks.{entry.Hook}.enforce to notice" : string.Empty);

    /// <summary>The hook was already over a budget, and the wrapper skips it from now on.</summary>
    internal static string NowSkipped(HookOverEntry entry) =>
        $"hook {entry.Hook} is over budget in session {entry.Session} and is now skipped for the rest of this session (hooks.{entry.Hook}.enforce is skip): {Observed(entry.Key, entry.Value, entry.Limit)}. To run it again, set {HookBudgetTable.EnforceVariable(entry.Hook)}=notice or hooks.{entry.Hook}.enforce to notice";

    /// <summary>The hook came back under a budget (or the budget is gone: limit 0).</summary>
    internal static string CameBack(HookOverEntry entry, long value, long limit) =>
        limit > 0
            ? $"hook {entry.Hook} is back under budget in session {entry.Session}: {Compared(entry.Key, value, limit, "<=")} ({HookBudgetKeys.Variable(entry.Hook, entry.Key)}, hooks.{entry.Hook}.{entry.Key})"
            : $"hook {entry.Hook} has no {entry.Key} budget any more in session {entry.Session} ({HookBudgetKeys.Variable(entry.Hook, entry.Key)}, hooks.{entry.Hook}.{entry.Key})";

    private static string Compared(string key, long value, long limit, string sign) => key switch
    {
        HookBudgetKeys.DurationMs => $"p95 {Duration(value)} {sign} {Duration(limit)}",
        HookBudgetKeys.OutBytes => string.Create(CultureInfo.InvariantCulture, $"out {value} B {sign} {limit} B"),
        HookBudgetKeys.WatchdogKills => string.Create(CultureInfo.InvariantCulture, $"watchdog kills {value} {sign} {limit}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{key} {value} {sign} {limit}"),
    };

    private static string Duration(long millis) =>
        millis >= MillisPerSecond
            ? string.Create(CultureInfo.InvariantCulture, $"{millis / (double)MillisPerSecond:0.###} s")
            : string.Create(CultureInfo.InvariantCulture, $"{millis} ms");
}
