using System.Globalization;

namespace Aw.Meta.Core.HookCosts;

/// <summary>What one budget check found.</summary>
/// <param name="Over">Every budget a hook is over now, in every session whose file still exists.</param>
/// <param name="Notices">The changes this check saw.</param>
public sealed record HookBudgetOutcome(IReadOnlyList<HookOverEntry> Over, IReadOnlyList<HookBudgetNotice> Notices)
{
    private const int Shown = 3;

    /// <summary>One line for health: how many budgets are over and the first three, each with the variable that changes it.</summary>
    /// <returns>The line, or null when nothing is over.</returns>
    public string? Line()
    {
        if (Over.Count == 0)
        {
            return null;
        }

        var shown = string.Join("; ", Over.Take(Shown).Select(static e => $"{e.Hook} {HookBudgetText.Observed(e.Key, e.Value, e.Limit)}{(e.Skipped ? ", skipped" : string.Empty)}, set {HookBudgetKeys.Variable(e.Hook, e.Key)}"));
        var more = Over.Count > Shown ? string.Create(CultureInfo.InvariantCulture, $"; +{Over.Count - Shown} more") : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{Over.Count} over budget ({shown}{more})");
    }
}
